using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Watches every server every few seconds (on the UI thread):
    ///  - Starting… vs Online (server answers RCON, or its log says it finished starting)
    ///  - Uptime, CPU and memory use
    ///  - Crashes: if a server closes without ASCT asking it to, start it again (max 3 times in 30 minutes)
    /// </summary>
    internal static class ServerMonitor
    {
        private const int MaxCrashRestarts = 3;
        private static readonly TimeSpan CrashWindow = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan CrashRestartDelay = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan OnlineCheckInterval = TimeSpan.FromSeconds(15);

        private static readonly Regex StartedLogRegex = new Regex(@"advertising for join", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private class State
        {
            public bool WasRunning;
            public bool FirstCheckDone;
            public TimeSpan LastCpu;
            public DateTime LastSample;
            public double CpuPercent = -1;
            public long MemoryBytes;
            public DateTime? ProcessStart;
            public DateTime LastOnlineCheck = DateTime.MinValue;
            public bool OnlineCheckRunning;
            public List<DateTime> CrashTimes = new List<DateTime>();
            public DateTime? RestartAt;
            public int MissedChecks; // how many checks in a row the process wasn't found
            public int PlayerCount = -1;
            public readonly HashSet<string> SeenPlayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // since the last history sample
            public string? PlayerError;      // why the last player check failed (null = it worked)
            public int PlayerFailures;
            public bool PlayerErrorLogged;
            public DateTime LastPlayerCheck = DateTime.MinValue;
            public bool PlayerCheckRunning;
        }

        private static readonly TimeSpan PlayerCheckInterval = TimeSpan.FromSeconds(30);

        /// <summary>Raised after every check, so the tray icon etc. can update.</summary>
        public static event Action? Checked;

        public static string GetPlayersText(int serverID)
        {
            ASCTServerConfig? server = ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == serverID);
            if (server == null || !states.TryGetValue(serverID, out State? state) || !state.WasRunning || !server.ProcessManager.OnlineDetected) return "—";
            return state.PlayerCount >= 0 ? $"{state.PlayerCount}/{server.MaxPlayers}" : "…";
        }

        /// <summary>Why the player count is unknown (null if it's fine).</summary>
        public static string? GetPlayerError(int serverID) =>
            states.TryGetValue(serverID, out State? state) && state.WasRunning ? state.PlayerError : null;

        /// <summary>Memory the server uses right now, in GB (0 if it's not running).</summary>
        public static double GetMemoryGb(int serverID) =>
            states.TryGetValue(serverID, out State? state) && state.WasRunning ? state.MemoryBytes / 1024d / 1024d / 1024d : 0;

        /// <summary>CPU use as a percent of the whole PC (-1 if not known yet).</summary>
        public static double GetCpuPercent(int serverID) =>
            states.TryGetValue(serverID, out State? state) && state.WasRunning ? state.CpuPercent : -1;

        /// <summary>How long the server has been running, e.g. "2h 40m" (empty if it isn't).</summary>
        public static string GetUptimeText(int serverID)
        {
            if (!states.TryGetValue(serverID, out State? state) || !state.WasRunning || state.ProcessStart == null) return string.Empty;
            TimeSpan up = DateTime.Now - state.ProcessStart.Value;
            return up.TotalDays >= 1 ? $"{(int)up.TotalDays}d {up.Hours}h" : up.TotalHours >= 1 ? $"{(int)up.TotalHours}h {up.Minutes}m" : $"{up.Minutes}m";
        }

        public static int GetPlayerCount(int serverID) =>
            states.TryGetValue(serverID, out State? state) && state.WasRunning ? state.PlayerCount : -1;

        /// <summary>Everyone seen on the server since this was last asked (their IDs), for the players-per-hour chart. UI thread only.</summary>
        public static string[] TakeSeenPlayers(int serverID)
        {
            if (!states.TryGetValue(serverID, out State? state)) return Array.Empty<string>();
            string[] seen = state.SeenPlayers.ToArray();
            state.SeenPlayers.Clear();
            return seen;
        }

        private static async Task RefreshPlayerCountAsync(ASCTServerConfig server, State state)
        {
            state.PlayerCheckRunning = true;
            try
            {
                List<(string Name, string Id)> players = await server.ProcessManager.GetPlayerEntriesAsync();
                state.PlayerCount = players.Count;
                foreach (var (name, id) in players) state.SeenPlayers.Add(id.Length > 0 ? id : "name:" + name);
                state.PlayerError = null;
                state.PlayerFailures = 0;
            }
            catch (Exception ex)
            {
                // Count unknown: show "—" instead of a wrong 0, and say why once in Activity
                state.PlayerCount = -1;
                state.PlayerError = ex.Message.Split('\n')[0].Trim();
                if (++state.PlayerFailures >= 3 && !state.PlayerErrorLogged)
                {
                    state.PlayerErrorLogged = true;
                    Log(server, "WARNING: Can't read the player list: " + state.PlayerError);
                }
            }
            finally
            {
                state.PlayerCheckRunning = false;
            }
        }

        private static readonly Dictionary<int, State> states = new Dictionary<int, State>();
        private static DispatcherTimer? timer;

        public static void Start()
        {
            if (timer != null) return;

            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timer.Tick += (s, e) => CheckAll();
            timer.Start();
            CheckAll();
        }

        private static State GetState(int serverID)
        {
            if (!states.TryGetValue(serverID, out State? state))
            {
                state = new State();
                states[serverID] = state;
            }
            return state;
        }

        public static string GetStatsText(int serverID)
        {
            if (!states.TryGetValue(serverID, out State? state) || !state.WasRunning || state.ProcessStart == null) return string.Empty;

            TimeSpan up = DateTime.Now - state.ProcessStart.Value;
            string uptime = up.TotalDays >= 1 ? $"{(int)up.TotalDays}d {up.Hours}h" : up.TotalHours >= 1 ? $"{(int)up.TotalHours}h {up.Minutes}m" : $"{up.Minutes}m";
            string cpu = state.CpuPercent >= 0 ? $"{state.CpuPercent:0}%" : "…";
            string ram = $"{state.MemoryBytes / 1024d / 1024d / 1024d:0.0} GB";

            return $"Up {uptime} · CPU {cpu} · RAM {ram}";
        }

        private static void CheckAll()
        {
            ASCTGlobalConfig? config = ASCTGlobalConfig.Instance;
            if (config == null) return;

            foreach (ASCTServerConfig server in config.Servers.ToList())
            {
                try
                {
                    CheckServer(server);
                }
                catch (Exception)
                {
                    // Never let one server's problem stop the monitor
                }
            }

            try { Checked?.Invoke(); } catch (Exception) { }
        }

        private static void CheckServer(ASCTServerConfig server)
        {
            State state = GetState(server.ID);
            GameProcessManager pm = server.ProcessManager;
            bool running = pm.IsRunning;

            // Only believe the server has stopped after two checks in a row (~10 seconds),
            // so a momentary hiccup finding the process is never mistaken for a crash
            if (!running && state.WasRunning && ++state.MissedChecks < 2)
            {
                return;
            }
            if (running) state.MissedChecks = 0;

            if (running)
            {
                if (!state.WasRunning)
                {
                    // Just started (by ASCT, or it was already running when ASCT opened)
                    pm.MarkObservedRunning(pm.GetProcessStats()?.startTime);
                    state.CpuPercent = -1;
                    state.LastSample = DateTime.MinValue;
                    state.RestartAt = null;
                }

                SampleStats(pm, state);

                if (!pm.OnlineDetected && !state.OnlineCheckRunning && DateTime.Now - state.LastOnlineCheck >= OnlineCheckInterval)
                {
                    state.LastOnlineCheck = DateTime.Now;
                    _ = CheckOnlineAsync(server, state);
                }

                // Keep a player count for the server list / tray
                if (pm.OnlineDetected && server.RconEnabled && !state.PlayerCheckRunning && DateTime.Now - state.LastPlayerCheck >= PlayerCheckInterval)
                {
                    state.LastPlayerCheck = DateTime.Now;
                    _ = RefreshPlayerCountAsync(server, state);
                }
            }
            else
            {
                state.ProcessStart = null;
                state.MissedChecks = 0;
                state.PlayerCount = -1;
                state.LastPlayerCheck = DateTime.MinValue;
                state.PlayerError = null;
                state.PlayerFailures = 0;
                state.PlayerErrorLogged = false;

                // Closed without ASCT asking: that's a crash
                if (state.WasRunning && state.FirstCheckDone && !pm.ExpectedStop)
                {
                    HandleCrash(server, state);
                }

                if (state.RestartAt.HasValue && DateTime.Now >= state.RestartAt.Value)
                {
                    state.RestartAt = null;

                    // Don't restart if someone stopped it on purpose since the crash
                    bool stoppedOnPurposeSinceCrash = state.CrashTimes.Count > 0 && pm.StopRequestedAt > state.CrashTimes[^1];

                    if (!pm.IsLocked && !ScheduledRestartManager.IsRestartInProgress(server.ID) && !stoppedOnPurposeSinceCrash)
                    {
                        bool started = pm.Start();
                        Log(server, started ? "Server started again after the crash." : "ERROR: Couldn't start the server after the crash.");
                    }
                }
            }

            state.WasRunning = running;
            state.FirstCheckDone = true;
        }

        private static void SampleStats(GameProcessManager pm, State state)
        {
            var stats = pm.GetProcessStats();
            if (stats == null) return;

            DateTime now = DateTime.Now;
            state.ProcessStart = stats.Value.startTime;
            state.MemoryBytes = stats.Value.memoryBytes;

            if (state.LastSample != DateTime.MinValue)
            {
                double wallMs = (now - state.LastSample).TotalMilliseconds;
                double cpuMs = (stats.Value.cpuTime - state.LastCpu).TotalMilliseconds;
                if (wallMs > 0)
                {
                    state.CpuPercent = Math.Clamp(cpuMs / (wallMs * Environment.ProcessorCount) * 100, 0, 100);
                }
            }

            state.LastCpu = stats.Value.cpuTime;
            state.LastSample = now;
        }

        private static async Task CheckOnlineAsync(ASCTServerConfig server, State state)
        {
            state.OnlineCheckRunning = true;
            try
            {
                GameProcessManager pm = server.ProcessManager;

                // 1. Does the server answer RCON? It only does once it has fully started.
                if (server.RconEnabled && !string.IsNullOrEmpty(server.GetAdminPassword()))
                {
                    try
                    {
                        await pm.SendRconCommandAsync("ListPlayers", 5000);
                        MarkOnline(server);
                        return;
                    }
                    catch (Exception)
                    {
                    }
                }

                // 2. Does the log say it has started?
                bool started = await Task.Run(() => LogSaysStarted(server, state.ProcessStart));
                if (started) MarkOnline(server);
            }
            finally
            {
                state.OnlineCheckRunning = false;
            }
        }

        private static void MarkOnline(ASCTServerConfig server)
        {
            if (server.ProcessManager.OnlineDetected) return;
            server.ProcessManager.MarkOnline();

            ActivityLog.Write(server.Name, "Server is online and ready for players.");
            TrayIcon.Notify(server.Name, "Server is online and ready for players.", NotifyKind.Info, onlyIfHidden: true);
        }

        private static bool LogSaysStarted(ASCTServerConfig server, DateTime? processStart)
        {
            try
            {
                string path = Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Logs\ShooterGame.log");
                if (!File.Exists(path)) return false;

                // The log is recreated when the server starts; ignore one left over from before
                if (processStart.HasValue && File.GetLastWriteTime(path) < processStart.Value) return false;

                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long start = Math.Max(0, fs.Length - 256 * 1024);
                fs.Seek(start, SeekOrigin.Begin);
                using var reader = new StreamReader(fs, Encoding.UTF8);
                return StartedLogRegex.IsMatch(reader.ReadToEnd());
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void HandleCrash(ASCTServerConfig server, State state)
        {
            DateTime now = DateTime.Now;
            state.CrashTimes.RemoveAll(t => now - t > CrashWindow);
            state.CrashTimes.Add(now);

            // How long this run lasted (for "it crashes every time within a minute of starting")
            DateTime runStartedAt = server.ProcessManager.StartedAt;

            // Don't treat the same crash twice (this doesn't count as someone stopping it on purpose)
            server.ProcessManager.MarkCrashHandled();

            if (!server.AutoRestartOnCrash)
            {
                Log(server, "WARNING: The server stopped unexpectedly (crash). Auto-restart is off.");
            }
            else if (state.CrashTimes.Count > MaxCrashRestarts)
            {
                Log(server, $"ERROR: The server crashed {state.CrashTimes.Count} times in 30 minutes. Not restarting it again, check the log.");
            }
            else
            {
                state.RestartAt = now + CrashRestartDelay;
                Log(server, $"WARNING: The server stopped unexpectedly (crash). Restarting it in {CrashRestartDelay.TotalSeconds:0} seconds ({state.CrashTimes.Count}/{MaxCrashRestarts}).");
            }

            // Work out why, in plain English (reads ARK's log and crash report in the background)
            _ = ExplainCrashAsync(server, state, state.CrashTimes.Count, runStartedAt);
        }

        /// <summary>Diagnoses a crash, tells the user why (activity, tray, Discord) and stops auto-restart if restarting can't fix it.</summary>
        private static async Task ExplainCrashAsync(ASCTServerConfig server, State state, int crashCount, DateTime runStartedAt)
        {
            try
            {
                // One diagnosis per crash loop is enough: the same cause repeats every time
                CrashDiagnosis? previous = CrashDiagnosisService.GetLatest(server.ID);
                bool sameAsLast = previous != null && crashCount > 1 && previous.CrashTime.HasValue && DateTime.Now - previous.CrashTime.Value < CrashWindow;

                CrashDiagnosis diagnosis = await CrashDiagnosisService.DiagnoseAsync(server, justCrashed: true, crashesRecently: crashCount, runStartedAt: runStartedAt);
                diagnosis.CrashTime ??= DateTime.Now;
                CrashDiagnosisService.Store(server.ID, diagnosis);

                bool repeat = sameAsLast && previous!.Cause == diagnosis.Cause;
                if (!repeat)
                {
                    ActivityLog.Write(server.Name, diagnosis.ToShortText());
                    DiscordBot.Notify(diagnosis.ToDiscord(server.Name));
                    TrayIcon.Notify(server.Name, $"Why it crashed: {diagnosis.Title}", diagnosis.RestartWontHelp ? NotifyKind.Error : NotifyKind.Warning);
                }

                // A damaged save, a taken port... restarting just crashes again (and can make things worse)
                if (diagnosis.RestartWontHelp && state.RestartAt.HasValue && !server.IsRunning)
                {
                    state.RestartAt = null;
                    Log(server, $"ERROR: Not restarting it: restarting won't fix this ({diagnosis.Title.ToLowerInvariant()}). Open the server and click Why did it crash? for what to do.");
                }
            }
            catch (Exception)
            {
                // Explaining a crash must never break crash handling
            }
        }

        private static void Log(ASCTServerConfig server, string message)
        {
            ActivityLog.Write(server.Name, message);
            DiscordBot.Notify($"**{server.Name}**: {message}");

            NotifyKind kind = message.StartsWith("ERROR") ? NotifyKind.Error : message.StartsWith("WARNING") ? NotifyKind.Warning : NotifyKind.Info;
            TrayIcon.Notify(server.Name, message, kind);
        }
    }
}
