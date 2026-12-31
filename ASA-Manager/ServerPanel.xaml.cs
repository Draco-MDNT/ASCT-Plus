using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// One server's page inside the main window: Overview, Players &amp; Console, Game Settings, Mods,
    /// Backups and Log tabs.
    /// </summary>
    public partial class ServerPanel : UserControl
    {
        public int targetServerID { get; private set; }

        private ASCTServerConfig targetServer => ASCTGlobalConfig.Instance.Servers.First(s => s.ID == targetServerID);

        private ASCTGlobalConfig config => ASCTGlobalConfig.Instance;

        private GameProcessManager processManager => GameProcessManager.GetGameProcessManager(targetServerID);

        /// <summary>A player row in the lists.</summary>
        public class PlayerEntry
        {
            public string Name { get; set; } = string.Empty;
            public string Id { get; set; } = string.Empty;
            public string AdminText => PlayerLists.IsAdmin(Id) ? "Admin ✓" : "Make admin";
            public string ShortId => Id.Length > 8 ? Id.Substring(0, 8) + "…" : Id;
            public string Initial => Name.Length > 0 ? Name.Substring(0, 1).ToUpperInvariant() : "?";
        }

        /// <summary>A backup row on the Backups tab.</summary>
        public class BackupRow
        {
            public string Path { get; set; } = string.Empty;
            public string When { get; set; } = string.Empty;
            public string Why { get; set; } = string.Empty;
            public string Size { get; set; } = string.Empty;
        }

        private readonly DispatcherTimer statusTimer;
        private int playerRefreshTicks = 17; // first refresh ~3 seconds after opening
        private int chartRefreshTicks = 0;
        private bool refreshingPlayers = false;
        private readonly List<string> commandHistory = new List<string>();
        private int historyIndex = -1;
        private bool isSaving = false;
        private bool isBackingUp = false;
        private string lastActionMessage = string.Empty;
        private DateTime backupsCheckedAt = DateTime.MinValue;

        public ServerPanel(int server) : base()
        {
            targetServerID = server;

            InitializeComponent();
            PreviewKeyDown += ServerWindow_PreviewKeyDown;

            UpdateStatus();

            // Refresh the status, countdown and numbers once a second
            statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            statusTimer.Tick += (s, e) =>
            {
                UpdateGameControls();

                // Players every 20 seconds, chart every 30
                if (++playerRefreshTicks >= 20)
                {
                    playerRefreshTicks = 0;
                    RefreshPlayersAsync();
                }
                if (++chartRefreshTicks >= 30)
                {
                    chartRefreshTicks = 0;
                    RefreshChart();
                }
            };
            UpdateGameControls();
        }

        // The page is kept in memory while you look at other servers, so only tick while it's on screen
        private void Panel_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateStatus();
            UpdateGameControls();
            RefreshChart();
            RefreshModsMini();
            statusTimer.Start();
        }

        private void Panel_Unloaded(object sender, RoutedEventArgs e)
        {
            statusTimer.Stop();
        }

        /// <summary>Called by the main window when this page is shown.</summary>
        public void Refresh()
        {
            UpdateStatus();
            UpdateGameControls();
            RefreshModsMini();
        }

        /// <summary>Switches to a tab: "overview", "players", "settings", "mods", "backups" or "log".</summary>
        public void ShowTab(string? tab)
        {
            switch (tab?.ToLowerInvariant())
            {
                case "players": tabs_server.SelectedItem = tab_players; break;
                case "log": tabs_server.SelectedItem = tab_log; break;
                case "settings": tabs_server.SelectedItem = tab_settings; break;
                case "mods": tabs_server.SelectedItem = tab_mods; break;
                case "backups": tabs_server.SelectedItem = tab_backups; break;
                case "overview": tabs_server.SelectedItem = tab_overview; break;
                case "configure": tabs_server.SelectedItem = tab_config; break;
                case "setup": tabs_server.SelectedItem = tab_config; break;
                default:
                    // "configure:Restarts" opens Setup at one of its sections
                    if (tab != null && tab.Equals("configure:Mods", StringComparison.OrdinalIgnoreCase))
                    {
                        tabs_server.SelectedItem = tab_mods; // mods have their own tab on the server page
                    }
                    else if (tab != null && tab.Equals("configure:Live Rates", StringComparison.OrdinalIgnoreCase))
                    {
                        tabs_server.SelectedItem = tab_settings; // live rates are part of Game Settings
                        (host_settings.Content as GameSettingsView)?.ShowSection("Live rates");
                    }
                    else if (tab != null && tab.StartsWith("configure:", StringComparison.OrdinalIgnoreCase))
                    {
                        tabs_server.SelectedItem = tab_config;
                        configView?.SelectTab(tab.Substring("configure:".Length));
                    }
                    break;
            }
        }

        // ---------------- Setup tab ----------------

        private ServerConfigurationWindow? configView;

        /// <summary>Builds the Setup tab from the current saved settings (so it never shows stale values).</summary>
        private void BuildConfigTab()
        {
            double scrolledTo = configView?.EmbeddedScroll?.VerticalOffset ?? 0;
            configView = new ServerConfigurationWindow(targetServerID, embedded: true);
            configView.EmbeddedSaved = () =>
            {
                UpdateStatus();
                UpdateGameControls();
                RefreshModsMini();
                BuildConfigTab(); // show what was just saved, at the same place
            };

            // Use the window's content as the tab's content (the window itself is never shown)
            var root = (UIElement)configView.Content;
            configView.Content = null;
            host_config.Content = root;
            if (scrolledTo > 0 && configView.EmbeddedScroll is ScrollViewer scroll)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => scroll.ScrollToVerticalOffset(scrolledTo)));
        }

        // Log, Game Settings and Mods are only created the first time their tab is opened
        private void tabs_server_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.OriginalSource != tabs_server) return;

            if (tabs_server.SelectedItem == tab_config)
            {
                BuildConfigTab();
            }
            else if (tabs_server.SelectedItem == tab_log && host_log.Content == null)
            {
                host_log.Content = new LogView(targetServerID);
            }
            else if (tabs_server.SelectedItem == tab_settings && host_settings.Content == null)
            {
                host_settings.Content = new GameSettingsView(targetServerID)
                {
                    EditInNotepad = file => OpenIni(file, file == "Game.ini" ? Properties.Resources.GameConfigTemplate : Properties.Resources.GUSConfigTemplate)
                };
            }
            else if (tabs_server.SelectedItem == tab_mods)
            {
                if (host_mods.Content == null) host_mods.Content = new ModsView(targetServerID);
                else if (host_mods.Content is ModsView mods) mods.ReloadIfUnchanged();
            }
            else if (tabs_server.SelectedItem == tab_backups)
            {
                RefreshBackups();
            }
            else if (tabs_server.SelectedItem == tab_players)
            {
                RefreshPlayersAsync();
            }
            else if (tabs_server.SelectedItem == tab_overview)
            {
                RefreshModsMini();
            }
        }

        private void btn_fullConsole_Click(object sender, RoutedEventArgs e) => ShowTab("players");

        private void btn_updateThis_Click(object sender, RoutedEventArgs e) => ServerActions.Update(targetServer);

        // ---------------- Chart ----------------

        private void chart_option_Checked(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) RefreshChart();
        }

        private void RefreshChart()
        {
            if (chart_server == null || rb_players == null || rb_24h == null) return;

            try
            {
                string range = rb_1h.IsChecked == true ? "1h" : rb_6h.IsChecked == true ? "6h" : "24h";
                List<WebPanel.ChartPoint> points = WebPanel.GetSeries(targetServerID.ToString(), range, 24);
                bool running = targetServer.IsRunning;

                if (points.Count > 0)
                {
                    lbl_c0.Text = points[0].Label;
                    lbl_c2.Text = points[points.Count / 2].Label;
                }

                if (rb_ram.IsChecked == true)
                {
                    double now = ServerMonitor.GetMemoryGb(targetServerID);
                    double peak = points.Count > 0 ? points.Max(p => p.Ram) : 0;
                    chart_server.SetData(points.Select(p => p.Ram).ToList(), Math.Max(1, Math.Max(peak, now) * 1.1));
                    lbl_chartBig.Text = running ? now.ToString("0.0") : "0";
                    lbl_chartUnit.Text = running ? "GB of memory" : "server is off";
                    lbl_chartNote.Text = peak > 0 ? $"Highest {peak:0.0} GB" : string.Empty;
                }
                else if (rb_cpu.IsChecked == true)
                {
                    double now = ServerMonitor.GetCpuPercent(targetServerID);
                    double peak = points.Count > 0 ? points.Max(p => p.Cpu) : 0;
                    chart_server.SetData(points.Select(p => p.Cpu).ToList(), Math.Max(10, peak * 1.1));
                    lbl_chartBig.Text = running && now >= 0 ? $"{now:0}%" : "0%";
                    lbl_chartUnit.Text = running ? "CPU" : "server is off";
                    lbl_chartNote.Text = peak > 0 ? $"Highest {peak:0}%" : string.Empty;
                }
                else
                {
                    int now = Math.Max(0, ServerMonitor.GetPlayerCount(targetServerID));
                    int peak = points.Count > 0 ? points.Max(p => p.Players) : 0;
                    chart_server.SetData(points.Select(p => (double)p.Players).ToList(), Math.Max(1, Math.Max(targetServer.MaxPlayers, peak)));
                    lbl_chartBig.Text = running ? now.ToString() : "0";
                    lbl_chartUnit.Text = running ? $"of {targetServer.MaxPlayers} players" : "server is off";
                    if (peak > 0)
                    {
                        WebPanel.ChartPoint top = points.Last(p => p.Players == peak);
                        int fullMinutes = points.Count(p => p.Players >= targetServer.MaxPlayers) * (range == "1h" ? 60 : range == "6h" ? 360 : 1440) / Math.Max(1, points.Count);
                        lbl_chartNote.Text = $"Peak {peak} at {top.Label}" + (fullMinutes > 0 ? $" · full for {fullMinutes} min" : string.Empty);
                    }
                    else
                    {
                        lbl_chartNote.Text = points.Any(p => p.HasData) ? "Nobody on in this time" : "The chart fills in as ASCT runs";
                    }
                }
            }
            catch (Exception)
            {
                // Chart just keeps its last numbers
            }
        }

        // ---------------- Players & console ----------------

        private async void RefreshPlayersAsync()
        {
            if (refreshingPlayers) return;

            if (!targetServer.IsRunning)
            {
                ShowPlayers(new List<PlayerEntry>(), "Server is off");
                return;
            }

            refreshingPlayers = true;
            try
            {
                List<(string Name, string Id)> players = await processManager.GetPlayerEntriesAsync();
                ShowPlayers(players.Select(p => new PlayerEntry { Name = p.Name, Id = p.Id }).ToList(), null);
            }
            catch (Exception ex)
            {
                // Say why, so problems like a blocked RCON port can be fixed
                string why = processManager.OnlineDetected ? ex.Message.Split("\n\n")[0].Trim() : "The server is still starting.";
                ShowPlayers(new List<PlayerEntry>(), "Can't read the player list: " + why);
                lbl_noPlayers.ToolTip = ex.Message;
            }
            finally
            {
                refreshingPlayers = false;
            }
        }

        private void ShowPlayers(List<PlayerEntry> players, string? problem)
        {
            ic_players.ItemsSource = players;
            ic_playersMini.ItemsSource = players.Take(12).ToList();

            string count = problem == null ? $"{players.Count} of {targetServer.MaxPlayers} online" : "—";
            lbl_playerCount.Text = count;
            lbl_playersMini.Text = problem == null ? $"{players.Count} of {targetServer.MaxPlayers}" : "—";

            string empty = problem ?? "Nobody is on right now.";
            lbl_noPlayers.Text = empty;
            lbl_noPlayersMini.Text = empty;
            lbl_noPlayers.Visibility = players.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            lbl_noPlayersMini.Visibility = players.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void btn_kick_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not PlayerEntry player) return;
            if (string.IsNullOrEmpty(player.Id))
            {
                MessageBox.Show($"Couldn't find {player.Name}'s ID to kick them. Try again in a moment.", "Kick", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show($"Kick {player.Name} off the server? They can join again.", "Kick Player", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            await RunConsoleCommandAsync($"KickPlayer {player.Id}");
        }

        private async void btn_ban_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not PlayerEntry player || string.IsNullOrEmpty(player.Id)) return;
            var (answer, everywhere) = DontShowAgainDialog.Show($"Ban {player.Name} from {targetServer.Name}? To let them back in later, run UnbanPlayer {player.Id}, or use Admins & bans if you ban them everywhere.", "Ban Player",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, "Ban them from all my servers");
            if (answer != MessageBoxResult.Yes) return;

            if (everywhere && PlayerLists.IsValidId(player.Id))
            {
                PlayerLists.Add(true, player.Id, player.Name);
                TellAboutRestart(true);
            }
            await RunConsoleCommandAsync($"BanPlayer {player.Id}");
        }

        private void btn_admin_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not PlayerEntry player) return;
            if (!PlayerLists.IsValidId(player.Id))
            {
                MessageBox.Show($"Couldn't find {player.Name}'s ID. Try again in a moment.", "Admins", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            bool remove = PlayerLists.IsAdmin(player.Id);
            if (MessageBox.Show(remove ? $"Remove {player.Name} from the admins? They can still use the admin password if they know it."
                                       : $"Make {player.Name} an admin on all your servers? They can use every admin command without typing the password.\n\nThey'll have to leave and rejoin once the server has checked the list (see Admins & bans for how often).",
                    remove ? "Remove Admin" : "Make Admin", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            if (remove) PlayerLists.Remove(false, player.Id);
            else
            {
                PlayerLists.Add(false, player.Id, player.Name);
                TellAboutRestart(false);
            }
            ic_players.Items.Refresh();
        }

        private static void TellAboutRestart(bool ban)
        {
            string names = string.Join(", ", ASCTGlobalConfig.Instance.Servers.Where(s => PlayerLists.NeedsRestart(s, ban)).Select(s => s.Name));
            if (names.Length > 0)
                MessageBox.Show($"Saved. These servers need one restart before they use the list: {names}.\n\nAfter that, they pick up changes by themselves.",
                    ban ? "Ban List" : "Admins", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void btn_playerLists_Click(object sender, RoutedEventArgs e)
        {
            new PlayerListsWindow(Window.GetWindow(this)).ShowDialog();
            ic_players.Items.Refresh();
        }

        private void AppendConsole(string text)
        {
            TextBox box = txt_consoleOutput;
            box.AppendText(text + Environment.NewLine);

            // Keep the console from growing forever
            if (box.Text.Length > 20000) box.Text = box.Text.Substring(box.Text.Length - 15000);
            box.ScrollToEnd();
        }

        /// <summary>Runs an admin command and shows the reply in the console.</summary>
        private async Task RunConsoleCommandAsync(string command)
        {
            command = command.Trim();
            if (command.Length == 0) return;

            // Typed "Broadcast hello": send it the same way as Message players (ServerChat too), so it shows in game
            if (GameProcessManager.TryGetBroadcastText(command, out string broadcastText))
            {
                await SendMessageAsync(broadcastText);
                return;
            }

            if (GameProcessManager.IsCrashingRconCommand(command, out string why))
            {
                AppendConsole($"› {command}");
                AppendConsole($"Not sent: {why}");
                return;
            }

            commandHistory.Remove(command);
            commandHistory.Add(command);
            historyIndex = -1;

            AppendConsole($"› {command}");
            try
            {
                string reply = await processManager.SendRconCommandAsync(command, 15000);
                AppendConsole(string.IsNullOrWhiteSpace(reply) || reply.Contains("Server received, But no response", StringComparison.OrdinalIgnoreCase)
                    ? "Done. No reply from the server, that's normal for this command."
                    : reply.Trim());

                if (command.StartsWith("ListPlayers", StringComparison.OrdinalIgnoreCase) || command.StartsWith("Kick", StringComparison.OrdinalIgnoreCase)
                    || command.StartsWith("Ban", StringComparison.OrdinalIgnoreCase))
                {
                    RefreshPlayersAsync();
                }
            }
            catch (Exception ex)
            {
                AppendConsole($"Error: {ex.Message}");
            }
        }

        private async Task SendMessageAsync(string message)
        {
            message = message.Trim();
            if (message.Length == 0) return;

            bool sent = await processManager.BroadcastAsync(message);
            AppendConsole(sent ? $"[Message to players] {message}" : "Error: couldn't send the message (is the server running and finished starting?)");
        }

        private void HistoryKeys(TextBox box, KeyEventArgs e)
        {
            if (e.Key == Key.Up && commandHistory.Count > 0)
            {
                e.Handled = true;
                historyIndex = historyIndex <= 0 ? commandHistory.Count - 1 : historyIndex - 1;
                box.Text = commandHistory[historyIndex];
                box.CaretIndex = box.Text.Length;
            }
            else if (e.Key == Key.Down && commandHistory.Count > 0)
            {
                e.Handled = true;
                historyIndex = historyIndex >= commandHistory.Count - 1 ? 0 : historyIndex + 1;
                box.Text = commandHistory[historyIndex];
                box.CaretIndex = box.Text.Length;
            }
        }

        private async void txt_consoleInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                string text = txt_consoleInput.Text;
                txt_consoleInput.Clear();
                await RunConsoleCommandAsync(text);
            }
            else
            {
                HistoryKeys(txt_consoleInput, e);
            }
        }

        private async void txt_messageInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            string text = txt_messageInput.Text;
            txt_messageInput.Clear();
            await SendMessageAsync(text);
        }

        private async void btn_sendCommand_Click(object sender, RoutedEventArgs e)
        {
            string text = txt_consoleInput.Text;
            txt_consoleInput.Clear();
            await RunConsoleCommandAsync(text);
        }

        private async void btn_messagePlayers_Click(object sender, RoutedEventArgs e)
        {
            string text = txt_messageInput.Text;
            txt_messageInput.Clear();
            await SendMessageAsync(text);
        }

        private async void btn_quick_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not string command) return;

            if (command.EndsWith(" "))
            {
                // Needs more text (e.g. a Broadcast message): put it in the box to finish
                txt_consoleInput.Text = command;
                txt_consoleInput.Focus();
                txt_consoleInput.CaretIndex = txt_consoleInput.Text.Length;
                return;
            }

            if (command.Equals("DestroyWildDinos", StringComparison.OrdinalIgnoreCase)
                && MessageBox.Show("Remove every wild dino on the map? They respawn over the next few minutes. Tamed dinos aren't touched.",
                    "DestroyWildDinos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            await RunConsoleCommandAsync(command);
        }

        // ---------------- Mods card ----------------

        private void RefreshModsMini()
        {
            try
            {
                ASCTServerConfig server = targetServer;
                List<ulong> all = server.modIDs.ToList();
                int on = all.Count(id => !server.disabledModIDs.Contains(id));
                lbl_modsMini.Text = all.Count == 0 ? "None" : all.Count == on ? $"{on} on" : $"{on} on, {all.Count - on} off";
            }
            catch (Exception)
            {
            }
        }

        // ---------------- Status ----------------

        private void UpdateGameControls()
        {
            ASCTServerConfig server = targetServer;
            bool isRunning = server.IsRunning;
            bool restartInProgress = ScheduledRestartManager.IsRestartInProgress(targetServerID);

            btn_saveWorld.IsEnabled = isRunning && !isSaving && !restartInProgress;
            btn_sendCommand.IsEnabled = isRunning;
            btn_messagePlayers.IsEnabled = isRunning;
            btn_backupNow.IsEnabled = !isBackingUp && !restartInProgress;
            btn_restoreBackup.IsEnabled = !isBackingUp && !restartInProgress;

            // Status pill
            string statusKind = server.StatusKind;
            string attention = server.Attention;   // crashed or an update is available: yellow
            bool on = statusKind is "Online" or "Starting";
            string dotKey = attention.Length > 0 ? "WarningBrush" : on ? "SuccessBrush" : "MutedTextBrush";
            string pillKey = attention.Length > 0 ? "WarningSoftBrush" : on ? "SuccessSoftBrush" : "Surface2Brush";
            dot_status.SetResourceReference(Shape_FillProperty, dotKey);
            lbl_pillText.SetResourceReference(TextBlock.ForegroundProperty, dotKey);
            pill_status.SetResourceReference(Border.BackgroundProperty, pillKey);
            lbl_pillText.Text = statusKind == "Online" ? "Online" : statusKind == "Starting" ? "Starting" : isRunning ? "Running" : attention == "Crashed" ? "Crashed" : "Stopped";
            if (attention == "Update") lbl_pillText.Text += " · update available";

            // Memory card
            double ram = ServerMonitor.GetMemoryGb(targetServerID);
            double pcTotal = WebPanel.GetPcMemoryGb()?.TotalGb ?? 0;
            lbl_ram.Text = !isRunning ? "Server is off" : ram <= 0 ? "Measuring…" : pcTotal > 0 ? $"{ram:0.0} GB of {pcTotal:0}" : $"{ram:0.0} GB";
            double track = grid_ramTrack.ActualWidth;
            if (track > 0) Motion.WidthTo(ram_fill, pcTotal > 0 ? track * Math.Clamp(ram / pcTotal, 0, 1) : 0);

            string uptime = ServerMonitor.GetUptimeText(targetServerID);
            double cpu = ServerMonitor.GetCpuPercent(targetServerID);
            lbl_stats.Text = isRunning ? (uptime.Length > 0 ? uptime : "Starting") + (cpu >= 0 ? $" · CPU {cpu:0}%" : string.Empty) : "Not running";

            string updateStatus = server.UpdateStatusText;
            lbl_version.Text = updateStatus;
            lbl_version.SetResourceReference(TextBlock.ForegroundProperty, updateStatus == "Update available" ? "WarningBrush" : updateStatus == "Up to date" ? "SuccessBrush" : "TextBrush");
            if (DateTime.Now - backupsCheckedAt > TimeSpan.FromSeconds(60))
            {
                backupsCheckedAt = DateTime.Now;
                List<FileInfo> backupFiles = BackupManager.GetBackups(server);
                lbl_backupStatus.Text = backupFiles.Count == 0 ? "None yet" : DescribeWhen(backupFiles[0].LastWriteTime);
                lbl_backupStatus.ToolTip = server.LastBackupText;
            }

            btn_restartNow.Content = restartInProgress ? "Cancel restart" : "Restart";
            btn_restartNow.IsEnabled = restartInProgress || isRunning;

            DateTime? next = ScheduledRestartManager.GetNextScheduledRestart(server);
            if (next == null)
            {
                lbl_restartSchedule.Text = server.ScheduledRestartEnabled ? "Invalid time set" : "Off";
            }
            else
            {
                TimeSpan until = next.Value - DateTime.Now;
                lbl_restartSchedule.Text = $"{next.Value:h:mm tt}, in {(int)until.TotalHours}h {until.Minutes}m";
            }

            string restartStatus = ScheduledRestartManager.GetStatus(targetServerID);
            string message = restartInProgress || string.IsNullOrEmpty(lastActionMessage) ? restartStatus : lastActionMessage;
            lbl_controlStatus.Text = message;
            lbl_controlStatus.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;

            UpdateStartStopButtons();
            UpdateCrashCard(server, isRunning, statusKind);
        }

        // ---------------- Why did it crash? ----------------

        private void UpdateCrashCard(ASCTServerConfig server, bool isRunning, string statusKind)
        {
            if (btn_whyCrash.IsEnabled) btn_whyCrash.Content = isRunning && statusKind == "Starting" ? "Why isn't it starting?" : "Why did it crash?";

            CrashDiagnosis? d = CrashDiagnosisService.GetLatest(targetServerID);
            bool recent = d?.CrashTime is DateTime when && DateTime.Now - when < TimeSpan.FromHours(2);
            bool show = d != null && d.Cause is not ("no-crash" or "online" or "stuck-loading") && (!isRunning || statusKind != "Online" || recent);

            card_crash.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show || d == null) return;

            lbl_crashWhen.Text = (d.CrashTime.HasValue ? $"Crashed {DescribeWhen(d.CrashTime.Value)}" : "Crashed") + (isRunning ? (statusKind == "Online" ? " · running again now" : " · starting again") : " · stopped");
            lbl_crashTitle.Text = d.Title;
            lbl_crashSummary.Text = d.Summary;
            string brush = d.RestartWontHelp ? "DangerBrush" : "WarningBrush";
            dot_crash.SetResourceReference(Border.BackgroundProperty, brush);
            card_crash.SetResourceReference(Border.BorderBrushProperty, brush);
            lbl_crashGlyph.Text = d.RestartWontHelp ? "✕" : "!";
        }

        private async void btn_whyCrash_Click(object sender, RoutedEventArgs e)
        {
            ASCTServerConfig server = targetServer;
            CrashDiagnosis? latest = CrashDiagnosisService.GetLatest(targetServerID);

            // The banner's button: show the crash it's about
            if (sender == btn_crashDetails && latest != null)
            {
                CrashDiagnosisWindow.ShowFor(server, latest);
                return;
            }

            object label = btn_whyCrash.Content;
            btn_whyCrash.IsEnabled = false;
            btn_whyCrash.Content = "Reading the logs…";
            try
            {
                CrashDiagnosis fresh = await CrashDiagnosisService.DiagnoseAsync(server);

                // Same crash as the one already explained? That one knows more (how often it crashed, run length)
                CrashDiagnosis shown = !server.IsRunning && latest != null && !string.IsNullOrEmpty(fresh.LogFile) &&
                                       string.Equals(fresh.LogFile, latest.LogFile, StringComparison.OrdinalIgnoreCase) && fresh.Cause == latest.Cause
                    ? latest
                    : fresh;
                CrashDiagnosisWindow.ShowFor(server, shown);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Couldn't read the logs: {ex.Message}", "Why did it crash?", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btn_whyCrash.IsEnabled = true;
                btn_whyCrash.Content = label;
            }
        }

        private void btn_crashDismiss_Click(object sender, RoutedEventArgs e)
        {
            CrashDiagnosisService.Clear(targetServerID);
            card_crash.Visibility = Visibility.Collapsed;
        }

        /// <summary>Labels treat "_" as a keyboard shortcut marker; double it so it shows.</summary>
        private static string NoAccessKey(string? text) => (text ?? string.Empty).Replace("_", "__");

        private static readonly DependencyProperty Shape_FillProperty = System.Windows.Shapes.Shape.FillProperty;

        private void UpdateStatus()
        {
            ASCTServerConfig server = targetServer;
            bool isServerClustered = server.ClusterKey != string.Empty;

            chk_entireCluster.Visibility = isServerClustered ? Visibility.Visible : Visibility.Collapsed;
            if (!isServerClustered) chk_entireCluster.IsChecked = false;

            lbl_serverName.Content = NoAccessKey(server.Name);
            var parts = new List<string>
            {
                string.IsNullOrEmpty(server.Map) ? "No map" : server.Map,
                $"port {server.GamePort}",
                isServerClustered ? $"cluster {server.ClusterKey}" : "not clustered",
                server.PlatformsText
            };
            lbl_serverCluster.Content = NoAccessKey(string.Join(" · ", parts));

            var cluster = config.Servers.Where(s => s.ClusterKey == server.ClusterKey).ToList();
            lbl_clusterStatus.Text = isServerClustered ? $"{server.ClusterKey}, {cluster.Count(s => s.IsRunning)} of {cluster.Count} on" : "Not clustered";

            UpdateStartStopButtons();
        }

        private void UpdateStartStopButtons()
        {
            ASCTServerConfig server = targetServer;
            bool actOnCluster = chk_entireCluster.IsChecked == true && server.ClusterKey != string.Empty;
            bool isRunning = server.IsRunning;

            btn_start.Content = actOnCluster ? "Start cluster" : "Start";
            btn_stop.Content = actOnCluster ? "Stop cluster" : "Stop";

            bool canStart, canStop;
            if (actOnCluster)
            {
                var cluster = config.Servers.Where(s => s.ClusterKey == server.ClusterKey).ToList();
                canStart = cluster.Any(s => !s.IsRunning);
                canStop = cluster.Any(s => s.IsRunning);
            }
            else
            {
                canStop = isRunning;
                canStart = !isRunning;
            }

            // Show only the button that makes sense right now (both when acting on a half-running cluster)
            btn_start.Visibility = canStart ? Visibility.Visible : Visibility.Collapsed;
            btn_stop.Visibility = canStop ? Visibility.Visible : Visibility.Collapsed;
            btn_start.IsEnabled = canStart;
            btn_stop.IsEnabled = canStop;
        }

        // ---------------- Backups ----------------

        private TimedBackupCard? timedCard;
        private BackupStorageCard? storageCard;

        private void RefreshBackups()
        {
            try
            {
                List<FileInfo> files = BackupManager.GetBackups(targetServer);
                ic_backups.ItemsSource = files.Select(f => new BackupRow
                {
                    Path = f.FullName,
                    When = DescribeWhen(f.LastWriteTime),
                    Why = DescribeReason(f.Name),
                    Size = FormatSize(f.Length)
                }).ToList();
                lbl_noBackups.Visibility = files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                if (timedCard == null)
                {
                    timedCard = new TimedBackupCard(targetServerID) { Margin = new Thickness(0, 0, 0, 16) };
                    storageCard = new BackupStorageCard(targetServerID);
                    panel_backupCards.Children.Add(timedCard);
                    panel_backupCards.Children.Add(storageCard);
                }
                else if (!panel_backupCards.IsKeyboardFocusWithin)   // don't undo what someone is typing
                {
                    timedCard.LoadValues();
                    storageCard!.LoadValues();
                }
            }
            catch (Exception)
            {
            }
        }

        internal static string DescribeWhen(DateTime time)
        {
            if (time.Date == DateTime.Today) return $"Today, {time:h:mm tt}";
            if (time.Date == DateTime.Today.AddDays(-1)) return $"Yesterday, {time:h:mm tt}";
            return time.ToString("MMM d, h:mm tt");
        }

        internal static string DescribeReason(string fileName)
        {
            // Files are named "2026-12-15_03-00-00_reason.zip" ("-CHECK" = looked wrong when it was made)
            bool check = fileName.Contains("-CHECK", StringComparison.OrdinalIgnoreCase);
            string text = DescribeReasonOnly(Regex.Replace(fileName, @"-CHECK", "", RegexOptions.IgnoreCase));
            return check ? "⚠ Looked wrong when made, check before restoring · " + text : text;
        }

        private static string DescribeReasonOnly(string fileName)
        {
            Match match = Regex.Match(Path.GetFileNameWithoutExtension(fileName), @"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}_(.+?)(?:-\d+)?$");
            string reason = match.Success ? match.Groups[1].Value.Replace('-', ' ') : fileName;
            return reason.ToLowerInvariant() switch
            {
                "timed" => "Timed backup",
                "manual" => "Back up now",
                "scheduled" or "scheduled restart" or "daily restart" => "Before the daily restart",
                "update" or "before update" => "Before an update",
                "discord" => "From Discord",
                "phone" => "From the phone app",
                "before restore" or "pre restore" => "Before restoring a backup",
                _ => reason.Length > 0 ? char.ToUpperInvariant(reason[0]) + reason.Substring(1) : fileName
            };
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return $"{bytes / 1024d / 1024 / 1024:0.0} GB";
            return $"{bytes / 1024d / 1024:0} MB";
        }

        private async void btn_backupNow_Click(object sender, RoutedEventArgs e)
        {
            isBackingUp = true;
            UpdateGameControls();

            try
            {
                if (targetServer.IsRunning)
                {
                    lastActionMessage = "Saving world before backup...";
                    UpdateGameControls();
                    try
                    {
                        await processManager.SaveWorldAsync();
                    }
                    catch (Exception)
                    {
                        // Back up the last autosave instead
                    }
                }

                lastActionMessage = "Backing up saved game...";
                UpdateGameControls();

                string zip = await BackupManager.CreateBackupAsync(targetServer, "manual");
                lastActionMessage = $"Backup saved: {Path.GetFileName(zip)}";
            }
            catch (Exception ex)
            {
                lastActionMessage = "Backup failed.";
                MessageBox.Show(ex.Message, "Couldn't create backup", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                isBackingUp = false;
                backupsCheckedAt = DateTime.MinValue;
                UpdateGameControls();
                RefreshBackups();
            }
        }

        private async void btn_restoreBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a backup to restore",
                Filter = "ASCT backups (*.zip)|*.zip",
                InitialDirectory = Directory.Exists(targetServer.BackupFolder) ? targetServer.BackupFolder : targetServer.GameDirectory
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            await RestoreAsync(dialog.FileName);
        }

        private async void btn_restoreThis_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is string path && File.Exists(path))
            {
                await RestoreAsync(path);
            }
        }

        private async Task RestoreAsync(string zipPath)
        {
            string backupName = Path.GetFileName(zipPath);
            string stopNote = targetServer.IsRunning ? "\n\nThe server is running. It will save and shut down first, and won't be started again automatically." : string.Empty;

            if (MessageBox.Show($"Replace this server's saved game with:\n\n{backupName}\n\nThe current save will be backed up first, so you can undo this.{stopNote}",
                    "Restore Backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            isBackingUp = true;
            UpdateGameControls();

            try
            {
                if (targetServer.IsRunning)
                {
                    lastActionMessage = "Stopping server...";
                    UpdateGameControls();
                    await processManager.GracefulStopAsync(msg => lastActionMessage = msg);
                    UpdateStatus();
                }

                await BackupManager.RestoreBackupAsync(targetServer, zipPath, msg => Dispatcher.Invoke(() => lastActionMessage = msg));
                lastActionMessage = $"Restored {backupName}. Start the server to play it.";
                MessageBox.Show($"Restored {backupName}.\n\nStart the server to load it.", "Restore Backup");
            }
            catch (Exception ex)
            {
                lastActionMessage = "Restore failed.";
                MessageBox.Show(ex.Message, "Couldn't restore backup", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                isBackingUp = false;
                UpdateStatus();
                UpdateGameControls();
                RefreshBackups();
            }
        }

        private void btn_openSaveFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (targetServer.IsRunning)
                {
                    MessageBox.Show("The server is running. Stop it before replacing save files, otherwise ARK will overwrite them with its next save.",
                        "Save Folder", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                BackupManager.OpenSaveFolder(targetServer);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't open save folder");
            }
        }

        private void btn_openBackups_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BackupManager.OpenBackupFolder(targetServer);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't open folder");
            }
        }

        // ---------------- Save / restart ----------------

        private async void btn_saveWorld_Click(object sender, RoutedEventArgs e)
        {
            isSaving = true;
            lastActionMessage = "Saving world...";
            UpdateGameControls();

            try
            {
                string reply = await processManager.SaveWorldAsync();
                lastActionMessage = $"World saved at {DateTime.Now:t}.";
            }
            catch (Exception ex)
            {
                lastActionMessage = "Save failed.";
                MessageBox.Show(ex.Message, "Couldn't save the world", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                isSaving = false;
                UpdateGameControls();
            }
        }

        private void btn_restartNow_Click(object sender, RoutedEventArgs e)
        {
            if (ScheduledRestartManager.IsRestartInProgress(targetServerID))
            {
                if (MessageBox.Show("Cancel the restart countdown?", "Cancel Restart", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    ScheduledRestartManager.Cancel(targetServerID);
                }
            }
            else
            {
                int minutes = Math.Clamp((int)targetServer.RestartWarningMinutes, 1, 60);
                string update = targetServer.UpdateOnScheduledRestart ? ", check for updates" : string.Empty;

                if (MessageBox.Show($"Players will get a {minutes} minute warning, then the server will save, shut down{update} and start again.\n\nContinue?",
                        "Restart Server", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    lastActionMessage = string.Empty;
                    ScheduledRestartManager.RestartNow(targetServerID);
                }
            }

            UpdateGameControls();
        }

        /// <summary>
        /// Saves the world on each server before it gets stopped, so nothing is lost. Failures are ignored.
        /// </summary>
        private async Task TrySaveBeforeStopAsync(IEnumerable<ASCTServerConfig> servers)
        {
            lastActionMessage = "Saving world before stopping...";
            UpdateGameControls();

            await GameProcessManager.TrySaveWorldsAsync(servers);

            lastActionMessage = string.Empty;
        }

        private void ServerWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (WindowMemory.IsShortcut(e, Key.S, ModifierKeys.Control)) { if (btn_saveWorld.IsEnabled) btn_saveWorld_Click(sender, e); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.B, ModifierKeys.Control)) { if (btn_backupNow.IsEnabled) btn_backupNow_Click(sender, e); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.L, ModifierKeys.Control)) { ShowTab("log"); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.G, ModifierKeys.Control)) { ShowTab("settings"); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.M, ModifierKeys.Control)) { ShowTab("mods"); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.R, ModifierKeys.Control)) { if (btn_restartNow.IsEnabled) btn_restartNow_Click(sender, e); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.F5, ModifierKeys.None)) { UpdateStatus(); UpdateGameControls(); RefreshPlayersAsync(); RefreshChart(); e.Handled = true; }
        }

        private void btn_openUpdater_Click(object sender, RoutedEventArgs e)
        {
            ASCTTools.FindOrCreateServerUpdaterWindow(targetServerID);
        }

        private void OpenIni(string fileName, string template)
        {
            string path = Path.Combine(targetServer.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer", fileName);

            if (File.Exists(path))
            {
                Process.Start("notepad.exe", $"\"{path}\"");
                return;
            }

            if (MessageBox.Show($"No {fileName} file exists yet. Would you like to create one from the template?", "Missing Config", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, template);
                Process.Start("notepad.exe", $"\"{path}\"");
            }
        }

        // ---------------- Start / stop ----------------

        /// <summary>Confirms before acting on every server in the cluster, listing them by name.</summary>
        private bool ConfirmClusterAction(bool start)
        {
            var servers = config.Servers.Where(s => s.ClusterKey == targetServer.ClusterKey && s.IsRunning != start).ToList();
            if (servers.Count <= 1) return true;

            string verb = start ? "Start" : "Stop";
            string names = string.Join(Environment.NewLine, servers.Select(s => $"  • {s.Name}"));

            return MessageBox.Show($"{verb} all {servers.Count} servers in cluster \"{targetServer.ClusterKey}\"?{Environment.NewLine}{Environment.NewLine}{names}{Environment.NewLine}{Environment.NewLine}" +
                                   "To act on just this server, turn off \"Start and stop the whole cluster\" on the Overview.",
                                   $"{verb} Cluster", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void btn_start_Click(object sender, RoutedEventArgs e)
        {
            bool actOnCluster = chk_entireCluster.IsChecked == true;

            if (actOnCluster)
            {
                if (!ConfirmClusterAction(start: true)) return;
                StartStopEntireCluster(targetServer.ClusterKey, true);
            }
            else
            {
                targetServer.ProcessManager.Start();
            }

            UpdateStatus();
            UpdateGameControls();
        }

        private async void btn_stop_Click(object sender, RoutedEventArgs e)
        {
            bool actOnCluster = chk_entireCluster.IsChecked == true;

            if (actOnCluster && !ConfirmClusterAction(start: false)) return;

            btn_stop.IsEnabled = false;

            if (actOnCluster)
            {
                await TrySaveBeforeStopAsync(config.Servers.Where(s => s.ClusterKey == targetServer.ClusterKey).ToList());
                StartStopEntireCluster(targetServer.ClusterKey, false);
            }
            else
            {
                await TrySaveBeforeStopAsync(new[] { targetServer });
                targetServer.ProcessManager.Stop();
            }

            UpdateStatus();
            UpdateGameControls();
        }

        private void StartStopEntireCluster(string clusterKey, bool start)
        {
            var cluster = config.Servers.Where(s => s.ClusterKey == clusterKey && s.IsRunning != start).ToList();

            foreach (ASCTServerConfig s in cluster)
            {
                if (start) s.ProcessManager.Start();
                else s.ProcessManager.Stop();
            }
        }

        private void chk_entireCluster_Click(object sender, RoutedEventArgs e)
        {
            UpdateStatus();
        }
    }
}
