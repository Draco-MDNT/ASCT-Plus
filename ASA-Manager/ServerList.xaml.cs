using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static ARKServerCreationTool.ASCTTools;

namespace ARKServerCreationTool
{
    /// <summary>
    /// ASCT's main window: a sidebar with the Dashboard and every server, and on the right either the
    /// dashboard (a card per server) or the selected server's page.
    /// </summary>
    public partial class ServerList : Window
    {
        ASCTGlobalConfig config = ASCTGlobalConfig.Instance;

        private readonly DispatcherTimer refreshTimer;

        // Server pages are kept so switching between servers keeps console history, scroll position etc.
        private readonly Dictionary<int, ServerPanel> panels = new Dictionary<int, ServerPanel>();
        private int? shownServerID = null;
        private bool changingSelection = false;

        // Live tiles shared by the sidebar and the dashboard cards
        private readonly ObservableCollection<ServerTile> tiles = new ObservableCollection<ServerTile>();

        public ServerList()
        {
            InitializeComponent();
            PreviewKeyDown += ServerList_PreviewKeyDown;

            // ASCT+ version and the GitHub update button in the sidebar
            AppUpdater.StateChanged += UpdateAppUpdateCard;
            Closed += (s, e) => AppUpdater.StateChanged -= UpdateAppUpdateCard;
            UpdateAppUpdateCard();
            ApplyDiscordButtonStyle();

            if (Icon != null) img_logo.Source = Icon;
            Loaded += (s, e) => { if (img_logo.Source == null) img_logo.Source = Icon; };

            CheckCertificates();

            lst_servers.ItemsSource = tiles;
            ic_running.ItemsSource = TilesWhere("1");
            ic_off.ItemsSource = TilesWhere("0");
            chart_all.HoverChanged += _ => ShowChartNote();
            CrashDiagnosisService.DiagnosisReady += OnDiagnosis;
            Closed += (s, e) => CrashDiagnosisService.DiagnosisReady -= OnDiagnosis;
            lst_servers.SizeChanged += (s, e) => UpdatePills(animate: false);

            UpdateList();
            ShowDashboard();

            // Keep statuses, players and stats fresh
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            refreshTimer.Tick += (s, e) =>
            {
                bool menuOpen = lst_servers.ContextMenu?.IsOpen == true;
                if (IsVisible && !menuOpen) UpdateList();
                if (IsVisible && view_dashboard.Visibility == Visibility.Visible && ++chartTicks >= 10)
                {
                    chartTicks = 0;
                    RefreshDashboardChart();
                    RefreshLatestActivity();
                }
            };
            refreshTimer.Start();

            RefreshLatestVersion();
        }

        /// <summary>The tiles that are on ("1") or off ("0"). Moves a server between the two by itself when it starts or stops.</summary>
        private System.ComponentModel.ICollectionView TilesWhere(string on)
        {
            var view = new System.Windows.Data.ListCollectionView(tiles) { Filter = t => ((ServerTile)t).IsOn == on };
            view.LiveFilteringProperties.Add(nameof(ServerTile.IsOn));
            view.IsLiveFiltering = true;
            return view;
        }

