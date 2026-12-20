using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Settings → Backup settings: how many backups to keep, the free-space limit for timed backups, and the
    /// second-copy folder (Browse… to pick another drive). The timed schedule itself is per server, in Configure.
    /// </summary>
    internal class BackupSettingsWindow : Window
    {
        private readonly TextBox txtKeep = NumberBox();
        private readonly TextBox txtDaily = NumberBox();
        private readonly TextBox txtMinFree = NumberBox();
        private readonly CheckBox chkSecond = new CheckBox { Content = "Also save a copy of every backup to this folder", VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBox txtFolder = new TextBox { Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBlock lblFolderStatus = Hint("");
        private readonly TextBlock lblUsage = Hint("");
        private readonly Button btnCopyNow = new Button { Content = "Copy current backups now", Height = 32, Padding = new Thickness(14, 0, 14, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };

        public static void ShowSettings()
        {
            var window = new BackupSettingsWindow();
            Window? owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != window && w.IsActive);
            if (owner != null) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            window.ShowDialog();
        }

        private BackupSettingsWindow()
        {
            Title = "ASCT+ - Backup settings";
            Width = 620;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SetResourceReference(BackgroundProperty, "WindowBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            ShowInTaskbar = false;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            txtKeep.Text = config.BackupsToKeep.ToString();
            txtDaily.Text = config.BackupDailyDays.ToString();
            txtMinFree.Text = config.BackupMinFreeGb.ToString();
            chkSecond.IsChecked = config.BackupSecondCopyEnabled;
            txtFolder.Text = config.BackupSecondCopyFolder;

            var root = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
            root.Children.Add(new TextBlock { Text = "Backup settings", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            root.Children.Add(Hint("For every server. How often each server backs up while running is set in its Configure → Restarts & Updates."));

            // ---- Keeping ----
            var keep = Card("Keeping backups");
            keep.Children.Add(Row("Keep the newest", txtKeep, "backups per server"));
            keep.Children.Add(Row("Plus one a day for", txtDaily, "days (0 = off)"));
            keep.Children.Add(Hint("Backups made before an update or a restore are kept separately, so frequent timed backups can't push them out. " +
                                   "If a new backup looks wrong (damaged save, or much smaller than before), it's marked ⚠ and nothing older is deleted until a good one is made."));
            root.Children.Add(keep.Parent as UIElement);

            // ---- Space ----
            var space = Card("Space");
            space.Children.Add(Row("Skip timed backups below", txtMinFree, "GB free on the drive"));
            space.Children.Add(lblUsage);
            root.Children.Add(space.Parent as UIElement);

            // ---- Second copy ----
            var second = Card("Second copy (another drive)");
            second.Children.Add(chkSecond);
            var folderRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var browse = new Button { Content = "Browse…", Width = 96, Height = 32, Margin = new Thickness(8, 0, 0, 0) };
            browse.Click += Browse_Click;
            var open = new Button { Content = "Open", Width = 70, Height = 32, Margin = new Thickness(8, 0, 0, 0) };
            open.Click += (s, e) => OpenFolder();
            DockPanel.SetDock(open, Dock.Right);
            DockPanel.SetDock(browse, Dock.Right);
            folderRow.Children.Add(open);
            folderRow.Children.Add(browse);
            folderRow.Children.Add(txtFolder);
            second.Children.Add(folderRow);
            second.Children.Add(lblFolderStatus);
            second.Children.Add(Hint("Pick a folder on a different drive (an external or second disk). Each server gets its own subfolder, and old copies are removed by the same rules as above."));
            btnCopyNow.Click += CopyNow_Click;
            second.Children.Add(btnCopyNow);
            root.Children.Add(second.Parent as UIElement);

            // ---- Buttons ----
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancel = new Button { Content = "Cancel", Width = 100, Height = 34, IsCancel = true };
            cancel.Click += (s, e) => Close();
            var save = new Button { Content = "Save", Width = 110, Height = 34, Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
            save.Style = (Style)FindResource("AccentButton");
            save.Click += Save_Click;
            buttons.Children.Add(cancel);
            buttons.Children.Add(save);
            root.Children.Add(buttons);

            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = SystemParameters.WorkArea.Height - 40 };

            txtFolder.TextChanged += (s, e) => UpdateStatus();
            chkSecond.Click += (s, e) => UpdateStatus();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            // How much space backups take now, per drive
            try
            {
                var servers = ASCTGlobalConfig.Instance.Servers.ToList();
                long total = servers.Sum(BackupManager.GetTotalSize);
                string drive = servers.Count > 0 ? (Path.GetPathRoot(Path.GetFullPath(servers[0].GameDirectory)) ?? "") : "";
                double free = servers.Count > 0 ? BackupManager.GetFreeSpaceGb(servers[0].GameDirectory) : -1;
                lblUsage.Text = $"Backups use {total / 1024d / 1024 / 1024:0.0} GB for {servers.Count} server{(servers.Count == 1 ? "" : "s")} right now" +
                                (free >= 0 ? $", {free:0} GB free on {drive.TrimEnd('\\')}." : ".");
            }
            catch (Exception) { lblUsage.Text = ""; }

            string folder = txtFolder.Text.Trim();
            bool on = chkSecond.IsChecked == true;
            txtFolder.IsEnabled = on;
            btnCopyNow.IsEnabled = on && folder.Length > 0;

            if (!on) { lblFolderStatus.Text = "Off."; return; }
            if (folder.Length == 0) { lblFolderStatus.Text = "Choose a folder with Browse…"; return; }

            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    lblFolderStatus.Text = $"⚠ Drive {root} isn't connected. Copies will be skipped (with a warning) until it is.";
                    return;
                }
                double free = BackupManager.GetFreeSpaceGb(folder);
                bool sameDrive = ASCTGlobalConfig.Instance.Servers.Any(s =>
                    string.Equals(Path.GetPathRoot(Path.GetFullPath(s.GameDirectory)), root, StringComparison.OrdinalIgnoreCase));
                lblFolderStatus.Text = $"Drive {root.TrimEnd('\\')}: {free:0} GB free." +
                                       (sameDrive ? " ⚠ That's the same drive as your servers, so it won't help if the drive fails." : "");
            }
            catch (Exception)
            {
                lblFolderStatus.Text = "⚠ That doesn't look like a folder path.";
            }
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose where to keep second copies of your backups (ideally another drive)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (Directory.Exists(txtFolder.Text.Trim())) dialog.SelectedPath = txtFolder.Text.Trim();
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string chosen = dialog.SelectedPath;
                // A drive root on its own (E:\) gets an ASCT+ folder so backups don't spill over the whole drive
                if (Path.GetPathRoot(chosen)?.TrimEnd('\\') == chosen.TrimEnd('\\')) chosen = Path.Combine(chosen, "ASCT+ Backups");
                txtFolder.Text = chosen;
                chkSecond.IsChecked = true;
                UpdateStatus();
            }
        }

        private void OpenFolder()
        {
            string folder = txtFolder.Text.Trim();
            try
            {
                if (folder.Length == 0) return;
                Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't open the folder", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void CopyNow_Click(object sender, RoutedEventArgs e)
        {
            if (!Apply()) return;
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
            finally
            {
                btnCopyNow.IsEnabled = true;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (Apply()) Close();
        }

        /// <summary>Checks and stores the values. False (with a message) if something isn't valid.</summary>
        private bool Apply()
        {
            if (!int.TryParse(txtKeep.Text.Trim(), out int keep) || keep < 1 || keep > 500)
            {
                MessageBox.Show("Keep the newest: enter a number from 1 to 500.", "Backup settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (!int.TryParse(txtDaily.Text.Trim(), out int daily) || daily < 0 || daily > 365)
            {
                MessageBox.Show("One a day for: enter a number of days from 0 to 365.", "Backup settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (!int.TryParse(txtMinFree.Text.Trim(), out int minFree) || minFree < 0 || minFree > 10000)
            {
                MessageBox.Show("Free space limit: enter a number of GB (0 = no limit).", "Backup settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            string folder = txtFolder.Text.Trim();
            bool second = chkSecond.IsChecked == true;
            if (second)
            {
                if (folder.Length == 0 || !Path.IsPathFullyQualified(folder))
                {
                    MessageBox.Show("Choose a full folder path for the second copy (use Browse…), or untick it.", "Backup settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                bool inside = ASCTGlobalConfig.Instance.Servers.Any(s =>
                    Path.GetFullPath(folder).StartsWith(Path.GetFullPath(s.BackupFolder), StringComparison.OrdinalIgnoreCase));
                if (inside)
                {
                    MessageBox.Show("The second copy can't go inside a server's own backups folder.", "Backup settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            bool changed = config.BackupsToKeep != keep || config.BackupDailyDays != daily || config.BackupMinFreeGb != minFree ||
                           config.BackupSecondCopyEnabled != second || config.BackupSecondCopyFolder != folder;
            config.BackupsToKeep = keep;
            config.BackupDailyDays = daily;
            config.BackupMinFreeGb = minFree;
            config.BackupSecondCopyEnabled = second;
            config.BackupSecondCopyFolder = folder;
            config.Save();
            if (changed)
            {
                ActivityLog.Write("ASCT+", $"Backup settings changed: keep {keep} (+1 a day for {daily} days), skip timed below {minFree} GB, second copy {(second ? folder : "off")}.");
            }
            return true;
        }

        // ---------------------------------------------------------------- layout helpers

        private StackPanel Card(string title)
        {
            var panel = new StackPanel();
            var border = new Border { Child = panel, Margin = new Thickness(0, 12, 0, 0) };
            border.SetResourceReference(StyleProperty, "Card");
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            return panel;
        }

        private static FrameworkElement Row(string label, TextBox box, string after)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock { Text = label, Width = 180, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = after, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            return row;
        }

        private static TextBox NumberBox()
        {
            var box = new TextBox { Width = 70, Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
            box.PreviewTextInput += (s, e) => e.Handled = !e.Text.All(char.IsDigit);
            return box;
        }

        private static TextBlock Hint(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            return t;
        }
    }
}
