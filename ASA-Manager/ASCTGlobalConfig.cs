using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace ARKServerCreationTool
{
    public class ASCTGlobalConfig
    {
        [JsonIgnore] public static ASCTGlobalConfig _instance = null;

        [JsonIgnore]
        public static ASCTGlobalConfig Instance
        {
            get
            {
                if (_instance == null)
                    _instance = LoadConfig();

                return _instance;
            }
        }

        public static void NewConfig()
        {
            if (Instance == null)
            {
                _instance = new ASCTGlobalConfig();
            }
        }

        [JsonIgnore] public const string configName = "ASCTGlobalConfig.json";

        [JsonIgnore] public const string relativeEXEPath = @"ShooterGame\Binaries\Win64\ArkAscendedServer.exe";
        [JsonIgnore] public string depotDownloaderFolder = "depotdownloader";

        [JsonIgnore] public string depotDownloaderURL =
            @"https://github.com/SteamRE/DepotDownloader/releases/latest/download/DepotDownloader-framework.zip";

        [JsonIgnore] public string depotDownloaderExe = "DepotDownloader.exe";
        [JsonIgnore] public ulong serverAppID = 2430930;

        [JsonIgnore] public static readonly string[] maps = new string[]
        {
            "TheIsland_WP", "ScorchedEarth_WP", "thecenter_wp", "Aberration_WP", "Extinction_WP", "Astraeos_WP",
            "Ragnarok_WP", "Valguero_WP", "LostColony_WP"
        };

        /// <summary>Official maps found in the game files after ASCT was released (e.g. a new DLC map).</summary>
        public List<string> ExtraMaps { get; set; } = new List<string>();

        public string ServersInstallationPath { get; set; } =
            Path.Combine(Directory.GetCurrentDirectory(), "InstalledServers");

        public string GlobalClusterDir { get; set; } =
            Path.Combine(Directory.GetCurrentDirectory(), "InstalledServers", "ClusterData");

        public bool AutomaticallyCreateFirewallRule { get; set; } = true;

        public bool AllowAutomaticStart { get; set; } = true;
        public bool PromptStartAllServersInCluster { get; set; } = true;

        public ushort AutoStartStaggerTime { get; set; } = 30;

        public ushort StartingGamePort { get; set; } = 7777;
        public ushort StartingRCONPort { get; set; } = 32330; // not 27015: Steam and other programs often hold 127.0.0.1:27015, which hijacks ASCT+'s RCON connection

        public ushort PortIncrement { get; set; } = 10;

        public bool validateUpdates = true;

        // How many save backups to keep per server (oldest are deleted first). Backups made before updates and
        // restores are counted separately, and the newest backup of each of the last BackupDailyDays days is kept too.
        public int BackupsToKeep { get; set; } = 15;
        public int BackupDailyDays { get; set; } = 7;

        // Timed backups are skipped (with a warning) when the drive has less free space than this
        public int BackupMinFreeGb { get; set; } = 20;

        // Optional second copy of every backup on another drive/folder (in a subfolder per server)
        public bool BackupSecondCopyEnabled { get; set; } = false;
        public string BackupSecondCopyFolder { get; set; } = string.Empty;

        // 1 = moved the old default of 7 backups to 15 (v0.9.5)
        public int BackupSettingsVersion { get; set; } = 0;

        // Optional CurseForge API key (free from console.curseforge.com) used to look up mod names
        public string CurseForgeApiKey { get; set; } = string.Empty;

        // ---- Interface ----
        public bool DarkMode { get; set; } = false;
        public bool MinimizeToTray { get; set; } = true; // closing the main window keeps ASCT running in the tray
        public bool ShowNotifications { get; set; } = true; // Windows notifications for crashes, restarts, updates...
        public string AccentColor { get; set; } = "Blue";
        public bool Animations { get; set; } = true; // smooth window, page and button animations

        // Remembered window positions/sizes, keyed by window type: "left,top,width,height"
        public Dictionary<string, string> WindowPlacements { get; set; } = new Dictionary<string, string>();

        // ---- Discord bot ----
        public bool DiscordBotEnabled { get; set; } = false;
        public string DiscordBotToken { get; set; } = string.Empty;
        public string DiscordAllowedIds { get; set; } = string.Empty; // role or user IDs allowed to use the bot, comma separated
        public string DiscordNotifyChannelId { get; set; } = string.Empty; // channel for restart/update messages (optional)

        // ---- Phone web app (built-in web server, see WebPanel.cs) ----
        public bool WebPanelEnabled { get; set; } = false;
        public ushort WebPanelPort { get; set; } = 8080;
        public string WebPanelPassword { get; set; } = string.Empty; // generated the first time it's turned on
        public string WebPanelSessionKey { get; set; } = string.Empty; // signs login cookies; changing the password logs everyone out
        public bool WebPanelLocalOnly { get; set; } = true; // only answer Tailscale and home-network addresses
        public bool HideWebPanelOffWarning { get; set; } = false; // "Don't show this again" on the turn-off warning

        // Sidebar "Join the ASCT+ Discord" button: "Discord" (Discord's blue), "Accent" (ASCT+ accent colour) or "Hidden"
        public string DiscordButtonStyle { get; set; } = "Discord";

        // ---- Live rates (dynamic config, see DynamicConfigServer.cs) ----
        public ushort DynamicConfigPort { get; set; } = 27080; // only answers this PC (127.0.0.1)

        // ---- Admin and ban lists shared by all servers (see PlayerLists.cs) ----
        public List<ListedPlayer> AdminPlayers { get; set; } = new List<ListedPlayer>();
        public List<ListedPlayer> BannedPlayers { get; set; } = new List<ListedPlayer>();

        /// <summary>How often servers check the admin list. Empty = never picked here, so whatever is in GameUserSettings.ini stays (ARK's own is 10 minutes).</summary>
        public int? AdminCheckMinutes { get; set; } = null;

        // Friendly names for CurseForge mod IDs, shared by all servers
        public Dictionary<ulong, string> ModNames { get; set; } = new Dictionary<ulong, string>();

        public string GetModDisplayName(ulong modID)
        {
            return ModNames.TryGetValue(modID, out string? name) && !string.IsNullOrWhiteSpace(name) ? name : string.Empty;
        }

        public List<ASCTServerConfig> Servers = new List<ASCTServerConfig>();

        public ushort NextAvailablePort()
        {
            return (ushort)(Servers.Select(s => s.GamePort).DefaultIfEmpty((ushort)(StartingGamePort - PortIncrement))
                .Max() + PortIncrement);
        }

        public int NextAvailableID()
        {
            return Servers.Select(s => s.ID).DefaultIfEmpty(-1).Max() + 1;
        }

        public void Save()
        {
            SaveConfig(this);
        }

        private static void SaveConfig(ASCTGlobalConfig config)
        {
            File.WriteAllText(AppPaths.ConfigPath, JsonConvert.SerializeObject(config, Formatting.Indented));
        }

        public static ASCTGlobalConfig LoadConfig()
        {
            ASCTGlobalConfig returnConfig = null;

            if (File.Exists(AppPaths.ConfigPath))
            {
                string json = File.ReadAllText(AppPaths.ConfigPath);

                returnConfig = JsonConvert.DeserializeObject<ASCTGlobalConfig>(json);
            }

            // v0.9.5: keep 15 backups instead of 7 (only if it was still on the old default)
            if (returnConfig != null && returnConfig.BackupSettingsVersion < 1)
            {
                if (returnConfig.BackupsToKeep == 7) returnConfig.BackupsToKeep = 15;
                returnConfig.BackupSettingsVersion = 1;
            }

            return returnConfig;
        }
    }

    public class ASCTServerConfig
    {
        public ASCTServerConfig(int ID, ushort GamePort)
        {
            this.ID = ID;
            this.Name = $"ASA Server {ID}";
            this.GameDirectory = $"ASA Server {ID}";
            this.GamePort = GamePort;
        }

        [JsonIgnore] internal GameProcessManager ProcessManager => GameProcessManager.GetGameProcessManager(this.ID);
        [JsonIgnore] public bool IsRunning => ProcessManager.IsRunning;
        [JsonIgnore] public string IsRunningToString => ProcessManager.StatusText;
        [JsonIgnore] public string StatusKind => ProcessManager.StatusKind; // "Online", "Starting" or "Stopped"
        /// <summary>Why this server needs a look: "Crashed", "Update", or "" when all is well. Shown in yellow.</summary>
        [JsonIgnore] public string Attention
        {
            get
            {
                if (!IsRunning && CrashDiagnosisService.GetLatest(ID) is { CrashTime: not null } crash && crash.Cause is not ("no-crash" or "online" or "stuck-loading")) return "Crashed";
                return UpdateStatusText == "Update available" ? "Update" : "";
            }
        }
        [JsonIgnore] public string StatsText => ServerMonitor.GetStatsText(ID);
        [JsonIgnore] public string PlayersText => ServerMonitor.GetPlayersText(ID);

        // Short lines for the sidebar and dashboard cards
        [JsonIgnore] public string SidebarText => PlayersText != "—" ? $"{IsRunningToString} · {PlayersText} players" : IsRunningToString;
        [JsonIgnore] public string MapAndPortText => $"{(string.IsNullOrEmpty(Map) ? "No map" : Map)} · Port {GamePort}";
        [JsonIgnore] public string StatsOrStoppedText => string.IsNullOrEmpty(StatsText) ? (IsRunning ? "Measuring…" : "Not running") : StatsText;
        [JsonIgnore] public string NextRestartText
        {
            get
            {
                if (ScheduledRestartManager.IsRestartInProgress(ID))
                {
                    string status = ScheduledRestartManager.GetStatus(ID);
                    return string.IsNullOrEmpty(status) ? "Restart in progress" : status;
                }
                DateTime? next = ScheduledRestartManager.GetNextScheduledRestart(this);
                return next.HasValue ? $"Daily restart at {next.Value:h:mm tt}" : "No daily restart";
            }
        }

        // Shown in the server list / server window
        [JsonIgnore] public string VersionText => ServerVersionInfo.GetVersionText(this);
        [JsonIgnore] public string UpdateStatusText => ServerVersionInfo.GetUpdateStatusText(this);

        [JsonIgnore] public string BackupFolder => Path.Combine(GameDirectory, "ASCT-Backups");
        [JsonIgnore] public string LastBackupText => BackupManager.GetLastBackupText(this);

        public bool StartAutomatically { get; set; } = false;

        public int ID { get; private set; } //to be used as a primary key
        public string Name { get; set; } //friendly name for identifying the server to the user

        public string ClusterKey { get; set; } = string.Empty; //The cluster targetServerID 

        public string GameDirectory { get; set; } //Path to where the server is located

        [JsonIgnore]
        public string EXEPath
        {
            get { return Path.Combine(GameDirectory, ASCTGlobalConfig.relativeEXEPath); }
        }

        public bool UseMultihome { get; set; } =
            false; //Whether the server should be launched with the MultihomeArgs argument

        public string IPAddress { get; set; } = string.Empty; //The IP address to pass to multihome
        public ushort GamePort { get; set; } //main gameport

        public string Map { get; set; } = "TheIsland_WP"; //Map that will be loaded

        public bool useCustomLaunchArgs { get; set; } = false; //Whether to use the user provided launch arguments
        public string customLaunchArgs { get; set; } = string.Empty; //user provided launch arguments

        public bool NoBattleye { get; set; } = false;

        public bool EnableIdlePlayerKick { get; set; } = false;

        /// <summary>Stops wild baby dinos from spawning (ASA's -NoWildBabies launch option).</summary>
        public bool NoWildBabies { get; set; } = false;

        /// <summary>Removes every wild dino each time the server starts, so fresh ones spawn (-ForceRespawnDinos). Tames aren't touched.</summary>
        public bool WipeWildDinosOnStart { get; set; } = false;

        /// <summary>AdminListURL / BanListURL that were in GameUserSettings.ini before ASCT+ put its own there (see PlayerLists.cs).</summary>
        public Dictionary<string, string> OtherListUrls { get; set; } = new Dictionary<string, string>();

        /// <summary>The admin list check time ASCT+ wrote to GameUserSettings.ini, so it can be taken out again (see PlayerLists.cs).</summary>
        public string? AdminCheckWritten { get; set; } = null;

        public uint Slots { get; set; } = 70;

        /// <summary>The player limit the server really starts with: the slots setting, or what someone's own launch arguments say.</summary>
        [JsonIgnore]
        public int MaxPlayers
        {
            get
            {
                if (!useCustomLaunchArgs) return (int)Slots;
                var match = System.Text.RegularExpressions.Regex.Match(customLaunchArgs ?? "", @"MaxPlayers=(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return match.Success && int.TryParse(match.Groups[1].Value, out int max) ? max : (int)Slots;
            }
        }

        /// <summary>Old on/off crossplay switch (before 0.9.3). Only read from old settings files; never saved.
        /// It never actually turned crossplay off: ARK lets every platform join when -ServerPlatform is left out.</summary>
        public bool AllowCrossplay { get; set; } = false;
        public bool ShouldSerializeAllowCrossplay() => false;

        /// <summary>The ARK platform codes for -ServerPlatform.</summary>
        [JsonIgnore] public static readonly string[] AllPlatforms = { "PC", "WINGDK", "XSX", "PS5" };

        /// <summary>Which platforms may join (PC, WINGDK, XSX, PS5). Null or all four = everyone (ARK's default).
        /// Only written to the settings file when someone limits it.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string>? ServerPlatforms { get; set; }

        [JsonIgnore]
        public bool AllPlatformsAllowed =>
            ServerPlatforms == null || AllPlatforms.All(p => ServerPlatforms.Contains(p, StringComparer.OrdinalIgnoreCase));

        [JsonIgnore]
        public string PlatformsText
        {
            get
            {
                if (AllPlatformsAllowed) return "all platforms";
                var names = new List<string>();
                if (ServerPlatforms!.Contains("PC")) names.Add("Steam");
                if (ServerPlatforms.Contains("WINGDK")) names.Add("MS Store");
                if (ServerPlatforms.Contains("XSX")) names.Add("Xbox");
                if (ServerPlatforms.Contains("PS5")) names.Add("PS5");
                return string.Join(" + ", names) + " only";
            }
        }

        public string ActiveEvent { get; set; } = string.Empty;

        /// <summary>Extra launch arguments (e.g. -ForceRespawnDinos) added on top of the ones ASCT builds,
        /// so you don't have to switch to writing the whole command line yourself. Each one can be turned on/off.</summary>
        public List<LaunchArgEntry> ExtraLaunchArgs { get; set; } = new List<LaunchArgEntry>();

        /// <summary>Live rates: change rates while the server runs, the way official servers do (see DynamicConfigServer).</summary>
        public bool DynamicConfigEnabled { get; set; } = false;

        /// <summary>Live rate values by ARK setting name (e.g. TamingSpeedMultiplier = "3"). Blank/missing = not changed live.</summary>
        public Dictionary<string, string> DynamicConfigValues { get; set; } = new Dictionary<string, string>();

        public HashSet<ulong> modIDs = new HashSet<ulong>();

        // Mods that stay in the list but aren't loaded (turned off in Server Configuration)
        public HashSet<ulong> disabledModIDs = new HashSet<ulong>();

        [JsonIgnore]
        public List<ulong> ActiveModIDs => modIDs.Where(id => !disabledModIDs.Contains(id)).ToList();

        // ---- RCON (needed for Save World, broadcasts and graceful shutdown) ----

        public bool RconEnabled { get; set; } = true;

        public ushort RconPort { get; set; } = 0; // 0 = pick automatically from the global starting RCON port

        public string AdminPassword { get; set; } = string.Empty; // blank = use ServerAdminPassword from GameUserSettings.ini

        // ---- Daily scheduled restart ----

        public bool ScheduledRestartEnabled { get; set; } = false;

        public string ScheduledRestartTime { get; set; } = "03:00"; // local time, 24h or "3:00 AM"

        public ushort RestartWarningMinutes { get; set; } = 10;

        public bool UpdateOnScheduledRestart { get; set; } = true;

        public bool AutoRestartOnCrash { get; set; } = true;

        // ---- Timed backups while the server runs (see TimedBackupManager) ----

        public int TimedBackupMinutes { get; set; } = 0; // 0 = off
        public bool TimedBackupWindow { get; set; } = false; // only between TimedBackupFrom and TimedBackupTo
        public string TimedBackupFrom { get; set; } = "08:00";
        public string TimedBackupTo { get; set; } = "02:00";
        public bool TimedBackupOnlyIfPlayed { get; set; } = true; // skip when nobody has played since the last backup

        [JsonIgnore]
        public ushort EffectiveRconPort
        {
            get
            {
                if (RconPort != 0) return RconPort;

                var global = ASCTGlobalConfig.Instance;
                int offset = Math.Max(0, GamePort - global.StartingGamePort);
                return (ushort)Math.Min(ushort.MaxValue, global.StartingRCONPort + offset);
            }
        }

        [JsonIgnore]
        public string GUSConfigPath =>
            Path.Combine(GameDirectory, @"ShooterGame\Saved\Config\WindowsServer\GameUserSettings.ini");

        /// <summary>
        /// The admin password used for RCON: ASCT's own setting if present, otherwise the one in GameUserSettings.ini.
        /// </summary>
        public string GetAdminPassword()
        {
            if (!string.IsNullOrWhiteSpace(AdminPassword)) return AdminPassword.Trim();

            try
            {
                if (File.Exists(GUSConfigPath))
                {
                    foreach (string line in File.ReadLines(GUSConfigPath))
                    {
                        string trimmed = line.Trim();
                        if (trimmed.StartsWith("ServerAdminPassword=", StringComparison.OrdinalIgnoreCase))
                        {
                            return trimmed.Substring("ServerAdminPassword=".Length).Trim();
                        }
                    }
                }
            }
            catch (IOException)
            {
                // File may be locked by the server for a moment, treat as unknown
            }

            return string.Empty;
        }

        /// <summary>
        /// Makes sure RCON will have a password to log in with. Returns true if a new one was generated.
        /// </summary>
        public bool EnsureAdminPassword()
        {
            if (!RconEnabled || !string.IsNullOrEmpty(GetAdminPassword())) return false;

            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
            AdminPassword = new string(Enumerable.Range(0, 16).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
            return true;
        }

        public static bool TryParseRestartTime(string? text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] formats = { "H:mm", "HH:mm", "h:mm tt", "h:mmtt", "h tt", "htt" };
            if (DateTime.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed) ||
                DateTime.TryParse(text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out parsed))
            {
                time = parsed.TimeOfDay;
                return true;
            }

            return false;
        }

        [JsonIgnore]
        public string RconArgs
        {
            get
            {
                if (!RconEnabled) return string.Empty;

                string args = $"?RCONEnabled=True?RCONPort={EffectiveRconPort}";
                if (!string.IsNullOrWhiteSpace(AdminPassword))
                {
                    args += $"?ServerAdminPassword={AdminPassword.Trim()}";
                }
                return args;
            }
        }

        [JsonIgnore]
        public string LaunchArguments
        {
            get
            {
                if (useCustomLaunchArgs)
                {
                    return customLaunchArgs;
                }
                else
                {
                    return
                        $"\"{Map}{MultihomeArgs}{RconArgs}{ExtraQueryArgs}\" \"-port={GamePort}\" -WinLiveMaxPlayers={Slots}{ModArgs}{ClusterArgs}{CrossplayArgs}{NoBattleyeArgs}{NoWildBabiesArgs}{WipeWildDinosArgs}{IdleKickArgs}{ActiveEventArgs}{DynamicConfigArgs}{ExtraArgs} -log -servergamelog"
                            .Trim();
                }
            }
        }

        [JsonIgnore]
        private IEnumerable<string> ActiveExtraArgs =>
            (ExtraLaunchArgs ?? new List<LaunchArgEntry>())
                .Where(a => a != null && a.Enabled && !string.IsNullOrWhiteSpace(a.Arg))
                .Select(a => a.Arg.Trim());

        /// <summary>Turned-on extra arguments that start with ? (e.g. ?AllowFlyerCarryPvE=True). These go inside the map part.</summary>
        [JsonIgnore]
        public string ExtraQueryArgs => string.Concat(ActiveExtraArgs.Where(a => a.StartsWith("?")));

        /// <summary>Turned-on extra arguments that start with - (or anything else), added after ASCT's own.</summary>
        [JsonIgnore]
        public string ExtraArgs => string.Concat(ActiveExtraArgs.Where(a => !a.StartsWith("?")).Select(a => " " + a));

        [JsonIgnore]
        public string NoWildBabiesArgs => NoWildBabies ? " -NoWildBabies" : string.Empty;

        [JsonIgnore]
        public string WipeWildDinosArgs => WipeWildDinosOnStart && !ActiveExtraArgs.Any(a => a.Equals("-ForceRespawnDinos", StringComparison.OrdinalIgnoreCase)) ? " -ForceRespawnDinos" : string.Empty;

        [JsonIgnore]
        public string DynamicConfigArgs => DynamicConfigEnabled ? " -UseDynamicConfig" : string.Empty;

        [JsonIgnore]
        public string IdleKickArgs => EnableIdlePlayerKick ? " -EnableIdlePlayerKick" : string.Empty;

        [JsonIgnore]
        public string NoBattleyeArgs
        {
            get { return NoBattleye ? " -NoBattlEye" : string.Empty; }
        }

        [JsonIgnore]
        public string ModArgs
        {
            get
            {
                List<ulong> activeMods = ActiveModIDs;

                if (activeMods.Count <= 0)
                {
                    return string.Empty;
                }

                return $" \"-mods={string.Join(",", activeMods)}\"";
            }
        }

        [JsonIgnore]
        public string ClusterArgs
        {
            get
            {
                if (ClusterKey == string.Empty)
                {
                    return string.Empty;
                }

                return
                    $" \"-clusterid={ClusterKey}\" \"-ClusterDirOverride={ASCTGlobalConfig.Instance.GlobalClusterDir}\"";
            }
        }

        [JsonIgnore]
        public string MultihomeArgs
        {
            get
            {
                if (UseMultihome && IPAddress != string.Empty)
                {
                    return $"?MultiHome={this.IPAddress}";
                }

                else
                {
                    return string.Empty;
                }
            }
        }

        [JsonIgnore]
        public string CrossplayArgs
        {
            get
            {
                // Someone who typed their own -ServerPlatform as an extra argument wants that one
                if (ActiveExtraArgs.Any(a => a.StartsWith("-ServerPlatform", StringComparison.OrdinalIgnoreCase))) return string.Empty;
                // Everyone can join without this too, but saying so makes it easy to see that crossplay is on
                if (AllPlatformsAllowed) return " -ServerPlatform=ALL";
                var chosen = AllPlatforms.Where(p => ServerPlatforms!.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
                return chosen.Count == 0 ? string.Empty : " -ServerPlatform=" + string.Join("+", chosen);
            }
        }

        [JsonIgnore]
        public string ActiveEventArgs
        {
            get { return !string.IsNullOrEmpty(ActiveEvent) ? $" -ActiveEvent={ActiveEvent}" : string.Empty; }
        }
    }

    /// <summary>One extra launch argument for a server, e.g. "-ForceRespawnDinos".</summary>
    public class LaunchArgEntry
    {
        public string Arg { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
    }
}
