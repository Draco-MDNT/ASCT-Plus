using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Everything we found out about one crash (or failed start), in plain English.
    /// Made by <see cref="CrashAnalyzer"/>; shown in ASCT+, the phone app and Discord.
    /// </summary>
    public class CrashDiagnosis
    {
        /// <summary>Short id of the cause, e.g. "corrupt-save", "out-of-memory". Used by the phone app.</summary>
        public string Cause { get; set; } = "unknown";

        /// <summary>One line, e.g. "The world save file is damaged".</summary>
        public string Title { get; set; } = "";

        /// <summary>One or two sentences that explain what happened, no jargon.</summary>
        public string Summary { get; set; } = "";

        /// <summary>What to do, in order.</summary>
        public List<string> Steps { get; set; } = new List<string>();

        /// <summary>The lines from the logs this is based on, so it can be checked.</summary>
        public List<string> Evidence { get; set; } = new List<string>();

        /// <summary>Changes made to this server in the day before the crash (from the activity log).</summary>
        public List<string> RecentChanges { get; set; } = new List<string>();

        /// <summary>"Sure", "Likely" or "Not sure".</summary>
        public string Confidence { get; set; } = "Not sure";

        /// <summary>Restarting again won't help (e.g. a damaged save), so auto-restart should stop.</summary>
        public bool RestartWontHelp { get; set; }

        /// <summary>When the crash happened (local time), if known.</summary>
        public DateTime? CrashTime { get; set; }

        /// <summary>The server log file this is based on.</summary>
        public string LogFile { get; set; } = "";

        /// <summary>The crash report file this is based on, if there was one.</summary>
        public string CrashReportFile { get; set; } = "";

        /// <summary>Folder with the save files, for the "Open save folder" button.</summary>
        public string SaveFolder { get; set; } = "";

        /// <summary>True for "still loading" (not a crash).</summary>
        public bool IsStuckLoading => Cause == "stuck-loading";

        /// <summary>One line for the activity log, tray and Discord notification.</summary>
        public string ToShortText() => $"Why: {Title}. {Summary}";

        /// <summary>The whole thing as plain text (dialog fallback, copy button).</summary>
        public string ToLongText(string serverName)
        {
            var text = new StringBuilder();
            text.AppendLine($"{serverName}: {Title}");
            if (CrashTime.HasValue) text.AppendLine($"When: {CrashTime.Value:MMM d, h:mm tt}");
            text.AppendLine($"How sure: {Confidence}");
            text.AppendLine();
            text.AppendLine(Summary);
            if (Steps.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("What to do:");
                for (int i = 0; i < Steps.Count; i++) text.AppendLine($"{i + 1}. {Steps[i]}");
            }
            if (RecentChanges.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("Changed recently (in case it's related):");
                foreach (string change in RecentChanges) text.AppendLine("- " + change);
            }
            if (Evidence.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("From the logs:");
                foreach (string line in Evidence) text.AppendLine("  " + line);
            }
            return text.ToString().TrimEnd();
        }

        /// <summary>Discord markdown, kept under Discord's 2000 character limit.</summary>
        public string ToDiscord(string serverName)
        {
            var text = new StringBuilder();
            text.AppendLine($"🩺 **{serverName}: {Title}**" + (CrashTime.HasValue ? $" ({CrashTime.Value:MMM d, h:mm tt})" : ""));
            text.AppendLine(Summary);
            if (Steps.Count > 0)
            {
                text.AppendLine("**What to do:**");
                for (int i = 0; i < Steps.Count; i++) text.AppendLine($"{i + 1}. {Steps[i]}");
            }
            if (RecentChanges.Count > 0)
            {
                text.AppendLine("**Changed recently:** " + string.Join("; ", RecentChanges.Take(4)));
            }
            if (Evidence.Count > 0)
            {
                text.AppendLine("```");
                foreach (string line in Evidence.Take(3)) text.AppendLine(line.Length > 160 ? line.Substring(0, 159) + "…" : line);
                text.AppendLine("```");
            }
            string result = text.ToString().TrimEnd();
            return result.Length <= 1900 ? result : result.Substring(0, 1899) + "…";
        }
    }

    /// <summary>
    /// What <see cref="CrashAnalyzer"/> looks at. Filled in by CrashDiagnosisService (which reads the files);
    /// kept separate so the rules can be tested without a real server.
    /// </summary>
    public class CrashEvidence
    {
        public string ServerName = "";
        public string Map = "";
        public int GamePort;

        /// <summary>The end of ShooterGame.log for the run that crashed (up to ~1 MB).</summary>
        public string Log = "";
        public string LogFile = "";
        /// <summary>When the log file was last written (local time), i.e. roughly when the server stopped.</summary>
        public DateTime? LogLastWrite;

        /// <summary>The newest .crashstack / crashcallstack.txt written by this run, already decoded.</summary>
        public string CrashReport = "";
        public string CrashReportFile = "";

        /// <summary>Mod id → name (from ASCT+'s mod names).</summary>
        public Dictionary<ulong, string> ModNames = new Dictionary<ulong, string>();

        /// <summary>When Windows last started (local time), to spot a PC restart or power cut.</summary>
        public DateTime? PcStartedAt;

        /// <summary>Free space on the drive the server is on, in GB (-1 = unknown).</summary>
        public double DiskFreeGb = -1;

        /// <summary>This PC's memory now, in GB (0 = unknown).</summary>
        public double PcRamGb;
        public double PcCommitLimitGb;

        /// <summary>Other servers that were running at the time, with their memory in GB.</summary>
        public List<(string name, double ramGb)> OtherServers = new List<(string, double)>();

        /// <summary>Something else is using this server's game port right now (name of the program if known).</summary>
        public string? PortTakenBy;

        /// <summary>The last log found ended with a normal shutdown: there's no crash to explain.</summary>
        public bool LastStopWasClean;

        /// <summary>The server is running right now (for "why isn't it starting?").</summary>
        public bool IsRunning;
        public bool IsOnline;
        public DateTime? ProcessStart;

        /// <summary>How many times it crashed in the last 30 minutes, and how long each run lasted.</summary>
        public int CrashesRecently;
        public TimeSpan? LastRunLength;

        /// <summary>Activity log lines for this server from the day before the crash (oldest first).</summary>
        public List<(DateTime time, string message)> RecentActivity = new List<(DateTime, string)>();

        /// <summary>Save files a damaged save can be replaced with: newest first.</summary>
        public List<(string file, DateTime time, string kind)> RestoreCandidates = new List<(string, DateTime, string)>();

        /// <summary>ARK's "AntiCorruptionBackup.bak" if it was written after the crash (so it's a copy of the damaged save).</summary>
        public string? AntiCorruptionBackup;
        public string SaveFolder = "";
    }

    /// <summary>
    /// Works out, from ARK's own logs and crash reports, why a server crashed or won't load, and says
    /// so in plain English with what to do about it. Rules are checked from most to least certain;
    /// the first one that fits is the answer.
    /// </summary>
    public static class CrashAnalyzer
    {
        private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        public static CrashDiagnosis Analyze(CrashEvidence e)
        {
            CrashDiagnosis d = e.IsRunning ? AnalyzeRunning(e) : AnalyzeStopped(e);

            d.LogFile = e.LogFile;
            d.CrashReportFile = e.CrashReportFile;
            d.SaveFolder = e.SaveFolder;
            d.CrashTime ??= e.LogLastWrite;
            // Recent changes only matter when the cause could be a setting or mod
            if (d.Cause is "mod-crash" or "game-crash" or "mod-download" or "missing-map" or "unknown" or "killed" or "port-in-use" or "out-of-memory")
                d.RecentChanges = DescribeRecentChanges(e);

            // The same crash over and over, seconds after starting, is worth saying
            if (!e.IsRunning && e.CrashesRecently >= 2 && e.LastRunLength.HasValue && e.LastRunLength.Value < TimeSpan.FromMinutes(3))
            {
                int minutes = Math.Max(1, (int)Math.Ceiling(e.LastRunLength.Value.TotalMinutes));
                d.Evidence.Insert(0, $"It crashed {e.CrashesRecently} times in the last 30 minutes, each time within {(minutes == 1 ? "a minute" : $"{minutes} minutes")} of starting.");
            }

            return d;
        }

        // ------------------------------------------------------------------ server stopped (crashed)

        private static CrashDiagnosis AnalyzeStopped(CrashEvidence e)
        {
            if (e.LastStopWasClean)
            {
                return new CrashDiagnosis
                {
                    Cause = "no-crash",
                    Title = "No recent crash found",
                    Summary = $"The last time the server stopped{(e.LogLastWrite.HasValue ? $" ({e.LogLastWrite.Value:MMM d, h:mm tt})" : "")}, it shut down normally.",
                    Confidence = "Sure"
                };
            }

            string log = e.Log ?? "";
            string report = e.CrashReport ?? "";
            string both = report + "\n" + log;

            // 1. Damaged save: certain, and restarting can't fix it
            Match m = Find(log, @"SQL database is corrupt[^\r\n]*|save game is compromised[^\r\n]*|database disk image is malformed[^\r\n]*|Failed to load (?:the )?save ?game[^\r\n]*|corrupt(?:ed)? save[^\r\n]*");
            if (m.Success) return CorruptSave(e, m);

            // 2. Out of memory
            m = Find(both, @"Ran out of memory[^\r\n]*|paging file is too small[^\r\n]*|Out of memory[^\r\n]*|OutOfMemory[^\r\n]*");
            if (m.Success) return OutOfMemory(e, m);

            // 3. slomo sent over RCON
            if (Regex.IsMatch(both, @"CheatManager::Slomo", Opt)) return Slomo(e);

            // 4. Couldn't reach CurseForge to check the mods
            m = Find(log, @"Handshake verify mods failed[^\r\n]*|Error querying server mods[^\r\n]*|serverUnreachable[^\r\n]*");
            if (m.Success) return CurseForgeUnreachable(e, m);

            // 5. A mod failed to download / install
            m = Find(log, @"LogCFCore: Error[^\r\n]*|Failed to (?:download|install|mount) mod[^\r\n]*|ASAMods: Error[^\r\n]*");
            if (m.Success) return ModDownloadFailed(e, m);

            // 6. Disk full
            m = Find(both, @"not enough space on the disk[^\r\n]*|disk is full[^\r\n]*|ERROR_DISK_FULL[^\r\n]*");
            if (m.Success || (e.DiskFreeGb >= 0 && e.DiskFreeGb < 2)) return DiskFull(e, m);

            // 7. Port already in use
            m = Find(log, @"(?:Unable|Failed|Could not) (?:to )?bind[^\r\n]*|WSAEADDRINUSE[^\r\n]*|address already in use[^\r\n]*|Only one usage of each socket address[^\r\n]*");
            if (m.Success) return PortInUse(e, m);

            // 8. Map couldn't be loaded
            m = Find(log, @"Failed to load map[^\r\n]*|Couldn't find file for package /Game/Maps[^\r\n]*|LoadMap: failed[^\r\n]*|Failed to find map[^\r\n]*");
            if (m.Success) return MissingMap(e, m);

            // 9. Crash report that points at a mod
            if (report.Length > 0)
            {
                CrashDiagnosis? modCrash = CrashInMod(e, report);
                if (modCrash != null) return modCrash;
            }

            // 10. Any other ARK crash report
            m = Find(report, @"EXCEPTION_ACCESS_VIOLATION[^\r\n]*|Fatal error[^\r\n]*|Assertion failed[^\r\n]*|Unhandled Exception[^\r\n]*");
            if (m.Success) return GameBug(e, report, m);

            // 11. A fatal error in the log, but no crash report
            m = Find(log, @"Fatal error[^\r\n]*|Assertion failed[^\r\n]*|Unhandled Exception[^\r\n]*|ERROR!!![^\r\n]*");
            if (m.Success) return GameBug(e, report, m);

            // 12. No error at all: the server was stopped from outside (or the PC went down)
            if (log.Length > 0) return StoppedFromOutside(e);

            return Unknown(e);
        }

        private static CrashDiagnosis CorruptSave(CrashEvidence e, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "corrupt-save",
                Title = "The world save file is damaged",
                Summary = "ARK opened the world save, found it damaged and closed straight away. It will do this every time it starts " +
                          "until the save is replaced. This usually happens when the PC or server is cut off in the middle of a save " +
                          "(power cut, freeze, forced restart).",
                Confidence = "Sure",
                RestartWontHelp = true
            };
            d.Evidence.Add(Clean(m.Value));

            d.Steps.Add("Keep the server stopped. Restarting won't help, so ASCT+ doesn't auto-restart it for this.");
            if (e.RestoreCandidates.Count > 0)
            {
                var newest = e.RestoreCandidates.First();
                d.Steps.Add($"Restore the newest backup. ARK's own copy from {newest.time:MMM d, h:mm tt} ({newest.kind}) is the most recent: " +
                            $"in the save folder, rename the damaged {Safe(e.Map)}.ark to {Safe(e.Map)}.ark.damaged, then copy \"{newest.file}\" " +
                            $"and rename the copy to {Safe(e.Map)}.ark.");
                if (e.RestoreCandidates.Count > 1)
                {
                    d.Steps.Add("If that one won't load either, try the next oldest: " +
                                string.Join(", ", e.RestoreCandidates.Skip(1).Take(3).Select(c => $"{c.file} ({c.time:MMM d, h:mm tt})")) + ".");
                }
            }
            d.Steps.Add("Or use Backups → Restore… in ASCT+ to put back one of ASCT+'s own backups (it backs up the damaged save first).");
            if (!string.IsNullOrEmpty(e.AntiCorruptionBackup))
                d.Steps.Add($"Also move {e.AntiCorruptionBackup} out of the save folder. It was made after the crash, so it's most likely a copy of the damaged file.");
            d.Steps.Add("Start the server. Then find out what cut it off (power, a freeze, Windows Update restarting the PC) so it doesn't happen during a save again.");

            return d;
        }

        private static CrashDiagnosis OutOfMemory(CrashEvidence e, Match m)
        {
            string report = e.CrashReport ?? "";
            var d = new CrashDiagnosis
            {
                Cause = "out-of-memory",
                Title = "The PC ran out of memory",
                Summary = "Windows ran out of memory (RAM plus the page file) and the server crashed when it asked for more.",
                Confidence = "Sure"
            };
            d.Evidence.Add(Clean(m.Value));

            // ARK's crash report: "Memory Used/Avail: 28042MB/752MB"
            Match used = Regex.Match(report, @"Memory Used/Avail:\s*(\d+)MB/(\d+)MB", Opt);
            if (used.Success)
            {
                double usedGb = double.Parse(used.Groups[1].Value, CultureInfo.InvariantCulture) / 1024;
                double availGb = double.Parse(used.Groups[2].Value, CultureInfo.InvariantCulture) / 1024;
                d.Summary += $" This server alone was using {usedGb:0.0} GB, with only {availGb:0.0} GB left.";
                d.Evidence.Add(used.Value);
            }

            // ARK's log: "Physical Memory: ... 36857.39 MB total" and "Virtual Memory: ... 38905.39 MB total"
            double physTotal = LastNumber(e.Log, @"LogMemory: Physical Memory:[^\r\n]*?([\d.]+) MB total");
            double virtTotal = LastNumber(e.Log, @"LogMemory: Virtual Memory:[^\r\n]*?([\d.]+) MB total");
            double pageFileGb = physTotal > 0 && virtTotal > 0 ? (virtTotal - physTotal) / 1024 : -1;
            if (pageFileGb < 0 && e.PcRamGb > 0 && e.PcCommitLimitGb > 0) pageFileGb = e.PcCommitLimitGb - e.PcRamGb;
            double ramGb = physTotal > 0 ? physTotal / 1024 : e.PcRamGb;

            bool smallPageFile = pageFileGb >= 0 && ramGb > 0 && pageFileGb < Math.Max(8, ramGb * 0.5);
            if (smallPageFile)
            {
                d.Summary += $" The PC has {ramGb:0} GB of RAM but the page file is only about {Math.Max(0, pageFileGb):0} GB, so there's almost nothing to fall back on.";
                d.Steps.Add($"Make the page file bigger: Start → type \"Advanced system settings\" → Performance Settings → Advanced → Virtual memory → Change. " +
                            $"Untick \"Automatically manage\", pick the drive with the most free space, choose Custom size and set both boxes to about {Math.Ceiling(ramGb * 1.5 / 8) * 8 * 1024:0} MB " +
                            $"({Math.Ceiling(ramGb * 1.5 / 8) * 8:0} GB), then Set, OK and restart the PC.");
            }
            else
            {
                d.Steps.Add("Check the page file isn't turned off or tiny: Start → \"Advanced system settings\" → Performance Settings → Advanced → Virtual memory. " +
                            "Let Windows manage it, or set it to about 1.5× your RAM on a drive with space.");
            }

            if (e.OtherServers.Count > 0)
            {
                double others = e.OtherServers.Sum(s => s.ramGb);
                d.Steps.Add(e.OtherServers.Count == 1
                    ? $"Run fewer servers at once. {e.OtherServers[0].name} was also running, using {others:0.0} GB."
                    : $"Run fewer servers at once. {string.Join(", ", e.OtherServers.Select(s => $"{s.name} ({s.ramGb:0.0} GB)"))} were also running, using {others:0.0} GB between them.");
            }
            else
            {
                d.Steps.Add("Close other big programs while the server runs, or run fewer servers at the same time.");
            }

            int npcs = (int)LastNumber(report, @"^NPC:\s*(\d+)");
            if (npcs > 60000)
            {
                d.Steps.Add($"This map had {npcs:N0} creatures loaded. Running DestroyWildDinos (in Players & Console) clears wild ones and frees memory; they respawn fresh.");
            }
            d.Steps.Add("If it keeps happening, more RAM is the real fix. Big modded maps like Dragontopia can use 25–30 GB on their own.");
            return d;
        }

        private static CrashDiagnosis Slomo(CrashEvidence e)
        {
            var d = new CrashDiagnosis
            {
                Cause = "slomo",
                Title = "The slomo command crashed the server",
                Summary = "Someone ran slomo from the console, the phone app, Discord or an RCON tool. ARK's server crashes when slomo is sent over RCON (it's an ARK bug, not your settings).",
                Confidence = "Sure"
            };
            d.Evidence.Add("Crash report: CheatManager::Slomo");
            d.Steps.Add("Nothing to fix, the server can just be started again.");
            d.Steps.Add("To change game speed, do it in game instead: open the console (Tab), type enablecheats <admin password>, then admincheat slomo 1.");
            d.Steps.Add("If you use another RCON tool or bot, make sure it never sends slomo.");
            return d;
        }

        private static CrashDiagnosis CurseForgeUnreachable(CrashEvidence e, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "curseforge-unreachable",
                Title = "The server couldn't reach CurseForge to check its mods",
                Summary = "Every time it starts, the server asks CurseForge (where ASA mods live) to check its mods. It couldn't get an answer, so it shut itself down.",
                Confidence = "Sure"
            };
            d.Evidence.Add(Clean(m.Value));
            d.Steps.Add("Check this PC's internet is working (open a website).");
            d.Steps.Add("If the internet is fine, CurseForge may be down for a bit. Wait a few minutes and start the server again.");
            d.Steps.Add("A firewall, VPN or ad-blocking DNS (like Pi-hole) can block it too. Allow api.curseforge.com and *.curseforge.com.");
            return d;
        }

        private static CrashDiagnosis ModDownloadFailed(CrashEvidence e, Match m)
        {
            string modText = "";
            Match id = Regex.Match(m.Value, @"\((\d{5,8})\)|\b(\d{6,8})\b");
            if (id.Success && ulong.TryParse(id.Groups[1].Success ? id.Groups[1].Value : id.Groups[2].Value, out ulong modId))
            {
                modText = e.ModNames.TryGetValue(modId, out string? name) && !string.IsNullOrWhiteSpace(name) ? $"{name} ({modId})" : modId.ToString();
            }

            var d = new CrashDiagnosis
            {
                Cause = "mod-download",
                Title = modText.Length > 0 ? $"A mod failed to download: {modText}" : "A mod failed to download or install",
                Summary = "The server stopped because it couldn't download or set up one of its mods.",
                Confidence = "Likely"
            };
            d.Evidence.Add(Clean(m.Value));
            d.Steps.Add("Start it again. Downloads sometimes just fail once.");
            d.Steps.Add(modText.Length > 0
                ? $"If it fails again, turn {modText} off in Manage mods and start the server without it. The mod may have been removed or be mid-update on CurseForge."
                : "If it fails again, turn off the most recently added or updated mod in Manage mods and try again.");
            d.Steps.Add("Check there's free space on the drive and the internet is working.");
            return d;
        }

        private static CrashDiagnosis DiskFull(CrashEvidence e, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "disk-full",
                Title = "The drive is (almost) full",
                Summary = e.DiskFreeGb >= 0
                    ? $"The drive the server is on has only {e.DiskFreeGb:0.0} GB free. ARK needs room to save the world, write logs and download updates."
                    : "Windows said the drive is full. ARK needs room to save the world, write logs and download updates.",
                Confidence = m.Success ? "Sure" : "Likely",
                RestartWontHelp = e.DiskFreeGb >= 0 && e.DiskFreeGb < 0.5
            };
            if (m.Success) d.Evidence.Add(Clean(m.Value));
            d.Steps.Add("Free up space: empty the Recycle Bin, delete old backups you don't need (Backups → Open backups) and old .arkrbf files in the save folder.");
            d.Steps.Add("Lower \"Backups to keep\" in ASCT+ Settings so old ones are cleaned up for you.");
            d.Steps.Add("Then start the server again.");
            return d;
        }

        private static CrashDiagnosis PortInUse(CrashEvidence e, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "port-in-use",
                Title = $"Port {e.GamePort} is already being used",
                Summary = $"The server couldn't open its game port ({e.GamePort}) because something else already has it" +
                          (string.IsNullOrEmpty(e.PortTakenBy) ? "." : $": {e.PortTakenBy}."),
                Confidence = "Sure",
                RestartWontHelp = true
            };
            d.Evidence.Add(Clean(m.Value));
            d.Steps.Add("Check another ARK server isn't set to the same port (each server needs its own, 10 apart is safest).");
            d.Steps.Add("An old copy of this server may still be running: look for ArkAscendedServer.exe in Task Manager and end it.");
            d.Steps.Add("Or change this server's port in Configure, then start it again.");
            return d;
        }

        private static CrashDiagnosis MissingMap(CrashEvidence e, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "missing-map",
                Title = $"The map \"{e.Map}\" couldn't be loaded",
                Summary = "ARK couldn't find or open the map this server is set to. The map name may be misspelled, or it's a mod map that isn't installed.",
                Confidence = "Sure",
                RestartWontHelp = true
            };
            d.Evidence.Add(Clean(m.Value));
            d.Steps.Add("Check the map name in Configure (it ends in _WP, e.g. TheIsland_WP).");
            d.Steps.Add("For a mod map, make sure the map's mod is in the mod list and turned on.");
            d.Steps.Add("If it's an official map, update/validate the server (Update this server) in case files are missing.");
            return d;
        }

        /// <summary>The crash report names a mod's files (anything outside /Game/ and /Script/).</summary>
        private static CrashDiagnosis? CrashInMod(CrashEvidence e, string report)
        {
            Dictionary<string, (ulong id, string name)> packages = ModPackages(e);

            // Blueprint frames look like:  ... self=Foo_C (Foo_C)  [/SCS/Blueprints/Foo]
            foreach (Match frame in Regex.Matches(report, @"\[/([A-Za-z0-9_]+)/[^\]]*\]"))
            {
                string package = frame.Groups[1].Value;
                if (package.Equals("Game", StringComparison.OrdinalIgnoreCase) || package.Equals("Script", StringComparison.OrdinalIgnoreCase) || package.Equals("Engine", StringComparison.OrdinalIgnoreCase)) continue;

                string modText = packages.TryGetValue(package, out var mod)
                    ? (string.IsNullOrWhiteSpace(mod.name) ? mod.id.ToString() : $"{mod.name} ({mod.id})")
                    : package;

                string line = report.Split('\n').FirstOrDefault(l => l.Contains("[/" + package + "/")) ?? frame.Value;
                var d = new CrashDiagnosis
                {
                    Cause = "mod-crash",
                    Title = $"A mod crashed the server: {modText}",
                    Summary = $"ARK's crash report shows it was running code from the mod {modText} when it crashed.",
                    Confidence = "Likely"
                };
                d.Evidence.Add(Clean(line));
                d.Steps.Add("Start it again. If it was a one-off, it may not come back.");
                d.Steps.Add($"If it crashes again, turn {modText} off in Manage mods and see if the crashes stop.");
                d.Steps.Add("Check the mod's CurseForge page for a recent update or known crash, and tell the mod author (send them the crash report from the Logs folder).");
                return d;
            }
            return null;
        }

        private static CrashDiagnosis GameBug(CrashEvidence e, string report, Match m)
        {
            var d = new CrashDiagnosis
            {
                Cause = "game-crash",
                Title = "ARK itself crashed",
                Summary = "The server hit an error inside ARK's own code. There's no sign it was your settings, a mod or the PC.",
                Confidence = "Not sure"
            };
            d.Evidence.Add(Clean(m.Value));

            // What was ARK doing? e.g. "most recently entered (already returned): NPCZoneVolume::OnBeginOverlap"
            Match last = Regex.Match(report, @"most recently entered[^:]*:\s*([^\r\n]+)", Opt);
            Match frame0 = Regex.Match(report, @"\[0\][^\r\n]*?([A-Za-z0-9_]+_C)::", Opt);
            string? doing = frame0.Success ? frame0.Groups[1].Value : last.Success ? last.Groups[1].Value.Trim() : null;
            if (!string.IsNullOrEmpty(doing))
            {
                string? creature = CreatureName(doing);
                if (creature != null) d.Summary += $" It happened while ARK was setting up a creature ({creature}).";
                d.Evidence.Add("Last thing ARK ran: " + doing);
            }

            d.Steps.Add("Start it again. One-off ARK crashes are common and often don't come back.");
            d.Steps.Add("Make sure ARK is up to date (Update this server). Crash fixes come with ARK updates.");
            d.Steps.Add("If it crashes the same way again and again, turn off the mods you added or updated most recently, one at a time, to rule them out.");
            return d;
        }

        private static CrashDiagnosis StoppedFromOutside(CrashEvidence e)
        {
            string? outside = DescribeOutsideStop(e);
            bool midSave = EndsMidSave(e.Log);

            var d = new CrashDiagnosis
            {
                Cause = outside != null && outside.Contains("PC") ? "pc-restart" : "killed",
                Title = outside != null && outside.Contains("PC") ? "The PC restarted or lost power" : "The server was closed without an error",
                Summary = outside ?? "The server's log just stops: no error and no crash report. Something closed it from outside, like Task Manager, " +
                                     "another program, Windows ending it, or the PC freezing.",
                Confidence = outside != null ? "Likely" : "Not sure"
            };

            string lastLine = LastLines(e.Log, 1).FirstOrDefault() ?? "";
            if (lastLine.Length > 0) d.Evidence.Add("Last line in the log: " + Clean(lastLine));

            if (midSave)
            {
                d.Summary += " It was in the middle of saving the world, so the save could be damaged.";
                d.Steps.Add("Start the server. If it crashes again within a few seconds, the save was damaged: ASCT+ will tell you and which backup to restore.");
            }
            else
            {
                d.Steps.Add("The server can just be started again.");
            }
            d.Steps.Add("If the PC restarted on its own, check Windows Update's active hours, power settings (sleep), and the power supply or UPS.");
            d.Steps.Add("If nothing restarted, check nothing else (another server manager, a script, Task Manager) is closing ArkAscendedServer.exe.");
            return d;
        }

        private static CrashDiagnosis Unknown(CrashEvidence e)
        {
            var d = new CrashDiagnosis
            {
                Cause = "unknown",
                Title = "No clear reason found",
                Summary = "There's no server log or crash report for this run, so there's nothing to go on. The server may have closed before it got far enough to write one.",
                Confidence = "Not sure"
            };
            d.Steps.Add("Start it again and watch the Server log tab.");
            d.Steps.Add("If it closes straight away, update/validate the server files (Update this server) and check the folder path has no odd characters.");
            return d;
        }

        // ------------------------------------------------------------------ server running but not online

        private static CrashDiagnosis AnalyzeRunning(CrashEvidence e)
        {
            TimeSpan running = e.ProcessStart.HasValue ? DateTime.Now - e.ProcessStart.Value : TimeSpan.Zero;
            TimeSpan quiet = e.LogLastWrite.HasValue ? DateTime.Now - e.LogLastWrite.Value : TimeSpan.Zero;
            string last = LastLines(e.Log, 1).FirstOrDefault() ?? "";
            string step = DescribeLoadingStep(e, last);

            if (e.IsOnline)
            {
                return new CrashDiagnosis
                {
                    Cause = "online",
                    Title = "The server is running fine",
                    Summary = "It's online and players can join. Nothing to diagnose right now.",
                    Confidence = "Sure"
                };
            }

            var d = new CrashDiagnosis
            {
                Cause = "stuck-loading",
                Title = quiet > TimeSpan.FromMinutes(10) ? "The server looks stuck while starting" : "The server is still starting",
                Summary = $"It has been starting for {Describe(running)}. Right now it's {step}" +
                          (quiet > TimeSpan.FromMinutes(2) ? $", and the log hasn't changed for {Describe(quiet)}." : "."),
                Confidence = quiet > TimeSpan.FromMinutes(10) ? "Likely" : "Not sure"
            };
            if (last.Length > 0) d.Evidence.Add("Last line in the log: " + Clean(last));

            if (quiet <= TimeSpan.FromMinutes(10))
            {
                d.Steps.Add("Give it a few more minutes. Big maps, many mods or a first start (downloading mods) can take 5–15 minutes.");
            }
            else
            {
                d.Steps.Add("Stop it and start it again.");
                if (step.Contains("mod")) d.Steps.Add("If it stops at the same mod again, turn that mod off in Manage mods.");
                d.Steps.Add("If it never shows up in the server list, check the PC has a graphics card or driver Windows can use (ARK's server needs one, even without a screen).");
            }
            return d;
        }

        private static string DescribeLoadingStep(CrashEvidence e, string line)
        {
            Match mod = Regex.Match(line, @"Loading Mod ShooterGame/Mods/\d+/(\d+)_", Opt);
            if (mod.Success && ulong.TryParse(mod.Groups[1].Value, out ulong id))
                return $"loading the mod {(e.ModNames.TryGetValue(id, out string? n) && !string.IsNullOrWhiteSpace(n) ? $"{n} ({id})" : id.ToString())}";
            if (Regex.IsMatch(line, @"LogCFCore|Download", Opt)) return "downloading or checking mods with CurseForge";
            if (Regex.IsMatch(line, @"HibernationLoad|Loading save|LoadOperation|SaveManager|Crop Plot|Structures", Opt)) return "loading the world save (big saves take a few minutes)";
            if (Regex.IsMatch(line, @"Explorer Note|Primal Game Data|ServerStreaming", Opt)) return "loading the map";
            if (Regex.IsMatch(line, @"Ticking", Opt)) return "waiting for the game to finish starting";
            return "loading";
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>"The PC restarted at 6:31 PM, right after the server's last log line (6:29 PM)."</summary>
        private static string? DescribeOutsideStop(CrashEvidence e)
        {
            if (e.PcStartedAt.HasValue && e.LogLastWrite.HasValue && e.PcStartedAt.Value > e.LogLastWrite.Value &&
                e.PcStartedAt.Value - e.LogLastWrite.Value < TimeSpan.FromHours(12))
            {
                return $"The PC started up at {e.PcStartedAt.Value:h:mm tt}, after the server's last log line at {e.LogLastWrite.Value:h:mm tt}, " +
                       "so the PC restarted, lost power or was switched off while the server was running.";
            }
            return null;
        }

        private static bool EndsMidSave(string log)
        {
            List<string> lines = LastLines(log, 6);
            int save = lines.FindLastIndex(l => l.Contains("Saving world...", StringComparison.OrdinalIgnoreCase));
            int done = lines.FindLastIndex(l => l.Contains("World Save Complete", StringComparison.OrdinalIgnoreCase));
            return save >= 0 && save > done;
        }

        /// <summary>Mod package folder → (mod id, name), from "Loading Mod ShooterGame/Mods/83374/933099_9591467/SCS/Content/...".</summary>
        private static Dictionary<string, (ulong id, string name)> ModPackages(CrashEvidence e)
        {
            var result = new Dictionary<string, (ulong, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(e.Log ?? "", @"Mods/\d+/(\d+)_\d+/([A-Za-z0-9_]+)/", Opt))
            {
                if (!ulong.TryParse(m.Groups[1].Value, out ulong id)) continue;
                string name = e.ModNames.TryGetValue(id, out string? n) ? n ?? "" : "";
                result[m.Groups[2].Value] = (id, name);
            }
            // The crash report also lists "  Name (id)" for active mods
            foreach (Match m in Regex.Matches(e.CrashReport ?? "", @"^\s+(.+?) \((\d{5,8})\)\s*$", Opt | RegexOptions.Multiline))
            {
                if (ulong.TryParse(m.Groups[2].Value, out ulong id) && !e.ModNames.ContainsKey(id)) e.ModNames[id] = m.Groups[1].Value.Trim();
            }
            return result;
        }

        /// <summary>"YiLing_AnimBP_C" → "YiLing", "Megaraptor_AnimBlueprint_C" → "Megaraptor".</summary>
        private static string? CreatureName(string text)
        {
            Match m = Regex.Match(text, @"\b([A-Z][A-Za-z]+?)_(?:AnimBP|AnimBlueprint|Character_BP)", RegexOptions.CultureInvariant);
            return m.Success && !m.Groups[1].Value.StartsWith("Dino", StringComparison.Ordinal) ? m.Groups[1].Value : null;
        }

        private static List<string> DescribeRecentChanges(CrashEvidence e)
        {
            var changes = new List<string>();
            foreach (var (time, message) in e.RecentActivity)
            {
                if (Regex.IsMatch(message, @"^(Mod list changed|Mods? (added|removed|turned)|Game settings changed|Wild baby|Live rates|Launch arguments|Updated|Update installed|Server updated|Restored|Phone app: edited|Extra launch)", Opt))
                {
                    changes.Add($"{time:MMM d, h:mm tt}: {message}");
                }
            }
            return changes.TakeLast(6).ToList();
        }

        private static Match Find(string text, string pattern) => Regex.Match(text ?? "", pattern, Opt);

        private static double LastNumber(string text, string pattern)
        {
            MatchCollection all = Regex.Matches(text ?? "", pattern, Opt | RegexOptions.Multiline);
            if (all.Count == 0) return 0;
            return double.TryParse(all[^1].Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        }

        private static List<string> LastLines(string text, int count)
        {
            var lines = (text ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
            return lines.Skip(Math.Max(0, lines.Count - count)).ToList();
        }

        /// <summary>Drops the "[2026.12.20-00.53.06:738][ 22]" prefix and trims.</summary>
        private static string Clean(string line)
        {
            line = Regex.Replace(line ?? "", @"^\s*\[\d{4}\.\d{2}\.\d{2}-[\d.:]+\]\[\s*\d+\]", "").Trim();
            return line.Length > 220 ? line.Substring(0, 219) + "…" : line;
        }

        private static string Safe(string map) => string.IsNullOrWhiteSpace(map) ? "<map>_WP" : map;

        private static string Describe(TimeSpan t) =>
            t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} minute{((int)t.TotalMinutes == 1 ? "" : "s")}" : $"{Math.Max(1, (int)t.TotalSeconds)} seconds";
    }
}
