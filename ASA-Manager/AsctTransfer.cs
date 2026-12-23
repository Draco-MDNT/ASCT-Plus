using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Copies servers from the original ASCT (by Ragonz) into ASCT+: worlds, characters, mods, .ini settings, clusters and
    /// the server's own options. The original is only ever read, so it keeps working exactly as before.
    /// ASCT+ started from the original's code, so its ASCTGlobalConfig.json has the same names for everything it stores.
    /// </summary>
    internal static class AsctTransfer
    {
        public const string ConfigName = "ASCTGlobalConfig.json";
        private const string Unfinished = ".copying";   // a folder that's still being copied; never added as a server

        public sealed class Source
        {
            public string Folder = "";                 // where the original's config (and usually the app) is
            public string ClusterDir = "";
            public List<SourceServer> Servers = new List<SourceServer>();
        }

        public sealed class SourceServer
        {
            public JObject Json = new JObject();
            public string Name = "", Map = "", Folder = "", ClusterKey = "";
            public ushort GamePort;
            public int Mods;
            public ushort RconPort;                    // 0 = none set
            public string AdminPassword = "";          // only when it's in launch arguments they wrote themselves
            public bool Installed;                     // the game files are there
            public string ExePath => Path.Combine(Folder, "ShooterGame", "Binaries", "Win64", "ArkAscendedServer.exe");
        }

        public sealed class Planned
        {
            public SourceServer From = null!;
            public string TargetFolder = "";
            public string Name = "";
            public ushort GamePort;
            public ushort RconPort;                    // 0 = ASCT+ picks one
        }

        public sealed class Progress
        {
            public long DoneBytes, TotalBytes;
            public string Server = "";
        }

        // ---------------------------------------------------------------- reading the original

        /// <summary>Reads the original's settings. Throws with a message for the user if it isn't one.</summary>
        public static Source Read(string folder)
        {
            string path = Path.Combine(folder, ConfigName);
            if (!File.Exists(path))
                throw new InvalidOperationException($"There's no {ConfigName} in that folder. Pick the folder that has the original \"ARK Server Creation Tool.exe\" in it.");

            JObject json;
            try { json = JObject.Parse(File.ReadAllText(path)); }
            catch (Exception ex) { throw new InvalidOperationException($"{ConfigName} in that folder can't be read: {ex.Message}"); }

            var source = new Source { Folder = Path.GetFullPath(folder) };
            source.ClusterDir = Resolve(folder, (string?)json["GlobalClusterDir"]);

            foreach (JObject s in (json["Servers"] as JArray ?? new JArray()).OfType<JObject>())
            {
                string dir = Resolve(folder, (string?)s["GameDirectory"]);
                if (dir.Length == 0) continue;
                var server = new SourceServer
                {
                    Json = s,
                    Name = ((string?)s["Name"])?.Trim() is { Length: > 0 } name ? name : Path.GetFileName(dir.TrimEnd('\\', '/')),
                    Map = (string?)s["Map"] ?? "",
                    Folder = dir,
                    ClusterKey = (string?)s["ClusterKey"] ?? "",
                    GamePort = (ushort?)s["GamePort"] ?? 7777,
                    Mods = (s["modIDs"] as JArray)?.Count ?? 0
                };
                server.Installed = File.Exists(server.ExePath);
                ReadRcon(server);
                source.Servers.Add(server);
            }
            return source;
        }

        /// <summary>
        /// The original has no RCON settings of its own: it's in GameUserSettings.ini, or in launch arguments someone wrote
        /// themselves. ASCT+ puts the port on the start-up line, so it has to know it or bots and RCON tools would lose it.
        /// (The admin password in GameUserSettings.ini is copied with the file, and ASCT+ reads it from there.)
        /// </summary>
        private static void ReadRcon(SourceServer server)
        {
            server.RconPort = (ushort?)server.Json["RconPort"] ?? 0;
            try
            {
                if ((bool?)server.Json["useCustomLaunchArgs"] == true)
                {
                    string args = (string?)server.Json["customLaunchArgs"] ?? "";
                    Match port = Regex.Match(args, @"RCONPort=(\d+)", RegexOptions.IgnoreCase);
                    if (port.Success && ushort.TryParse(port.Groups[1].Value, out ushort fromArgs)) server.RconPort = fromArgs;
                    server.AdminPassword = Regex.Match(args, @"ServerAdminPassword=([^?\s""]+)", RegexOptions.IgnoreCase).Groups[1].Value;
                }
                if (server.RconPort != 0) return;
                IniFile gus = IniFile.Load(Path.Combine(server.Folder, "ShooterGame", "Saved", "Config", "WindowsServer", "GameUserSettings.ini"));
                if (bool.TryParse(gus.Get("ServerSettings", "RCONEnabled"), out bool on) && on &&
                    ushort.TryParse(gus.Get("ServerSettings", "RCONPort"), out ushort fromIni)) server.RconPort = fromIni;
            }
            catch (Exception) { }   // unreadable: ASCT+ picks a port
        }

        /// <summary>The original stored some paths relative to its own folder.</summary>
        private static string Resolve(string folder, string? path) =>
            string.IsNullOrWhiteSpace(path) ? "" : Path.GetFullPath(Path.IsPathFullyQualified(path) ? path : Path.Combine(folder, path));

        /// <summary>
        /// Looks for the original in the usual places: next to ASCT+, Desktop, Downloads, Documents and the top folders of
        /// each drive. Never looks inside Windows or system folders.
        /// </summary>
        public static List<string> Find(IEnumerable<(string folder, int depth)> places, IEnumerable<string> ignore, CancellationToken cancel)
        {
            var skip = new HashSet<string>(ignore.Where(i => i.Length > 0).Select(Key), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new List<string>();

            void Look(string dir, int depth)
            {
                if (cancel.IsCancellationRequested) return;
                try
                {
                    if (!Directory.Exists(dir)) return;
                    if (!skip.Contains(Key(dir)) && File.Exists(Path.Combine(dir, ConfigName)) && !found.Contains(dir, StringComparer.OrdinalIgnoreCase)) found.Add(dir);
                    if (depth == 0) return;
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        string name = Path.GetFileName(sub);
                        if (name.StartsWith('$') || name.StartsWith('.') || SystemFolders.Contains(name)) continue;
                        if (IsLink(sub) || !seen.Add(Key(sub) + "|" + depth)) continue;
                        Look(sub, depth - 1);
                    }
                }
                catch (Exception) { }   // no access: not there as far as we're concerned
            }

            foreach (var (folder, depth) in places) if (!string.IsNullOrEmpty(folder)) Look(folder, depth);
            return found;
        }

        private static readonly HashSet<string> SystemFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Windows", "ProgramData", "Recovery", "System Volume Information", "PerfLogs", "AppData", "ShooterGame", "Engine", "node_modules" };

        private static string Key(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
        private static bool Same(string a, string b) => string.Equals(Key(a), Key(b), StringComparison.OrdinalIgnoreCase);
        private static bool Inside(string path, string parent) =>
            (Key(path) + Path.DirectorySeparatorChar).StartsWith(Key(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        private static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

        // ---------------------------------------------------------------- planning

        /// <summary>True if ASCT+ already runs this server from the same folder (ASCT+ was unzipped over the original).</summary>
        public static bool AlreadyInAsctPlus(SourceServer server, ASCTGlobalConfig config) => config.Servers.Any(s => Same(s.GameDirectory, server.Folder));

        /// <summary>Works out folders, names and ports so nothing clashes with what's already in ASCT+.</summary>
        public static List<Planned> Plan(IEnumerable<SourceServer> servers, string destination, ASCTGlobalConfig config)
        {
            string? problem = PathSafety.CheckFolderPath(destination);
            if (problem != null) throw new InvalidOperationException(problem);

            var folders = new HashSet<string>(config.Servers.Select(s => Key(s.GameDirectory)), StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(config.Servers.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var ports = new HashSet<ushort>(config.Servers.Select(s => s.GamePort));
            int Rcon(ushort rcon, int game) => rcon != 0 ? rcon : config.StartingRCONPort + Math.Max(0, game - config.StartingGamePort);
            var rconPorts = new HashSet<int>(config.Servers.Select(s => Rcon(s.RconPort, s.GamePort)));
            var plan = new List<Planned>();

            foreach (SourceServer server in servers)
            {
                if (Inside(destination, server.Folder))
                    throw new InvalidOperationException($"The new folder can't be inside {server.Name}'s own folder. Choose another one.");

                string baseName = PathSafety.SafeFolderName(server.Name, "ASA Server"), folder = baseName;
                for (int n = 2; folders.Contains(Key(Path.Combine(destination, folder))) || Directory.Exists(Path.Combine(destination, folder)); n++) folder = $"{baseName} {n}";
                string target = Path.GetFullPath(Path.Combine(destination, folder));
                folders.Add(Key(target));

                string name = server.Name;
                for (int n = 2; !names.Add(name); n++) name = $"{server.Name} ({n})";

                int port = server.GamePort;
                int step = Math.Max((int)config.PortIncrement, 1);
                while (ports.Contains((ushort)port) && port + step < ushort.MaxValue) port += step;
                ports.Add((ushort)port);

                // Same RCON port as before, unless another server has it. 27015 is often taken by Steam, which breaks the console.
                ushort rcon = server.RconPort == 27015 || rconPorts.Contains(server.RconPort) ? (ushort)0 : server.RconPort;
                rconPorts.Add(Rcon(rcon, port));

                plan.Add(new Planned { From = server, TargetFolder = target, Name = name, GamePort = (ushort)port, RconPort = rcon });
            }
            return plan;
        }

        // ---------------------------------------------------------------- copying

        /// <summary>All real files in a folder. Links to other places aren't followed.</summary>
        private static IEnumerable<FileInfo> Files(string folder) =>
            new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false });

        public static long Size(string folder) => Directory.Exists(folder) ? Files(folder).Sum(f => f.Length) : 0;

        /// <summary>
        /// Copies one server's whole folder. It's copied under a temporary name and only gets its real name once every file is
        /// there and the saved worlds match the originals exactly. If anything goes wrong the half-made copy is removed.
        /// </summary>
        public static void CopyServer(Planned server, Progress progress, CancellationToken cancel)
        {
            string from = server.From.Folder, partial = server.TargetFolder + Unfinished;
            progress.Server = server.Name;
            if (Directory.Exists(server.TargetFolder)) throw new IOException($"{server.TargetFolder} already exists.");
            if (Directory.Exists(partial)) Directory.Delete(partial, true);   // left over from a copy that was cut off

            try
            {
                Directory.CreateDirectory(partial);
                CopyTree(from, partial, false, progress, cancel);
                Directory.Move(partial, server.TargetFolder);
            }
            catch
            {
                try { if (Directory.Exists(partial)) Directory.Delete(partial, true); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>Characters and dinos waiting in the cluster. Files ASCT+ already has are left alone.</summary>
        public static void CopyClusterData(string from, string to, Progress progress, CancellationToken cancel)
        {
            if (from.Length == 0 || !Directory.Exists(from) || Same(from, to) || Inside(to, from) || Inside(from, to)) return;
            Directory.CreateDirectory(to);
            CopyTree(from, to, true, progress, cancel);
        }

        private static void CopyTree(string from, string to, bool keepExisting, Progress progress, CancellationToken cancel)
        {
            foreach (string dir in Directory.EnumerateDirectories(from, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
                Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));

            byte[] buffer = new byte[1024 * 1024];
            foreach (FileInfo file in Files(from))
            {
                cancel.ThrowIfCancellationRequested();
                string target = Path.Combine(to, Path.GetRelativePath(from, file.FullName));
                if (keepExisting && File.Exists(target)) { progress.DoneBytes += file.Length; continue; }

                // Worlds and characters are checked byte for byte after copying; game files by size
                bool check = file.FullName.Contains("SavedArks", StringComparison.OrdinalIgnoreCase);
                using (IncrementalHash? hash = check ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null)
                {
                    long copied = 0;
                    using (var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        long length = input.Length;
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            cancel.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                            hash?.AppendData(buffer, 0, read);
                            copied += read;
                            progress.DoneBytes += read;
                        }
                        if (copied != length) throw new IOException($"{file.Name} didn't copy completely.");
                    }
                    if (hash != null)
                    {
                        using var again = File.OpenRead(target);
                        if (!hash.GetHashAndReset().AsSpan().SequenceEqual(SHA256.HashData(again)))
                            throw new IOException($"The copy of {file.Name} doesn't match the original. Check the drive for errors.");
                    }
                }
                File.SetLastWriteTimeUtc(target, file.LastWriteTimeUtc);
            }
        }

        // ---------------------------------------------------------------- adding to ASCT+

        /// <summary>Makes the ASCT+ entry for a copied server: every option from the original, pointed at the copy.</summary>
        public static ASCTServerConfig ToServer(Planned planned, int id, Source source, string clusterDir)
        {
            var json = (JObject)planned.From.Json.DeepClone();
            json["ID"] = id;
            json["Name"] = planned.Name;
            json["GamePort"] = planned.GamePort;
            json["GameDirectory"] = planned.TargetFolder;
            json["RconPort"] = planned.RconPort;
            if (planned.From.AdminPassword.Length > 0) json["AdminPassword"] = planned.From.AdminPassword;
            // Both tools starting the same server when the PC boots would fight over the port
            json["StartAutomatically"] = false;

            // Launch arguments someone wrote themselves can point at the original's folders
            string custom = (string?)json["customLaunchArgs"] ?? "";
            if (custom.Length > 0)
            {
                custom = custom.Replace(planned.From.Folder, planned.TargetFolder, StringComparison.OrdinalIgnoreCase);
                if (source.ClusterDir.Length > 0) custom = custom.Replace(source.ClusterDir, clusterDir, StringComparison.OrdinalIgnoreCase);
                if (planned.GamePort != planned.From.GamePort) custom = custom.Replace($"-port={planned.From.GamePort}", $"-port={planned.GamePort}", StringComparison.OrdinalIgnoreCase);
                // Their own arguments decide the RCON port, so if it couldn't stay the same, change it there too
                if (planned.RconPort == 0 && planned.From.RconPort != 0)
                    custom = Regex.Replace(custom, @"RCONPort=\d+", "RCONPort=" + (ASCTGlobalConfig.Instance.StartingRCONPort + Math.Max(0, planned.GamePort - ASCTGlobalConfig.Instance.StartingGamePort)), RegexOptions.IgnoreCase);
                json["customLaunchArgs"] = custom;
            }
            return json.ToObject<ASCTServerConfig>() ?? throw new InvalidOperationException("The original's settings for this server couldn't be read.");
        }
    }
}
