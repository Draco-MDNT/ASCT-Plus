using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static ARKServerCreationTool.GameSettingsCatalog;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Friendly editor for the most common ARK server settings (rates, breeding, server name, PvE...).
    /// Only settings the user changes are written; everything else in the ini files is left alone.
    /// </summary>
    public partial class GameSettingsView : UserControl
    {
        private sealed class SettingRow
        {
            public SettingDef Def = null!;
            public string? Original;            // value in the file (null = not in the file)
            public Func<string> GetValue = null!;
            public Action<string> SetValue = null!;
            public bool Dirty;                  // changed by the user since the page was loaded
            public FrameworkElement Element = null!;
            public Border Card = null!;
        }

        /// <summary>Opens GameUserSettings.ini or Game.ini in Notepad (the server page does it, it knows the templates).</summary>
        public Action<string>? EditInNotepad { get; set; }

        private readonly List<(Border card, string title)> cards = new List<(Border, string)>();

        // When the files were last written at load time, to notice files edited, deleted or recreated later
        private DateTime gusStamp, gameStamp;
        private bool building;

        private static DateTime Stamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

        private bool FilesChangedOnDisk => Stamp(Server.GUSConfigPath) != gusStamp || Stamp(GameIniPath) != gameStamp;

        private bool HasUnsavedChanges => rows.Any(r => r.Dirty);

        private string? builtForMap;   // the map this page was built for, to rebuild when it changes in Configure

        private readonly int serverID;
        private readonly LiveRatesCard card_live;
        private readonly SectionNav nav;

        /// <summary>Scrolls to a section, e.g. "Live rates".</summary>
        public void ShowSection(string title)
        {
            txt_search.Clear();
            nav.GoTo(title);
        }

        private readonly List<SettingRow> rows = new List<SettingRow>();
        private IniFile gus = null!;
        private IniFile gameIni = null!;

        private ASCTServerConfig Server => ASCTGlobalConfig.Instance.Servers.First(s => s.ID == serverID);
        private string GameIniPath => Path.Combine(Server.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer\Game.ini");

        public int ServerID => serverID;

        public GameSettingsView(int serverID)
        {
            InitializeComponent();
            this.serverID = serverID;

            chk_noBattleye.IsChecked = Server.NoBattleye;
            chk_noWildBabies.IsChecked = Server.NoWildBabies;
            chk_wipeDinos.IsChecked = Server.WipeWildDinosOnStart;
            card_live = new LiveRatesCard(serverID);
            nav = new SectionNav(scroll_page);
            host_nav.Content = nav;

            LoadAndBuild();
        }

        private void View_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible) return;
            chk_noBattleye.IsChecked = Server.NoBattleye;
            chk_noWildBabies.IsChecked = Server.NoWildBabies;
            chk_wipeDinos.IsChecked = Server.WipeWildDinosOnStart;

            banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;

            // The files may have been edited, deleted or recreated since this page was built
            if (FilesChangedOnDisk)
            {
                if (HasUnsavedChanges) banner_changed.Visibility = Visibility.Visible;
                else LoadAndBuild();
            }
            else if (builtForMap != Server.Map && !HasUnsavedChanges) LoadAndBuild();   // map-only settings come and go with the map
        }

        private async void btn_copyFrom_Click(object sender, RoutedEventArgs e)
        {
            if (HasUnsavedChanges &&
                MessageBox.Show("You have unsaved changes on this page. They'll be lost when the copied settings are loaded.\n\nContinue?",
                    "Copy Game Settings", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            var dialog = new CopySettingsWindow(Server) { Owner = Window.GetWindow(this) };
            if (dialog.ShowDialog() != true) return;

            GameProcessManager pm = Server.ProcessManager;
            bool wasRunning = Server.IsRunning;

            if (wasRunning &&
                MessageBox.Show($"{Server.Name} is running. It will save the world, shut down, take the copied settings and start again. Players will be disconnected for a few minutes.\n\nContinue?",
                    "Copy Game Settings", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            btn_files.IsEnabled = false;
            btn_save.IsEnabled = false;
            try
            {
                if (wasRunning)
                {
                    btn_files.Content = "Stopping…";
                    await pm.BroadcastAsync("Server restarting in a moment to apply new settings. Your progress is being saved.");
                    await System.Threading.Tasks.Task.Delay(3000);
                    await pm.GracefulStopAsync(_ => { });
                }

                var copied = new List<string>();

                if (dialog.SourceGus != null)
                {
                    IniCopier.CopyGameUserSettings(dialog.SourceGus, Server.GUSConfigPath, dialog.KeepIdentity);
                    copied.Add("GameUserSettings.ini");
                }

                if (dialog.SourceGame != null)
                {
                    IniCopier.CopyWhole(dialog.SourceGame, GameIniPath);
                    copied.Add("Game.ini");
                }

                ActivityLog.Write(Server.Name, $"Copied {string.Join(" and ", copied)} from {dialog.SourceDescription}" + (dialog.KeepIdentity ? " (kept this server's name, passwords and ports)." : "."));

                if (wasRunning) pm.Start();

                LoadAndBuild();

                MessageBox.Show($"Copied {string.Join(" and ", copied)} from {dialog.SourceDescription}." +
                                "\n\nThe old files were kept as .bak copies in the same folder." +
                                (wasRunning ? "\n\nThe server is starting again with the copied settings." : "\n\nThey'll apply the next time the server starts."),
                                "Copy Game Settings");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't copy settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btn_files.Content = "Files  ▾";
                btn_files.IsEnabled = true;
                btn_save.IsEnabled = true;
                banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void btn_files_Click(object sender, RoutedEventArgs e)
        {
            menu_files.PlacementTarget = btn_files;
            menu_files.Placement = PlacementMode.Bottom;
            menu_files.IsOpen = true;
        }

        private void menu_editGus_Click(object sender, RoutedEventArgs e) => EditInNotepad?.Invoke("GameUserSettings.ini");
        private void menu_editGame_Click(object sender, RoutedEventArgs e) => EditInNotepad?.Invoke("Game.ini");

        private void btn_openFolder_Click(object sender, RoutedEventArgs e)
        {
            string? folder = Path.GetDirectoryName(Server.GUSConfigPath);
            if (folder == null) return;

            if (!Directory.Exists(folder))
            {
                MessageBox.Show($"This folder doesn't exist yet:\n\n{folder}\n\nARK creates it the first time the server starts. Saving here will also create it.", "Open Folder");
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }

        // ---------- Search ----------
        private void txt_search_TextChanged(object sender, TextChangedEventArgs e) => ApplySearch();

        private void ApplySearch()
        {
            string q = txt_search.Text.Trim();
            lbl_searchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            string[] words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            foreach (var (card, title) in cards)
            {
                bool titleMatch = words.Length > 0 && words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase));
                bool any = false;
                foreach (var row in rows.Where(r => r.Card == card))
                {
                    string hay = row.Def.Label + " " + row.Def.Key + " " + row.Def.Help;
                    bool show = words.Length == 0 || titleMatch || words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase));
                    row.Element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    any |= show;
                }
                card.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
            // The start-up switches aren't .ini settings, but searching should find them too
            const string startup = "Start-up options";
            bool startupMatch = words.All(w => startup.Contains(w, StringComparison.OrdinalIgnoreCase));
            bool Shows(string text) => startupMatch || words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
            row_battleye.Visibility = Shows("BattlEye anti-cheat cheaters kicked") ? Visibility.Visible : Visibility.Collapsed;
            row_wildBabies.Visibility = Shows("wild baby dinos babies") ? Visibility.Visible : Visibility.Collapsed;
            row_wipeDinos.Visibility = Shows("wipe wild dinos auto wipe restart respawn ForceRespawnDinos") ? Visibility.Visible : Visibility.Collapsed;
            card_startup.Visibility = new[] { row_battleye, row_wildBabies, row_wipeDinos }.Any(r => r.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

            card_live.Visibility = words.All(w => card_live.SearchText.Contains(w, StringComparison.OrdinalIgnoreCase)) ? Visibility.Visible : Visibility.Collapsed;
            nav.UpdateVisible();

            lbl_noMatch.Visibility = cards.Count > 0 && card_live.Visibility != Visibility.Visible && card_startup.Visibility != Visibility.Visible && cards.All(c => c.card.Visibility != Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void chk_noBattleye_Click(object sender, RoutedEventArgs e)
        {
            bool off = chk_noBattleye.IsChecked == true;
            if (Server.NoBattleye == off) return;

            Server.NoBattleye = off;
            ASCTGlobalConfig.Instance.Save();
            ActivityLog.Write(Server.Name, off ? "BattlEye turned off (applies on next start)." : "BattlEye turned on (applies on next start).");

            if (Server.IsRunning)
            {
                MessageBox.Show($"BattlEye will be {(off ? "off" : "on")} the next time {Server.Name} starts. Restart the server to apply it now.",
                    "BattlEye", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void chk_noWildBabies_Click(object sender, RoutedEventArgs e)
        {
            bool off = chk_noWildBabies.IsChecked == true;
            if (Server.NoWildBabies == off) return;

            Server.NoWildBabies = off;
            ASCTGlobalConfig.Instance.Save();
            ActivityLog.Write(Server.Name, off ? "Wild baby dinos turned off (applies on next start)." : "Wild baby dinos turned on (applies on next start).");

            if (Server.IsRunning)
            {
                MessageBox.Show($"Wild baby dinos will be {(off ? "off" : "on")} the next time {Server.Name} starts. Restart the server to apply it now.",
                    "Wild Baby Dinos", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void chk_wipeDinos_Click(object sender, RoutedEventArgs e)
        {
            Server.WipeWildDinosOnStart = chk_wipeDinos.IsChecked == true;
            ASCTGlobalConfig.Instance.Save();
            ActivityLog.Write(Server.Name, $"Wiping wild dinos on every start turned {(Server.WipeWildDinosOnStart ? "on" : "off")}.");
        }

        private void LoadAndBuild()
        {
            building = true;

            gusStamp = Stamp(Server.GUSConfigPath);
            gameStamp = Stamp(GameIniPath);
            gus = IniFile.Load(Server.GUSConfigPath);
            gameIni = IniFile.Load(GameIniPath);

            static string DescribeFile(string path) => File.Exists(path)
                ? $"{path}   (last saved {File.GetLastWriteTime(path):MMM d, h:mm tt})"
                : $"{path}   (doesn't exist yet - ARK's defaults shown)";
            lbl_files.Text = "These settings are in:\n" + DescribeFile(Server.GUSConfigPath) + "\n" + DescribeFile(GameIniPath);
            banner_changed.Visibility = Visibility.Collapsed;

            rows.Clear();
            cards.Clear();
            panel_settings.Children.Clear();
            (card_startup.Parent as Panel)?.Children.Remove(card_startup);   // goes back in right after the Server card

            builtForMap = Server.Map;
            foreach (var (title, settings) in GroupsFor(builtForMap))
            {
                var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 12) };
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("SectionTitle"), Margin = new Thickness(0, 0, 0, 8) });

                foreach (SettingDef def in settings)
                {
                    var element = BuildRow(def);
                    rows[^1].Element = element;
                    rows[^1].Card = card;
                    stack.Children.Add(element);
                }

                card.Child = stack;
                panel_settings.Children.Add(card);
                cards.Add((card, title));
                if (title == "Server")
                {
                    panel_settings.Children.Add(card_startup);
                    panel_settings.Children.Add(card_live);
                }
            }
            var sections = cards.Select(c => (c.title, (FrameworkElement)c.card)).ToList();
            sections.Insert(1, ("Start-up options", card_startup));
            sections.Insert(2, ("Live rates", card_live));
            nav.SetSections(sections);
            ApplySearch();

            banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            building = false;
        }

        private FrameworkElement BuildRow(SettingDef def)
        {
            string? original = ReadValue(Server, def, gus, gameIni);
            string current = original ?? def.Default;
            // The password ASCT+ puts on the start-up line wins over the .ini, so show that one
            if (def.Key == "ServerAdminPassword" && !string.IsNullOrWhiteSpace(Server.AdminPassword)) current = Server.AdminPassword.Trim();

            var row = new SettingRow { Def = def, Original = original };
            rows.Add(row);

            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = def.Help };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

            if (def.Kind == SettingKind.Toggle && def.OnText == null)
            {
                var check = new CheckBox { Content = def.Label, IsChecked = bool.TryParse(current, out bool b) && b, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetColumnSpan(check, 3);
                grid.Children.Add(check);

                check.Click += (s, e) => row.Dirty = true;
                row.GetValue = () => check.IsChecked == true ? "True" : "False";
                row.SetValue = v => check.IsChecked = bool.TryParse(v, out bool vb) && vb;
                return grid;
            }

            var label = new TextBlock { Text = def.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) };
            grid.Children.Add(label);

            if (def.Kind == SettingKind.Toggle)   // two named choices
            {
                var combo = new ComboBox { Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
                combo.Items.Add(def.OffText);
                combo.Items.Add(def.OnText);
                combo.SelectedIndex = bool.TryParse(current, out bool on) && on ? 1 : 0;
                combo.SelectionChanged += (s, e) => { if (!building) row.Dirty = true; };
                // Scrolling the page with the mouse over the closed list must not change the setting
                combo.PreviewMouseWheel += (s, e) =>
                {
                    if (combo.IsDropDownOpen) return;
                    e.Handled = true;
                    panel_settings.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
                };
                Grid.SetColumn(combo, 1);
                Grid.SetColumnSpan(combo, 2);
                grid.Children.Add(combo);

                row.GetValue = () => combo.SelectedIndex == 1 ? "True" : "False";
                row.SetValue = v => combo.SelectedIndex = bool.TryParse(v, out bool vb) && vb ? 1 : 0;
                return grid;
            }

            if (def.Kind == SettingKind.Text)
            {
                var box = new TextBox { Text = current, Height = 30 };
                box.TextChanged += (s, e) => { if (!building) row.Dirty = true; };
                Grid.SetColumn(box, 1);
                Grid.SetColumnSpan(box, 2);
                grid.Children.Add(box);

                row.GetValue = () => box.Text.Trim();
                row.SetValue = v => box.Text = v;
                return grid;
            }

            // Number: slider + text box kept in sync
            double value = ParseNumber(current) ?? ParseNumber(def.Default) ?? 1;
            var slider = new Slider
            {
                Minimum = def.Min,
                Maximum = def.Max,
                Value = Math.Clamp(value, def.Min, def.Max),
                VerticalAlignment = VerticalAlignment.Center,
                SmallChange = 0.1,
                LargeChange = 1,
                Margin = new Thickness(0, 0, 10, 0)
            };
            var text = new TextBox { Text = FormatNumber(value), Height = 30, HorizontalContentAlignment = HorizontalAlignment.Right };

            bool syncing = false;
            slider.ValueChanged += (s, e) =>
            {
                if (!building) row.Dirty = true;
                if (syncing) return;
                syncing = true;
                // Round to something sensible for the range
                double step = def.Max - def.Min > 20 ? 0.5 : def.Max - def.Min > 2 ? 0.1 : 0.01;
                text.Text = FormatNumber(Math.Round(slider.Value / step) * step);
                syncing = false;
            };
            text.TextChanged += (s, e) =>
            {
                if (!building) row.Dirty = true;
                if (syncing) return;
                double? typed = ParseNumber(text.Text);
                if (typed == null) return;
                syncing = true;
                slider.Value = Math.Clamp(typed.Value, def.Min, def.Max);
                syncing = false;
            };

            Grid.SetColumn(slider, 1);
            Grid.SetColumn(text, 2);
            grid.Children.Add(slider);
            grid.Children.Add(text);

            row.GetValue = () => text.Text.Trim();
            row.SetValue = v => text.Text = v;
            return grid;
        }

        private List<string> InvalidNumbers() =>
            rows.Where(r => r.Dirty && r.Def.Kind == SettingKind.Number && ParseNumber(r.GetValue()) == null)
                .Select(r => r.Def.Label).ToList();

        /// <summary>
        /// Settings the user touched whose value differs from what's in the files right now.
        /// Always compared against the files as they are on disk at save time (never against what the
        /// page loaded earlier), so recreated or hand-edited files still get updated.
        /// </summary>
        private List<(SettingRow row, string value)> GetChanges(IniFile currentGus, IniFile currentGame)
        {
            var changes = new List<(SettingRow, string)>();

            foreach (SettingRow row in rows.Where(r => r.Dirty))
            {
                string? inFile = ReadValue(Server, row.Def, currentGus, currentGame);
                string value = row.GetValue();

                if (ValueToWrite(row.Def, inFile, value) is string write) changes.Add((row, write));
            }

            return changes;
        }

        private async void btn_save_Click(object sender, RoutedEventArgs e)
        {
            List<string> invalid = InvalidNumbers();
            if (invalid.Count > 0)
            {
                MessageBox.Show("These need to be numbers:\n\n" + string.Join("\n", invalid), "Game Settings");
                return;
            }

            if (!HasUnsavedChanges)
            {
                MessageBox.Show("You haven't changed anything yet.", "Game Settings");
                return;
            }

            // A read-only file can't be saved into
            foreach (string path in new[] { Server.GUSConfigPath, GameIniPath })
            {
                if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                {
                    if (MessageBox.Show($"{Path.GetFileName(path)} is set to read-only, so ASCT can't save into it.\n\nRemove the read-only setting and continue?",
                            "Game Settings", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

                    File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                }
            }

            GameProcessManager pm = Server.ProcessManager;
            bool wasRunning = Server.IsRunning;

            if (wasRunning)
            {
                if (MessageBox.Show("Save your changes?\n\nThe server will save the world, shut down, apply the settings and start again. Players will be disconnected for a few minutes.",
                        "Game Settings", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            btn_save.IsEnabled = false;
            try
            {
                if (wasRunning)
                {
                    btn_save.Content = "Stopping...";
                    await pm.BroadcastAsync("Server restarting in a moment to apply new settings. Your progress is being saved.");
                    await System.Threading.Tasks.Task.Delay(3000);
                    await pm.GracefulStopAsync(_ => { });
                }

                // Read the files as they are now (the server may have just rewritten them while shutting down)
                gus = IniFile.Load(Server.GUSConfigPath);
                gameIni = IniFile.Load(GameIniPath);

                var changes = GetChanges(gus, gameIni);

                bool configChanged = false;
                foreach (var (row, value) in changes) configChanged |= Write(Server, row.Def, value, gus, gameIni);
                if (configChanged) ASCTGlobalConfig.Instance.Save();

                if (changes.Any(c => c.row.Def.File == IniTarget.GameUserSettings)) gus.Save();
                if (changes.Any(c => c.row.Def.File == IniTarget.GameIni)) gameIni.Save();

                // Make sure the new values really landed in the files
                IniFile checkGus = IniFile.Load(Server.GUSConfigPath);
                IniFile checkGame = IniFile.Load(GameIniPath);
                List<string> notSaved = changes
                    .Where(c => c.row.Def.File != IniTarget.Launch && ReadValue(Server, c.row.Def, checkGus, checkGame) != c.value)
                    .Select(c => c.row.Def.Label).ToList();

                if (changes.Count > 0)
                {
                    ActivityLog.Write(Server.Name, "Game settings changed: " + Describe(changes.Select(c => (c.row.Def, c.value))));
                }

                if (wasRunning) pm.Start();

                // Show exactly what's in the files now
                LoadAndBuild();

                if (notSaved.Count > 0)
                {
                    MessageBox.Show("These settings didn't stick in the file:\n\n" + string.Join("\n", notSaved) +
                                    "\n\nCheck that nothing else (another server manager, a sync tool) is rewriting the .ini files.",
                                    "Game Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else if (changes.Count == 0)
                {
                    MessageBox.Show("The files already had those values, so nothing needed saving." + (wasRunning ? " The server is starting again." : string.Empty), "Game Settings");
                }
                else
                {
                    MessageBox.Show($"Saved {changes.Count} change(s) into the .ini files." +
                                    (wasRunning ? " The server is starting again with the new settings." : " They'll apply the next time the server starts."), "Game Settings");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Couldn't save settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btn_save.Content = "Save";
                btn_save.IsEnabled = true;
                banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void btn_reset_Click(object sender, RoutedEventArgs e)
        {
            if (HasUnsavedChanges && sender is MenuItem &&
                MessageBox.Show("Throw away your unsaved changes and read the .ini files again?", "Reload from Files",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            LoadAndBuild();
        }
    }
}
