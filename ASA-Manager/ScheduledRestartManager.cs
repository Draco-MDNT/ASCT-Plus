using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Handles the daily restart: in-game warnings, save, clean shutdown, update check and start again.
    /// Everything runs on the UI thread (DispatcherTimer + async/await), so no extra locking is needed.
    /// ASCT has to be left open for scheduled restarts to happen.
    /// </summary>
    internal static class ScheduledRestartManager
    {
        public const string LogFileName = "ASCT_RestartLog.txt";

        // If the PC was asleep at restart time, still run it if we wake up within this window, otherwise wait for the next day.
        private static readonly TimeSpan LateStartGrace = TimeSpan.FromMinutes(5);

        // When to remind players during the countdown (only the ones shorter than the warning period are used).
        private static readonly TimeSpan[] WarningMarks =
        {
            TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(10),
            TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10)
        };

        private static DispatcherTimer? timer;
        private static readonly Dictionary<int, CancellationTokenSource> running = new Dictionary<int, CancellationTokenSource>();
        private static readonly Dictionary<int, DateTime> lastTriggered = new Dictionary<int, DateTime>();
        private static readonly Dictionary<int, string> statuses = new Dictionary<int, string>();

        public static void Start()
        {
            if (timer != null) return;

            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += (s, e) => CheckSchedules();
            timer.Start();
            CheckSchedules();
        }

        public static bool IsRestartInProgress(int serverID) => running.ContainsKey(serverID);

        public static string GetStatus(int serverID) => statuses.TryGetValue(serverID, out string? s) ? s : string.Empty;

        public static DateTime? GetNextScheduledRestart(ASCTServerConfig server)
        {
            if (!server.ScheduledRestartEnabled || !ASCTServerConfig.TryParseRestartTime(server.ScheduledRestartTime, out TimeSpan time))
            {
                return null;
            }

            DateTime now = DateTime.Now;
            DateTime next = now.Date + time;
            if (next <= now) next = next.AddDays(1);
            return next;
        }

        /// <summary>Starts a restart right now, with the server's normal warning countdown.</summary>
        public static void RestartNow(int serverID, bool forceUpdate = false)
        {
            if (running.ContainsKey(serverID)) return;

            ASCTServerConfig? server = ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == serverID);
            if (server == null) return;

            DateTime restartAt = DateTime.Now.AddMinutes(WarningMinutes(server));
            _ = RunRestartAsync(serverID, restartAt, scheduled: false, forceUpdate: forceUpdate);
        }

        public static void Cancel(int serverID)
        {
            if (running.TryGetValue(serverID, out CancellationTokenSource? cts))
            {
                cts.Cancel();
            }
        }

        private static int WarningMinutes(ASCTServerConfig server) => Math.Clamp((int)server.RestartWarningMinutes, 1, 60);

        private static void CheckSchedules()
        {
            ASCTGlobalConfig? config = ASCTGlobalConfig.Instance;
            if (config == null) return;

            // Keep the "latest version" info fresh (only actually checks Steam every 15 minutes)
            _ = ServerVersionInfo.RefreshLatestAsync();

            DateTime now = DateTime.Now;

            foreach (ASCTServerConfig server in config.Servers.ToList())
            {
                if (!server.ScheduledRestartEnabled || running.ContainsKey(server.ID)) continue;
                if (!ASCTServerConfig.TryParseRestartTime(server.ScheduledRestartTime, out TimeSpan time)) continue;

                TimeSpan warning = TimeSpan.FromMinutes(WarningMinutes(server));

                // Check today and tomorrow so a restart just after midnight still gets its warning before midnight.
                foreach (DateTime restartAt in new[] { now.Date + time, now.Date.AddDays(1) + time })
                {
                    bool inWindow = now >= restartAt - warning && now < restartAt + LateStartGrace;
                    bool alreadyDone = lastTriggered.TryGetValue(server.ID, out DateTime last) && last == restartAt;

                    if (inWindow && !alreadyDone)
                    {
                        lastTriggered[server.ID] = restartAt;
                        _ = RunRestartAsync(server.ID, restartAt, scheduled: true);
                        break;
                    }
                }
            }
        }

        private static async Task RunRestartAsync(int serverID, DateTime restartAt, bool scheduled, bool forceUpdate = false)
        {
            ASCTServerConfig? server = ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == serverID);
            if (server == null || running.ContainsKey(serverID)) return;

            var cts = new CancellationTokenSource();
            running[serverID] = cts;
            GameProcessManager pm = server.ProcessManager;
            bool stoppedByUs = false;

            bool doUpdate = forceUpdate || server.UpdateOnScheduledRestart;

            void Log(string message)
            {
                statuses[serverID] = message;
                WriteLogFile(server.Name, message);

                // Let Discord (and Windows notifications) know about the important moments
                if (message.StartsWith("ERROR") || message.StartsWith("WARNING") || message.Contains("restart starting")
                    || message.StartsWith("Restart finished") || message.StartsWith("Restart cancelled") || message.StartsWith("Update available"))
                {
                    DiscordBot.Notify($"**{server.Name}**: {message}");

                    NotifyKind kind = message.StartsWith("ERROR") ? NotifyKind.Error : message.StartsWith("WARNING") ? NotifyKind.Warning : NotifyKind.Info;
                    TrayIcon.Notify(server.Name, message, kind);
                }
            }

            try
            {
                Log(scheduled ? "Scheduled restart starting." : "Manual restart starting.");

                if (!pm.IsRunning)
                {
                    Log("Server isn't running, so it won't be restarted.");

                    if (doUpdate)
                    {
                        int updateLock = pm.LockServer("Scheduled update in progress");
                        try
                        {
                            await BackupAndUpdateIfNeededAsync(server, Log);
                        }
                        finally
                        {
                            pm.UnlockServer(updateLock);
                        }
                    }

                    Log($"Finished at {DateTime.Now:t}.");
                    return;
                }

                // ---- Countdown with in-game warnings ----
                string reason = scheduled ? "for its daily restart" : "for a restart";
                TimeSpan remaining = restartAt - DateTime.Now;

                if (remaining > TimeSpan.FromSeconds(5))
                {
                    await Announce(pm, $"Server going offline in {FormatSpan(remaining)} {reason}. Your progress will be saved.", Log);

                    foreach (TimeSpan mark in WarningMarks.Where(m => m < remaining - TimeSpan.FromSeconds(20)))
                    {
                        await DelayUntil(restartAt - mark, cts.Token);
                        await Announce(pm, $"Server going offline in {FormatSpan(mark)} {reason}.", Log);
                    }
                }

                await DelayUntil(restartAt, cts.Token);
                cts.Token.ThrowIfCancellationRequested();

                // From here on the restart can't be cancelled.
                if (!pm.IsRunning)
                {
                    Log("Server was stopped during the countdown, so it won't be restarted.");
                    return;
                }

                await pm.BroadcastAsync("Saving the world and restarting now. Back in a few minutes!");
                await Task.Delay(3000);

                int lockId = pm.LockServer("Scheduled restart in progress");
                try
                {
                    stoppedByUs = true;
                    await pm.GracefulStopAsync(Log);

                    if (doUpdate)
                    {
                        await BackupAndUpdateIfNeededAsync(server, Log);
                    }
                }
                finally
                {
                    pm.UnlockServer(lockId);
                }

                Log("Starting server...");
                bool started = pm.Start();
                stoppedByUs = false;
                Log(started ? $"Restart finished at {DateTime.Now:t}." : "ERROR: The server didn't start after the restart.");
            }
            catch (OperationCanceledException)
            {
                Log("Restart cancelled.");
                await pm.BroadcastAsync("The server restart has been cancelled.");
            }
            catch (Exception ex)
            {
                Log($"ERROR: {ex.Message}");

                // Never leave the server down because something went wrong part way through.
                if (stoppedByUs && !pm.IsRunning && !pm.IsLocked)
                {
                    Log("Starting the server again after the error...");
                    pm.Start();
                }
            }
            finally
            {
                running.Remove(serverID);
                cts.Dispose();
            }
        }

        /// <summary>
        /// Checks Steam for a newer build. If there is one (or we can't tell), backs up the save and then updates.
        /// The server must already be stopped.
        /// </summary>
        public static async Task BackupAndUpdateIfNeededAsync(ASCTServerConfig server, Action<string> log)
        {
            await ServerVersionInfo.RefreshLatestAsync(force: true);
            bool? updateAvailable = ServerVersionInfo.IsUpdateAvailable(server);

            if (updateAvailable == false)
            {
                log("Already on the latest version, no update needed.");
                return;
            }

            log(updateAvailable == true
                ? $"Update available (build {ServerVersionInfo.LatestBuildId})."
                : "Couldn't tell whether there's an update, checking anyway.");

            try
            {
                ServerVersionInfo.SetLiveStatus(server.ID, "Backing up");
                try
                {
                    await BackupManager.CreateBackupIfChangedAsync(server, "before-update", log, writeActivity: false); // log already records it; skipped if the save is the same as the last backup
                }
                catch (Exception ex)
                {
                    log($"WARNING: Backup failed: {ex.Message}");
                }

                ServerVersionInfo.SetLiveStatus(server.ID, "Downloading update");
                await ServerUpdater.UpdateServerFilesAsync(server, false, log);
            }
            finally
            {
                ServerVersionInfo.SetLiveStatus(server.ID, null);
            }
        }

        private static async Task Announce(GameProcessManager pm, string message, Action<string> log)
        {
            bool sent = await pm.BroadcastAsync(message);
            log(sent ? $"Warned players: {message}" : $"Couldn't send the in-game warning (RCON not reachable): {message}");
        }

        private static async Task DelayUntil(DateTime when, CancellationToken token)
        {
            TimeSpan wait = when - DateTime.Now;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, token);
            }
        }

        private static string FormatSpan(TimeSpan span)
        {
            if (span >= TimeSpan.FromMinutes(1))
            {
                int minutes = (int)Math.Ceiling(span.TotalMinutes - 0.05);
                return minutes == 1 ? "1 minute" : $"{minutes} minutes";
            }

            int seconds = (int)Math.Ceiling(span.TotalSeconds);
            return $"{seconds} seconds";
        }

        public static void WriteLog(string serverName, string message) => WriteLogFile(serverName, message);

        private static void WriteLogFile(string serverName, string message) => ActivityLog.Write(serverName, message);
    }
}
