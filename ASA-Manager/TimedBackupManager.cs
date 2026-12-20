using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Backs servers up while they run, on the schedule set in Configure → Restarts &amp; Updates (presets or a custom
    /// interval, optionally only between two times). The world is saved over RCON first, then zipped; players don't
    /// have to leave. Skipped when nobody has played since the last backup, when the save hasn't changed, during a
    /// restart or update, or when the drive is nearly full.
    /// Runs on the UI thread (DispatcherTimer); the zipping happens in the background.
    /// </summary>
    internal static class TimedBackupManager
    {
        private class State
        {
            public bool PlayedSinceBackup;
            public DateTime? LastBackupSeen;
            public DateTime NextTryAfter = DateTime.MinValue;
            public bool Busy;
            public string LastSkip = "";
        }

        private static DispatcherTimer? timer;
        private static readonly Dictionary<int, State> states = new Dictionary<int, State>();
        private static readonly Dictionary<int, string> statuses = new Dictionary<int, string>();

        public static void Start()
        {
            if (timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += (s, e) => Check();
            timer.Start();
        }

        /// <summary>"Every 2 hours · next about 10:00 PM", "Every 2 hours · skipped: nobody has played", "Off".</summary>
        public static string GetStatusText(ASCTServerConfig server)
        {
            if (server.TimedBackupMinutes <= 0) return "Timed backups off";
            string text = BackupPolicy.DescribeInterval(server.TimedBackupMinutes);
            if (server.TimedBackupWindow) text += $", {server.TimedBackupFrom}–{server.TimedBackupTo}";
            if (statuses.TryGetValue(server.ID, out string? status) && status.Length > 0) return $"{text} · {status}";
            if (!server.IsRunning) return $"{text} · while the server runs";
            DateTime? next = GetNextDue(server);
            return next.HasValue ? $"{text} · next about {next.Value:h:mm tt}" : text;
        }

        public static DateTime? GetNextDue(ASCTServerConfig server)
        {
            TryWindow(server, out TimeSpan from, out TimeSpan to);
            return BackupPolicy.NextDue(BackupManager.GetLastBackupTime(server), server.TimedBackupMinutes, server.TimedBackupWindow, from, to, DateTime.Now);
        }

        private static bool TryWindow(ASCTServerConfig server, out TimeSpan from, out TimeSpan to)
        {
            bool ok = ASCTServerConfig.TryParseRestartTime(server.TimedBackupFrom, out from) & ASCTServerConfig.TryParseRestartTime(server.TimedBackupTo, out to);
            if (!ok) { from = TimeSpan.Zero; to = TimeSpan.Zero; }
            return ok;
        }

        private static void Check()
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            if (config?.Servers == null) return;
            DateTime now = DateTime.Now;

            foreach (ASCTServerConfig server in config.Servers.ToList())
            {
                if (!states.TryGetValue(server.ID, out State? state)) states[server.ID] = state = new State();

                // Remember whether anyone played since the last backup
                if (ServerMonitor.GetPlayerCount(server.ID) > 0) state.PlayedSinceBackup = true;

                // A backup made any other way (manual, phone, daily restart) resets the clock and the "played" flag
                DateTime? last = BackupManager.GetLastBackupTime(server);
                if (last != state.LastBackupSeen)
                {
                    if (state.LastBackupSeen.HasValue && last > state.LastBackupSeen) state.PlayedSinceBackup = ServerMonitor.GetPlayerCount(server.ID) > 0;
                    state.LastBackupSeen = last;
                }

                if (server.TimedBackupMinutes <= 0 || state.Busy || now < state.NextTryAfter) continue;
                if (!server.IsRunning || server.StatusKind != "Online") { statuses.Remove(server.ID); continue; }
                if (ScheduledRestartManager.IsRestartInProgress(server.ID) || ServerVersionInfo.IsBeingUpdated(server.ID)) continue;

                TryWindow(server, out TimeSpan from, out TimeSpan to);
                DateTime? due = BackupPolicy.NextDue(last, server.TimedBackupMinutes, server.TimedBackupWindow, from, to, now);
                if (!due.HasValue || due.Value > now) { statuses.Remove(server.ID); continue; }

                // Nobody played since the last backup: it would just be the same world again
                if (server.TimedBackupOnlyIfPlayed && last.HasValue && !state.PlayedSinceBackup)
                {
                    Skip(server, state, "skipped, nobody has played since the last one", TimeSpan.FromMinutes(10));
                    continue;
                }

                // Nearly full drive
                double freeGb = BackupManager.GetFreeSpaceGb(server.GameDirectory);
                if (freeGb >= 0 && freeGb < config.BackupMinFreeGb)
                {
                    string message = $"skipped, only {freeGb:0.0} GB free (needs {config.BackupMinFreeGb} GB)";
                    if (state.LastSkip != message)
                    {
                        ActivityLog.Write(server.Name, $"WARNING: Timed backup skipped: the drive has only {freeGb:0.0} GB free. Free up space or lower the limit in Settings → Backup settings.");
                        TrayIcon.Notify(server.Name, $"Timed backup skipped: only {freeGb:0.0} GB free on the drive.", NotifyKind.Warning);
                        DiscordBot.Notify($"⚠️ **{server.Name}**: timed backup skipped, the drive has only {freeGb:0.0} GB free.");
                    }
                    Skip(server, state, message, TimeSpan.FromMinutes(30));
                    continue;
                }

                _ = RunAsync(server, state);
            }
        }

        private static void Skip(ASCTServerConfig server, State state, string why, TimeSpan retry)
        {
            statuses[server.ID] = why;
            state.LastSkip = why;
            state.NextTryAfter = DateTime.Now + retry;
        }

        private static async Task RunAsync(ASCTServerConfig server, State state)
        {
            state.Busy = true;
            statuses[server.ID] = "backing up now…";
            try
            {
                // Save first so the backup has the world as it is right now
                try { await server.ProcessManager.SaveWorldAsync(); } catch (Exception) { }
                await Task.Delay(TimeSpan.FromSeconds(3));

                string? zip = await BackupManager.CreateBackupIfChangedAsync(server, "timed", writeActivity: true);
                if (zip == null)
                {
                    Skip(server, state, "skipped, the save hasn't changed", TimeSpan.FromMinutes(10));
                }
                else
                {
                    statuses.Remove(server.ID);
                    state.LastSkip = "";
                    state.PlayedSinceBackup = ServerMonitor.GetPlayerCount(server.ID) > 0;
                    state.LastBackupSeen = BackupManager.GetLastBackupTime(server);
                    state.NextTryAfter = DateTime.MinValue;
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Timed backup failed: {ex.Message}");
                Skip(server, state, "last try failed, trying again soon", TimeSpan.FromMinutes(15));
            }
            finally
            {
                state.Busy = false;
                ASCTTools.FindAndUpdateListWindow();
            }
        }
    }
}
