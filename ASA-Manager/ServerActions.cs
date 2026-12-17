using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Common server actions with friendly confirmations and messages, shared by the
    /// server list's right-click menu and the tray icon menu.
    /// </summary>
    internal static class ServerActions
    {
        public static void Start(ASCTServerConfig server)
        {
            if (server.IsRunning) return;
            server.ProcessManager.Start();
        }

        public static async Task StopAsync(ASCTServerConfig server)
        {
            if (!server.IsRunning) return;

            if (ScheduledRestartManager.IsRestartInProgress(server.ID))
            {
                MessageBox.Show($"A restart is in progress on {server.Name}. Cancel it from the server window first.", "Stop Server", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await GameProcessManager.TrySaveWorldsAsync(new[] { server });
            server.ProcessManager.Stop();
        }

        public static async Task SaveWorldAsync(ASCTServerConfig server)
        {
            try
            {
                await server.ProcessManager.SaveWorldAsync();
                TrayIcon.Notify("World saved", $"{server.Name} has been saved.", NotifyKind.Info, onlyIfHidden: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't save the world", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static async Task BackupAsync(ASCTServerConfig server)
        {
            try
            {
                if (server.IsRunning)
                {
                    try { await server.ProcessManager.SaveWorldAsync(); } catch (Exception) { }
                }

                string zip = await BackupManager.CreateBackupAsync(server, "manual");
                TrayIcon.Notify("Backup saved", $"{server.Name}: {Path.GetFileName(zip)}", NotifyKind.Info, onlyIfHidden: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't create backup", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static void RestartWithWarning(ASCTServerConfig server)
        {
            if (!server.IsRunning || ScheduledRestartManager.IsRestartInProgress(server.ID)) return;

            int minutes = Math.Clamp((int)server.RestartWarningMinutes, 1, 60);
            if (MessageBox.Show($"Restart {server.Name}?\n\nPlayers get a {minutes} minute warning, then the server saves, shuts down{(server.UpdateOnScheduledRestart ? ", checks for updates" : "")} and starts again.",
                    "Restart Server", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ScheduledRestartManager.RestartNow(server.ID);
            }
        }

        public static void Update(ASCTServerConfig server)
        {
            string running = server.IsRunning ? " It will save, shut down and start again afterwards." : string.Empty;
            if (MessageBox.Show($"Update {server.Name} now? The saved game is backed up first.{running}",
                    "Update Server", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ASCTTools.UpdateServersNow(new HashSet<int> { server.ID });
            }
        }
    }
}
