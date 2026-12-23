using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ARKServerCreationTool
{
    /// <summary>Building blocks shared by the cards below.</summary>
    internal static class CardParts
    {
        public static TextBlock Hint(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return t;
        }

        /// <summary>A card title, with an optional pill that says what it applies to ("This server" / "All servers").</summary>
        public static FrameworkElement Title(string title, string? scope = null, FrameworkElement? right = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            if (scope != null)
            {
                var label = new TextBlock { Text = scope, FontSize = 12 };
                label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                var pill = new Border { Child = label, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center };
                pill.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                right = pill;
            }
            if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
            row.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        public static FrameworkElement Row(string label, FrameworkElement control, string? tip = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10), ToolTip = tip };
            control.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            row.Children.Add(new TextBlock { Text = label, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            return row;
        }

        public static CheckBox Switch(string label, string? tip = null)
        {
            var box = new CheckBox { Content = new TextBlock { Text = label, FontSize = 13, TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 10), ToolTip = tip };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            return box;
        }

        public static TextBox SmallBox(double width = 72) =>
            new TextBox { Width = width, Height = 32, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };

        /// <summary>Saves when you're done typing: on Enter, or when you leave the box.</summary>
        public static void WhenDone(TextBox box, Action save)
        {
            box.LostKeyboardFocus += (s, e) => save();
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; save(); } };
        }

        public static void SetProblem(TextBlock label, string text, bool bad)
        {
            label.Text = text;
            label.SetResourceReference(TextBlock.ForegroundProperty, bad ? "DangerBrush" : "MutedTextBrush");
        }
    }

    /// <summary>Game Settings → Live rates: rates that change while people are playing (see DynamicConfigServer). Has its own Save, because it doesn't need a restart.</summary>
    internal class LiveRatesCard : Border
    {
        private readonly int serverID;
        private readonly CheckBox chkOn = new CheckBox { VerticalAlignment = VerticalAlignment.Center, ToolTip = "Starts the server with -UseDynamicConfig and points it at ASCT+. Turning this on or off needs a server restart." };
        private readonly AutoGrid grid = new AutoGrid { MinItemWidth = 150, ColumnGap = 12, RowGap = 10, MaxColumns = 5 };
        private readonly Dictionary<string, TextBox> boxes = new Dictionary<string, TextBox>();
        private readonly Button btnSave = new Button { Content = "Save live rates", Height = 34, Padding = new Thickness(16, 0, 16, 0), IsEnabled = false };
        private readonly TextBlock lblResult = CardParts.Hint("");
        private bool loading;
        private bool dirty;

        private ASCTServerConfig? Server => ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == serverID);

        /// <summary>Words the Game Settings search looks through.</summary>
        public string SearchText => "Live rates dynamic config " + string.Join(" ", DynamicConfigServer.SupportedRates.Select(r => r.Label + " " + r.Key));

        public LiveRatesCard(int serverID)
        {
            this.serverID = serverID;
            SetResourceReference(StyleProperty, "Card");
            Margin = new Thickness(0, 0, 0, 12);
            chkOn.SetResourceReference(StyleProperty, "Switch");

            var root = new StackPanel();
            root.Children.Add(CardParts.Title("Live rates", right: chkOn));
            root.Children.Add(CardParts.Hint("Change these while people are playing, without a restart. They replace the normal rates below while they're set. Leave a box blank to use the normal one."));
            grid.Margin = new Thickness(0, 12, 0, 0);
            foreach (var (key, label) in DynamicConfigServer.SupportedRates)
            {
                var box = new TextBox { Height = 34, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0), ToolTip = $"{key} (blank = normal)" };
                box.TextChanged += (s, e) => Changed();
                boxes[key] = box;
                grid.Children.Add(new StackPanel { Children = { CardParts.Hint(label), box } });
            }
            root.Children.Add(grid);
            var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            btnSave.SetResourceReference(StyleProperty, "AccentButton");
            DockPanel.SetDock(btnSave, Dock.Right);
            bottom.Children.Add(btnSave);
            lblResult.Margin = new Thickness(0, 0, 14, 0);
            lblResult.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(lblResult);
            root.Children.Add(bottom);
            Child = root;

            chkOn.Click += (s, e) => { UpdateEnabled(); Changed(); };
            btnSave.Click += (s, e) => Save();
            IsVisibleChanged += (s, e) => { if (IsVisible && !dirty) LoadValues(); };
            LoadValues();
        }

        private void LoadValues()
        {
            if (Server is not ASCTServerConfig server) return;
            loading = true;
            chkOn.IsChecked = server.DynamicConfigEnabled;
            foreach (var (key, box) in boxes) box.Text = server.DynamicConfigValues != null && server.DynamicConfigValues.TryGetValue(key, out string? value) ? value : "";
            loading = false;
            dirty = false;
            btnSave.IsEnabled = false;
            UpdateEnabled();
        }

        private void UpdateEnabled()
        {
            grid.IsEnabled = chkOn.IsChecked == true;
            grid.Opacity = grid.IsEnabled ? 1 : 0.55;
        }

        private void Changed()
        {
            if (loading) return;
            dirty = true;
            btnSave.IsEnabled = true;
            CardParts.SetProblem(lblResult, "Not saved yet.", false);
        }

        private void Save()
        {
            if (Server is not ASCTServerConfig server) return;
            var values = new Dictionary<string, string>();
            foreach (var (key, label) in DynamicConfigServer.SupportedRates)
            {
                if (!DynamicConfigServer.TryNormalize(boxes[key].Text, out string normalized))
                {
                    CardParts.SetProblem(lblResult, $"{label} must be a number like 2 or 1.5, or left blank.", true);
                    boxes[key].Focus();
                    return;
                }
                if (normalized.Length > 0) values[key] = normalized;
            }

            bool wasOn = server.DynamicConfigEnabled, on = chkOn.IsChecked == true;
            string before = DynamicConfigServer.BuildIni(server);
            bool cleared = server.DynamicConfigValues?.Keys.Any(k => !values.ContainsKey(k)) == true;
            server.DynamicConfigEnabled = on;
            server.DynamicConfigValues = values;
            ASCTGlobalConfig.Instance.Save();

            string result = "Saved.";
            if (on) DynamicConfigServer.EnsureStarted();
            if (on != wasOn) result = server.IsRunning ? $"Saved. Restart the server to turn live rates {(on ? "on" : "off")}." : "Saved. Used the next time the server starts.";
            else if (on && server.IsRunning && before != DynamicConfigServer.BuildIni(server))
            {
                _ = DynamicConfigServer.ApplyNowAsync(server);
                result = "Saved. Telling the server now." + (cleared ? " A rate you cleared goes back to normal after a restart; to undo it now, type the normal value." : "");
            }
            if (on != wasOn) ActivityLog.Write(server.Name, $"Live rates turned {(on ? "on" : "off")} (applies on next start).");

            LoadValues();
            CardParts.SetProblem(lblResult, result, false);
        }
    }

    /// <summary>Backups → Timed backups, for one server. Saves as you change it.</summary>
    internal class TimedBackupCard : Border
    {
        private const string Custom = "Custom…";
        private readonly int serverID;
        private readonly ComboBox cmbEvery = new ComboBox { Width = 170, Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBox txtCustom = CardParts.SmallBox(110);
        private readonly FrameworkElement rowCustom;
        private readonly CheckBox chkWindow = CardParts.Switch("Only between two times", "Only make timed backups in this time range, e.g. while people usually play. Can cross midnight (18:00 to 02:00).");
        private readonly TextBox txtFrom = CardParts.SmallBox(86), txtTo = CardParts.SmallBox(86);
        private readonly FrameworkElement rowWindow;
        private readonly CheckBox chkPlayed = CardParts.Switch("Skip if nobody has played", "Skips a backup when nobody has played since the last one. An empty server's backups are all the same world, they'd just push out the useful ones.");
        private readonly StackPanel options = new StackPanel();
        private readonly TextBlock lblStatus = CardParts.Hint("");
        private bool loading;

        private ASCTServerConfig? Server => ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == serverID);

        public TimedBackupCard(int serverID)
        {
            this.serverID = serverID;
            SetResourceReference(StyleProperty, "Card");
            var root = new StackPanel();
            root.Children.Add(CardParts.Title("Timed backups", "This server"));
            root.Children.Add(CardParts.Row("Back up", cmbEvery, "Backs the server up while it runs. The world is saved first; players don't have to leave."));
            rowCustom = CardParts.Row("Every", txtCustom, "e.g. 45m, 90m, 1.5h or 4h. At least 10 minutes.");
            root.Children.Add(rowCustom);
            var times = new StackPanel { Orientation = Orientation.Horizontal, Children = { txtFrom, new TextBlock { Text = "to", Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, txtTo } };
            rowWindow = CardParts.Row("From", times);
            options.Children.Add(chkWindow);
            options.Children.Add(rowWindow);
            options.Children.Add(chkPlayed);
            root.Children.Add(options);
            root.Children.Add(lblStatus);
            root.Children.Add(CardParts.Hint("One is always made before an update too."));
            Child = root;

            foreach (var preset in BackupPolicy.Presets) cmbEvery.Items.Add(preset.label);
            cmbEvery.Items.Add(Custom);
            cmbEvery.SelectionChanged += (s, e) => { if (!loading) { Save(); if (cmbEvery.SelectedItem as string == Custom) txtCustom.Focus(); } };
            chkWindow.Click += (s, e) => Save();
            chkPlayed.Click += (s, e) => Save();
            foreach (TextBox box in new[] { txtCustom, txtFrom, txtTo }) CardParts.WhenDone(box, Save);
            LoadValues();
        }

        public void LoadValues()
        {
            if (Server is not ASCTServerConfig server) return;
            loading = true;
            int index = Array.FindIndex(BackupPolicy.Presets, p => p.minutes == server.TimedBackupMinutes);
            if (index >= 0) cmbEvery.SelectedIndex = index;
            else
            {
                cmbEvery.SelectedItem = Custom;
                txtCustom.Text = server.TimedBackupMinutes % 60 == 0 ? $"{server.TimedBackupMinutes / 60}h" : $"{server.TimedBackupMinutes}m";
            }
            chkWindow.IsChecked = server.TimedBackupWindow;
            txtFrom.Text = server.TimedBackupFrom;
            txtTo.Text = server.TimedBackupTo;
            chkPlayed.IsChecked = server.TimedBackupOnlyIfPlayed;
            loading = false;
            ShowState(null);
        }

        private void ShowState(string? problem)
        {
            if (Server is not ASCTServerConfig server) return;
            bool custom = cmbEvery.SelectedItem as string == Custom;
            rowCustom.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            options.IsEnabled = custom || cmbEvery.SelectedIndex > 0;
            rowWindow.Visibility = chkWindow.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            CardParts.SetProblem(lblStatus, problem ?? TimedBackupManager.GetStatusText(server), problem != null);
        }

        private void Save()
        {
            if (loading || Server is not ASCTServerConfig server) return;
            string? problem = null;
            int minutes = server.TimedBackupMinutes;
            if (cmbEvery.SelectedItem as string == Custom)
            {
                if (txtCustom.Text.Trim().Length == 0) { ShowState("Type how often, e.g. 45m or 4h."); return; }
                if (BackupPolicy.TryParseInterval(txtCustom.Text, out int custom)) minutes = custom;
                else problem = "Use a time like 45m, 1.5h or 4h (10 minutes or more).";
            }
            else if (cmbEvery.SelectedIndex >= 0) minutes = BackupPolicy.Presets[cmbEvery.SelectedIndex].minutes;

            string from = server.TimedBackupFrom, to = server.TimedBackupTo;
            if (ASCTServerConfig.TryParseRestartTime(txtFrom.Text.Trim(), out TimeSpan f)) from = f.ToString(@"hh\:mm"); else problem ??= "The start time isn't valid. Use a time like 08:00 or 6:00 PM.";
            if (ASCTServerConfig.TryParseRestartTime(txtTo.Text.Trim(), out TimeSpan t)) to = t.ToString(@"hh\:mm"); else problem ??= "The end time isn't valid. Use a time like 02:00.";

            bool window = chkWindow.IsChecked == true, played = chkPlayed.IsChecked == true;
            if (minutes != server.TimedBackupMinutes || window != server.TimedBackupWindow || from != server.TimedBackupFrom || to != server.TimedBackupTo || played != server.TimedBackupOnlyIfPlayed)
            {
                server.TimedBackupMinutes = minutes;
                server.TimedBackupWindow = window;
                server.TimedBackupFrom = from;
                server.TimedBackupTo = to;
                server.TimedBackupOnlyIfPlayed = played;
                ASCTGlobalConfig.Instance.Save();
            }
            ShowState(problem);
        }
    }

    /// <summary>How many backups to keep, the free-space limit and the second-copy folder. For every server. Saves as you change it.
    /// Shown on each server's Backups page and in Settings → Backup settings.</summary>
    internal class BackupStorageCard : Border
    {
        private readonly int? serverID;
        private readonly TextBox txtKeep = CardParts.SmallBox(), txtDaily = CardParts.SmallBox(), txtMinFree = CardParts.SmallBox();
        private readonly CheckBox chkSecond = CardParts.Switch("Second copy on another drive", "Also saves a copy of every backup to this folder. Each server gets its own subfolder, and old copies are removed by the same rules.");
        private readonly TextBox txtFolder = new TextBox { Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly StackPanel second = new StackPanel();
        private readonly TextBlock lblUsage = CardParts.Hint(""), lblFolder = CardParts.Hint(""), lblProblem = CardParts.Hint("");
        private readonly Button btnCopyNow = new Button { Content = "Copy current backups now", Height = 34, Margin = new Thickness(0, 10, 0, 0) };
        private bool loading;

        public BackupStorageCard(int? serverID = null)
        {
            this.serverID = serverID;
            SetResourceReference(StyleProperty, "Card");
            var root = new StackPanel();
            root.Children.Add(CardParts.Title("Storage", "All servers"));
            lblUsage.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(lblUsage);
            root.Children.Add(CardParts.Row("Keep the newest", txtKeep, "Backups per server. Ones made before an update or a restore are kept separately, so frequent timed backups can't push them out."));
            root.Children.Add(CardParts.Row("Plus one a day, for days", txtDaily, "Keeps the newest backup of each day for this many days (0 = off)."));
            root.Children.Add(CardParts.Row("Pause below GB free", txtMinFree, "Timed backups are skipped (with a warning) when the drive has less free space than this. 0 = no limit."));
            root.Children.Add(chkSecond);
            var browse = new Button { Content = "Browse…", Width = 88, Height = 32, Margin = new Thickness(8, 0, 0, 0) };
            var open = new Button { Content = "Open", Width = 62, Height = 32, Margin = new Thickness(6, 0, 0, 0) };
            var row = new DockPanel();
            DockPanel.SetDock(open, Dock.Right);
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(open);
            row.Children.Add(browse);
            row.Children.Add(txtFolder);
            second.Children.Add(row);
            second.Children.Add(lblFolder);
            second.Children.Add(btnCopyNow);
            root.Children.Add(second);
            root.Children.Add(lblProblem);
            Child = root;

            foreach (TextBox box in new[] { txtKeep, txtDaily, txtMinFree, txtFolder }) CardParts.WhenDone(box, () => Save());
            chkSecond.Click += (s, e) => { Save(); if (chkSecond.IsChecked == true && txtFolder.Text.Trim().Length == 0) Browse(); };
            browse.Click += (s, e) => Browse();
            open.Click += (s, e) => OpenFolder();
            btnCopyNow.Click += CopyNow_Click;
            LoadValues();
        }

        public void LoadValues()
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            loading = true;
            txtKeep.Text = config.BackupsToKeep.ToString();
            txtDaily.Text = config.BackupDailyDays.ToString();
            txtMinFree.Text = config.BackupMinFreeGb.ToString();
            chkSecond.IsChecked = config.BackupSecondCopyEnabled;
            txtFolder.Text = config.BackupSecondCopyFolder;
            loading = false;
            ShowState(null);
        }

        private void ShowState(string? problem)
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            try
            {
                var servers = config.Servers.Where(s => serverID == null || s.ID == serverID).ToList();
                double used = servers.Sum(BackupManager.GetTotalSize) / 1024d / 1024 / 1024;
                double free = servers.Count > 0 ? BackupManager.GetFreeSpaceGb(servers[0].GameDirectory) : -1;
                string drive = servers.Count > 0 ? (Path.GetPathRoot(Path.GetFullPath(servers[0].GameDirectory)) ?? "").TrimEnd('\\') : "";
                CardParts.SetProblem(lblUsage, $"{used:0.0} GB used by {(serverID == null ? $"{servers.Count} server{(servers.Count == 1 ? "" : "s")}" : "this server")}." +
                    (free >= 0 ? $" {free:0} GB free on {drive}." : ""), free >= 0 && free < config.BackupMinFreeGb);
            }
            catch (Exception) { lblUsage.Text = ""; }

            string folder = txtFolder.Text.Trim();
            second.Visibility = chkSecond.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            btnCopyNow.IsEnabled = config.BackupSecondCopyEnabled && folder.Length > 0;
            CardParts.SetProblem(lblFolder, DescribeFolder(folder, out bool bad), bad);
            CardParts.SetProblem(lblProblem, problem ?? "", true);
            lblProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private static string DescribeFolder(string folder, out bool bad)
        {
            bad = false;
            if (folder.Length == 0) return "Choose a folder with Browse…";
            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    bad = true;
                    return $"Drive {root} isn't connected. Copies are skipped (with a warning) until it is.";
                }
                bool sameDrive = ASCTGlobalConfig.Instance.Servers.Any(s => string.Equals(Path.GetPathRoot(Path.GetFullPath(s.GameDirectory)), root, StringComparison.OrdinalIgnoreCase));
                bad = sameDrive;
                return $"{BackupManager.GetFreeSpaceGb(folder):0} GB free on {root.TrimEnd('\\')}." + (sameDrive ? " That's the same drive as your servers, so it won't help if the drive fails." : "");
            }
            catch (Exception) { bad = true; return "That doesn't look like a folder path."; }
        }

        private bool Save()
        {
            if (loading) return true;
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            string? problem = null;
            if (!int.TryParse(txtKeep.Text.Trim(), out int keep) || keep < 1 || keep > 500) problem = "Keep the newest: enter a number from 1 to 500.";
            if (!int.TryParse(txtDaily.Text.Trim(), out int daily) || daily < 0 || daily > 365) problem ??= "One a day: enter a number of days from 0 to 365.";
            if (!int.TryParse(txtMinFree.Text.Trim(), out int minFree) || minFree < 0 || minFree > 10000) problem ??= "Free space: enter a number of GB (0 = no limit).";

            string folder = txtFolder.Text.Trim();
            bool on = chkSecond.IsChecked == true;
            if (on && folder.Length > 0)
            {
                try
                {
                    if (!Path.IsPathFullyQualified(folder)) problem ??= "The second copy needs a full folder path. Use Browse…";
                    else if (config.Servers.Any(s => Path.GetFullPath(folder).StartsWith(Path.GetFullPath(s.BackupFolder), StringComparison.OrdinalIgnoreCase)))
                        problem ??= "The second copy can't go inside a server's own backups folder.";
                }
                catch (Exception) { problem ??= "The second copy's folder path isn't valid. Use Browse…"; }
            }
            if (problem != null) { ShowState(problem); return false; }

            bool secondOn = on && folder.Length > 0;   // on without a folder yet: nothing to save
            if (config.BackupsToKeep != keep || config.BackupDailyDays != daily || config.BackupMinFreeGb != minFree || config.BackupSecondCopyEnabled != secondOn || config.BackupSecondCopyFolder != folder)
            {
                config.BackupsToKeep = keep;
                config.BackupDailyDays = daily;
                config.BackupMinFreeGb = minFree;
                config.BackupSecondCopyEnabled = secondOn;
                config.BackupSecondCopyFolder = folder;
                config.Save();
                ActivityLog.Write("ASCT+", $"Backup settings changed: keep {keep} (+1 a day for {daily} days), skip timed below {minFree} GB, second copy {(secondOn ? folder : "off")}.");
            }
            ShowState(null);
            return true;
        }

        private void Browse()
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose where to keep second copies of your backups (ideally another drive)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (Directory.Exists(txtFolder.Text.Trim())) dialog.SelectedPath = txtFolder.Text.Trim();
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            string chosen = dialog.SelectedPath;
            // A drive root on its own (E:\) gets an ASCT+ folder so backups don't spill over the whole drive
            if (Path.GetPathRoot(chosen)?.TrimEnd('\\') == chosen.TrimEnd('\\')) chosen = Path.Combine(chosen, "ASCT+ Backups");
            txtFolder.Text = chosen;
            chkSecond.IsChecked = true;
            Save();
        }

        private void OpenFolder()
        {
            string folder = txtFolder.Text.Trim();
            if (folder.Length == 0) return;
            try
            {
                Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Couldn't open the folder", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private async void CopyNow_Click(object sender, RoutedEventArgs e)
        {
            if (!Save()) return;
            btnCopyNow.IsEnabled = false;
            btnCopyNow.Content = "Copying…";
            try
            {
                var servers = ASCTGlobalConfig.Instance.Servers.ToList();
                int copied = await Task.Run(() => servers.Sum(BackupManager.CopyExistingToSecondFolder));
                btnCopyNow.Content = copied == 0 ? "Already up to date ✓" : $"Copied {copied} backup{(copied == 1 ? "" : "s")} ✓";
            }
            catch (Exception ex)
            {
                btnCopyNow.Content = "Copy current backups now";
                MessageBox.Show(ex.Message, "Couldn't copy the backups", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { btnCopyNow.IsEnabled = true; }
        }
    }
}
