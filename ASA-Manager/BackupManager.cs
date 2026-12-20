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
    /// Zips a server's saved game (SavedArks + GameUserSettings.ini/Game.ini) into &lt;server&gt;\ASCT-Backups,
    /// checks it looks right, copies it to the second-copy folder if one is set, and deletes old ones by the
    /// rules in <see cref="BackupPolicy"/> (newest 15, plus one a day for 7 days, plus before-update/restore ones).
    /// </summary>
    internal static class BackupManager
    {
        // ARK makes its own timestamped copies (LostColony_WP_03.12.2026_19.25.23.ark, .arkrbf rollback copies and old
        // .ark.gz ones). They stay in the save folder and can be several times the size of the save, so they're left out.
        private static readonly Regex ArkAutoBackupRegex = new Regex(@"_\d{2}\.\d{2}\.\d{4}_\d{2}\.\d{2}\.\d{2}\.(?:ark|arkrbf|ark\.gz)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Only one backup of a server at a time (timed, manual, phone and Discord can overlap)
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, object> serverLocks = new System.Collections.Concurrent.ConcurrentDictionary<int, object>();

        // Don't repeat the same warning (second copy drive missing...) more than every few hours
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> lastWarned = new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>();
        private static readonly HashSet<string> SkippedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".tmp", ".bak", ".profilebak", ".tribebak" };

        public static Task<string> CreateBackupAsync(ASCTServerConfig server, string reason, Action<string>? log = null, bool writeActivity = true)
        {
            return Task.Run(() => CreateBackup(server, reason, log, writeActivity));
        }

        /// <summary>Creates a backup zip and returns its path. Throws if there's nothing to back up.</summary>
        public static string CreateBackup(ASCTServerConfig server, string reason, Action<string>? log = null, bool writeActivity = true)
        {
            lock (serverLocks.GetOrAdd(server.ID, _ => new object()))
            {
                return CreateBackupLocked(server, reason, log, writeActivity);
            }
        }

        /// <summary>
        /// Like <see cref="CreateBackupAsync"/>, but skips it (returns null) when the save hasn't changed since the last
        /// backup, so an idle or stopped server doesn't fill the folder with identical copies.
        /// </summary>
        public static Task<string?> CreateBackupIfChangedAsync(ASCTServerConfig server, string reason, Action<string>? log = null, bool writeActivity = true)
        {
            return Task.Run<string?>(() =>
            {
                DateTime? last = GetLastBackupTime(server);
                DateTime? changed = GetSaveLastChanged(server);
                if (last.HasValue && changed.HasValue && changed.Value <= last.Value)
                {
                    log?.Invoke($"The save hasn't changed since the last backup ({last.Value:MMM d, h:mm tt}), so no new backup was needed.");
                    return null;
                }
                return CreateBackup(server, reason, log, writeActivity);
            });
        }

        private static string CreateBackupLocked(ASCTServerConfig server, string reason, Action<string>? log, bool writeActivity)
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

            // Does it look right? A damaged or half-written save must not quietly replace the good backups.
            string? problem = CheckBackup(server, tempPath);
            if (problem != null)
            {
                zipPath = Path.Combine(server.BackupFolder, Path.GetFileNameWithoutExtension(zipPath) + "-CHECK.zip");
                for (int i = 2; File.Exists(zipPath); i++) zipPath = Path.Combine(server.BackupFolder, $"{baseName}-CHECK-{i}.zip");
            }

            File.Move(tempPath, zipPath);

            if (skippedLocked > 0)
            {
                log?.Invoke($"WARNING: {skippedLocked} file(s) were in use and couldn't be backed up.");
            }

            long sizeMB = new FileInfo(zipPath).Length / (1024 * 1024);
            log?.Invoke($"Backup saved: {Path.GetFileName(zipPath)} ({sizeMB} MB)");
            if (writeActivity) ActivityLog.Write(server.Name, $"Backup saved: {Path.GetFileName(zipPath)} ({sizeMB} MB)");

            if (problem != null)
            {
                string warning = $"WARNING: This backup looks wrong: {problem}. It's marked -CHECK and older backups are being kept until a good one is made.";
                log?.Invoke(warning);
                ActivityLog.Write(server.Name, warning);
                TrayIcon.Notify(server.Name, "A backup looks wrong. Older backups are being kept.", NotifyKind.Warning);
                DiscordBot.Notify($"⚠️ **{server.Name}**: a backup looks wrong ({problem}). Older backups are being kept until a good one is made.");
            }

            CopyToSecondFolder(server, zipPath, log);
            PruneOldBackups(server);
            return zipPath;
        }

        // ---------------------------------------------------------------- checks

        /// <summary>The map's main save file, e.g. SavedArks\Dragontopia_WP\Dragontopia_WP.ark.</summary>
        public static string? FindMainSave(ASCTServerConfig server)
        {
            string savedArks = GetSavedArksFolder(server);
            if (string.IsNullOrEmpty(server.Map)) return null;
            foreach (string candidate in new[] { Path.Combine(savedArks, server.Map, server.Map + ".ark"), Path.Combine(savedArks, server.Map + ".ark") })
            {
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        /// <summary>Null if the new backup looks fine, otherwise why not.</summary>
        private static string? CheckBackup(ASCTServerConfig server, string newZip)
        {
            try
            {
                string? save = FindMainSave(server);
                if (save == null) return string.IsNullOrEmpty(server.Map) ? null : BackupPolicy.CheckNewBackup(0, null, false, false);

                bool headerOk;
                long saveSize;
                using (var fs = new FileStream(save, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    saveSize = fs.Length;
                    var header = new byte[16];
                    int read = fs.Read(header, 0, 16);
                    // ASA saves are SQLite databases
                    headerOk = read == 16 && System.Text.Encoding.ASCII.GetString(header, 0, 15) == "SQLite format 3";
                }

                // Compare the save inside the zip with the save in the last good backup (not zip sizes: what's
                // included changed in v0.9.5, and compression varies)
                long? previous = null;
                string entryName = Path.GetFileName(save);
                foreach (FileInfo old in GetBackups(server).Where(b => !b.Name.Contains("-CHECK", StringComparison.OrdinalIgnoreCase)).Take(3))
                {
                    try
                    {
                        using ZipArchive zip = ZipFile.OpenRead(old.FullName);
                        ZipArchiveEntry? entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase));
                        if (entry != null) { previous = entry.Length; break; }
                    }
                    catch (Exception) { }
                }

                return BackupPolicy.CheckNewBackup(saveSize, previous, headerOk, true);
            }
            catch (Exception)
            {
                return null; // can't tell: don't cry wolf
            }
        }

        /// <summary>When the save last changed (newest of the map save, player and tribe files).</summary>
        public static DateTime? GetSaveLastChanged(ASCTServerConfig server)
        {
            try
            {
                string savedArks = GetSavedArksFolder(server);
                if (!Directory.Exists(savedArks)) return null;
                DateTime newest = DateTime.MinValue;
                foreach (string file in Directory.EnumerateFiles(savedArks, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(file);
                    if (SkippedExtensions.Contains(ext) || ArkAutoBackupRegex.IsMatch(file)) continue;
                    if (!(ext.Equals(".ark", StringComparison.OrdinalIgnoreCase) || ext.Equals(".arkprofile", StringComparison.OrdinalIgnoreCase) ||
                          ext.Equals(".arktribe", StringComparison.OrdinalIgnoreCase))) continue;
                    DateTime t = File.GetLastWriteTime(file);
                    if (t > newest) newest = t;
                }
                return newest == DateTime.MinValue ? null : newest;
            }
            catch (Exception) { return null; }
        }

        /// <summary>When the newest backup (any kind) was made.</summary>
        public static DateTime? GetLastBackupTime(ASCTServerConfig server)
        {
            try
            {
                FileInfo? newest = GetBackups(server).FirstOrDefault();
                return newest == null ? null : BackupPolicy.Describe(newest.Name, newest.LastWriteTime, newest.Length).Time;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Free space on the drive the backups go to, in GB (-1 if unknown).</summary>
        public static double GetFreeSpaceGb(string folder)
        {
            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(folder));
                return string.IsNullOrEmpty(root) ? -1 : new DriveInfo(root).AvailableFreeSpace / 1024d / 1024 / 1024;
            }
            catch (Exception) { return -1; }
        }

        /// <summary>Total size of this server's backups in bytes.</summary>
        public static long GetTotalSize(ASCTServerConfig server)
        {
            try { return GetBackups(server).Sum(f => f.Length); } catch (Exception) { return 0; }
        }

        // ---------------------------------------------------------------- second copy

        /// <summary>The second-copy folder for this server (one subfolder per server), or null if it's off.</summary>
        public static string? GetSecondCopyFolder(ASCTServerConfig server)
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            if (!config.BackupSecondCopyEnabled || string.IsNullOrWhiteSpace(config.BackupSecondCopyFolder)) return null;
            string safeName = Regex.Replace(server.Name, @"[<>:""/\\|?*]+", "_").Trim().TrimEnd('.');
            if (safeName.Length == 0) safeName = "Server " + server.ID;
            return Path.Combine(config.BackupSecondCopyFolder.Trim(), safeName);
        }

        private static void CopyToSecondFolder(ASCTServerConfig server, string zipPath, Action<string>? log)
        {
            string? folder = GetSecondCopyFolder(server);
            if (folder == null) return;

            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (!string.IsNullOrEmpty(root) && !Directory.Exists(root))
                {
                    WarnOnce("second-drive", server, $"WARNING: The second-copy drive ({root}) isn't connected, so this backup is only on the main drive.");
                    return;
                }

                Directory.CreateDirectory(folder);
                string destination = Path.Combine(folder, Path.GetFileName(zipPath));
                string partial = destination + ".partial";
                File.Copy(zipPath, partial, true);
                File.Move(partial, destination, true);
                log?.Invoke($"Second copy saved to {folder}");
                PruneFolder(folder);
            }
            catch (Exception ex)
            {
                WarnOnce("second-copy-" + server.ID, server, $"WARNING: Couldn't save the second copy of the backup: {ex.Message}");
            }
        }

        /// <summary>Copies the backups that aren't in the second-copy folder yet. Returns how many were copied.</summary>
        public static int CopyExistingToSecondFolder(ASCTServerConfig server)
        {
            string? folder = GetSecondCopyFolder(server);
            if (folder == null) return 0;
            Directory.CreateDirectory(folder);
            int copied = 0;
            foreach (FileInfo backup in GetBackups(server))
            {
                string destination = Path.Combine(folder, backup.Name);
                if (File.Exists(destination) && new FileInfo(destination).Length == backup.Length) continue;
                string partial = destination + ".partial";
                File.Copy(backup.FullName, partial, true);
                File.Move(partial, destination, true);
                copied++;
            }
            PruneFolder(folder);
            return copied;
        }

        private static void WarnOnce(string key, ASCTServerConfig server, string message)
        {
            if (lastWarned.TryGetValue(key, out DateTime last) && DateTime.Now - last < TimeSpan.FromHours(6)) return;
            lastWarned[key] = DateTime.Now;
            ActivityLog.Write(server.Name, message);
            TrayIcon.Notify(server.Name, message.Replace("WARNING: ", ""), NotifyKind.Warning);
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

                // Restore worked. Put ARK's own timestamped copies back (they aren't in ASCT+ backups), then the old copy
                // is no longer needed (it's in the before-restore backup)
                if (replacedFolder != null)
                {
                    try
                    {
                        foreach (string file in Directory.EnumerateFiles(replacedFolder, "*", SearchOption.AllDirectories).Where(f => ArkAutoBackupRegex.IsMatch(f)))
                        {
                            string target = Path.Combine(savedArks, Path.GetRelativePath(replacedFolder, file));
                            if (File.Exists(target)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                            File.Move(file, target);
                        }
                    }
                    catch (Exception) { }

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
            PruneFolder(server.BackupFolder);
        }

        /// <summary>Deletes old backups in a folder by the keep rules (see <see cref="BackupPolicy.ToDelete"/>).</summary>
        private static void PruneFolder(string folder)
        {
            if (!Directory.Exists(folder)) return;
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;

            var files = new DirectoryInfo(folder).GetFiles("*.zip").ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            List<BackupFile> doomed = BackupPolicy.ToDelete(
                files.Values.Select(f => BackupPolicy.Describe(f.Name, f.LastWriteTime, f.Length)),
                config.BackupsToKeep, config.BackupDailyDays, DateTime.Now);

            foreach (BackupFile old in doomed)
            {
                try { files[old.Name].Delete(); } catch (Exception) { }
            }

            // Leftovers from a backup that was interrupted
            foreach (string partial in Directory.GetFiles(folder, "*.partial"))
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

                return $"Last backup {backups[0].LastWriteTime:MMM d, h:mm tt} · {backups.Count} kept";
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
