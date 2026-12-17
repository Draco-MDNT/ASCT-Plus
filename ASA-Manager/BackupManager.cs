using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Zips a server's saved game (SavedArks + GameUserSettings.ini/Game.ini) into &lt;server&gt;\ASCT-Backups
    /// and keeps only the newest few (BackupsToKeep, default 7).
    /// </summary>
    internal static class BackupManager
    {
        // ARK makes its own timestamped copies like LostColony_WP_03.12.2026_19.25.23.ark, no need to back those up
        private static readonly Regex ArkAutoBackupRegex = new Regex(@"_\d{2}\.\d{2}\.\d{4}_\d{2}\.\d{2}\.\d{2}\.ark$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly HashSet<string> SkippedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".tmp", ".bak", ".profilebak", ".tribebak" };

        public static Task<string> CreateBackupAsync(ASCTServerConfig server, string reason, Action<string>? log = null, bool writeActivity = true)
        {
            return Task.Run(() => CreateBackup(server, reason, log, writeActivity));
        }

        /// <summary>Creates a backup zip and returns its path. Throws if there's nothing to back up.</summary>
        public static string CreateBackup(ASCTServerConfig server, string reason, Action<string>? log = null, bool writeActivity = true)
        {
            string savedDir = Path.Combine(server.GameDirectory, @"ShooterGame\Saved");
            string savedArks = Path.Combine(savedDir, "SavedArks");
            string configDir = Path.Combine(savedDir, @"Config\WindowsServer");

            if (!Directory.Exists(savedArks))
            {
                throw new DirectoryNotFoundException("There's no saved game for this server yet, so there's nothing to back up.");
            }

            Directory.CreateDirectory(server.BackupFolder);

            string safeReason = Regex.Replace(reason, @"[^A-Za-z0-9\-]+", "-").Trim('-');
            string baseName = $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{safeReason}";
            string zipPath = Path.Combine(server.BackupFolder, baseName + ".zip");
            for (int i = 2; File.Exists(zipPath); i++)
            {
                zipPath = Path.Combine(server.BackupFolder, $"{baseName}-{i}.zip");
            }

            string tempPath = zipPath + ".partial";
            log?.Invoke("Backing up the saved game...");

            int skippedLocked = 0;
            using (var zipStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.EnumerateFiles(savedArks, "*", SearchOption.AllDirectories))
                {
                    if (SkippedExtensions.Contains(Path.GetExtension(file)) || ArkAutoBackupRegex.IsMatch(file)) continue;

                    if (!AddFile(zip, file, Path.Combine("SavedArks", Path.GetRelativePath(savedArks, file)))) skippedLocked++;
                }

                foreach (string ini in new[] { "GameUserSettings.ini", "Game.ini" })
                {
                    string iniPath = Path.Combine(configDir, ini);
                    if (File.Exists(iniPath)) AddFile(zip, iniPath, Path.Combine("Config", ini));
                }
            }

            File.Move(tempPath, zipPath);

            if (skippedLocked > 0)
            {
                log?.Invoke($"WARNING: {skippedLocked} file(s) were in use and couldn't be backed up.");
            }

            long sizeMB = new FileInfo(zipPath).Length / (1024 * 1024);
            log?.Invoke($"Backup saved: {Path.GetFileName(zipPath)} ({sizeMB} MB)");
            if (writeActivity) ActivityLog.Write(server.Name, $"Backup saved: {Path.GetFileName(zipPath)} ({sizeMB} MB)");

            PruneOldBackups(server);
            return zipPath;
        }

        private static bool AddFile(ZipArchive zip, string filePath, string entryName)
        {
            try
            {
                // Open with sharing so files the running server has open can still be read
                using var source = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                ZipArchiveEntry entry = zip.CreateEntry(entryName.Replace('\\', '/'), CompressionLevel.Fastest);
                entry.LastWriteTime = File.GetLastWriteTime(filePath);
                using Stream destination = entry.Open();
                source.CopyTo(destination);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static string GetSavedArksFolder(ASCTServerConfig server) =>
            Path.Combine(server.GameDirectory, @"ShooterGame\Saved\SavedArks");

        public static Task RestoreBackupAsync(ASCTServerConfig server, string zipPath, Action<string>? log = null)
        {
            return Task.Run(() => RestoreBackup(server, zipPath, log));
        }

        /// <summary>
        /// Replaces the server's saved game with the one in a backup zip. The current save is backed up first.
        /// The server must be stopped.
        /// </summary>
        public static void RestoreBackup(ASCTServerConfig server, string zipPath, Action<string>? log = null)
        {
            if (server.IsRunning)
            {
                throw new InvalidOperationException("Stop the server before restoring a backup.");
            }

            const string prefix = "SavedArks/";
            string savedArks = GetSavedArksFolder(server);
            string savedArksFull = Path.GetFullPath(savedArks) + Path.DirectorySeparatorChar;

            // Work from a temporary copy so the chosen backup can't be pruned or locked while we restore it
            string tempZip = Path.Combine(Path.GetTempPath(), $"ASCT-restore-{Guid.NewGuid():N}.zip");
            File.Copy(zipPath, tempZip);

            string? replacedFolder = null;
            try
            {
                using ZipArchive zip = ZipFile.OpenRead(tempZip);
                List<ZipArchiveEntry> entries = zip.Entries
                    .Where(e => e.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(e.Name))
                    .ToList();

                if (entries.Count == 0)
                {
                    throw new InvalidDataException("This zip doesn't look like an ASCT backup (there's no SavedArks folder inside it).");
                }

                // Safety net: back up what's there now
                if (Directory.Exists(savedArks) && Directory.EnumerateFiles(savedArks, "*", SearchOption.AllDirectories).Any())
                {
                    CreateBackup(server, "before-restore", log);

                    replacedFolder = savedArks + "_replaced_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    Directory.Move(savedArks, replacedFolder);
                }

                log?.Invoke($"Restoring {Path.GetFileName(zipPath)}...");
                Directory.CreateDirectory(savedArks);

                foreach (ZipArchiveEntry entry in entries)
                {
                    string relative = entry.FullName.Replace('\\', '/').Substring(prefix.Length);
                    string destination = Path.GetFullPath(Path.Combine(savedArks, relative));

                    // Never write outside the save folder
                    if (!destination.StartsWith(savedArksFull, StringComparison.OrdinalIgnoreCase)) continue;

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, true);
                }

                // Restore worked, the old copy is no longer needed (it's in the before-restore backup)
                if (replacedFolder != null)
                {
                    try { Directory.Delete(replacedFolder, true); } catch (Exception) { }
                }

                log?.Invoke("Backup restored.");
                ActivityLog.Write(server.Name, $"Restored backup {Path.GetFileName(zipPath)}.");
            }
            catch (Exception)
            {
                // Put the original save back if we moved it
                if (replacedFolder != null && Directory.Exists(replacedFolder))
                {
                    try
                    {
                        if (Directory.Exists(savedArks)) Directory.Delete(savedArks, true);
                        Directory.Move(replacedFolder, savedArks);
                    }
                    catch (Exception) { }
                }
                throw;
            }
            finally
            {
                try { File.Delete(tempZip); } catch (Exception) { }
            }
        }

        /// <summary>Opens the folder with the server's save files (the map's folder if it exists).</summary>
        public static void OpenSaveFolder(ASCTServerConfig server)
        {
            string savedArks = GetSavedArksFolder(server);
            string mapFolder = Path.Combine(savedArks, server.Map ?? string.Empty);

            string folder = !string.IsNullOrEmpty(server.Map) && Directory.Exists(mapFolder) ? mapFolder : savedArks;

            if (!Directory.Exists(folder))
            {
                throw new DirectoryNotFoundException("This server doesn't have a saved game yet. Start it once to create one.");
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }

        public static void PruneOldBackups(ASCTServerConfig server)
        {
            if (!Directory.Exists(server.BackupFolder)) return;

            int keep = Math.Max(1, ASCTGlobalConfig.Instance.BackupsToKeep);

            foreach (FileInfo old in GetBackups(server).Skip(keep))
            {
                try { old.Delete(); } catch (Exception) { }
            }

            // Leftovers from a backup that was interrupted
            foreach (string partial in Directory.GetFiles(server.BackupFolder, "*.partial"))
            {
                try
                {
                    if (File.GetLastWriteTime(partial) < DateTime.Now.AddHours(-1)) File.Delete(partial);
                }
                catch (Exception) { }
            }
        }

        /// <summary>Backups, newest first.</summary>
        public static List<FileInfo> GetBackups(ASCTServerConfig server)
        {
            if (!Directory.Exists(server.BackupFolder)) return new List<FileInfo>();

            return new DirectoryInfo(server.BackupFolder).GetFiles("*.zip")
                .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static string GetLastBackupText(ASCTServerConfig server)
        {
            try
            {
                List<FileInfo> backups = GetBackups(server);
                if (backups.Count == 0) return "No backups yet";

                return $"Last backup {backups[0].LastWriteTime:MMM d, h:mm tt} · {backups.Count} of {Math.Max(1, ASCTGlobalConfig.Instance.BackupsToKeep)} kept";
            }
            catch (Exception)
            {
                return "No backups yet";
            }
        }

        public static void OpenBackupFolder(ASCTServerConfig server)
        {
            Directory.CreateDirectory(server.BackupFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{server.BackupFolder}\"") { UseShellExecute = true });
        }
    }
}
