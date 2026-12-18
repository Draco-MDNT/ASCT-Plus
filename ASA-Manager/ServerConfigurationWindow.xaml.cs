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
        public ServerConfigurationWindow(int? targetServerID = null)
        {

            if (targetServerID == null)
            {
                newServer = true;
                targetServer = new ASCTServerConfig(config.NextAvailableID(), config.NextAvailablePort());
                targetServer.GameDirectory = Path.Combine(config.ServersInstallationPath, targetServer.Name);
            }
            else
            {
                targetServer = config.Servers.First(s => s.ID == targetServerID.Value);
            }

            InitializeComponent();

            txt_serverName.Text = targetServer.Name;
            txt_gameDir.Text = targetServer.GameDirectory;
            chkbx_overrideCommandline.IsChecked = targetServer.useCustomLaunchArgs;
            txt_commandLine.IsEnabled = targetServer.useCustomLaunchArgs;
            txt_commandLine.Text = targetServer.LaunchArguments;
            ValidateGamePortString(txt_gamePort.Text = targetServer.GamePort.ToString());
            ValidateSlotString(txt_slots.Text = targetServer.Slots.ToString());
            foreach (var (box, code) in PlatformBoxes())
                box.IsChecked = targetServer.AllPlatformsAllowed || targetServer.ServerPlatforms!.Contains(code, StringComparer.OrdinalIgnoreCase);
            chk_noBattleye.IsChecked = targetServer.NoBattleye;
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

            UpdateClusterCombo();
            UpdateMapCombo();
            CheckForMaps(quiet: true);
            UpdateCommandLineBox();
            UpdateModList();

            windowReady = true;
        }

        /// <summary>Opens the tab whose header starts with the given text (e.g. "Mods").</summary>
        public void SelectTab(string header)
        {
            foreach (TabItem tab in tabs_config.Items.OfType<TabItem>())
            {
                if ((tab.Header as string ?? string.Empty).StartsWith(header, StringComparison.OrdinalIgnoreCase))
                {
                    tabs_config.SelectedItem = tab;
                    return;
                }
            }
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
            if (!IsLoaded) return;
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
            string? settingsError = ValidateRestartAndRconSettings();
            if (settingsError != null)
            {
                MessageBox.Show(settingsError, "Check your settings");
                return;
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

            string previousLaunchArgs = targetServer.LaunchArguments;

            UpdateServerObject(ref targetServer);

            // Remember mod names (shared by all servers)
            dg_mods.CommitEdit();
            foreach (ModEntry mod in modEntries)
            {
                if (!string.IsNullOrWhiteSpace(mod.Name)) config.ModNames[mod.Id] = mod.Name.Trim();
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

            if (newServer)
            {
                ASCTTools.FindOrCreateServerUpdaterWindow(targetServer.ID);
                Close();
            }
            else
            {
                ASCTTools.FindOrCreateServerWindow(targetServer.ID);
                Close();
            }
        }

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
            serv.modIDs = new HashSet<ulong>(modEntries.Select(m => m.Id));
            serv.disabledModIDs = new HashSet<ulong>(modEntries.Where(m => !m.Active).Select(m => m.Id));
            var platforms = PlatformBoxes().Where(p => p.box.IsChecked == true).Select(p => p.code).ToList();
            serv.ServerPlatforms = platforms.Count == ASCTServerConfig.AllPlatforms.Length ? null : platforms;
            serv.NoBattleye = chk_noBattleye.IsChecked.Value;
            serv.UseMultihome = chk_useMultiHome.IsChecked.Value;
            serv.IPAddress = txt_multiHomeIPaddress.Text.Trim();
            if (chkbx_overrideCommandline.IsChecked.Value) serv.customLaunchArgs = txt_commandLine.Text.Trim();
            serv.ActiveEvent = txt_activeEvent.Text.Trim();
            serv.StartAutomatically = chk_automaticStart.IsChecked.Value;
            serv.RconEnabled = chk_rconEnabled.IsChecked.Value;
            serv.RconPort = ushort.TryParse(txt_rconPort.Text.Trim(), out ushort rconPort) ? rconPort : (ushort)0;
            serv.AdminPassword = txt_adminPassword.Text.Trim();
            serv.ScheduledRestartEnabled = chk_dailyRestart.IsChecked.Value;
            serv.ScheduledRestartTime = txt_restartTime.Text.Trim();
            if (ushort.TryParse(txt_restartWarning.Text.Trim(), out ushort warningMinutes))
            {
                serv.RestartWarningMinutes = (ushort)Math.Clamp((int)warningMinutes, 1, 60);
            }
            serv.UpdateOnScheduledRestart = chk_updateOnRestart.IsChecked.Value;
            serv.AutoRestartOnCrash = chk_autoRestartCrash.IsChecked.Value;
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

            string password = txt_adminPassword.Text.Trim();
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