        private void CheckCertificates()
        {
            IEnumerable<string> missingCerts = CertificateManagement.GetMissingCertificates();
            if (!missingCerts.Any()) return;

            MessageBoxResult result = MessageBox.Show(
                "The following certificates are missing: " + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, missingCerts) + Environment.NewLine + Environment.NewLine +
                @"Some game features may not work without them, such as CurseForge mods. Would you like to install them?",
                "Install Missing Certificates?",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                foreach (string cert in missingCerts)
                {
                    try
                    {
                        CertificateManagement.InstallCertByName(cert);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.ToString(), "Error");
                        throw;
                    }
                }
            }
        }

        private async void RefreshLatestVersion()
        {
            ShowLatestVersion();
            await ServerVersionInfo.RefreshLatestAsync();
            ShowLatestVersion();
            UpdateList();
        }

        /// <summary>Refreshes the sidebar, the dashboard cards and the buttons.</summary>
        public void UpdateList()
        {
            Dispatcher.Invoke(() =>
            {
                // Sidebar + dashboard cards update in place
                changingSelection = true;
                ServerTile.Sync(tiles, config.Servers);
                changingSelection = false;

                panel_empty.Visibility = config.Servers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                ShowLatestVersion();

                bool anyStopped = config.Servers.Any(s => !s.IsRunning);
                bool anyRunning = config.Servers.Any(s => s.IsRunning);
                btn_startAll.IsEnabled = anyStopped;
                btn_stopAll.IsEnabled = anyRunning;
                btn_updateAll.IsEnabled = config.Servers.Count > 0;

                RefreshDashboardNumbers();

                // The server that was shown may have been removed
                if (shownServerID.HasValue && !config.Servers.Any(s => s.ID == shownServerID.Value))
                {
                    panels.Remove(shownServerID.Value);
                    ShowDashboard();
                }
            });
        }

        // ---------------- Dashboard numbers and chart ----------------

        private int chartTicks;

        private void RefreshDashboardNumbers()
        {
            try
            {
                var servers = config.Servers;
                int online = servers.Count(s => s.StatusKind == "Online");
                int players = servers.Sum(s => Math.Max(0, ServerMonitor.GetPlayerCount(s.ID)));
                // Unknown (player list can't be read) shows as "—" rather than a misleading 0
                bool unknown = servers.Any(s => s.StatusKind == "Online" && ServerMonitor.GetPlayerCount(s.ID) < 0) && players == 0;

                lbl_allPlayers.Text = unknown ? "—" : players.ToString();
                lbl_onCount.Text = online.ToString();
                lbl_ofCount.Text = $"of {servers.Count}";

                var clusters = servers.Select(s => s.ClusterKey).Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
                var restartTimes = servers.Where(s => s.ScheduledRestartEnabled).Select(s => s.ScheduledRestartTime).Distinct().ToList();
                var parts = new List<string> { $"{servers.Count} server{(servers.Count == 1 ? "" : "s")}" };
                if (clusters.Count == 1) parts.Add($"cluster {clusters[0]}");
                else if (clusters.Count > 1) parts.Add($"{clusters.Count} clusters");
                if (restartTimes.Count == 1 && ASCTServerConfig.TryParseRestartTime(restartTimes[0], out TimeSpan rt)) parts.Add($"daily restart {DateTime.Today.Add(rt):h:mm tt}");
                lbl_dashSub.Text = string.Join(" · ", parts);

                // Next daily restart of any server
                DateTime? next = servers.Select(s => ScheduledRestartManager.GetNextScheduledRestart(s)).Where(d => d.HasValue).OrderBy(d => d).FirstOrDefault();
                if (next.HasValue)
                {
                    TimeSpan until = next.Value - DateTime.Now;
                    lbl_nextRestart.Text = next.Value.ToString("h:mm tt");
                    lbl_nextRestartIn.Text = $"in {(int)until.TotalHours}h {until.Minutes}m";
                }
                else
                {
                    lbl_nextRestart.Text = "Off";
                    lbl_nextRestartIn.Text = "Turn it on in a server's Setup";
                }

                // PC memory
                if (WebPanel.GetPcMemoryGb() is { } mem && mem.TotalGb > 0)
                {
                    double pct = mem.UsedGb / mem.TotalGb;
                    lbl_pcUsed.Text = mem.UsedGb.ToString("0.0");
                    lbl_pcTotal.Text = $"of {mem.TotalGb:0} GB";
                    double trackWidth = grid_pcTrack.ActualWidth;
                    if (trackWidth > 0) Motion.WidthTo(pc_fill, trackWidth * Math.Clamp(pct, 0, 1));
                    pc_fill.SetResourceReference(Border.BackgroundProperty, pct >= 0.85 ? "AttentionBrush" : "AccentBrush");

                    ASCTServerConfig? biggest = servers.Where(s => s.IsRunning).OrderByDescending(s => ServerMonitor.GetMemoryGb(s.ID)).FirstOrDefault();
                    string bigText = biggest != null && ServerMonitor.GetMemoryGb(biggest.ID) > 0.1
                        ? $" · {ShortName(biggest)} {ServerMonitor.GetMemoryGb(biggest.ID):0.0} GB" : string.Empty;
                    // Windows usually reports a little less than what's installed; a big gap means RAM isn't being seen
                    bool looksShort = mem.TotalGb > 20 && mem.TotalGb < 60 && Math.Abs(mem.TotalGb - Math.Round(mem.TotalGb / 16) * 16) > 3;
                    lbl_pcNote.Text = $"{pct * 100:0}% used{bigText}";
                    lbl_pcNote.ToolTip = "Memory used by the whole PC, all servers included." +
                        (looksShort ? $"\n\nWindows sees {mem.TotalGb:0.0} GB. If more is installed, check the RAM sticks." : "");
                }
                else
                {
                    lbl_pcUsed.Text = "—";
                    lbl_pcTotal.Text = string.Empty;
                    lbl_pcNote.Text = string.Empty;
                }

                bool any = servers.Count > 0;
                panel_dash.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                panel_running.Visibility = tiles.Any(t => t.IsOn == "1") ? Visibility.Visible : Visibility.Collapsed;
                panel_off.Visibility = tiles.Any(t => t.IsOn != "1") ? Visibility.Visible : Visibility.Collapsed;
                RefreshAlerts();
            }
            catch (Exception)
            {
                // Numbers just stay as they were
            }
        }

        private static string ShortName(ASCTServerConfig server) => ShortName(server.Name ?? string.Empty);

        private static string ShortName(string name)
        {
            var match = System.Text.RegularExpressions.Regex.Match(name, @"^\s*(?:ASA\s+)?Server\s+\d+\s+(.+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : name;
        }

        /// <summary>The line above the chart: the hour the mouse is on, otherwise the busiest one.</summary>
        private void ShowChartNote()
        {
            int? at = chart_all.Hovered;
            if (at is int i && i < hours.Count)
            {
                PlayerHours.Hour hour = hours[i];
                string when = i == hours.Count - 1 ? "This hour" : hour.Label;
                lbl_allPeak.Text = $"{when}: " + (!hour.HasData ? "ASCT+ wasn't open" : hour.Players == 0 ? "nobody on" : $"{hour.Players} player{(hour.Players == 1 ? "" : "s")}");
                lbl_allPeak.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                return;
            }
            PlayerHours.Hour? busiest = hours.Where(h => h.Players > 0).OrderByDescending(h => h.Players).ThenByDescending(h => h.From).FirstOrDefault();
            lbl_allPeak.Text = busiest != null ? $"Busiest: {busiest.Label}" : hours.Any(h => h.HasData) ? "No players seen yet" : "Fills in while ASCT+ is open";
            lbl_allPeak.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        }

        public class LatestRow
        {
            public string Message { get; set; } = "";
            public string When { get; set; } = "";
        }

        private void RefreshLatestActivity()
        {
            try
            {
                ic_latest.ItemsSource = ActivityLog.Read(5).Select(e => new LatestRow
                {
                    Message = (e.Server.Length > 0 ? ShortName(e.Server) + ": " : "") + System.Text.RegularExpressions.Regex.Replace(e.Message, "^(WARNING|ERROR): ", ""),
                    When = ServerPanel.DescribeWhen(e.Time)
                }).ToList();
            }
            catch (Exception) { }
        }

        // ---------------- Things that need you ----------------

        private string alertsShown = "";
        private string updatesDismissed = "";

        private void OnDiagnosis(int serverID) => Dispatcher.BeginInvoke(new Action(UpdateList));

        private void RefreshAlerts()
        {
            // Crashes that haven't sorted themselves out: off, or crashed in the last two hours
            var crashes = config.Servers.Select(s => (server: s, crash: CrashDiagnosisService.GetLatest(s.ID)))
                .Where(x => x.crash?.CrashTime != null && x.crash.Cause is not ("no-crash" or "online" or "stuck-loading")
                            && (!x.server.IsRunning || DateTime.Now - x.crash.CrashTime.Value < TimeSpan.FromHours(2)))
                .OrderByDescending(x => x.crash!.CrashTime).Take(3).ToList();
            var behind = config.Servers.Where(s => ServerVersionInfo.IsUpdateAvailable(s) == true && !ServerVersionInfo.IsBeingUpdated(s.ID)).ToList();
            string updateKey = string.Join(",", behind.Select(s => s.ID)) + "|" + ServerVersionInfo.GetLatestManifestId();
            if (updateKey == updatesDismissed) behind.Clear();

            // Only rebuilt when something changed, so buttons don't vanish under the mouse
            string now = string.Join(";", crashes.Select(x => $"{x.server.ID}:{x.crash!.CrashTime:s}:{x.server.StatusKind}:{ServerTile.Ago(x.crash.CrashTime!.Value)}")) + "/" + (behind.Count > 0 ? updateKey : "");
            if (now == alertsShown) return;
            alertsShown = now;
            panel_alerts.Children.Clear();

            foreach (var (server, crash) in crashes)
            {
                string state = server.StatusKind == "Online" ? " It's running again." : server.StatusKind == "Starting" ? " It's starting again." : "";
                panel_alerts.Children.Add(Alert($"{ShortName(server)} crashed {ServerTile.Ago(crash!.CrashTime!.Value)}.", crash.Title.TrimEnd('.') + "." + state, "What to do",
                    () => CrashDiagnosisWindow.ShowFor(server, crash),
                    () => { CrashDiagnosisService.Clear(server.ID); UpdateList(); }));
            }
            if (behind.Count > 0)
            {
                panel_alerts.Children.Add(Alert("ARK has an update.", behind.Count == 1 ? $"{ShortName(behind[0])} needs it." : $"{behind.Count} servers need it.",
                    behind.Count == 1 ? "Update it" : "Update all",
                    () => { if (behind.Count == 1) ServerActions.Update(behind[0]); else btn_updateAll_Click(this, new RoutedEventArgs()); },
                    () => { updatesDismissed = updateKey; RefreshAlerts(); }));
            }
        }

        private static Border Alert(string title, string text, string action, Action act, Action dismiss)
        {
            var words = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            var strong = new System.Windows.Documents.Run(title + " ") { FontWeight = FontWeights.SemiBold };
            strong.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "WarningBrush");
            words.Inlines.Add(strong);
            words.Inlines.Add(new System.Windows.Documents.Run(text));

            var doIt = new Button { Content = action, Height = 36, Padding = new Thickness(16, 0, 16, 0), FontWeight = FontWeights.SemiBold, Margin = new Thickness(14, 0, 6, 0) };
            doIt.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
            doIt.Click += (s, e) => act();
            var hide = new Button { Content = "Dismiss", Height = 36, Padding = new Thickness(14, 0, 14, 0), FontWeight = FontWeights.SemiBold, Background = System.Windows.Media.Brushes.Transparent };
            hide.Click += (s, e) => dismiss();

            var row = new DockPanel();
            DockPanel.SetDock(hide, Dock.Right);
            DockPanel.SetDock(doIt, Dock.Right);
            row.Children.Add(hide);
            row.Children.Add(doIt);
            row.Children.Add(words);
            var box = new Border { Child = row, CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 11, 12, 11), Margin = new Thickness(0, 0, 0, 12) };
            box.SetResourceReference(Border.BackgroundProperty, "WarningSoftBrush");
            return box;
        }

        private List<PlayerHours.Hour> hours = new List<PlayerHours.Hour>();

        /// <summary>Different players in each clock hour, all servers together.</summary>
        private void RefreshDashboardChart()
        {
            try
            {
                hours = WebPanel.GetPlayersPerHour();
                chart_all.SetData(hours.Select(h => (double)h.Players).ToList(), Math.Max(1, hours.Max(h => h.Players)));
                lbl_a0.Text = hours[0].From.ToString("h tt");
                lbl_a2.Text = hours[hours.Count / 2].From.ToString("h tt");
                ShowChartNote();
            }
            catch (Exception)
            {
            }
        }

        private void ShowLatestVersion()
        {
            // Only whether servers are up to date: the version number came from a server's last log, so it was often old
            card_arkStatus.ToolTip = ServerVersionInfo.GetLatestText();
            if (config.Servers.Count == 0 || ServerVersionInfo.GetLatestManifestId() == 0)
            {
                lbl_latestStatus.Text = config.Servers.Count == 0 ? "No servers yet" : ServerVersionInfo.LastError != null ? "Couldn't check for updates" : "Checking for updates…";
                lbl_latestStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                return;
            }

            int behind = config.Servers.Count(s => ServerVersionInfo.IsUpdateAvailable(s) == true);
            int updating = config.Servers.Count(s => ServerVersionInfo.IsBeingUpdated(s.ID));
            lbl_latestStatus.Text = updating > 0 ? (updating == 1 ? "Updating 1 server…" : $"Updating {updating} servers…")
                : behind == 0 ? "Up to date" : behind == 1 ? "1 server needs an update" : $"{behind} servers need an update";
            lbl_latestStatus.SetResourceReference(TextBlock.ForegroundProperty, behind == 0 ? "SuccessBrush" : "WarningBrush");
        }

        // ---------------- Gliding selection pills ----------------

        private void UpdatePills(bool animate)
        {
            try
            {
                bool dashboard = view_dashboard.Visibility == Visibility.Visible;
                Button? activeNav = dashboard ? nav_dashboard
                    : shownPage == "activity" ? btn_activity
                    : shownPage == "updater" ? btn_openUpdater
                    : shownPage == "settings" ? btn_mainConfig
                    : shownPage == "help" ? btn_help : null;
                foreach (Button b in new[] { nav_dashboard, btn_activity, btn_openUpdater, btn_mainConfig, btn_help }) b.Tag = b == activeNav ? "active" : null;
                btn_newServer.SetResourceReference(BackgroundProperty, shownPage == "newserver" ? "SurfaceBrush" : "WindowBrush");

                bool pillWasHidden = nav_pill.Opacity < 0.5;
                FadeTo(nav_pill, activeNav != null ? 1 : 0, animate);
                if (activeNav != null && nav_pill.Parent is UIElement navArea)
                {
                    Point at = activeNav.TranslatePoint(new Point(0, 0), navArea);
                    Motion.GlideY(nav_pill, at.Y, activeNav.ActualHeight > 0 ? activeNav.ActualHeight : 40, animate && !pillWasHidden);
                }

                if (!dashboard && shownPage == null && lst_servers.SelectedItem != null
                    && lst_servers.ItemContainerGenerator.ContainerFromItem(lst_servers.SelectedItem) is FrameworkElement item
                    && srv_pill.Parent is UIElement area)
                {
                    Point at = item.TranslatePoint(new Point(0, 0), area);
                    bool wasHidden = srv_pill.Opacity < 0.5;
                    Motion.GlideY(srv_pill, at.Y, item.ActualHeight, animate && !wasHidden);
                    FadeTo(srv_pill, 1, animate);
                }
                else
                {
                    FadeTo(srv_pill, 0, animate);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void FadeTo(UIElement element, double opacity, bool animate)
        {
            if (animate && Motion.Enabled)
            {
                element.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(opacity, new Duration(TimeSpan.FromMilliseconds(240))));
            }
            else
            {
                element.BeginAnimation(OpacityProperty, null);
                element.Opacity = opacity;
            }
        }

        // ---------------- Navigation ----------------

        private bool shownServerWasVisible;
        private bool dashboardAnimatedOnce;
        private int? lastAnimatedServerID;

        private void ShowDashboard()
        {
            LeavePage();
            shownServerID = null;
            host_server.Content = null;
            host_server.Visibility = Visibility.Collapsed;
            view_dashboard.Visibility = Visibility.Visible;
            nav_dashboard.Tag = "active";

            changingSelection = true;
            lst_servers.SelectedItem = null;
            changingSelection = false;

            Title = "ASCT+";
            RefreshDashboardNumbers();
            RefreshDashboardChart();
            RefreshLatestActivity();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdatePills(animate: true)));

            // Glide the dashboard in, then ripple its server cards
            bool wasShowingServer = shownServerWasVisible;
            shownServerWasVisible = false;
            if (wasShowingServer || !dashboardAnimatedOnce)
            {
                dashboardAnimatedOnce = true;
                Motion.AnimateIn(view_dashboard, fromY: 0, fromX: -18, ms: 380);
                Motion.Stagger(ic_running);
            }
        }

        /// <summary>Shows a server's page, optionally on a tab ("overview", "players", "log", "settings").</summary>
        public void ShowServer(int serverID, string? tab = null)
        {
            ASCTServerConfig? server = config.Servers.FirstOrDefault(s => s.ID == serverID);
            if (server == null)
            {
                ShowDashboard();
                return;
            }

            if (!panels.TryGetValue(serverID, out ServerPanel? panel))
            {
                panel = new ServerPanel(serverID);
                panels[serverID] = panel;
            }

            bool cameFromPage = shownPage != null;
            LeavePage();
            if (cameFromPage) shownServerWasVisible = false;
            shownServerID = serverID;
            view_dashboard.Visibility = Visibility.Collapsed;
            host_server.Content = panel;
            host_server.Visibility = Visibility.Visible;
            nav_dashboard.Tag = null;

            // Slide the server page in (only when it changes, not on every refresh)
            if (lastAnimatedServerID != serverID || !shownServerWasVisible)
            {
                lastAnimatedServerID = serverID;
                Motion.AnimateIn(host_server, fromY: 0, fromX: 24, ms: 400);
            }
            shownServerWasVisible = true;

            changingSelection = true;
            lst_servers.SelectedItem = tiles.FirstOrDefault(t => t.ID == serverID);
            changingSelection = false;

            panel.Refresh();
            panel.ShowTab(tab);
            Title = $"ASCT+ - {server.Name}";
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdatePills(animate: true)));
        }

        private void nav_dashboard_Click(object sender, RoutedEventArgs e) => ShowDashboard();

        private void lst_servers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (changingSelection) return;

            if (lst_servers.SelectedItem is ServerTile tile)
            {
                ShowServer(tile.ID);
            }
        }

        // The server the right-click / ⋯ menu acts on
        private ASCTServerConfig? menuTarget;
        private ASCTServerConfig? SelectedServer => menuTarget ?? (lst_servers.SelectedItem as ServerTile)?.Server;

        // ---------------- Dashboard cards ----------------

        private static ASCTServerConfig? CardServer(object sender) => ((sender as FrameworkElement)?.DataContext as ServerTile)?.Server;

        private void card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (CardServer(sender) is ASCTServerConfig server) ShowServer(server.ID);
        }

        private void card_menu_Click(object sender, RoutedEventArgs e)
        {
            if (CardServer(sender) is not ASCTServerConfig server) return;
            e.Handled = true;

            menuTarget = server;
            PrepareMenu(server);
            menu_server.PlacementTarget = (UIElement)sender;
            menu_server.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu_server.IsOpen = true;
        }

        private void card_open_Click(object sender, RoutedEventArgs e)
        {
            if (CardServer(sender) is ASCTServerConfig server) ShowServer(server.ID);
        }

        private void card_start_Click(object sender, RoutedEventArgs e)
        {
            if (CardServer(sender) is ASCTServerConfig server) ServerActions.Start(server);
            UpdateList();
        }

        private async void card_stop_Click(object sender, RoutedEventArgs e)
        {
            if (CardServer(sender) is ASCTServerConfig server)
            {
                ((Button)sender).IsEnabled = false;
                await ServerActions.StopAsync(server);
            }
            UpdateList();
        }

        private async void card_save_Click(object sender, RoutedEventArgs e)
        {
            if (CardServer(sender) is not ASCTServerConfig server) return;

            if (!server.IsRunning)
            {
                MessageBox.Show($"{server.Name} isn't running, so there's nothing to save.", "Save World", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await ServerActions.SaveWorldAsync(server);
            MessageBox.Show($"{server.Name} has been saved.", "Save World", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ---------------- Dashboard header ----------------

        private void btn_updateAll_Click(object sender, RoutedEventArgs e)
        {
            if (config.Servers.Count == 0) return;

            int running = config.Servers.Count(s => s.IsRunning);
            int needUpdate = config.Servers.Count(s => ServerVersionInfo.IsUpdateAvailable(s) == true);

            string message = $"Update all {config.Servers.Count} server(s)?" + Environment.NewLine + Environment.NewLine +
                             (needUpdate > 0 ? $"{needUpdate} server(s) have an update available. " : string.Empty) +
                             (running > 0 ? $"{running} running server(s) will save the world and shut down, then start again after updating. " : string.Empty) +
                             "Each server's saved game is backed up first.";

            if (MessageBox.Show(message, "Update All Servers", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ASCTTools.UpdateServersNow(config.Servers.Select(s => s.ID).ToHashSet());
            }
        }

        private void btn_startAll_Click(object sender, RoutedEventArgs e)
        {
            var stopped = config.Servers.Where(s => !s.IsRunning).ToList();
            if (stopped.Count == 0) return;

            if (MessageBox.Show($"Start all {stopped.Count} stopped server(s)?\n\n" + string.Join("\n", stopped.Select(s => $"  • {s.Name}")),
                    "Start All", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            foreach (ASCTServerConfig server in stopped)
            {
                server.ProcessManager.Start();
            }
            UpdateList();
        }

        private async void btn_stopAll_Click(object sender, RoutedEventArgs e)
        {
            var running = config.Servers.Where(s => s.IsRunning).ToList();
            if (running.Count == 0) return;

            if (MessageBox.Show($"Save and stop all {running.Count} running server(s)?\n\n" + string.Join("\n", running.Select(s => $"  • {s.Name}")),
                    "Stop All", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            btn_stopAll.IsEnabled = false;
            await GameProcessManager.TrySaveWorldsAsync(running);

            foreach (ASCTServerConfig server in running)
            {
                server.ProcessManager.Stop();
            }
            UpdateList();
        }

        // ---------------- Sidebar buttons ----------------

        private void btn_addServer_Click(object sender, RoutedEventArgs e)
        {
            ASCTTools.FindOrCreateServerConfigWindow(null);
        }

        private void btn_transfer_Click(object sender, RoutedEventArgs e)
        {
            TransferWindow.ShowTransfer();
            UpdateList();
        }

        private void btn_activity_Click(object sender, RoutedEventArgs e) => ShowPage("activity");
        private void btn_help_Click(object sender, RoutedEventArgs e) => ShowPage("help");
        private void btn_discord_Click(object sender, RoutedEventArgs e) => HelpView.OpenDiscord();

        /// <summary>Settings → Discord button: Discord's blue, the ASCT+ accent colour, or hidden.</summary>
        public void ApplyDiscordButtonStyle()
        {
            string style = ASCTGlobalConfig.Instance.DiscordButtonStyle ?? "Discord";
            btn_discord.Visibility = style.Equals("Hidden", StringComparison.OrdinalIgnoreCase) ? Visibility.Collapsed : Visibility.Visible;
            btn_discord.Tag = style.Equals("Accent", StringComparison.OrdinalIgnoreCase) ? "Accent" : null;
        }
        private HelpView? helpPage;

        private void btn_mainConfig_Click(object sender, RoutedEventArgs e) => ShowPage("settings");

        private void btn_openUpdater_Click(object sender, RoutedEventArgs e) =>
            ShowPage("updater", shownServerID.HasValue ? new HashSet<int> { shownServerID.Value } : null);

        // ---------------- Built-in pages: Activity, Updater, Settings ----------------
        // These used to be separate windows. Their screens (and all their code) are reused,
        // just shown inside the main window instead.

        private string? shownPage;
        private ActivityWindow? activityWindow;
        private UIElement? activityPage;
        private UpdaterWindow? updaterWindow;
        private UIElement? updaterPage;
        private ASCTConfigWindow? settingsWindow;

        /// <summary>Opens a page in the main window (bringing ASCT to the front from the tray).</summary>
        public static void OpenPage(string page, HashSet<int>? serverIDs = null, bool startUpdate = false)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                ServerList list = Application.Current.Windows.OfType<ServerList>().FirstOrDefault() ?? new ServerList();
                list.Show();
                if (list.WindowState == WindowState.Minimized) list.WindowState = WindowState.Normal;
                list.Activate();
                list.ShowPage(page, serverIDs, startUpdate);
            });
        }

        /// <summary>Starts an update without changing what's on screen (phone app / Discord).</summary>
        public static void StartUpdateQuietly(HashSet<int> serverIDs)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                ServerList list = Application.Current.Windows.OfType<ServerList>().FirstOrDefault() ?? new ServerList();
                list.EnsureUpdater().SelectAndStartUpdate(serverIDs);
            });
        }

        private UpdaterWindow EnsureUpdater()
        {
            if (updaterWindow == null)
            {
                updaterWindow = new UpdaterWindow();
                updaterPage = TakeContent(updaterWindow);
            }
            return updaterWindow;
        }

        private static UIElement TakeContent(Window window, double fixedWidth = double.NaN, double fixedHeight = double.NaN)
        {
            var root = (FrameworkElement)window.Content;
            window.Content = null;

            if (double.IsNaN(fixedHeight)) return root;

            // Screens laid out for a fixed window size scroll if the main window is smaller
            root.Width = fixedWidth;
            root.Height = fixedHeight;
            root.HorizontalAlignment = HorizontalAlignment.Left;
            root.VerticalAlignment = VerticalAlignment.Top;
            return new ScrollViewer
            {
                Content = root,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Focusable = false
            };
        }

        public void ShowPage(string page, HashSet<int>? serverIDs = null, bool startUpdate = false)
        {
            UIElement content;
            switch (page)
            {
                case "activity":
                    if (activityPage == null)
                    {
                        activityWindow = new ActivityWindow();
                        activityPage = TakeContent(activityWindow);
                    }
                    content = activityPage;
                    Title = "ASCT+ - Activity";
                    break;

                case "updater":
                    UpdaterWindow updater = EnsureUpdater();
                    updater.Refresh();
                    if (serverIDs != null)
                    {
                        if (startUpdate) updater.SelectAndStartUpdate(serverIDs);
                        else updater.Preselect(serverIDs);
                    }
                    content = updaterPage!;
                    Title = "ASCT+ - Updater";
                    break;

                case "settings":
                    if (shownPage == "settings" && host_page.Content != null) return;
                    // Fresh each time, so it always shows the current settings
                    settingsWindow?.Discard();
                    settingsWindow = new ASCTConfigWindow();
                    settingsWindow.EmbeddedDone = () =>
                    {
                        ApplyDiscordButtonStyle();
                        UpdateList();
                        ShowDashboard();
                    };
                    content = TakeContent(settingsWindow, 620, 860);
                    Title = "ASCT+ - Settings";
                    break;

                case "newserver":
                    // Kept until it's created or cancelled, so looking at another page doesn't lose what's typed
                    if (newServerWindow is { NewServerStillFits: false }) DropNewServer();
                    if (newServerWindow == null)
                    {
                        newServerWindow = new ServerConfigurationWindow();
                        newServerPage = TakeContent(newServerWindow);
                        newServerWindow.NewServerCancelled = () => { DropNewServer(); ShowDashboard(); };
                        newServerWindow.NewServerCreated = id => { DropNewServer(); ASCTTools.InstallNewServer(id); };
                    }
                    content = newServerPage!;
                    Title = "ASCT+ - New server";
                    btn_newServer.Visibility = Visibility.Visible;
                    break;

                case "help":
                    helpPage ??= new HelpView();
                    content = helpPage;
                    Title = "ASCT+ - Help";
                    break;

                default:
                    ShowDashboard();
                    return;
            }

            bool changed = shownPage != page;
            shownPage = page;
            shownServerID = null;
            view_dashboard.Visibility = Visibility.Collapsed;
            host_server.Content = null;
            host_server.Visibility = Visibility.Collapsed;
            host_page.Content = content;
            host_page.Visibility = Visibility.Visible;

            changingSelection = true;
            lst_servers.SelectedItem = null;
            changingSelection = false;

            if (changed) Motion.AnimateIn(host_page, fromY: 0, fromX: 28, ms: 420);
            shownServerWasVisible = true; // so going back to the dashboard glides it in
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => UpdatePills(animate: true)));
        }

        private ServerConfigurationWindow? newServerWindow;
        private UIElement? newServerPage;

        private void DropNewServer()
        {
            newServerWindow = null;
            newServerPage = null;
            btn_newServer.Visibility = Visibility.Collapsed;
        }

        private void LeavePage()
        {
            if (shownPage == null) return;
            if (shownPage == "settings")
            {
                settingsWindow?.Discard();
                settingsWindow = null;
            }
            shownPage = null;
            host_page.Content = null;
            host_page.Visibility = Visibility.Collapsed;
        }

        // ---------------- Keyboard shortcuts ----------------

        private void ServerList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (WindowMemory.IsShortcut(e, Key.F5, ModifierKeys.None)) { UpdateList(); RefreshLatestVersion(); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.D, ModifierKeys.Control)) { ShowDashboard(); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.N, ModifierKeys.Control)) { btn_addServer_Click(sender, e); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.U, ModifierKeys.Control)) { btn_updateAll_Click(sender, e); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.H, ModifierKeys.Control)) { ShowPage("activity"); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.F1, ModifierKeys.None)) { ShowPage("help"); e.Handled = true; }
            else if (WindowMemory.IsShortcut(e, Key.OemComma, ModifierKeys.Control)) { btn_mainConfig_Click(sender, e); e.Handled = true; }
        }

        // ---------------- Right-click menu (sidebar) ----------------

        private void lst_servers_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Select the server that was right-clicked so the menu acts on it
            DependencyObject? element = e.OriginalSource as DependencyObject;
            while (element != null && element is not ListBoxItem)
            {
                element = VisualTreeHelper.GetParent(element);
            }

            if (element is ListBoxItem item && item.DataContext is ServerTile tile)
            {
                ShowServer(tile.ID);
            }
        }

        private void lst_servers_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            menuTarget = null;
            menu_server.PlacementTarget = lst_servers;
            menu_server.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;

            ASCTServerConfig? server = SelectedServer;
            if (server == null)
            {
                e.Handled = true; // nothing to act on
                return;
            }

            PrepareMenu(server);
        }

        /// <summary>Turns menu items on or off to suit the server's state.</summary>
        private void PrepareMenu(ASCTServerConfig server)
        {
            bool running = server.IsRunning;
            bool busy = ScheduledRestartManager.IsRestartInProgress(server.ID) || server.ProcessManager.IsLocked;

            menu_open.Header = $"Open {server.Name}";
            menu_start.IsEnabled = !running && !busy;
            menu_stop.IsEnabled = running && !busy;
            menu_restart.IsEnabled = running && !busy;
            menu_save.IsEnabled = running && server.RconEnabled;
            menu_backup.IsEnabled = !busy;
            menu_update.IsEnabled = !busy;
            menu_remove.IsEnabled = !running && !busy;
        }

        private void menu_open_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ShowServer(server.ID, "overview");
        }

        private void menu_start_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ServerActions.Start(server);
            UpdateList();
        }

        private async void menu_stop_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) await ServerActions.StopAsync(server);
            UpdateList();
        }

        private void menu_restart_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ServerActions.RestartWithWarning(server);
        }

        private async void menu_save_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server)
            {
                await ServerActions.SaveWorldAsync(server);
                MessageBox.Show($"{server.Name} has been saved.", "Save World", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private async void menu_backup_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server)
            {
                await ServerActions.BackupAsync(server);
                UpdateList();
            }
        }

        private void menu_saveFolder_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is not ASCTServerConfig server) return;
            try
            {
                BackupManager.OpenSaveFolder(server);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't open save folder");
            }
        }

        private void menu_log_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ShowServer(server.ID, "log");
        }

        private void menu_gameSettings_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ShowServer(server.ID, "settings");
        }

        private void menu_mods_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ShowServer(server.ID, "mods");
        }

        private void menu_configure_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ShowServer(server.ID, "configure");
        }

        private void menu_update_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is ASCTServerConfig server) ServerActions.Update(server);
        }

        private void menu_remove_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedServer is not ASCTServerConfig server) return;

            var removeResult = MessageBox.Show($"Remove \"{server.Name}\" from ASCT?", "Remove Server", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (removeResult != MessageBoxResult.Yes) return;

            var deleteResult = MessageBox.Show($"Also permanently delete the server's files (including its saved game and backups)?\n\n{server.GameDirectory}",
                "Delete Files?", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.No);
            if (deleteResult == MessageBoxResult.Cancel) return;

            try
            {
                string path = server.GameDirectory;

                config.Servers.Remove(server);
                config.Save();
                panels.Remove(server.ID);
                ActivityLog.Write(server.Name, "Server removed from ASCT.");

                if (deleteResult == MessageBoxResult.Yes && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }

                ShowDashboard();
                UpdateList();
                DiscordBot.RefreshCommands();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't remove the server", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ---------------- Window ----------------

        private void Window_Activated(object sender, EventArgs e)
        {
            UpdateList();
            if (shownServerID.HasValue && panels.TryGetValue(shownServerID.Value, out ServerPanel? panel)) panel.Refresh();
        }

        // ---------------- ASCT+ self-update ----------------

        private void UpdateAppUpdateCard()
        {
            lbl_appVersion.Text = $"ASCT+ {AppUpdater.CurrentVersionText}";
            btn_appUpdate.ToolTip = AppUpdater.IsTestInstall ? $"Test PC: gets test builds from {AppUpdater.TestFolder}. Your servers keep running."
                                                              : "Gets the newest ASCT+ from GitHub. Your servers keep running.";

            if (AppUpdater.IsInstalling)
            {
                lbl_appUpdateStatus.Text = "Downloading update…";
                lbl_appUpdateStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                btn_appUpdate.IsEnabled = false;
                return;
            }

            btn_appUpdate.IsEnabled = !AppUpdater.IsChecking;

            if (AppUpdater.Available != null)
            {
                string newVersion = AppUpdater.Pretty(AppUpdater.Available);
                lbl_appUpdateStatus.Text = $"{newVersion} is available";
                lbl_appUpdateStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                btn_appUpdate.Content = $"Update to {newVersion}";
                btn_appUpdate.SetResourceReference(StyleProperty, "AccentButton");
            }
            else
            {
                lbl_appUpdateStatus.Text = AppUpdater.IsChecking ? (AppUpdater.IsTestInstall ? "Checking test builds…" : "Checking GitHub…")
                    : AppUpdater.LastError != null ? "Couldn't check for updates"
                    : AppUpdater.IsTestInstall ? "Test PC: newest test build" : "Up to date";
                lbl_appUpdateStatus.SetResourceReference(TextBlock.ForegroundProperty,
                    AppUpdater.LastError != null ? "WarningBrush" : AppUpdater.IsChecking ? "MutedTextBrush" : "SuccessBrush");
                btn_appUpdate.Content = "Check for updates";
                btn_appUpdate.ClearValue(StyleProperty);
            }
        }

        private async void btn_appUpdate_Click(object sender, RoutedEventArgs e)
        {
            await AppUpdater.CheckAndPromptAsync();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (TrayIcon.ExitRequested) return;

            e.Cancel = true;

            if (config.MinimizeToTray)
            {
                // Keep running in the tray so restarts and the Discord bot keep working
                Hide();
                TrayIcon.ShowHiddenTip();
            }
            else
            {
                // Quit ASCT (asks first if servers are running)
                Dispatcher.BeginInvoke(new Action(() => TrayIcon.RequestExit()));
            }
        }

        // ---------------- Window frame (no title bar) ----------------

        private void drag_strip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                win_max_Click(sender, e);
                return;
            }
            try { DragMove(); } catch (InvalidOperationException) { }
        }

        private void win_min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void win_max_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void win_close_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_StateChanged(object sender, EventArgs e)
        {
            // A maximised borderless window hangs over the screen edges a little; pull the content back in
            root_grid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            ic_winMax.Data = System.Windows.Media.Geometry.Parse(WindowState == WindowState.Maximized
                ? "M2.5,0.5 H9.5 V7.5 M0.5,2.5 H7.5 V9.5 H0.5 Z"
                : "M0.5,0.5 H9.5 V9.5 H0.5 Z");
            btn_winMax.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximise";

            // Minimising keeps ASCT+ in the taskbar like any app; only the X sends it to the tray
        }
    }
}
