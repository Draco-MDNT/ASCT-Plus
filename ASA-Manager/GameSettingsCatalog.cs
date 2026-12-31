using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ARKServerCreationTool
{
    internal enum SettingKind { Number, Toggle, Text }
    internal enum IniTarget { GameUserSettings, GameIni, Launch }  // Launch = a start-up option kept in ASCT+, not in an .ini

    internal sealed class SettingDef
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

    /// <summary>
    /// The settings on the Game Settings page, shared by the Windows app and the phone app: what they're called,
    /// where they live in the .ini files, and how they're read, compared and written.
    /// </summary>
    internal static class GameSettingsCatalog
    {
        internal const string ServerSettings = "ServerSettings";
        internal const string GameMode = "/script/shootergame.shootergamemode";

        internal static SettingDef Num(IniTarget file, string section, string key, string label, double min, double max, string def, string help) =>
            new SettingDef { File = file, Section = section, Key = key, Label = label, Kind = SettingKind.Number, Min = min, Max = max, Default = def, Help = help };

        internal static SettingDef Bool(string key, string label, bool def, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = ServerSettings, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help };

        /// <summary>A True/False setting shown as two named choices, for when a checkbox isn't clear.</summary>
        internal static SettingDef Choice(string key, string label, string offText, string onText, bool def, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = ServerSettings, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help, OffText = offText, OnText = onText };

        internal static SettingDef GBool(string key, string label, bool def, string help) =>
            new SettingDef { File = IniTarget.GameIni, Section = GameMode, Key = key, Label = label, Kind = SettingKind.Toggle, Default = def ? "True" : "False", Help = help };

        internal static SettingDef Launch(string key, string label, string help) =>
            new SettingDef { File = IniTarget.Launch, Key = key, Label = label, Kind = SettingKind.Toggle, Default = "False", Help = help };

        internal static SettingDef GUS(string key, string label, double min, double max, string def, string help) =>
            Num(IniTarget.GameUserSettings, ServerSettings, key, label, min, max, def, help);

        internal static SettingDef GNum(string key, string label, double min, double max, string def, string help) =>
            Num(IniTarget.GameIni, GameMode, key, label, min, max, def, help);

        internal static SettingDef PerLevel(int stat, string name, string help) =>
            GNum($"PerLevelStatsMultiplier_Player[{stat}]", name + " per level", 0.1, 20, "1", help + " 1 = normal.");

        private const string WildNote = " Changes tamed dinos too, because they keep the levels they had in the wild.";

        internal static SettingDef DinoLevel(string kind, int stat, string label, string help) =>
            GNum($"PerLevelStatsMultiplier_{kind}[{stat}]", label, 0.1, 20, "1", help);

        internal static SettingDef Text(string section, string key, string label, string help) =>
            new SettingDef { File = IniTarget.GameUserSettings, Section = section, Key = key, Label = label, Kind = SettingKind.Text, Help = help };

        internal static readonly (string title, SettingDef[] settings)[] Groups =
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
                Bool("OverrideStructurePlatformPrevention", "Allow turrets and spikes on platform saddles", false, "Lets players place auto turrets and spike walls on platform saddles, where ARK normally blocks them. They also work there."),
                GUS("TheMaxStructuresInRange", "Max structures in an area", 1000, 50000, "10500", "How many structures can be placed close together."),
                GUS("StructureResistanceMultiplier", "Structure damage taken", 0.1, 5, "1", "Lower = buildings take less damage. 0.5 = half damage."),
            }),
            ("Dinos & taming", new[]
            {
                GUS("MaxTamedDinos", "Max tamed dinos on the server", 100, 20000, "5000", "The most tamed dinos the whole server can have."),
                GNum("MaxPersonalTamedDinos", "Max tamed dinos per tribe (0 = no limit)", 0, 2000, "0", "The most tamed dinos one tribe can have. 0 means no limit."),
                Bool("DisableDinoDecayPvE", "Tamed dinos don't decay (PvE)", false, "Tamed dinos are never auto-claimable when their owners stop playing."),
                Bool("AllowRaidDinoFeeding", "Titanosaurs can be fed (kept for good)", false, "Lets players feed a tamed Titanosaur so it doesn't starve."),
                GUS("DinoDamageMultiplier", "Dino damage dealt", 0.1, 10, "1", "Higher = dinos hit harder."),
                GBool("bAllowSpeedLeveling", "Allow speed leveling (players and ground dinos)", false, "Lets players put points into movement speed for themselves and for dinos that don't fly."),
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
                Bool("DisableWeatherFog", "Turn off weather fog", false, "Stops foggy weather. Underwater haze and the haze in the distance come from each player's own graphics settings."),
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
                GNum("BabyImprintingStatScaleMultiplier", "Imprint stat bonus", 0, 10, "1", "Higher = imprinting makes a dino's stats go up more. 0 = no bonus."),
                GNum("BabyCuddleGracePeriodMultiplier", "Extra time for a late cuddle", 0.1, 20, "1", "Higher = you can be later with a cuddle before the imprint starts to drop."),
                GNum("BabyCuddleLoseImprintQualitySpeedMultiplier", "Imprint loss when a cuddle is missed", 0, 10, "1", "Lower = imprint drops more slowly after a missed cuddle. 0 = it doesn't drop."),
                GNum("BabyFoodConsumptionSpeedMultiplier", "Baby hunger", 0.05, 5, "1", "Lower = babies eat less food while they grow."),
                GNum("LayEggIntervalMultiplier", "Time between eggs", 0.05, 5, "1", "Lower = dinos lay unfertilized eggs more often."),
                Bool("AllowAnyoneBabyImprintCuddle", "Anyone can imprint babies", false, "Anyone can cuddle a baby, not just the player who imprinted on it first."),
                Bool("DisableImprintDinoBuff", "Turn off the imprint rider bonus", false, "The player who raised a dino gets no extra damage or resistance when riding it."),
                Bool("PreventMateBoost", "Turn off mate boost", false, "A male and female near each other don't get the mate boost."),
            }),
            // How much one level-up point gives. The number in the key is ARK's number for that stat.
            ("Player levels", new[]
            {
                PerLevel(7, "Weight", "A point in Weight normally gives 10. 2 = 20 per point."),
                PerLevel(0, "Health", "A point in Health normally gives 10. 2 = 20 per point."),
                PerLevel(1, "Stamina", "Higher = more stamina for each point."),
                PerLevel(8, "Melee damage", "Higher = more melee damage for each point."),
                PerLevel(3, "Oxygen", "Higher = more oxygen for each point."),
                PerLevel(4, "Food", "Higher = more food for each point."),
                PerLevel(5, "Water", "Higher = more water for each point."),
                PerLevel(10, "Fortitude", "Higher = more fortitude for each point."),
                PerLevel(11, "Crafting skill", "Higher = more crafting skill for each point."),
                PerLevel(9, "Movement speed", "Only matters when Allow speed leveling is on (Dinos & taming)."),
            }),
            // ARK's normal for a tamed dino's health and melee isn't 1, so those two say so in their name
            ("Dino levels", new[]
            {
                DinoLevel("DinoTamed", 7, "Tamed: weight per level", "How much weight each point you put into a tamed dino gives. 2 = twice as much."),
                GNum("PerLevelStatsMultiplier_DinoTamed[0]", "Tamed: health (normal is 0.2)", 0.01, 2, "0.2", "ARK's normal is 0.2, not 1. 0.4 = twice as much health for each point, 1 = five times as much."),
                DinoLevel("DinoTamed", 1, "Tamed: stamina per level", "Higher = more stamina for each point."),
                GNum("PerLevelStatsMultiplier_DinoTamed[8]", "Tamed: melee (normal is 0.17)", 0.01, 2, "0.17", "ARK's normal is 0.17, not 1. 0.34 = twice as much melee damage for each point, 1 = almost six times as much."),
                DinoLevel("DinoTamed", 3, "Tamed: oxygen per level", "Higher = more oxygen for each point."),
                DinoLevel("DinoTamed", 4, "Tamed: food per level", "Higher = more food for each point."),
                DinoLevel("DinoTamed", 9, "Tamed: speed per level", "Only matters when speed leveling is on for ground dinos or flyers (Dinos & taming)."),
                DinoLevel("DinoWild", 0, "Wild: health per level", "Higher = tougher wild dinos, more so at high levels." + WildNote),
                DinoLevel("DinoWild", 1, "Wild: stamina per level", "Higher = more stamina for each wild level." + WildNote),
                DinoLevel("DinoWild", 8, "Wild: melee per level", "Higher = wild dinos hit harder, more so at high levels." + WildNote),
                DinoLevel("DinoWild", 7, "Wild: weight per level", "Higher = more weight for each wild level." + WildNote),
                DinoLevel("DinoWild", 3, "Wild: oxygen per level", "Higher = more oxygen for each wild level." + WildNote),
                DinoLevel("DinoWild", 4, "Wild: food per level", "Higher = more food for each wild level." + WildNote),
            }),
        };

        /// <summary>Settings that only do something on one map. Shown only on servers running that map.</summary>
        internal static readonly (string map, string title, SettingDef[] settings)[] MapGroups =
        {
            ("Dragontopia_WP", "Dragontopia", new[]
            {
                GUS("ElementalIslandShutdownFrequencyMultiplier", "Elemental Island: how often it shuts down", 0, 5, "1",
                    "Higher = shuts down more often. 1 = every 3 in-game days, 0.5 = every 6 days, 2 = every day and a half. 0 = always shut down (safe)."),
                GUS("ElementalIslandShutdownDurationMultiplier", "Elemental Island: how long shutdowns last", 0, 10, "1",
                    "Higher = each shutdown (the safe time) lasts longer. 2 = twice as long. 0 = never shuts down, always charged and dangerous."),
            }),
        };

        internal static IEnumerable<(string title, SettingDef[] settings)> GroupsFor(string? map) =>
            Order.Select(t => Groups.First(g => g.title == t))
                 .Concat(MapGroups.Where(g => string.Equals(g.map, map?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(g => (g.title, g.settings)));

        // The order on the page: what people change most first
        private static readonly string[] Order = { "Server", "Rates", "Breeding", "Dinos & taming", "Players", "Player levels", "Dino levels", "Items & world", "Building", "Cluster transfers" };

        /// <summary>The value a server has now, or null if the file doesn't set it (ARK then uses the default).</summary>
        internal static string? ReadValue(ASCTServerConfig server, SettingDef d, IniFile g, IniFile game) => d.File switch
        {
            IniTarget.GameIni => game.Get(d.Section, d.Key),
            IniTarget.Launch => d.Key == "EnableIdlePlayerKick" ? (server.EnableIdlePlayerKick ? "True" : "False") : null,
            _ => g.Get(d.Section, d.Key) ?? (d.Key == ImprintKey ? game.Get(GameMode, OldImprintKey) : null)
        };

        // Up to v0.9.9 this one was written to Game.ini, where ARK doesn't look for it
        private const string ImprintKey = "AllowAnyoneBabyImprintCuddle", OldImprintKey = "bAllowAnyoneBabyImprintCuddle";

        /// <summary>Just before a server starts: moves settings that older versions wrote to the wrong place.</summary>
        internal static void MoveOldKeys(ASCTServerConfig server)
        {
            try
            {
                IniFile game = IniFile.Load(System.IO.Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer\Game.ini"));
                if (game.Get(GameMode, OldImprintKey) is not string old) return;
                IniFile gus = IniFile.Load(server.GUSConfigPath);
                if (gus.Get(ServerSettings, ImprintKey) == null)
                {
                    gus.Set(ServerSettings, ImprintKey, old);
                    gus.Save();
                }
                game.Remove(GameMode, OldImprintKey);
                game.Save();
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't move \"Anyone can imprint babies\" to GameUserSettings.ini ({ex.Message}).");
            }
        }

        /// <summary>
        /// The value to write if this one differs from what's in the file, or null if nothing needs writing.
        /// Numbers have to be checked with ParseNumber first.
        /// </summary>
        internal static string? ValueToWrite(SettingDef def, string? inFile, string value)
        {
            if (def.Kind == SettingKind.Number)
            {
                double number = ParseNumber(value)!.Value;
                double? fileNumber = ParseNumber(inFile);
                return fileNumber.HasValue && Math.Abs(fileNumber.Value - number) < 0.0000001 ? null : FormatNumber(number);
            }
            if (def.Kind == SettingKind.Toggle)
            {
                return inFile != null && bool.TryParse(inFile, out bool fileBool) && fileBool == (value == "True") ? null : value;
            }
            return inFile == value || (inFile == null && value.Length == 0) ? null : value;
        }

        /// <summary>Puts one value where it belongs. Returns true if ASCT+'s own config changed too and needs saving.</summary>
        internal static bool Write(ASCTServerConfig server, SettingDef def, string value, IniFile gus, IniFile gameIni)
        {
            if (def.File == IniTarget.Launch)
            {
                if (def.Key == "EnableIdlePlayerKick") server.EnableIdlePlayerKick = value == "True";
                return true;
            }
            (def.File == IniTarget.GameIni ? gameIni : gus).Set(def.Section, def.Key, value);

            // ASCT+ also puts the admin password on the start-up line, which wins over the .ini, so keep them the same
            if (def.Key == "ServerAdminPassword" && server.AdminPassword != value)
            {
                server.AdminPassword = value;
                return true;
            }
            return false;
        }

        /// <summary>Changes as text for the activity log. Passwords are never written there (the phone app shows it).</summary>
        internal static string Describe(IEnumerable<(SettingDef def, string value)> changes) =>
            string.Join(", ", changes.Select(c => IsPassword(c.def) ? $"{c.def.Key} (changed)" : $"{c.def.Key}={c.value}"));

        internal static bool IsPassword(SettingDef def) => def.Key.Contains("Password", StringComparison.OrdinalIgnoreCase);

        internal static double? ParseNumber(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return v;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return v;
            return null;
        }

        internal static string FormatNumber(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    }
}
