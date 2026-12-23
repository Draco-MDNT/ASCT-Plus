using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Friendly editor for the most common ARK server settings (rates, breeding, server name, PvE...).
    /// Only settings the user changes are written; everything else in the ini files is left alone.
    /// </summary>
    public partial class GameSettingsView : UserControl
    {
        private enum SettingKind { Number, Toggle, Text }
        private enum IniTarget { GameUserSettings, GameIni, Launch }  // Launch = a start-up option kept in ASCT+, not in an .ini

        private sealed class SettingDef
        {
            public IniTarget File;
            public string Section = "";
            public string Key = "";
            public string Label = "";
            public SettingKind Kind;
            public double Min, Max;
            public string Default = "";
            public string Help = "";
            public string? OffText, OnText;     // a toggle with these is shown as a list of two named choices
        }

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

        private readonly List<(Border card, string title)> cards = new List<(Border, string)>();

        // When the files were last written at load time, to notice files edited, deleted or recreated later
        private DateTime gusStamp, gameStamp;
        private bool building;

        private static DateTime Stamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

        private bool FilesChangedOnDisk => Stamp(Server.GUSConfigPath) != gusStamp || Stamp(GameIniPath) != gameStamp;

        private bool HasUnsavedChanges => rows.Any(r => r.Dirty);

        private const string ServerSettings = "ServerSettings";
        private const string GameMode = "/script/shootergame.shootergamemode";

        private static SettingDef Num(IniTarget file, string section, string key, string label, double min, double max, string def, string help) =>
            new SettingDef { File = file, Section = section, Key = key, Label = label, Kind = SettingKind.Number, Min = min, Max = max, Default = def, Help = help };

        private static SettingDef Bool(string key, string label, bool def, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = ServerSettings, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help };

        /// <summary>A True/False setting shown as two named choices, for when a checkbox isn't clear.</summary>
        private static SettingDef Choice(string key, string label, string offText, string onText, bool def, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = ServerSettings, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help, OffText = offText, OnText = onText };

        private static SettingDef GBool(string key, string label, bool def, string help) =>
            new SettingDef { File = IniTarget.GameIni, Section = GameMode, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help };

        private static SettingDef Launch(string key, string label, string help) =>
            new SettingDef { File = IniTarget.Launch, Key = key, Label = label, Kind = SettingKind.Toggle, Default = "False", Help = help };

        private static SettingDef GUS(string key, string label, double min, double max, string def, string help) =>
            Num(IniTarget.GameUserSettings, ServerSettings, key, label, min, max, def, help);

        private static SettingDef GNum(string key, string label, double min, double max, string def, string help) =>
            Num(IniTarget.GameIni, GameMode, key, label, min, max, def, help);

        private string? ReadValue(SettingDef d, IniFile g, IniFile game) => d.File switch
        {
            IniTarget.GameIni => game.Get(d.Section, d.Key),
            IniTarget.Launch => d.Key == "EnableIdlePlayerKick" ? (Server.EnableIdlePlayerKick ? "True" : "False") : null,
            _ => g.Get(d.Section, d.Key)
        };

        private static SettingDef Text(string section, string key, string label, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = section, Key = key, Label = label, Kind = SettingKind.Text, Help = help };

        private static readonly (string title, SettingDef[] settings)[] Groups =
        {
            ("Server", new[]
            {
                Text("SessionSettings", "SessionName", "Server name", "The name shown in the server list."),
                Choice("ServerPVE", "Game mode (PvP or PvE)", "PvP - players can fight each other", "PvE - players can't damage each other", false,
                    "PvP: players can damage and raid each other. PvE: they can't. Settings marked (PvE) on this page only matter in PvE."),
                Text(ServerSettings, "ServerPassword", "Join password", "Players need this to join. Leave blank for no password."),
                Text(ServerSettings, "ServerAdminPassword", "Admin password", "Lets you use admin commands in game: open the console and type enablecheats <password>. ASCT+ also uses it to show players and run commands."),
                Bool("AdminLogging", "Log admin commands to chat", false, "Everyone sees in chat when an admin uses a command."),
                Text("MessageOfTheDay", "Message", "Message of the day", "Shown to players when they join."),
                Num(IniTarget.GameUserSettings, "MessageOfTheDay", "Duration", "Message of the day duration (seconds)", 5, 120, "20", "How long the message of the day stays on screen."),
                Bool("AllowThirdPersonPlayer", "Allow third-person view", true, "Lets players switch to third person."),
                Bool("ServerCrosshair", "Show crosshair", true, "Shows the aiming crosshair."),
                Bool("ShowMapPlayerLocation", "Show your own location on the map", true, "Players can see where they are on the map."),
                Bool("AllowFlyerCarryPvE", "Flyers can pick up dinos (PvE)", false, "Lets flying dinos carry other creatures on PvE servers."),
                Bool("alwaysNotifyPlayerJoined", "Announce when players join", false, "Shows a message when someone joins."),
                Bool("alwaysNotifyPlayerLeft", "Announce when players leave", false, "Shows a message when someone leaves."),
            }),
            ("Rates", new[]
            {
                Num(IniTarget.GameUserSettings, ServerSettings, "XPMultiplier", "XP", 0.1, 20, "1", "How fast players and dinos gain experience. 2 = double XP."),
                Num(IniTarget.GameUserSettings, ServerSettings, "TamingSpeedMultiplier", "Taming speed", 0.1, 50, "1", "How fast dinos tame. 3 = three times faster."),
                Num(IniTarget.GameUserSettings, ServerSettings, "HarvestAmountMultiplier", "Harvest amount", 0.1, 20, "1", "How many resources you get per hit."),
                Num(IniTarget.GameUserSettings, ServerSettings, "ResourcesRespawnPeriodMultiplier", "Resource respawn time", 0.1, 5, "1", "Lower = trees, rocks and bushes grow back faster."),
                Num(IniTarget.GameUserSettings, ServerSettings, "OverrideOfficialDifficulty", "Difficulty (max wild level ÷ 30)", 1, 10, "5", "5 = wild dinos up to level 150. 10 = up to level 300."),
                Num(IniTarget.GameUserSettings, ServerSettings, "DayCycleSpeedScale", "Day/night cycle speed", 0.1, 5, "1", "Higher = days and nights pass faster."),
                Num(IniTarget.GameUserSettings, ServerSettings, "NightTimeSpeedScale", "Night speed", 0.1, 5, "1", "Higher = nights pass faster than days."),
                Num(IniTarget.GameUserSettings, ServerSettings, "PlayerCharacterFoodDrainMultiplier", "Player hunger", 0.1, 5, "1", "Lower = players get hungry more slowly."),
                Num(IniTarget.GameUserSettings, ServerSettings, "PlayerCharacterWaterDrainMultiplier", "Player thirst", 0.1, 5, "1", "Lower = players get thirsty more slowly."),
                Num(IniTarget.GameUserSettings, ServerSettings, "DinoCharacterFoodDrainMultiplier", "Dino hunger", 0.1, 5, "1", "Lower = tamed dinos get hungry more slowly."),
            }),
            ("Building", new[]
            {
                Bool("DisableStructureDecayPvE", "Structures don't decay (PvE)", false, "Buildings are never auto-destroyed when their owners stop playing."),
                Bool("AllowCaveBuildingPvE", "Allow building in caves (PvE)", false, "Lets players build inside caves on PvE servers."),
                Bool("PvEAllowStructuresAtSupplyDrops", "Allow building near supply drops (PvE)", false, "Lets players build next to supply drop locations."),
                GUS("TheMaxStructuresInRange", "Max structures in an area", 1000, 50000, "10500", "How many structures can be placed close together."),
                GUS("StructureResistanceMultiplier", "Structure damage taken", 0.1, 5, "1", "Lower = buildings take less damage. 0.5 = half damage."),
            }),
            ("Dinos & taming", new[]
            {
                GUS("MaxTamedDinos", "Max tamed dinos on the server", 100, 20000, "5000", "The most tamed dinos the whole server can have."),
                GNum("MaxPersonalTamedDinos", "Max tamed dinos per tribe (0 = no limit)", 0, 2000, "0", "The most tamed dinos one tribe can have. 0 means no limit."),
                Bool("DisableDinoDecayPvE", "Tamed dinos don't decay (PvE)", false, "Tamed dinos are never auto-claimable when their owners stop playing."),
                GBool("bAllowAnyoneBabyImprintCuddle", "Anyone can imprint babies", false, "Any tribe member can cuddle a baby, not just the one who raised it."),
                GUS("DinoDamageMultiplier", "Dino damage dealt", 0.1, 10, "1", "Higher = dinos hit harder."),
                GBool("bAllowSpeedLeveling", "Allow speed leveling (ground dinos)", false, "Lets players put points into movement speed for dinos."),
                GBool("bAllowFlyerSpeedLeveling", "Allow speed leveling (flyers)", false, "Lets players put points into movement speed for flying dinos."),
                Bool("AllowFlyingStaminaRecovery", "Flyers get stamina back while flying", false, "Flying dinos regain stamina while a player is riding them in the air."),
            }),
            ("Players", new[]
            {
                GUS("PlayerDamageMultiplier", "Player damage dealt", 0.1, 10, "1", "Higher = players hit harder."),
                GUS("PlayerCharacterStaminaDrainMultiplier", "Player stamina drain", 0.1, 5, "1", "Lower = players get tired more slowly."),
                Launch("EnableIdlePlayerKick", "Kick idle players", "Kicks players who don't move for the time below. Applies the next time the server starts."),
                GUS("KickIdlePlayersPeriod", "Idle time before kick (seconds)", 300, 86400, "3600", "3600 = one hour. Only used when Kick idle players is on."),
                GBool("bDisableFriendlyFire", "Turn off friendly fire", false, "Tribe members can't hurt each other."),
                Bool("ShowFloatingDamageText", "Show damage numbers", false, "Shows floating numbers for the damage you deal."),
                Bool("AllowHitMarkers", "Show hit markers", true, "Shows a marker when your shots hit."),
            }),
            ("Items & world", new[]
            {
                GUS("ItemStackSizeMultiplier", "Item stack size", 1, 100, "1", "How many of an item fit in one stack. 10 = ten times as many."),
                GNum("GlobalSpoilingTimeMultiplier", "Spoil time", 0.1, 20, "1", "Higher = food and other items take longer to spoil."),
                GNum("CropGrowthSpeedMultiplier", "Crop growth speed", 0.1, 20, "1", "Higher = crops grow faster."),
                GNum("FuelConsumptionIntervalMultiplier", "Fuel lasts", 0.1, 20, "1", "Higher = fuel lasts longer in generators, campfires and forges."),
                GNum("SupplyCrateLootQualityMultiplier", "Supply crate loot quality", 1, 5, "1", "Higher = better items in supply drops."),
                GUS("AutoSavePeriodMinutes", "Auto-save every (minutes)", 5, 60, "15", "How often the server saves the world on its own."),
                Bool("DisableWeatherFog", "Turn off fog", false, "Removes fog from the weather."),
            }),
            ("Cluster transfers", new[]
            {
                Bool("PreventUploadSurvivors", "Block uploading survivors", false, "Players can't upload their character to move to another server."),
                Bool("PreventDownloadSurvivors", "Block downloading survivors", false, "Players can't bring a character in from another server."),
                Bool("PreventUploadDinos", "Block uploading dinos", false, "Players can't upload dinos."),
                Bool("PreventDownloadDinos", "Block downloading dinos", false, "Players can't bring dinos in from another server."),
                Bool("PreventUploadItems", "Block uploading items", false, "Players can't upload items."),
                Bool("PreventDownloadItems", "Block downloading items", false, "Players can't bring items in from another server."),
            }),
            ("Breeding", new[]
            {
                Num(IniTarget.GameIni, GameMode, "MatingIntervalMultiplier", "Time between matings", 0.01, 5, "1", "Lower = dinos can mate again sooner. 0.1 = ten times sooner."),
                Num(IniTarget.GameIni, GameMode, "MatingSpeedMultiplier", "Mating speed", 0.1, 10, "1", "Higher = mating finishes faster."),
                Num(IniTarget.GameIni, GameMode, "EggHatchSpeedMultiplier", "Egg hatch speed", 0.1, 100, "1", "Higher = eggs hatch faster (and gestation finishes faster)."),
                Num(IniTarget.GameIni, GameMode, "BabyMatureSpeedMultiplier", "Baby grow-up speed", 0.1, 100, "1", "Higher = babies grow up faster."),
                Num(IniTarget.GameIni, GameMode, "BabyCuddleIntervalMultiplier", "Time between imprint cuddles", 0.01, 5, "1", "Lower = babies want cuddles more often."),
                Num(IniTarget.GameIni, GameMode, "BabyImprintAmountMultiplier", "Imprint per cuddle", 0.1, 10, "1", "Higher = each cuddle gives more imprint."),
            }),
        };

        /// <summary>Settings that only do something on one map. Shown only on servers running that map.</summary>
        private static readonly (string map, string title, SettingDef[] settings)[] MapGroups =
        {
            ("Dragontopia_WP", "Dragontopia", new[]
            {
                GUS("ElementalIslandShutdownFrequencyMultiplier", "Elemental Island: how often it shuts down", 0, 5, "1",
                    "Higher = shuts down more often. 1 = every 3 in-game days, 0.5 = every 6 days, 2 = every day and a half. 0 = always shut down (safe)."),
                GUS("ElementalIslandShutdownDurationMultiplier", "Elemental Island: how long shutdowns last", 0, 10, "1",
                    "Higher = each shutdown (the safe time) lasts longer. 2 = twice as long. 0 = never shuts down, always charged and dangerous."),
            }),
        };

        private static IEnumerable<(string title, SettingDef[] settings)> GroupsFor(string? map) =>
            MapGroups.Where(g => string.Equals(g.map, map?.Trim(), StringComparison.OrdinalIgnoreCase))
                     .Select(g => (g.title, g.settings))
                     .Concat(Groups);

        private string? builtForMap;   // the map this page was built for, to rebuild when it changes in Configure

        private readonly int serverID;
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

            lbl_title.Text = "Game Settings";
            chk_noBattleye.IsChecked = Server.NoBattleye;
            chk_noWildBabies.IsChecked = Server.NoWildBabies;

            LoadAndBuild();
        }

        private void View_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible) return;
            chk_noBattleye.IsChecked = Server.NoBattleye;
            chk_noWildBabies.IsChecked = Server.NoWildBabies;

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

            btn_copyFrom.IsEnabled = false;
            btn_save.IsEnabled = false;
            try
            {
                if (wasRunning)
                {
                    btn_copyFrom.Content = "Stopping...";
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
                btn_copyFrom.Content = "Copy From...";
                btn_copyFrom.IsEnabled = true;
                btn_save.IsEnabled = true;
                banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            }
        }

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
            lbl_noMatch.Visibility = cards.Count > 0 && cards.All(c => c.card.Visibility != Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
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

        private void LoadAndBuild()
        {
            building = true;

            gusStamp = Stamp(Server.GUSConfigPath);
            gameStamp = Stamp(GameIniPath);
            gus = IniFile.Load(Server.GUSConfigPath);
            gameIni = IniFile.Load(GameIniPath);

            static string Describe(string path) => File.Exists(path)
                ? $"{path}   (last saved {File.GetLastWriteTime(path):MMM d, h:mm tt})"
                : $"{path}   (doesn't exist yet - ARK's defaults shown)";
            lbl_files.Text = "Reading:\n" + Describe(Server.GUSConfigPath) + "\n" + Describe(GameIniPath);
            banner_changed.Visibility = Visibility.Collapsed;

            rows.Clear();
            cards.Clear();
            panel_settings.Children.Clear();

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
            }
            ApplySearch();

            banner_running.Visibility = Server.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            building = false;
        }

        private FrameworkElement BuildRow(SettingDef def)
        {
            string? original = ReadValue(def, gus, gameIni);
            string current = original ?? def.Default;
            // The password ASCT+ puts on the start-up line wins over the .ini, so show that one
            if (def.Key == "ServerAdminPassword" && !string.IsNullOrWhiteSpace(Server.AdminPassword)) current = Server.AdminPassword.Trim();

            var row = new SettingRow { Def = def, Original = original };
            rows.Add(row);

            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = def.Help };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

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

        private static double? ParseNumber(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return v;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return v;
            return null;
        }

        private static string FormatNumber(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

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
                string? inFile = ReadValue(row.Def, currentGus, currentGame);
                string value = row.GetValue();

                if (row.Def.Kind == SettingKind.Number)
                {
                    double number = ParseNumber(value)!.Value;
                    double? fileNumber = ParseNumber(inFile);
                    if (fileNumber.HasValue && Math.Abs(fileNumber.Value - number) < 0.0000001) continue;
                    changes.Add((row, FormatNumber(number)));
                }
                else if (row.Def.Kind == SettingKind.Toggle)
                {
                    if (inFile != null && bool.TryParse(inFile, out bool fileBool) && fileBool == (value == "True")) continue;
                    changes.Add((row, value));
                }
                else
                {
                    if (inFile == value) continue;
                    if (inFile == null && value.Length == 0) continue;
                    changes.Add((row, value));
                }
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
                foreach (var (row, value) in changes)
                {
                    if (row.Def.File == IniTarget.Launch)
                    {
                        if (row.Def.Key == "EnableIdlePlayerKick") Server.EnableIdlePlayerKick = value == "True";
                        configChanged = true;
                        continue;
                    }
                    IniFile file = row.Def.File == IniTarget.GameIni ? gameIni : gus;
                    file.Set(row.Def.Section, row.Def.Key, value);

                    // ASCT+ also puts the admin password on the start-up line, which wins over the .ini, so keep them the same
                    if (row.Def.Key == "ServerAdminPassword" && Server.AdminPassword != value)
                    {
                        Server.AdminPassword = value;
                        configChanged = true;
                    }
                }
                if (configChanged) ASCTGlobalConfig.Instance.Save();

                if (changes.Any(c => c.row.Def.File == IniTarget.GameUserSettings)) gus.Save();
                if (changes.Any(c => c.row.Def.File == IniTarget.GameIni)) gameIni.Save();

                // Make sure the new values really landed in the files
                IniFile checkGus = IniFile.Load(Server.GUSConfigPath);
                IniFile checkGame = IniFile.Load(GameIniPath);
                List<string> notSaved = changes
                    .Where(c => c.row.Def.File != IniTarget.Launch && ReadValue(c.row.Def, checkGus, checkGame) != c.value)
                    .Select(c => c.row.Def.Label).ToList();

                if (changes.Count > 0)
                {
                    ActivityLog.Write(Server.Name, "Game settings changed: " + string.Join(", ", changes.Select(c => c.row.Def.Key.Contains("Password", StringComparison.OrdinalIgnoreCase)
                        ? $"{c.row.Def.Key} (changed)"   // never write passwords into the activity log (the phone app shows it)
                        : $"{c.row.Def.Key}={c.value}")));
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
            if (HasUnsavedChanges && sender == btn_reset &&
                MessageBox.Show("Throw away your unsaved changes and read the .ini files again?", "Reload from Files",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            LoadAndBuild();
        }
    }
}
