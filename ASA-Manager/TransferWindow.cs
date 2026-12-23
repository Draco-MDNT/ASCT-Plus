using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>"Copy servers from the original ASCT": finds it, lists its servers and copies the ticked ones (see AsctTransfer).</summary>
    internal class TransferWindow : Window
    {
        private readonly TextBlock lblFound = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock lblFolder = Hint("");
        private readonly Button btnChoose = new Button { Content = "Choose folder…", Height = 34, Padding = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly ComboBox cmbFound = new ComboBox { Height = 32, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly StackPanel pnlServers = new StackPanel();
        private readonly TextBox txtDestination = new TextBox { Height = 34, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly Button btnBrowse = new Button { Content = "Browse…", Width = 96, Height = 34, Margin = new Thickness(8, 0, 0, 0) };
        private readonly TextBlock lblSpace = Hint("");
        private readonly CheckBox chkMods = new CheckBox { IsChecked = true, Margin = new Thickness(0, 14, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
        private readonly UIElement listCard;
        private string? stage;   // what's happening after the copying (loading mods), shown instead of the copy progress
        private readonly ProgressBar bar = new ProgressBar { Height = 10, Maximum = 1, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
        private readonly TextBlock lblStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        private readonly Button btnCancel = new Button { Content = "Close", Width = 100, Height = 36 };
        private readonly Button btnCopy = new Button { Content = "Copy servers", MinWidth = 150, Height = 36, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };

        private AsctTransfer.Source? source;
        private readonly Dictionary<AsctTransfer.SourceServer, CheckBox> boxes = new Dictionary<AsctTransfer.SourceServer, CheckBox>();
        private readonly Dictionary<AsctTransfer.SourceServer, long> sizes = new Dictionary<AsctTransfer.SourceServer, long>();
        private CancellationTokenSource? copying;
        private readonly CancellationTokenSource closing = new CancellationTokenSource();

        public static void ShowTransfer()
        {
            var window = new TransferWindow();
            Window? owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != window && w.IsActive);
            if (owner != null) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            window.ShowDialog();
        }

        private TransferWindow()
        {
            Title = "ASCT+ - Copy servers from the original ASCT (beta testing)";
            Width = 700;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 20;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SetResourceReference(BackgroundProperty, "WindowBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            ShowInTaskbar = false;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            var root = new StackPanel { Margin = new Thickness(24, 18, 24, 20) };
            root.Children.Add(new TextBlock { Text = "Copy servers from the original ASCT (beta testing)", FontSize = 22, FontWeight = FontWeights.SemiBold });
            root.Children.Add(Hint("ASCT+ makes its own copy of your worlds, characters, mods and settings. The original is only read, never changed, so you can always go back to it. This is new and still being tested, so keep the original until you've checked your world in ASCT+."));

            var found = Card();
            var foundRow = new DockPanel();
            DockPanel.SetDock(btnChoose, Dock.Right);
            foundRow.Children.Add(btnChoose);
            foundRow.Children.Add(new StackPanel { Children = { lblFound, lblFolder }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
            found.Children.Add(foundRow);
            found.Children.Add(cmbFound);
            root.Children.Add((UIElement)found.Parent);

            var list = Card();
            list.Children.Add(new ScrollViewer { Content = pnlServers, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            listCard = (UIElement)list.Parent;
            listCard.Visibility = Visibility.Collapsed;   // nothing to list until an ASCT with servers is found
            root.Children.Add(listCard);

            var to = Card();
            to.Children.Add(new TextBlock { Text = "Copy to", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var toRow = new DockPanel();
            DockPanel.SetDock(btnBrowse, Dock.Right);
            toRow.Children.Add(btnBrowse);
            toRow.Children.Add(txtDestination);
            to.Children.Add(toRow);
            to.Children.Add(lblSpace);
            chkMods.Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Load the mods first, then put the world in (recommended)" },
                    Hint("Keeps modded items and structures safe. Each copied server with mods starts on an empty world, runs 4 minutes after it's fully loaded, stops, and then gets your real world. Nobody can join while that happens.")
                }
            };
            to.Children.Add(chkMods);
            root.Children.Add((UIElement)to.Parent);

            root.Children.Add(bar);
            root.Children.Add(lblStatus);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            btnCopy.Style = (Style)FindResource("AccentButton");
            buttons.Children.Add(btnCancel);
            buttons.Children.Add(btnCopy);
            root.Children.Add(buttons);
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            txtDestination.Text = ASCTGlobalConfig.Instance.ServersInstallationPath;
            txtDestination.TextChanged += (s, e) => UpdateSummary();
            btnChoose.Click += (s, e) => ChooseSource();
            btnBrowse.Click += (s, e) => { if (PickFolder("Choose where ASCT+ should keep the copies", txtDestination.Text) is string f) txtDestination.Text = f; };
            cmbFound.SelectionChanged += (s, e) => { if (cmbFound.SelectedItem is string f) Load(f); };
            btnCancel.Click += (s, e) => { if (copying != null) copying.Cancel(); else Close(); };
            btnCopy.Click += async (s, e) => await CopyAsync();
            Loaded += async (s, e) => await FindAsync();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (copying != null)
            {
                e.Cancel = true;
                if (MessageBox.Show("Stop now? A server that's only half copied is removed again. Servers that are already copied keep their world. Your originals aren't affected.", "Copy servers",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) copying?.Cancel();
                return;
            }
            closing.Cancel();
            base.OnClosing(e);
        }

        // ---------------------------------------------------------------- finding it

        private async Task FindAsync()
        {
            lblFound.Text = "Looking for the original ASCT…";
            lblFolder.Text = "Checking the usual places on this PC.";

            var places = new List<(string, int)>();
            foreach (Process p in Process.GetProcessesByName("ARK Server Creation Tool"))
            {
                if (GameProcessManager.GetProcessPath(p) is string exe) places.Add((Path.GetDirectoryName(exe) ?? "", 0));   // it's open right now
            }
            string app = AppContext.BaseDirectory.TrimEnd('\\');
            places.Add((Path.GetDirectoryName(app) ?? "", 2));
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            places.Add((Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 3));
            places.Add((Path.Combine(profile, "Downloads"), 3));
            places.Add((Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 3));

            CancellationToken stop = closing.Token;
            List<string> found = await Task.Run(() =>
            {
                try { places.AddRange(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => (d.RootDirectory.FullName, 2))); } catch (Exception) { }
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(TimeSpan.FromSeconds(20));
                return AsctTransfer.Find(places, new[] { app, AppPaths.DataDir }, limit.Token);
            });
            if (stop.IsCancellationRequested || source != null) return;   // closed, or a folder was chosen meanwhile

            if (found.Count == 0)
            {
                lblFound.Text = "Couldn't find the original ASCT";
                lblFolder.Text = "Click Choose folder… and pick the folder that has the original \"ARK Server Creation Tool.exe\" in it.";
                return;
            }
            if (found.Count > 1)
            {
                cmbFound.ItemsSource = found;
                cmbFound.Visibility = Visibility.Visible;
                cmbFound.SelectedIndex = 0;   // loads it
            }
            else Load(found[0]);
        }

        private void ChooseSource()
        {
            if (PickFolder("Pick the folder that has the original ASCT in it", source?.Folder ?? "") is string folder) Load(folder);
        }

        private static string? PickFolder(string title, string start)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = title, UseDescriptionForTitle = true, ShowNewFolderButton = true };
            if (Directory.Exists(start)) dialog.SelectedPath = start;
            return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
        }

        private void Load(string folder)
        {
            if (copying != null) return;
            AsctTransfer.Source loaded;
            try { loaded = AsctTransfer.Read(folder); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Copy servers", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            source = loaded;
            lblFound.Text = loaded.Servers.Count == 0 ? "This ASCT has no servers" : "Found the original ASCT";
            lblFolder.Text = $"{loaded.Folder} · {loaded.Servers.Count} server{(loaded.Servers.Count == 1 ? "" : "s")}";
            lblStatus.Text = "";
            pnlServers.Children.Clear();
            listCard.Visibility = loaded.Servers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            boxes.Clear();
            sizes.Clear();

            foreach (AsctTransfer.SourceServer server in loaded.Servers)
            {
                bool already = AsctTransfer.AlreadyInAsctPlus(server, ASCTGlobalConfig.Instance);
                bool there = Directory.Exists(server.Folder);
                var size = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Text = already || !there ? "" : "Measuring…", MinWidth = 80, TextAlignment = TextAlignment.Right };
                string details = already ? "Already in ASCT+" : !there ? $"Its folder is missing: {server.Folder}"
                    : $"{server.Map} · port {server.GamePort}" + (server.RconPort != 0 ? $" · RCON {server.RconPort}" : "") + (server.Mods > 0 ? $" · {server.Mods} mod{(server.Mods == 1 ? "" : "s")}" : "") + (server.ClusterKey.Length > 0 ? $" · cluster {server.ClusterKey}" : "") + (server.Installed ? "" : " · game files not downloaded yet");
                var text = new StackPanel { Children = { new TextBlock { Text = server.Name, FontWeight = FontWeights.SemiBold }, Hint(details) } };
                var box = new CheckBox { Content = text, IsChecked = !already && there, IsEnabled = !already && there, VerticalContentAlignment = VerticalAlignment.Center };
                box.Click += (s, e) => UpdateSummary();
                boxes[server] = box;

                var row = new DockPanel { Margin = new Thickness(0, 5, 8, 5) };
                DockPanel.SetDock(size, Dock.Right);
                row.Children.Add(size);
                row.Children.Add(box);
                pnlServers.Children.Add(row);
                if (!already && there) _ = MeasureAsync(loaded, server, size);
            }
            UpdateSummary();
        }

        private async Task MeasureAsync(AsctTransfer.Source from, AsctTransfer.SourceServer server, TextBlock label)
        {
            try
            {
                long bytes = await Task.Run(() => AsctTransfer.Size(server.Folder));
                label.Text = Gb(bytes);
                if (source == from) sizes[server] = bytes;
            }
            catch (Exception) { label.Text = "Can't read it"; }
            if (source == from) UpdateSummary();
        }

        private static string Gb(long bytes) => $"{bytes / 1024d / 1024 / 1024:0.0} GB";
        private List<AsctTransfer.SourceServer> Ticked => boxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList();

        private void UpdateSummary()
        {
            if (copying != null) return;
            var ticked = Ticked;
            bool measured = ticked.All(sizes.ContainsKey);
            long needed = ticked.Where(sizes.ContainsKey).Sum(s => sizes[s]);
            double free = -1;
            try { free = BackupManager.GetFreeSpaceGb(txtDestination.Text.Trim()); } catch (Exception) { }
            bool fits = free < 0 || needed / 1024d / 1024 / 1024 + 2 < free;

            btnCopy.Content = ticked.Count == 1 ? "Copy 1 server" : $"Copy {ticked.Count} servers";
            btnCopy.IsEnabled = ticked.Count > 0 && measured && fits;
            lblSpace.Text = ticked.Count == 0 ? "Tick the servers you want in ASCT+." :
                (measured ? $"Needs {Gb(needed)}." : "Measuring…") + (free >= 0 ? $" This drive has {free:0} GB free." : "") + (fits ? "" : " ⚠ That's not enough. Untick a server or choose another drive.");
        }

        // ---------------------------------------------------------------- copying

        private static bool IsRunning(AsctTransfer.SourceServer server) =>
            Process.GetProcessesByName("ArkAscendedServer").Any(p => string.Equals(GameProcessManager.GetProcessPath(p), server.ExePath, StringComparison.OrdinalIgnoreCase));

        private async Task CopyAsync()
        {
            if (source == null) return;
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            var running = Ticked.Where(IsRunning).ToList();
            if (running.Count > 0)
            {
                MessageBox.Show($"Stop {string.Join(", ", running.Select(s => s.Name))} in the original ASCT first, so the world is copied cleanly.", "Copy servers", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string destination = txtDestination.Text.Trim();
            List<AsctTransfer.Planned> plan;
            try
            {
                plan = AsctTransfer.Plan(Ticked, destination, config);
                Directory.CreateDirectory(destination);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Copy servers", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            AsctTransfer.Source from = source;
            var progress = new AsctTransfer.Progress { TotalBytes = Math.Max(1, plan.Sum(p => sizes.GetValueOrDefault(p.From))) };
            copying = new CancellationTokenSource();
            CancellationToken token = copying.Token;
            foreach (Control c in new Control[] { btnChoose, cmbFound, txtDestination, btnBrowse, btnCopy, chkMods }.Concat(boxes.Values)) c.IsEnabled = false;
            btnCancel.Content = "Stop";
            bar.Visibility = Visibility.Visible;
            var started = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (s, e) =>
            {
                if (stage != null) { bar.IsIndeterminate = true; lblStatus.Text = stage; return; }
                double part = Math.Min(1, progress.DoneBytes / (double)progress.TotalBytes);
                bar.Value = part;
                string left = part > 0.03 && started.Elapsed.TotalSeconds > 5 ? $" · about {TimeLeft(started.Elapsed * ((1 - part) / part))} left" : "";
                lblStatus.Text = $"Copying {progress.Server}… {Gb(progress.DoneBytes)} of {Gb(progress.TotalBytes)}{left}";
            };
            timer.Start();

            var done = new List<AsctTransfer.Planned>();
            var modsReady = new List<string>();
            var warnings = new List<string>();
            string? problem = null;
            try
            {
                if (plan.Any(p => p.From.ClusterKey.Length > 0))
                {
                    progress.Server = "cluster data";
                    var clusterProgress = new AsctTransfer.Progress();
                    await Task.Run(() => AsctTransfer.CopyClusterData(from.ClusterDir, config.GlobalClusterDir, clusterProgress, token));
                }
                foreach (AsctTransfer.Planned planned in plan)
                {
                    await Task.Run(() => AsctTransfer.CopyServer(planned, progress, token));
                    if (IsRunning(planned.From)) throw new InvalidOperationException($"{planned.From.Name} was started in the original while it was being copied, so this copy may be incomplete. Delete {planned.TargetFolder}, stop the server and try again.");

                    // Added one by one, so what's finished is kept if a later one fails
                    config.Servers.Add(AsctTransfer.ToServer(planned, config.NextAvailableID(), from, config.GlobalClusterDir));
                    config.Save();
                    done.Add(planned);
                    ActivityLog.Write(planned.Name, $"Copied from the original ASCT ({planned.From.Folder}) to {planned.TargetFolder}. The original wasn't changed.");
                }

                // Mods before worlds: ARK deletes a mod's items and structures if it opens the world before the mod is ready
                if (chkMods.IsChecked == true)
                {
                    foreach (AsctTransfer.Planned planned in plan.Where(p => p.From.Installed))
                    {
                        ASCTServerConfig? server = config.Servers.FirstOrDefault(s => s.GameDirectory == planned.TargetFolder);
                        if (server == null || ModWarmup.Mods(server).Count == 0) continue;
                        string? trouble = IsRunning(planned.From) ? "it's running in the original, which uses the same port"
                            : await ModWarmup.RunAsync(server, what => stage = $"{planned.Name}: {what}…", token);
                        if (trouble != null) warnings.Add($"⚠ {planned.Name}: the mods may not be ready ({trouble}). Its world is copied, but sort out the mods before you start it, or modded items could disappear from the copy.");
                        else modsReady.Add(planned.Name);
                    }
                }
            }
            catch (OperationCanceledException) { problem = "Stopped."; }
            catch (Exception ex) { problem = ex.Message; }
            finally
            {
                timer.Stop();
                stage = null;
                bar.IsIndeterminate = false;
                copying.Dispose();
                copying = null;
            }

            Load(from.Folder);   // copied servers can be seen in the sidebar; the list shows what's left
            foreach (AsctTransfer.Planned p in done)
            {
                CheckBox? box = boxes.FirstOrDefault(b => b.Key.Folder == p.From.Folder).Value;
                if (box != null) box.IsChecked = false;
            }
            foreach (Control c in new Control[] { btnChoose, cmbFound, txtDestination, btnBrowse, chkMods }) c.IsEnabled = true;
            btnCancel.Content = "Close";
            bar.Visibility = Visibility.Collapsed;
            UpdateSummary();

            var result = new List<string>();
            if (done.Count > 0)
            {
                result.Add($"✓ Copied {string.Join(", ", done.Select(d => d.Name))}. You'll find {(done.Count == 1 ? "it" : "them")} in ASCT+'s server list.");
                if (modsReady.Count > 0) result.Add($"✓ Mods loaded first on {string.Join(", ", modsReady)}, then your world went in.");
                foreach (AsctTransfer.Planned moved in done.Where(d => d.GamePort != d.From.GamePort)) result.Add($"{moved.Name} now uses port {moved.GamePort}, because {moved.From.GamePort} was taken. Forward that one on your router.");
                foreach (AsctTransfer.Planned moved in done.Where(d => d.From.RconPort != 0 && d.RconPort == 0))
                    result.Add($"{moved.Name}'s RCON port changed from {moved.From.RconPort} to {config.Servers.First(s => s.GameDirectory == moved.TargetFolder).EffectiveRconPort}, because {(moved.From.RconPort == 27015 ? "Steam often uses 27015" : "another server uses it")}. Update any bot or tool that connects to it.");
                result.Add("Don't run a server in both tools at once: they use the same ports. \"Start when ASCT+ opens\" is off for the copies until you turn it on.");
            }
            result.AddRange(warnings);
            if (problem != null) result.Add($"⚠ {problem}" + (done.Count < plan.Count ? " Servers that weren't finished were not added. The originals are unchanged." : ""));
            lblStatus.Text = string.Join("\n", result);
        }

        private static string TimeLeft(TimeSpan t) => t.TotalMinutes < 1.5 ? "a minute" : t.TotalMinutes < 90 ? $"{t.TotalMinutes:0} minutes" : $"{t.TotalHours:0.#} hours";

        private static StackPanel Card()
        {
            var panel = new StackPanel();
            var border = new Border { Child = panel, Margin = new Thickness(0, 14, 0, 0) };
            border.SetResourceReference(StyleProperty, "Card");
            return panel;
        }

        private static TextBlock Hint(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return t;
        }
    }
}
