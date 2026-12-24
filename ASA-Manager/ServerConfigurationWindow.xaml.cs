using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Interaction logic for ServerConfigurationWindow.xaml
    /// </summary>
    public partial class ServerConfigurationWindow : Window
    {
        public bool newServer { get; private set; } = false;
        private ASCTServerConfig targetServer;
        public int? targetServerID { get { return newServer ? null : targetServer.ID; } }

        ASCTGlobalConfig config = ASCTGlobalConfig.Instance;


        bool windowReady = false;
        /// <summary>True when this is shown as the Setup tab on a server's page instead of its own window.
        /// Mods (the Mods tab) and BattlEye (Game Settings) are managed on their own tabs there, so they're hidden here.</summary>
        public bool Embedded { get; private set; }

        /// <summary>Called after Save when embedded, so the server page can refresh (instead of closing a window).</summary>
        public Action? EmbeddedSaved;

        /// <summary>New server: called with its ID once it's saved, so the main window can install it.</summary>
        public Action<int>? NewServerCreated;

        /// <summary>New server: called when it's cancelled.</summary>
        public Action? NewServerCancelled;

        /// <summary>Mods and BattlEye are only edited here when creating a new server.</summary>
        private bool ManagesModsAndBattleye => !Embedded;

        public ServerConfigurationWindow(int? targetServerID = null, bool embedded = false)
        {
            Embedded = embedded && targetServerID != null;

            if (targetServerID == null)
            {
                newServer = true;
                targetServer = new ASCTServerConfig(config.NextAvailableID(), config.NextAvailablePort());
                targetServer.GameDirectory = Path.Combine(config.ServersInstallationPath, PathSafety.SafeFolderName(targetServer.Name, $"ASA Server {targetServer.ID}"));
            }
            else
            {
                targetServer = config.Servers.First(s => s.ID == targetServerID.Value);
            }

            InitializeComponent();

            txt_serverName.Text = targetServer.Name;
            txt_gameDir.Text = targetServer.GameDirectory;

            // The folder follows the name while nothing is installed in it yet and it's still the name's folder
            gameDirFollowsName = !Directory.Exists(targetServer.GameDirectory) &&
                                 string.Equals(targetServer.GameDirectory, FolderForName(targetServer.Name), StringComparison.OrdinalIgnoreCase);
            lbl_gameDirFollows.Visibility = gameDirFollowsName ? Visibility.Visible : Visibility.Collapsed;
            ShowGameDirProblem();
            chkbx_overrideCommandline.IsChecked = targetServer.useCustomLaunchArgs;
            txt_commandLine.IsEnabled = targetServer.useCustomLaunchArgs;
            txt_commandLine.Text = targetServer.LaunchArguments;
            ValidateGamePortString(txt_gamePort.Text = targetServer.GamePort.ToString());
            ValidateSlotString(txt_slots.Text = targetServer.Slots.ToString());
            foreach (var (box, code) in PlatformBoxes())
                box.IsChecked = targetServer.AllPlatformsAllowed || targetServer.ServerPlatforms!.Contains(code, StringComparer.OrdinalIgnoreCase);
            chk_noBattleye.IsChecked = targetServer.NoBattleye;
            if (Embedded)
            {
                row_battleye.Visibility = Visibility.Collapsed;
                row_timedBackups.Visibility = Visibility.Collapsed;    // on the Backups page
                row_adminPassword.Visibility = Visibility.Collapsed;   // in Game Settings
            }
            BuildPage();
            chk_useMultiHome.IsChecked = targetServer.UseMultihome;
            txt_multiHomeIPaddress.IsEnabled = targetServer.UseMultihome;
            txt_multiHomeIPaddress.Text = targetServer.IPAddress.ToString();
            txt_activeEvent.Text = targetServer.ActiveEvent;
            chk_automaticStart.IsChecked = targetServer.StartAutomatically;
            lbl_allowAutoLaunchDisabled.Visibility = (chk_automaticStart.IsChecked.Value == true && ASCTGlobalConfig.Instance.AllowAutomaticStart == false) ? Visibility.Visible : Visibility.Collapsed;
            chk_rconEnabled.IsChecked = targetServer.RconEnabled;
            txt_rconPort.Text = targetServer.RconPort == 0 ? string.Empty : targetServer.RconPort.ToString();
            txt_adminPassword.Text = targetServer.AdminPassword;
            chk_dailyRestart.IsChecked = targetServer.ScheduledRestartEnabled;
            txt_restartTime.Text = targetServer.ScheduledRestartTime;
            txt_restartWarning.Text = targetServer.RestartWarningMinutes.ToString();
            chk_updateOnRestart.IsChecked = targetServer.UpdateOnScheduledRestart;
            chk_autoRestartCrash.IsChecked = targetServer.AutoRestartOnCrash;
            LoadTimedBackup(targetServer);

            UpdateClusterCombo();
            UpdateMapCombo();
            CheckForMaps(quiet: true);
            UpdateCommandLineBox();
            UpdateModList();
            UpdateExtraArgList();
            BuildDynamicRateBoxes();
            ShowExtraArgList();
            extraArgRows.CollectionChanged += (s, e) => ShowExtraArgList();

            windowReady = true;
        }

        private SectionNav? embeddedNav;
        public ScrollViewer? EmbeddedScroll { get; private set; }

        /// <summary>One scrolling page with a jump list, for the Setup tab and for a new server.
        /// Mods, live rates and timed backups have their own places on a server's page, so they're only here for a new one.</summary>
        private void BuildPage()
        {
            var page = (Grid)Content;
            page.Margin = new Thickness(0);
            lbl_configNote.FontSize = newServer ? 14 : 13;
            if (newServer)
            {
                // Same text as the Setup tab, which gets it from the server page
                TextElement.SetFontSize(page, 13);
                TextElement.SetFontWeight(page, FontWeights.SemiBold);
                lbl_configTitle.Text = "New server";
                lbl_configTitle.FontSize = 32;
                lbl_configTitle.FontWeight = FontWeights.Bold;
                lbl_configNote.Text = "Only the name and map matter to get going. The rest is already set and you can change it later.";
                btn_cancelNew.Visibility = Visibility.Visible;
                btn_save.Content = "Create and install";
                btn_save.Height = 44;
                btn_save.Padding = new Thickness(22, 0, 22, 0);
                btn_save.ToolTip = "Makes the server, then downloads its files from Steam (about 10-15 GB). Press Start when it's done.";
            }
            else
            {
                lbl_configTitle.Visibility = Visibility.Collapsed;
                lbl_configNote.Text = "How this server is installed, reached and kept running. Mods, backups and game rules have their own tabs.";
            }

            var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
            var sections = new List<(string, FrameworkElement)>();
            foreach (TabItem tab in tabs_config.Items.OfType<TabItem>().Where(t => newServer || (t != tab_configMods && t != tab_configLive))
                         .OrderBy(t => t == tab_configLive ? tabs_config.Items.IndexOf(tab_configMods) : tabs_config.Items.IndexOf(t)).ToList())
            {
                string title = tab.Header as string ?? "";
                var content = (FrameworkElement)tab.Content;
                tab.Content = null;
                if (content is ScrollViewer inner)
                {
                    content = (FrameworkElement)inner.Content;
                    inner.Content = null;
                }
                content.Margin = new Thickness(0, 0, 0, 12);
                if (content is Border { Child: StackPanel card })
                {
                    card.Children.Insert(0, new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14) });
                }
                stack.Children.Add(content);
                sections.Add((title, content));

                // Timed backups get their own card on the new server page
                if (newServer && content.IsAncestorOf(row_timedBackups))
                {
                    ((Panel)row_timedBackups.Parent).Children.Remove(row_timedBackups);
                    row_timedBackups.Margin = new Thickness(0);
                    var backups = new Border { Margin = new Thickness(0, 0, 0, 12), Child = new StackPanel { Children = {
                        new TextBlock { Text = "Backups", FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14) },
                        row_timedBackups } } };
                    backups.SetResourceReference(StyleProperty, "Card");
                    stack.Children.Add(backups);
                    sections.Add(("Backups", backups));
                }
            }

            foreach (UIElement list in new UIElement[] { dg_mods, dg_extraArgs, txt_commandLine }) PassWheelToPage(list);

            EmbeddedScroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            embeddedNav = new SectionNav(EmbeddedScroll);
            embeddedNav.SetSections(sections);
            var body = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(embeddedNav, Dock.Left);
            body.Children.Add(embeddedNav);
            body.Children.Add(EmbeddedScroll);
            Grid.SetRow(body, 1);
            page.Children.Remove(tabs_config);
            page.Children.Add(body);

            // The page is shown without this window, so controls that look each other up by name need its names
            if (NameScope.GetNameScope(this) is System.Windows.Markup.INameScope names) NameScope.SetNameScope(page, names);
        }

        /// <summary>Lists inside the page swallow the mouse wheel; once they can't scroll any further, scroll the page instead.</summary>
        private void PassWheelToPage(UIElement element)
        {
            element.PreviewMouseWheel += (s, e) =>
            {
                if (EmbeddedScroll == null || e.Handled) return;
                ScrollViewer? inner = FindInside<ScrollViewer>(element);
                bool canScroll = inner != null && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight);
                if (canScroll) return;
                e.Handled = true;
                EmbeddedScroll.ScrollToVerticalOffset(EmbeddedScroll.VerticalOffset - e.Delta);
            };
        }

        private static T? FindInside<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found || (found = FindInside<T>(child)!) != null) return found;
            }
            return null;
        }

        /// <summary>A new server starts with no extra arguments, so its empty list stays out of the way.</summary>
        private void ShowExtraArgList()
        {
            Visibility show = newServer && extraArgRows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            dg_extraArgs.Visibility = btn_removeExtraArg.Visibility = show;
            txt_addExtraArg.Margin = new Thickness(0, 0, show == Visibility.Visible ? 226 : 90, 0);
            btn_addExtraArg.Margin = new Thickness(0, 0, show == Visibility.Visible ? 6 : 0, 0);
        }

        /// <summary>True once something worth keeping has been typed into the new server page.</summary>
        private bool HasNewServerInput => txt_serverName.Text != targetServer.Name || modEntries.Count > 0 || extraArgRows.Count > 0;

        private void btn_cancelNew_Click(object sender, RoutedEventArgs e)
        {
            if (HasNewServerInput && MessageBox.Show("Discard this new server? What you've filled in will be lost.", "New server",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            NewServerCancelled?.Invoke();
        }

        /// <summary>False when another server has taken this one's number since the page was opened (e.g. servers copied from the original ASCT).</summary>
        public bool NewServerStillFits => !config.Servers.Any(s => s.ID == targetServer.ID);

        /// <summary>Opens the tab (or section) whose title starts with the given text (e.g. "Mods").</summary>
        public void SelectTab(string header)
        {
            if (embeddedNav != null) { embeddedNav.GoTo(header); return; }
            foreach (TabItem tab in tabs_config.Items.OfType<TabItem>())
            {
                if ((tab.Header as string ?? string.Empty).StartsWith(header, StringComparison.OrdinalIgnoreCase))
                {
                    tabs_config.SelectedItem = tab;
                    return;
                }
            }
        }

        // ---------------- Live rates (dynamic config) ----------------

        private readonly Dictionary<string, TextBox> dynamicRateBoxes = new Dictionary<string, TextBox>();

        private void BuildDynamicRateBoxes()
        {
            chk_dynamicConfig.IsChecked = targetServer.DynamicConfigEnabled;

            grid_dynamicRates.Children.Clear();
            dynamicRateBoxes.Clear();

            foreach (var (key, label) in DynamicConfigServer.SupportedRates)
            {
                var text = new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(0, 0, 0, 5), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = key };
                text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                var box = new TextBox { Height = 32, ToolTip = $"{key} (blank = normal)" };
                if (targetServer.DynamicConfigValues != null && targetServer.DynamicConfigValues.TryGetValue(key, out string? value)) box.Text = value;
                grid_dynamicRates.Children.Add(new StackPanel { Margin = new Thickness(6, 0, 6, 12), Children = { text, box } });
                dynamicRateBoxes[key] = box;
            }

            UpdateDynamicRateBoxesEnabled();
        }

        private void UpdateDynamicRateBoxesEnabled()
        {
            grid_dynamicRates.IsEnabled = chk_dynamicConfig.IsChecked == true;
            grid_dynamicRates.Opacity = grid_dynamicRates.IsEnabled ? 1.0 : 0.55;
        }

        private void chk_dynamicConfig_Click(object sender, RoutedEventArgs e)
        {
            UpdateDynamicRateBoxesEnabled();
            UpdateCommandLineBox();
        }

        /// <summary>Returns an error message if a live rate isn't a valid number, otherwise null.</summary>
        private string? ValidateDynamicRates()
        {
            foreach (var (key, label) in DynamicConfigServer.SupportedRates)
            {
                if (dynamicRateBoxes.TryGetValue(key, out TextBox? box) && !DynamicConfigServer.TryNormalize(box.Text, out _))
                {
                    return $"Live rates: \"{label}\" must be a number like 2 or 1.5, or left blank.";
                }
            }
            return null;
        }

        // ---------------- Extra launch arguments ----------------

        public class ExtraArgRow : System.ComponentModel.INotifyPropertyChanged
        {
            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
            private void Changed(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

            private string arg = string.Empty;
            public string Arg { get => arg; set { arg = value; Changed(nameof(Arg)); } }

            private bool enabled = true;
            public bool Enabled { get => enabled; set { enabled = value; Changed(nameof(Enabled)); } }
        }

        private readonly ObservableCollection<ExtraArgRow> extraArgRows = new ObservableCollection<ExtraArgRow>();

        private void UpdateExtraArgList()
        {
            extraArgRows.Clear();
            foreach (LaunchArgEntry entry in targetServer.ExtraLaunchArgs ?? new List<LaunchArgEntry>())
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Arg)) continue;
                extraArgRows.Add(new ExtraArgRow { Arg = entry.Arg.Trim(), Enabled = entry.Enabled });
            }
            dg_extraArgs.ItemsSource = extraArgRows;
        }

        /// <summary>Splits what was typed into separate arguments. Quoted parts stay together, e.g. -Foo="a b".</summary>
        private static IEnumerable<string> SplitArgs(string text)
        {
            var current = new StringBuilder();
            bool inQuotes = false;
            foreach (char c in text)
            {
                if (c == '"') inQuotes = !inQuotes;
                if (char.IsWhiteSpace(c) && !inQuotes)
                {
                    if (current.Length > 0) { yield return current.ToString(); current.Clear(); }
                    continue;
                }
                current.Append(c);
            }
            if (current.Length > 0) yield return current.ToString();
        }

        private void AddExtraArgsFromBox()
        {
            foreach (string raw in SplitArgs(txt_addExtraArg.Text))
            {
                string arg = raw.Trim();
                if (arg.Length == 0) continue;

                // ARK arguments always start with - or ?; add the - if it was left off (ForceRespawnDinos -> -ForceRespawnDinos)
                if (arg[0] != '-' && arg[0] != '?') arg = "-" + arg;

                if (extraArgRows.Any(r => string.Equals(r.Arg.Trim(), arg, StringComparison.OrdinalIgnoreCase))) continue;
                extraArgRows.Add(new ExtraArgRow { Arg = arg, Enabled = true });
            }

            txt_addExtraArg.Clear();
            UpdateCommandLineBox();
        }

        private void btn_addExtraArg_Click(object sender, RoutedEventArgs e) => AddExtraArgsFromBox();

        private void txt_addExtraArg_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                AddExtraArgsFromBox();
            }
        }

        private void btn_removeExtraArg_Click(object sender, RoutedEventArgs e)
        {
            foreach (ExtraArgRow row in dg_extraArgs.SelectedItems.OfType<ExtraArgRow>().ToList())
            {
                extraArgRows.Remove(row);
            }
            UpdateCommandLineBox();
        }

        private void dg_extraArgs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            btn_removeExtraArg.IsEnabled = dg_extraArgs.SelectedItems.Count > 0;
        }

        private void extraArgEnabled_Click(object sender, RoutedEventArgs e) => UpdateCommandLineBox();

        private void dg_extraArgs_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            // The new text is only in the row after the edit finishes
            Dispatcher.BeginInvoke(new Action(UpdateCommandLineBox), System.Windows.Threading.DispatcherPriority.Background);
        }

        // ---------------- Mods ----------------

        public class ModEntry
        {
            public ulong Id { get; set; }
            public string Name { get; set; } = string.Empty;
            public bool Active { get; set; } = true;
            public int Position { get; set; } // load order shown in the list (1 = loads first)
        }

        private readonly ObservableCollection<ModEntry> modEntries = new ObservableCollection<ModEntry>();

        private void UpdateModList()
        {
            modEntries.Clear();

            foreach (ulong id in targetServer.modIDs)
            {
                modEntries.Add(new ModEntry
                {
                    Id = id,
                    Name = ASCTGlobalConfig.Instance.GetModDisplayName(id),
                    Active = !targetServer.disabledModIDs.Contains(id)
                });
            }

            dg_mods.ItemsSource = modEntries;

            // Search filter
            System.ComponentModel.ICollectionView view = System.Windows.Data.CollectionViewSource.GetDefaultView(modEntries);
            view.Filter = item =>
            {
                string search = txt_modSearch.Text.Trim();
                if (search.Length == 0 || item is not ModEntry mod) return true;
                return mod.Id.ToString().Contains(search) || mod.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
            };

            RenumberMods();
            UpdateModCount();
        }

        private void RenumberMods()
        {
            for (int i = 0; i < modEntries.Count; i++) modEntries[i].Position = i + 1;
            RefreshModGrid();
        }

        /// <summary>Refreshing while a name is being edited throws, so finish the edit first.</summary>
        private void RefreshModGrid()
        {
            dg_mods.CommitEdit(DataGridEditingUnit.Row, true);
            dg_mods.Items.Refresh();
        }

        private bool IsFiltering => txt_modSearch.Text.Trim().Length > 0;

        private void txt_modSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!windowReady) return;
            System.Windows.Data.CollectionViewSource.GetDefaultView(modEntries).Refresh();
            UpdateOrderButtons();
        }

        private void UpdateOrderButtons()
        {
            bool canMove = dg_mods.SelectedItems.Count > 0 && !IsFiltering;
            btn_modTop.IsEnabled = btn_modUp.IsEnabled = btn_modDown.IsEnabled = btn_modBottom.IsEnabled = canMove;
        }

        // ---- Load order ----

        private List<ModEntry> SelectedModsInOrder() =>
            dg_mods.SelectedItems.Cast<ModEntry>().OrderBy(m => modEntries.IndexOf(m)).ToList();

        private void AfterReorder(List<ModEntry> keepSelected)
        {
            RenumberMods();
            dg_mods.SelectedItems.Clear();
            foreach (ModEntry m in keepSelected) dg_mods.SelectedItems.Add(m);
            if (keepSelected.Count > 0) dg_mods.ScrollIntoView(keepSelected[0]);
            UpdateCommandLineBox();
        }

        private void btn_modUp_Click(object sender, RoutedEventArgs e)
        {
            List<ModEntry> selected = SelectedModsInOrder();
            foreach (ModEntry mod in selected)
            {
                int index = modEntries.IndexOf(mod);
                if (index > 0 && !selected.Contains(modEntries[index - 1])) modEntries.Move(index, index - 1);
            }
            AfterReorder(selected);
        }

        private void btn_modDown_Click(object sender, RoutedEventArgs e)
        {
            List<ModEntry> selected = SelectedModsInOrder();
            for (int i = selected.Count - 1; i >= 0; i--)
            {
                int index = modEntries.IndexOf(selected[i]);
                if (index < modEntries.Count - 1 && !selected.Contains(modEntries[index + 1])) modEntries.Move(index, index + 1);
            }
            AfterReorder(selected);
        }

        private void btn_modTop_Click(object sender, RoutedEventArgs e)
        {
            List<ModEntry> selected = SelectedModsInOrder();
            for (int i = 0; i < selected.Count; i++) modEntries.Move(modEntries.IndexOf(selected[i]), i);
            AfterReorder(selected);
        }

        private void btn_modBottom_Click(object sender, RoutedEventArgs e)
        {
            List<ModEntry> selected = SelectedModsInOrder();
            foreach (ModEntry mod in selected) modEntries.Move(modEntries.IndexOf(mod), modEntries.Count - 1);
            AfterReorder(selected);
        }

        // ---- Drag and drop reordering ----

        private Point dragStart;
        private ModEntry? dragItem;

        private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
        {
            while (element != null && element is not T)
            {
                element = element is System.Windows.Media.Visual || element is System.Windows.Media.Media3D.Visual3D
                    ? System.Windows.Media.VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
            }
            return element as T;
        }

        private void dg_mods_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            dragItem = null;
            var source = e.OriginalSource as DependencyObject;

            // Don't start a drag from the checkbox or while editing a name
            if (FindAncestor<CheckBox>(source) != null || FindAncestor<TextBox>(source) != null) return;

            DataGridRow? row = FindAncestor<DataGridRow>(source);
            if (row?.Item is ModEntry mod)
            {
                dragItem = mod;
                dragStart = e.GetPosition(dg_mods);
            }
        }

        private void dg_mods_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (dragItem == null || e.LeftButton != MouseButtonState.Pressed || IsFiltering) return;

            Vector moved = e.GetPosition(dg_mods) - dragStart;
            if (Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;

            ModEntry item = dragItem;
            dragItem = null;
            DragDrop.DoDragDrop(dg_mods, item, DragDropEffects.Move);
        }

        private void dg_mods_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(typeof(ModEntry)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void dg_mods_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(ModEntry)) is not ModEntry dragged) return;

            DataGridRow? targetRow = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject);
            int from = modEntries.IndexOf(dragged);
            int to = targetRow?.Item is ModEntry target ? modEntries.IndexOf(target) : modEntries.Count - 1;

            if (from >= 0 && to >= 0 && from != to)
            {
                modEntries.Move(from, to);
                AfterReorder(new List<ModEntry> { dragged });
            }
        }

        private void UpdateModCount()
        {
            int active = modEntries.Count(m => m.Active);
            lbl_modCount.Text = modEntries.Count == 0 ? string.Empty : $"{active} of {modEntries.Count} on";
            bool any = modEntries.Count > 0;
            lbl_noMods.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            pnl_modSearch.Visibility = pnl_modList.Visibility = pnl_modActions.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        private void modActive_Click(object sender, RoutedEventArgs e)
        {
            UpdateModCount();
            UpdateCommandLineBox();
        }

        private void btn_toggleMods_Click(object sender, RoutedEventArgs e)
        {
            List<ModEntry> selected = dg_mods.SelectedItems.Cast<ModEntry>().ToList();
            if (selected.Count == 0) return;

            // If any selected mod is on, turn them all off; otherwise turn them all on
            bool turnOn = !selected.Any(m => m.Active);
            foreach (ModEntry entry in selected) entry.Active = turnOn;

            RefreshModGrid();
            UpdateModCount();
            UpdateCommandLineBox();
        }

        /// <summary>
        /// Reads "928708, 931047" or "928708 Awesome Spyglass" (one per line/comma) into IDs and optional names.
        /// </summary>
        internal static List<(ulong id, string name)> ParseModInput(string text, List<string> invalid)
        {
            var result = new List<(ulong, string)>();

            foreach (string raw in text.Split(new[] { ',', ';', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;

                // Only numbers separated by spaces, e.g. "928708 931047"
                if (Regex.IsMatch(part, @"^[\d\s]+$"))
                {
                    foreach (string idText in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (ulong.TryParse(idText, out ulong onlyId) && onlyId > 0) result.Add((onlyId, string.Empty));
                        else invalid.Add(idText);
                    }
                    continue;
                }

                // An ID followed by a name, e.g. "928708 Awesome Spyglass" or "928708 - Awesome Spyglass"
                Match match = Regex.Match(part, @"^(\d+)\s*[-:|]?\s*(.*)$");
                if (match.Success && ulong.TryParse(match.Groups[1].Value, out ulong id) && id > 0)
                {
                    result.Add((id, match.Groups[2].Value.Trim()));
                }
                else
                {
                    invalid.Add(part);
                }
            }

            return result;
        }

        private void txt_addMod_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                btn_addMod_Click(sender, e);
            }
        }

        private void dg_mods_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            btn_removeMod.IsEnabled = dg_mods.SelectedItems.Count > 0;
            btn_toggleMods.IsEnabled = dg_mods.SelectedItems.Count > 0;
            UpdateOrderButtons();
            btn_openModPage.IsEnabled = dg_mods.SelectedItems.Count == 1;
            btn_removeMod.Content = dg_mods.SelectedItems.Count > 1 ? $"Remove {dg_mods.SelectedItems.Count} Mods" : "Remove Selected";
        }

        private async void btn_lookupModNames_Click(object sender, RoutedEventArgs e)
        {
            dg_mods.CommitEdit();
            List<ModEntry> missing = modEntries.Where(m => string.IsNullOrWhiteSpace(m.Name)).ToList();

            if (missing.Count == 0)
            {
                MessageBox.Show("All mods already have names. You can change a name by double-clicking it.", "Look Up Names");
                return;
            }

            await LookUpNamesAsync(missing, showResult: true);
        }

        private async Task LookUpNamesAsync(List<ModEntry> entries, bool showResult)
        {
            btn_lookupModNames.IsEnabled = false;
            btn_lookupModNames.Content = "Looking up...";

            try
            {
                await ModNameLookup.LookupAsync(entries.Select(m => m.Id), config.Servers);

                int named = 0;
                foreach (ModEntry entry in entries)
                {
                    string name = ASCTGlobalConfig.Instance.GetModDisplayName(entry.Id);
                    if (string.IsNullOrWhiteSpace(entry.Name) && name != string.Empty)
                    {
                        entry.Name = name;
                        named++;
                    }
                }

                RefreshModGrid();

                if (showResult && named < entries.Count)
                {
                    MessageBox.Show(
                        $"Found names for {named} of {entries.Count} mod(s).\n\n" +
                        "Names are found from mods the server has already downloaded (start the server once with the mod), " +
                        "or from CurseForge if you add a free CurseForge API key in ASCT Settings.\n\n" +
                        "You can also type a name yourself by double-clicking the Name column.",
                        "Look Up Names");
                }
            }
            catch (Exception ex)
            {
                if (showResult) MessageBox.Show(ex.Message, "Look Up Names");
            }
            finally
            {
                btn_lookupModNames.IsEnabled = true;
                btn_lookupModNames.Content = "Look Up Names";
            }
        }

        private void btn_openModPage_Click(object sender, RoutedEventArgs e)
        {
            if (dg_mods.SelectedItem is ModEntry entry)
            {
                Process.Start(new ProcessStartInfo($"https://www.curseforge.com/projects/{entry.Id}") { UseShellExecute = true });
            }
        }

        private void UpdateClusterCombo()
        {
            cmbo_clusterKey.Items.Clear();
            cmbo_clusterKey.Items.Add(string.Empty);

            foreach (var item in config.Servers.Select(s => s.ClusterKey).Distinct().Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                cmbo_clusterKey.Items.Add(item);
            }

            cmbo_clusterKey.SelectedItem = targetServer.ClusterKey;

            cmbo_clusterKey.Items.Refresh();
        }

        private void UpdateMapCombo()
        {
            cmbo_Map.Items.Clear();

            foreach (string map in OfficialMaps.AllKnown(config))
            {
                cmbo_Map.Items.Add(map);
            }

            cmbo_Map.SelectedItem = targetServer.Map;

            cmbo_Map.Items.Refresh();
        }

        /// <summary>Checks the game files for official maps; quietly when the window opens, with a message from the button.</summary>
        private async void CheckForMaps(bool quiet)
        {
            btn_findMaps.IsEnabled = false;
            try
            {
                List<string>? found = await OfficialMaps.FindAsync();
                if (found == null)
                {
                    if (!quiet) MessageBox.Show("No installed server files to check yet. Once a server is installed, new official maps are found automatically.", "Check for maps");
                    return;
                }

                List<string> added = OfficialMaps.Remember(found);
                if (added.Count > 0)
                {
                    object? selected = cmbo_Map.SelectedItem;
                    UpdateMapCombo();
                    if (selected != null) cmbo_Map.SelectedItem = selected;
                }

                if (!quiet)
                {
                    MessageBox.Show(added.Count > 0
                            ? $"Found {added.Count} new official map{(added.Count == 1 ? "" : "s")}:\n\n{string.Join("\n", added)}\n\nThey're now in the Map list."
                            : $"No new maps. Your game files have {found.Count} official maps, and they're all in the list.\n\nNew maps show up here after a server update.",
                        "Check for maps");
                }
            }
            catch (Exception ex)
            {
                if (!quiet) MessageBox.Show($"Couldn't check the game files: {ex.Message}", "Check for maps");
            }
            finally
            {
                btn_findMaps.IsEnabled = true;
            }
        }

        private void btn_findMaps_Click(object sender, RoutedEventArgs e) => CheckForMaps(quiet: false);

        private void btn_save_Click(object sender, RoutedEventArgs e)
        {
            string? settingsError = ValidatePortAndSlots() ?? ValidateRestartAndRconSettings() ?? (Embedded ? null : ValidateDynamicRates());
            if (settingsError != null)
            {
                MessageBox.Show(settingsError, "Check your settings");
                return;
            }

            // A folder Windows can't create (e.g. "*" in the name) makes installing the server fail.
            // Only checked when it's new, changed or not there yet, so an existing server that works is never blocked.
            txt_gameDir.Text = txt_gameDir.Text.Trim();
            if (newServer || !string.Equals(txt_gameDir.Text, targetServer.GameDirectory, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(txt_gameDir.Text))
            {
                string? pathProblem = PathSafety.CheckFolderPath(txt_gameDir.Text);
                if (pathProblem != null)
                {
                    MessageBox.Show(pathProblem, "Install folder");
                    return;
                }
            }

            if (config.Servers.Any(s => s.ID != targetServer.ID && s.GameDirectory.Equals(txt_gameDir.Text, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("Another server is already using this directory. ASCT does not support this.");
                return;
            }

            if (txt_gameDir.Text != targetServer.GameDirectory && Directory.Exists(targetServer.GameDirectory))
            {
                var result = MessageBox.Show($"Changing the directory will not move the existing files in {Environment.NewLine}{targetServer.GameDirectory}{Environment.NewLine}Are you sure you wish to continue?", "Are you sure?", MessageBoxButton.YesNo);
                if (result == MessageBoxResult.No)
                {
                    return;
                }
            }

            if (chk_useMultiHome.IsChecked.Value == true)
            {
                bool ipKnown = false;
                string desiredIP = txt_multiHomeIPaddress.Text.Trim();

                foreach (NetworkInterface netInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    IPInterfaceProperties iPInterfaceProperties = netInterface.GetIPProperties();

                    foreach (UnicastIPAddressInformation addr in iPInterfaceProperties.UnicastAddresses)
                    {
                        if (desiredIP.Equals(addr.Address.ToString())) { ipKnown = true; break; }
                    }

                    if (ipKnown) { break; }
                }

                if (!ipKnown)
                {
                    var result = MessageBox.Show($"The IP address you have entered is not configured on any interface on this machine: {Environment.NewLine}{desiredIP}{Environment.NewLine}The ARK server may fail to start, or may not work as expected.{Environment.NewLine}Are you sure you wish to continue?", "Are you sure?", MessageBoxButton.YesNo);
                    if (result == MessageBoxResult.No)
                    {
                        return;
                    }
                }
            }

            dg_extraArgs.CommitEdit(DataGridEditingUnit.Row, true);
            string previousLaunchArgs = targetServer.LaunchArguments;
            bool liveRatesWereOn = targetServer.DynamicConfigEnabled;
            string previousLiveRates = DynamicConfigServer.BuildIni(targetServer);
            string previousGameDirectory = targetServer.GameDirectory;

            UpdateServerObject(ref targetServer);

            // Remember mod names (shared by all servers)
            if (ManagesModsAndBattleye)
            {
                dg_mods.CommitEdit();
                foreach (ModEntry mod in modEntries)
                {
                    if (!string.IsNullOrWhiteSpace(mod.Name)) config.ModNames[mod.Id] = mod.Name.Trim();
                }
            }

            if (!newServer && targetServer.IsRunning && previousLaunchArgs != targetServer.LaunchArguments)
            {
                MessageBox.Show("Some changes (like RCON or the admin password) only take effect after the server is restarted.", "Restart needed");
            }

            if (newServer)
            {
                config.Servers.Add(targetServer);
            }

            config.Save();
            DiscordBot.RefreshCommands(); // keep the bot's server list in sync

            // Moved to another folder: its firewall rule has to follow the new ArkAscendedServer.exe
            if (!newServer && !string.Equals(previousGameDirectory, targetServer.GameDirectory, StringComparison.OrdinalIgnoreCase))
            {
                ServerFirewall.FolderChanged(targetServer, previousGameDirectory);
            }

            // Live rates: make sure ASCT is serving them, and push changed rates to a running server straight away
            if (targetServer.DynamicConfigEnabled)
            {
                DynamicConfigServer.EnsureStarted();
                if (!newServer && liveRatesWereOn && targetServer.IsRunning && previousLiveRates != DynamicConfigServer.BuildIni(targetServer))
                {
                    _ = DynamicConfigServer.ApplyNowAsync(targetServer);
                }
            }

            ASCTTools.FindAndUpdateListWindow(); // name/cluster in the sidebar
            if (newServer) NewServerCreated?.Invoke(targetServer.ID);
            else EmbeddedSaved?.Invoke();
        }

        // ---------------- Timed backups ----------------

        private const string CustomLabel = "Custom…";

        private void LoadTimedBackup(ASCTServerConfig server)
        {
            cmbo_timedBackup.Items.Clear();
            foreach (var preset in BackupPolicy.Presets) cmbo_timedBackup.Items.Add(preset.label);
            cmbo_timedBackup.Items.Add(CustomLabel);

            int index = Array.FindIndex(BackupPolicy.Presets, p => p.minutes == server.TimedBackupMinutes);
            if (index >= 0)
            {
                cmbo_timedBackup.SelectedIndex = index;
            }
            else
            {
                cmbo_timedBackup.SelectedItem = CustomLabel;
                txt_timedCustom.Text = server.TimedBackupMinutes % 60 == 0 ? $"{server.TimedBackupMinutes / 60}h" : $"{server.TimedBackupMinutes}m";
            }
            chk_timedWindow.IsChecked = server.TimedBackupWindow;
            txt_timedFrom.Text = server.TimedBackupFrom;
            txt_timedTo.Text = server.TimedBackupTo;
            chk_timedOnlyIfPlayed.IsChecked = server.TimedBackupOnlyIfPlayed;
            UpdateTimedBackupControls();
        }

        /// <summary>Minutes from the preset or the custom box; 0 when off. A custom value that can't be read keeps the saved one.</summary>
        private int SelectedTimedBackupMinutes()
        {
            if (cmbo_timedBackup.SelectedItem as string == CustomLabel)
            {
                return BackupPolicy.TryParseInterval(txt_timedCustom.Text, out int minutes) ? minutes : targetServer.TimedBackupMinutes;
            }
            int index = cmbo_timedBackup.SelectedIndex;
            return index >= 0 && index < BackupPolicy.Presets.Length ? BackupPolicy.Presets[index].minutes : 0;
        }

        private void UpdateTimedBackupControls()
        {
            if (pnl_timedCustom == null || pnl_timedOptions == null) return;
            bool custom = cmbo_timedBackup.SelectedItem as string == CustomLabel;
            bool off = !custom && cmbo_timedBackup.SelectedIndex == 0;
            pnl_timedCustom.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            pnl_timedOptions.IsEnabled = !off;
            txt_timedFrom.IsEnabled = txt_timedTo.IsEnabled = !off && chk_timedWindow.IsChecked == true;

            if (custom)
            {
                lbl_timedCustom.Text = string.IsNullOrWhiteSpace(txt_timedCustom.Text) ? "e.g. 45m or 4h"
                    : BackupPolicy.TryParseInterval(txt_timedCustom.Text, out int minutes) ? BackupPolicy.DescribeInterval(minutes).Replace("Every ", "= every ")
                    : "⚠ use e.g. 45m, 1.5h or 4h (10 min or more)";
            }
        }

        private void cmbo_timedBackup_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateTimedBackupControls();
        private void txt_timedCustom_TextChanged(object sender, TextChangedEventArgs e) => UpdateTimedBackupControls();
        private void chk_timedWindow_Click(object sender, RoutedEventArgs e) => UpdateTimedBackupControls();

        private void UpdateServerObject(ref ASCTServerConfig serv)
        {
            if (!ValidateGamePortString(txt_gamePort.Text) || !ValidateSlotString(txt_slots.Text))
            {
                return;
            }

            serv.Name = txt_serverName.Text;
            serv.GameDirectory = txt_gameDir.Text;
            serv.ClusterKey = cmbo_clusterKey.Visibility == Visibility.Visible ? (string)cmbo_clusterKey.SelectedItem : txt_newClusterID.Text.Trim();
            serv.Map = cmbo_Map.Visibility == Visibility.Visible ? (string)cmbo_Map.SelectedItem : txt_customMap.Text.Trim();
            serv.useCustomLaunchArgs = chkbx_overrideCommandline.IsChecked.Value;
            serv.GamePort = ushort.Parse(txt_gamePort.Text);
            serv.Slots = ushort.Parse(txt_slots.Text);
            if (ManagesModsAndBattleye)
            {
                serv.modIDs = new HashSet<ulong>(modEntries.Select(m => m.Id));
                serv.disabledModIDs = new HashSet<ulong>(modEntries.Where(m => !m.Active).Select(m => m.Id));
            }
            else
            {
                // Managed on the server page's Mods tab: keep whatever is saved there now
                serv.modIDs = new HashSet<ulong>(targetServer.modIDs);
                serv.disabledModIDs = new HashSet<ulong>(targetServer.disabledModIDs);
            }
            var platforms = PlatformBoxes().Where(p => p.box.IsChecked == true).Select(p => p.code).ToList();
            serv.ServerPlatforms = platforms.Count == ASCTServerConfig.AllPlatforms.Length ? null : platforms;
            serv.NoBattleye = ManagesModsAndBattleye ? chk_noBattleye.IsChecked.Value : targetServer.NoBattleye; // else set in Game Settings
            serv.UseMultihome = chk_useMultiHome.IsChecked.Value;
            serv.IPAddress = txt_multiHomeIPaddress.Text.Trim();
            if (chkbx_overrideCommandline.IsChecked.Value) serv.customLaunchArgs = txt_commandLine.Text.Trim();
            serv.ActiveEvent = txt_activeEvent.Text.Trim();
            serv.StartAutomatically = chk_automaticStart.IsChecked.Value;
            serv.RconEnabled = chk_rconEnabled.IsChecked.Value;
            serv.RconPort = ushort.TryParse(txt_rconPort.Text.Trim(), out ushort rconPort) ? rconPort : (ushort)0;
            serv.AdminPassword = Embedded ? targetServer.AdminPassword : txt_adminPassword.Text.Trim();
            serv.ScheduledRestartEnabled = chk_dailyRestart.IsChecked.Value;
            serv.ScheduledRestartTime = txt_restartTime.Text.Trim();
            if (ushort.TryParse(txt_restartWarning.Text.Trim(), out ushort warningMinutes))
            {
                serv.RestartWarningMinutes = (ushort)Math.Clamp((int)warningMinutes, 1, 60);
            }
            serv.UpdateOnScheduledRestart = chk_updateOnRestart.IsChecked.Value;
            serv.AutoRestartOnCrash = chk_autoRestartCrash.IsChecked.Value;
            if (Embedded)
            {
                // Changed on the Backups page and in Game Settings: keep whatever is saved there now
                serv.TimedBackupMinutes = targetServer.TimedBackupMinutes;
                serv.TimedBackupWindow = targetServer.TimedBackupWindow;
                serv.TimedBackupFrom = targetServer.TimedBackupFrom;
                serv.TimedBackupTo = targetServer.TimedBackupTo;
                serv.TimedBackupOnlyIfPlayed = targetServer.TimedBackupOnlyIfPlayed;
                serv.DynamicConfigEnabled = targetServer.DynamicConfigEnabled;
                serv.DynamicConfigValues = targetServer.DynamicConfigValues;
            }
            else
            {
            serv.TimedBackupMinutes = SelectedTimedBackupMinutes();
            serv.TimedBackupWindow = chk_timedWindow.IsChecked == true;
            if (ASCTServerConfig.TryParseRestartTime(txt_timedFrom.Text.Trim(), out TimeSpan timedFrom)) serv.TimedBackupFrom = timedFrom.ToString(@"hh\:mm");
            if (ASCTServerConfig.TryParseRestartTime(txt_timedTo.Text.Trim(), out TimeSpan timedTo)) serv.TimedBackupTo = timedTo.ToString(@"hh\:mm");
            serv.TimedBackupOnlyIfPlayed = chk_timedOnlyIfPlayed.IsChecked == true;
            serv.DynamicConfigEnabled = chk_dynamicConfig.IsChecked == true;
            var liveRates = new Dictionary<string, string>();
            foreach (var (key, box) in dynamicRateBoxes)
            {
                if (DynamicConfigServer.TryNormalize(box.Text, out string normalized) && normalized.Length > 0) liveRates[key] = normalized;
            }
            serv.DynamicConfigValues = liveRates;
            }
            serv.ExtraLaunchArgs = extraArgRows
                .Where(r => !string.IsNullOrWhiteSpace(r.Arg))
                .Select(r => new LaunchArgEntry { Arg = r.Arg.Trim(), Enabled = r.Enabled })
                .ToList();
        }

        private string? ValidatePortAndSlots()
        {
            if (!ValidateGamePortString(txt_gamePort.Text) || txt_gamePort.Text.Trim('0').Length == 0) return "The game port must be a number between 1 and 65535 (usually 7777).";
            if (!ValidateSlotString(txt_slots.Text) || txt_slots.Text.Trim('0').Length == 0) return "Max players must be a number, 1 or more.";
            if (newServer && string.IsNullOrWhiteSpace(txt_serverName.Text)) return "Give the server a name.";
            string map = cmbo_Map.Visibility == Visibility.Visible ? cmbo_Map.SelectedItem as string ?? "" : txt_customMap.Text;
            return string.IsNullOrWhiteSpace(map) ? "Pick a map, or type one with New Map..." : null;
        }

        /// <summary>
        /// Checks the RCON and restart settings. Returns an error message, or null if everything is fine.
        /// </summary>
        private string? ValidateRestartAndRconSettings()
        {
            string port = txt_rconPort.Text.Trim();
            if (port != string.Empty && (!ushort.TryParse(port, out ushort p) || p == 0))
            {
                return "The RCON port must be a number between 1 and 65535, or blank to pick one automatically.";
            }

            string password = Embedded ? "" : txt_adminPassword.Text.Trim();
            if (password.IndexOfAny(new[] { ' ', '?', '"', '=' }) >= 0)
            {
                return "The admin password can't contain spaces or the characters ? \" =";
            }

            if (chk_dailyRestart.IsChecked.Value)
            {
                if (!ASCTServerConfig.TryParseRestartTime(txt_restartTime.Text, out _))
                {
                    return "The daily restart time isn't valid. Use a time like 03:00 or 3:00 AM.";
                }

                if (!ushort.TryParse(txt_restartWarning.Text.Trim(), out ushort minutes) || minutes < 1 || minutes > 60)
                {
                    return "The restart warning must be between 1 and 60 minutes.";
                }

                if (!chk_rconEnabled.IsChecked.Value)
                {
                    return "Daily restart needs RCON turned on so it can warn players and save the world.";
                }
            }

            return null;
        }

        private void btn_newCluster_Click(object sender, RoutedEventArgs e)
        {
            cmbo_clusterKey.Visibility = cmbo_clusterKey.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            txt_newClusterID.Visibility = txt_newClusterID.Visibility == Visibility.Collapsed ? Visibility.Visible : Visibility.Collapsed;
            btn_newCluster.Content = cmbo_clusterKey.Visibility == Visibility.Visible ? "New Cluster..." : "Existing Cluster...";
            UpdateClusterCombo();
        }

        private void btn_newMap_Click(object sender, RoutedEventArgs e)
        {
            cmbo_Map.Visibility = cmbo_Map.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            txt_customMap.Visibility = txt_customMap.Visibility == Visibility.Collapsed ? Visibility.Visible : Visibility.Collapsed;
            btn_newMap.Content = cmbo_Map.Visibility == Visibility.Visible ? "New Map..." : "Existing Map...";
            UpdateClusterCombo();
        }

        ASCTServerConfig copyObject = null;

        private void UpdateCommandLineBox()
        {
            if (!chkbx_overrideCommandline.IsChecked.Value && windowReady && targetServer != null)
            {
                if (copyObject == null) copyObject = new ASCTServerConfig(targetServer.ID, targetServer.GamePort);

                UpdateServerObject(ref copyObject);

                txt_commandLine.Text = copyObject.LaunchArguments;
            }
        }

        private void TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateCommandLineBox();
        }

        // ---------------- Install folder follows the server name ----------------

        private bool gameDirFollowsName;
        private bool settingGameDirFromName;

        /// <summary>The folder a server with this name gets: the same parent folder as now, named after the server.</summary>
        private string FolderForName(string name)
        {
            string parent = Path.GetDirectoryName(targetServer.GameDirectory) is string p && p.Length > 0 ? p : config.ServersInstallationPath;
            return Path.Combine(parent, PathSafety.SafeFolderName(name, $"ASA Server {targetServer.ID}"));
        }

        private void txt_serverName_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (gameDirFollowsName && txt_gameDir != null)
            {
                settingGameDirFromName = true;
                try { txt_gameDir.Text = FolderForName(txt_serverName.Text); }
                finally { settingGameDirFromName = false; }
            }
            UpdateCommandLineBox();
        }

        private void txt_gameDir_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Typing in the folder box yourself stops it following the name (until Configure is opened again)
            if (!settingGameDirFromName && gameDirFollowsName && txt_gameDir.IsKeyboardFocusWithin)
            {
                gameDirFollowsName = false;
                lbl_gameDirFollows.Visibility = Visibility.Collapsed;
            }
            ShowGameDirProblem();
            UpdateCommandLineBox();
        }

        private void ShowGameDirProblem()
        {
            if (lbl_invalidGameDir == null || txt_gameDir == null || targetServer == null) return;
            string path = txt_gameDir.Text.Trim();
            bool check = newServer || !string.Equals(path, targetServer.GameDirectory, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(path);
            string? problem = check ? PathSafety.CheckFolderPath(path) : null;
            lbl_invalidGameDir.Text = problem ?? string.Empty;
            lbl_invalidGameDir.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void comboSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCommandLineBox();
        }

        private void chkbx_overrideCommandline_Click(object sender, RoutedEventArgs e)
        {
            txt_commandLine.IsEnabled = chkbx_overrideCommandline.IsChecked.Value;

            UpdateCommandLineBox();
        }

        Regex numberRegex = new Regex("^[0-9]+$", RegexOptions.Compiled);
        private bool ValidateGamePortString(string portString)
        {
            bool valid = ushort.TryParse(portString, out _) && numberRegex.Match(portString).Success;

            lbl_invalidPort.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;

            return valid;
        }

        private bool ValidateSlotString(string slotString) 
        {
            bool valid = ushort.TryParse(slotString, out _) && numberRegex.Match(slotString).Success;

            lbl_invalidSlots.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;

            return valid;
        }

        private void txt_gamePort_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !ValidateGamePortString(((TextBox)sender).Text + e.Text);
        }

        private void txt_slot_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !ValidateSlotString(((TextBox)sender).Text + e.Text);
        }

        private void btn_browse_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.InitialDirectory = txt_gameDir.Text;

                System.Windows.Forms.DialogResult result = dialog.ShowDialog();

                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    gameDirFollowsName = false;
                    lbl_gameDirFollows.Visibility = Visibility.Collapsed;
                    txt_gameDir.Text = dialog.SelectedPath;
                }
            }
        }

        private async void btn_addMod_Click(object sender, RoutedEventArgs e)
        {
            var invalid = new List<string>();
            List<(ulong id, string name)> parsed = ParseModInput(txt_addMod.Text, invalid);

            var needNames = new List<ModEntry>();
            foreach (var (id, name) in parsed)
            {
                ModEntry? existing = modEntries.FirstOrDefault(m => m.Id == id);
                if (existing == null)
                {
                    existing = new ModEntry { Id = id, Name = name != string.Empty ? name : ASCTGlobalConfig.Instance.GetModDisplayName(id) };
                    modEntries.Add(existing);
                }
                else if (name != string.Empty)
                {
                    existing.Name = name;
                }

                if (string.IsNullOrWhiteSpace(existing.Name)) needNames.Add(existing);
            }

            RenumberMods();
            UpdateModCount();

            if (invalid.Count > 0)
            {
                MessageBox.Show("These aren't valid CurseForge mod IDs and were skipped:\n\n" + string.Join("\n", invalid.Take(10)), "Add Mods");
                txt_addMod.Text = string.Join(", ", invalid);
            }
            else
            {
                txt_addMod.Clear();
            }

            UpdateCommandLineBox();

            if (needNames.Count > 0)
            {
                await LookUpNamesAsync(needNames, showResult: false);
            }
        }

        private void btn_removeMod_Click(object sender, RoutedEventArgs e)
        {
            foreach (ModEntry entry in dg_mods.SelectedItems.Cast<ModEntry>().ToList())
            {
                modEntries.Remove(entry);
            }

            RenumberMods();
            UpdateModCount();
            UpdateCommandLineBox();
        }

        private (CheckBox box, string code)[] PlatformBoxes() => new[]
        {
            (chk_platPC, "PC"), (chk_platWINGDK, "WINGDK"), (chk_platXSX, "XSX"), (chk_platPS5, "PS5")
        };

        private void chk_platform_Click(object sender, RoutedEventArgs e)
        {
            // At least one platform has to be allowed
            if (PlatformBoxes().All(p => p.box.IsChecked != true) && sender is CheckBox box)
            {
                box.IsChecked = true;
                MessageBox.Show("At least one platform has to be able to join.", "Who can join", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            TextChanged(sender, null);
        }

        private void chk_crossplay_Checked(object sender, RoutedEventArgs e)
        {
            UpdateCommandLineBox();
            lbl_allowAutoLaunchDisabled.Visibility = (chk_automaticStart.IsChecked.Value == true && ASCTGlobalConfig.Instance.AllowAutomaticStart == false) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void chk_useMultiHome_Checked(object sender, RoutedEventArgs e)
        {
            txt_multiHomeIPaddress.IsEnabled = chk_useMultiHome.IsChecked.Value;
            UpdateCommandLineBox();
        }
    }
}
