using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Loads a copied server's mods on an empty world before its real world goes in. If ARK opens a world while a mod isn't
    /// ready, it deletes that mod's items and structures from the save, so:
    /// real world set aside → start → fully loaded → a few more minutes → stop → real world put back.
    /// The real world waits in Saved\ASCT-world-waiting. If ASCT+ is closed halfway, it's put back before the next start
    /// (GameProcessManager.Start calls RestoreIfWaiting), so the server never runs on the empty world by accident.
    /// </summary>
    internal static class ModWarmup
    {
        private const string WaitingName = "ASCT-world-waiting";
        private static readonly string[] WorldFolders = { "SavedArks", "SaveGames" };   // worlds and players, mods' own data
        private static readonly HashSet<int> active = new HashSet<int>();

        internal static TimeSpan ExtraTime = TimeSpan.FromMinutes(4);
        internal static TimeSpan LoadLimit = TimeSpan.FromMinutes(60);
        internal static TimeSpan Poll = TimeSpan.FromSeconds(2);

        private static string Saved(ASCTServerConfig s) => Path.Combine(s.GameDirectory, "ShooterGame", "Saved");
        private static string Waiting(ASCTServerConfig s) => Path.Combine(Saved(s), WaitingName);
        private static string[] Inis(ASCTServerConfig s) => new[] { s.GUSConfigPath, Path.Combine(Path.GetDirectoryName(s.GUSConfigPath)!, "Game.ini") };

        /// <summary>The mods this server loads, also when someone wrote the launch arguments themselves.</summary>
        public static List<ulong> Mods(ASCTServerConfig server)
        {
            if (!server.useCustomLaunchArgs) return server.ActiveModIDs;
            Match m = Regex.Match(server.customLaunchArgs ?? "", @"-mods=([\d,\s]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                .Select(x => ulong.TryParse(x, out ulong id) ? id : 0).Where(id => id != 0).ToList() : new List<ulong>();
        }

        /// <summary>Mods with no downloaded files yet. ARK keeps them in ...\Win64\ShooterGame\Mods\83374\(mod)_(file).</summary>
        public static List<ulong> MissingMods(ASCTServerConfig server)
        {
            string root = Path.Combine(server.GameDirectory, "ShooterGame", "Binaries", "Win64", "ShooterGame", "Mods");
            var there = new HashSet<string>();
            if (Directory.Exists(root))
                foreach (string game in Directory.EnumerateDirectories(root))
                    foreach (string mod in Directory.EnumerateDirectories(game))
                        if (Directory.EnumerateFiles(mod, "*", SearchOption.AllDirectories).Any()) there.Add(Path.GetFileName(mod).Split('_')[0]);
            return Mods(server).Where(id => !there.Contains(id.ToString())).ToList();
        }

        /// <summary>Does the whole routine. Returns null if it went well, otherwise what went wrong. The real world is back either way.</summary>
        public static async Task<string?> RunAsync(ASCTServerConfig server, Action<string> status, CancellationToken cancel)
        {
            GameProcessManager pm = server.ProcessManager;
            if (pm.IsRunning || pm.IsLocked) return "the server was busy";

            int? lockId = null;
            string? problem = null;
            bool cancelled = false;
            lock (active) active.Add(server.ID);
            try
            {
                status("setting your world aside");
                SetAside(server);
                KeepPlayersOut(server);

                ActivityLog.Write(server.Name, "Loading mods on an empty world before the copied world goes in.");
                status("starting it on an empty world to load the mods");
                if (!pm.Start()) problem = "the server didn't start";
                else
                {
                    lockId = pm.LockServer("Loading mods before your copied world goes in");   // no restarts or updates meanwhile
                    problem = await WaitAsync(pm, status, cancel);
                }
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception ex) { problem = ex.Message; }

            try
            {
                if (pm.IsRunning)
                {
                    status("stopping it");
                    await pm.GracefulStopAsync(_ => { });
                }
                for (int i = 0; pm.IsRunning && i < 15; i++) await Task.Delay(Poll);
                if (pm.IsRunning) return "the server wouldn't stop. Stop it yourself, and your world is put back the next time you start it from ASCT+";

                status("putting your world in");
                await Task.Run(() => Restore(server));
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't put the copied world back yet ({ex.Message}). ASCT+ tries again before the next start.");
                return $"your world couldn't be put back yet ({ex.Message}). ASCT+ tries again before the next start";
            }
            finally
            {
                if (lockId.HasValue) pm.UnlockServer(lockId.Value);
                lock (active) active.Remove(server.ID);
            }

            if (cancelled) throw new OperationCanceledException();
            if (problem == null)
            {
                List<ulong> missing = MissingMods(server);
                if (missing.Count > 0) problem = $"{(missing.Count == 1 ? "this mod" : "these mods")} didn't download: {string.Join(", ", missing.Select(ModName))}";
            }
            ActivityLog.Write(server.Name, problem == null ? "Mods loaded and the copied world is in place." : $"WARNING: Mods may not be ready: {problem}. The copied world is in place.");
            return problem;
        }

        private static string ModName(ulong id)
        {
            string name = ASCTGlobalConfig.Instance?.GetModDisplayName(id) ?? "";
            return name.Length > 0 ? $"{name} ({id})" : id.ToString();
        }

        private static async Task<string?> WaitAsync(GameProcessManager pm, Action<string> status, CancellationToken cancel)
        {
            DateTime giveUp = DateTime.Now + LoadLimit;
            while (!pm.OnlineDetected)
            {
                await Task.Delay(Poll, cancel);
                if (!pm.IsRunning) return "the server closed while it was loading the mods";
                if (DateTime.Now > giveUp) return $"the server hadn't finished loading after {LoadLimit.TotalMinutes:0} minutes";
            }

            DateTime until = DateTime.Now + ExtraTime;
            while (DateTime.Now < until)
            {
                TimeSpan left = until - DateTime.Now;
                status($"mods loaded, letting it run {(int)left.TotalMinutes}:{left.Seconds:00} more");
                await Task.Delay(Poll, cancel);
                if (!pm.IsRunning) return "the server closed soon after loading the mods";
            }
            return null;
        }

        // ---------------------------------------------------------------- moving the world

        internal static void SetAside(ASCTServerConfig server)
        {
            string waiting = Waiting(server);
            if (Directory.Exists(waiting)) Restore(server);   // left from a run that was cut off
            Directory.CreateDirectory(waiting);

            // Settings first: the empty run changes them (temporary password, ARK rewrites them on shutdown)
            foreach (string ini in Inis(server))
            {
                string copy = Path.Combine(waiting, Path.GetFileName(ini));
                if (File.Exists(ini)) File.Copy(ini, copy, true);
                else File.WriteAllText(copy + ".none", "");
            }
            foreach (string name in WorldFolders)
            {
                string from = Path.Combine(Saved(server), name);
                if (Directory.Exists(from)) Directory.Move(from, Path.Combine(waiting, name));   // same drive: instant, nothing is rewritten
            }
        }

        /// <summary>Puts the real world and settings back. Safe to repeat: only replaces what is still waiting.</summary>
        internal static void Restore(ASCTServerConfig server)
        {
            string waiting = Waiting(server);
            if (!Directory.Exists(waiting)) return;

            foreach (string name in WorldFolders)
            {
                string real = Path.Combine(waiting, name), empty = Path.Combine(Saved(server), name);
                if (!Directory.Exists(real)) continue;
                if (Directory.Exists(empty)) Directory.Delete(empty, true);
                Directory.Move(real, empty);
            }
            foreach (string ini in Inis(server))
            {
                string copy = Path.Combine(waiting, Path.GetFileName(ini));
                if (File.Exists(ini)) File.SetAttributes(ini, FileAttributes.Normal);
                if (File.Exists(copy)) File.Copy(copy, ini, true);
                else if (File.Exists(copy + ".none")) File.Delete(ini);
            }
            foreach (string file in Directory.EnumerateFiles(waiting)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(waiting, true);
        }

        /// <summary>Called before every start: if a mod run was cut off, the real world goes back first. Throws if it can't, so the server doesn't start.</summary>
        public static void RestoreIfWaiting(ASCTServerConfig server)
        {
            lock (active) if (active.Contains(server.ID)) return;
            if (!Directory.Exists(Waiting(server))) return;
            try { Restore(server); }
            catch (Exception ex) { throw new IOException($"Your copied world is still waiting to be put back, and that didn't work: {ex.Message}\n\nThe server wasn't started, so nothing is lost. Close anything using its files and try again.", ex); }
            ActivityLog.Write(server.Name, "Put the copied world back (loading the mods was cut off last time).");
        }

        /// <summary>Anything built on the empty world would be thrown away, so nobody gets in: a random join password until the real settings are back.</summary>
        private static void KeepPlayersOut(ASCTServerConfig server)
        {
            string path = server.GUSConfigPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            IniFile gus = IniFile.Load(path);
            gus.Set("ServerSettings", "ServerPassword", Guid.NewGuid().ToString("N").Substring(0, 16));
            gus.Set("SessionSettings", "SessionName", "Setting up, not open yet");
            gus.Save();
        }
    }
}
