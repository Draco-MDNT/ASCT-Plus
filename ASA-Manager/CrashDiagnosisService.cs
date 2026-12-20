using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Collects what's needed to explain a crash (the server's log, ARK's crash report, the PC's memory and
    /// restart time, recent changes in ASCT+) and hands it to <see cref="CrashAnalyzer"/>. Keeps the latest
    /// diagnosis per server so the server page, phone app and Discord can show it.
    /// </summary>
    internal static class CrashDiagnosisService
    {
        private static readonly ConcurrentDictionary<int, CrashDiagnosis> latest = new ConcurrentDictionary<int, CrashDiagnosis>();

        /// <summary>Raised (on the UI thread) when a new crash diagnosis is ready.</summary>
        public static event Action<int>? DiagnosisReady;

        /// <summary>The diagnosis of this server's most recent crash this session, or null.</summary>
        public static CrashDiagnosis? GetLatest(int serverID) => latest.TryGetValue(serverID, out CrashDiagnosis? d) ? d : null;

        /// <summary>Forget the last crash (e.g. once the server has been online for a while).</summary>
        public static void Clear(int serverID) => latest.TryRemove(serverID, out _);

        internal static void Store(int serverID, CrashDiagnosis diagnosis)
        {
            latest[serverID] = diagnosis;
            try { DiagnosisReady?.Invoke(serverID); } catch (Exception) { }
        }

        /// <summary>
        /// Explains why this server crashed (or, if it's running but not online yet, why it's still starting).
        /// Call on the UI thread; the file reading happens in the background.
        /// </summary>
        /// <param name="justCrashed">True when called right after a crash: the current log is the one that crashed.</param>
        public static async Task<CrashDiagnosis> DiagnoseAsync(ASCTServerConfig server, bool justCrashed = false, int crashesRecently = 0, DateTime? runStartedAt = null)
        {
            // Read what we need from ASCT+ here, on the UI thread
            var evidence = new CrashEvidence
            {
                ServerName = server.Name,
                Map = server.Map ?? "",
                GamePort = server.GamePort,
                IsRunning = !justCrashed && server.IsRunning,
                IsOnline = !justCrashed && server.ProcessManager.OnlineDetected,
                CrashesRecently = crashesRecently,
                SaveFolder = SaveFolderFor(server)
            };

            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            foreach (ulong id in server.modIDs)
            {
                try { evidence.ModNames[id] = config.GetModDisplayName(id) ?? ""; } catch (Exception) { }
            }

            foreach (ASCTServerConfig other in config.Servers.Where(s => s.ID != server.ID && s.IsRunning))
            {
                double gb = ServerMonitor.GetMemoryGb(other.ID);
                if (gb > 0.5) evidence.OtherServers.Add((other.Name, gb));
            }

            if (evidence.IsRunning)
            {
                DateTime started = server.ProcessManager.StartedAt;
                evidence.ProcessStart = started > DateTime.MinValue ? started : null;
            }
            else if (runStartedAt.HasValue && runStartedAt.Value > DateTime.MinValue)
            {
                evidence.LastRunLength = DateTime.Now - runStartedAt.Value;
            }

            string gameDir = server.GameDirectory ?? "";
            string serverName = server.Name;

            // Give ARK a moment to finish writing its crash report
            if (justCrashed) await Task.Delay(2500);

            return await Task.Run(() =>
            {
                try
                {
                    ReadFiles(evidence, gameDir, serverName, justCrashed);
                    return CrashAnalyzer.Analyze(evidence);
                }
                catch (Exception ex)
                {
                    return new CrashDiagnosis
                    {
                        Cause = "error",
                        Title = "Couldn't read the server's logs",
                        Summary = ex.Message,
                        Confidence = "Not sure"
                    };
                }
            });
        }

        // ---------------------------------------------------------------- files

        private static void ReadFiles(CrashEvidence e, string gameDir, string serverName, bool justCrashed)
        {
            string logsDir = Path.Combine(gameDir, "ShooterGame", "Saved", "Logs");

            // ASCT+'s own history for this server: when it crashed, and when it was stopped on purpose
            List<(DateTime time, string message)> history = new List<(DateTime, string)>();
            try
            {
                history = ActivityLog.Read(3000).Where(a => a.Server == serverName).OrderBy(a => a.Time).Select(a => (a.Time, a.Message)).ToList();
            }
            catch (Exception) { }

            // Which log? Right after a crash (or while running) it's the current one. Otherwise work out
            // whether the last run crashed; if it was stopped normally, explain the most recent crash instead.
            string? logPath = null;
            if (Directory.Exists(logsDir))
            {
                var logs = new DirectoryInfo(logsDir).GetFiles("ShooterGame*.log")
                    .OrderByDescending(f => f.LastWriteTime).Take(12).ToList();
                FileInfo? current = logs.FirstOrDefault(f => f.Name.Equals("ShooterGame.log", StringComparison.OrdinalIgnoreCase)) ?? logs.FirstOrDefault();

                if (justCrashed || e.IsRunning)
                {
                    logPath = current?.FullName;
                }
                else if (logs.Count > 0)
                {
                    FileInfo last = logs[0];
                    if (RunCrashed(last, history))
                    {
                        logPath = last.FullName;
                    }
                    else
                    {
                        // Stopped normally. Was there a crash in the last day? Explain that one.
                        DateTime? crash = history.Where(h => IsCrashEntry(h.message) && DateTime.Now - h.time < TimeSpan.FromHours(24))
                                                 .Select(h => (DateTime?)h.time).LastOrDefault();
                        FileInfo? crashed = crash.HasValue
                            ? logs.Where(f => f.LastWriteTime <= crash.Value.AddSeconds(30) && crash.Value - f.LastWriteTime < TimeSpan.FromMinutes(30))
                                  .OrderByDescending(f => f.LastWriteTime).FirstOrDefault()
                            : null;

                        if (crashed != null)
                        {
                            logPath = crashed.FullName;
                        }
                        else
                        {
                            e.Log = "";
                            e.LastStopWasClean = true;
                            e.LogFile = last.FullName;
                            e.LogLastWrite = last.LastWriteTime;
                            return;
                        }
                    }
                }
            }

            DateTime? logStart = null;
            if (logPath != null)
            {
                e.LogFile = logPath;
                e.LogLastWrite = File.GetLastWriteTime(logPath);
                e.Log = ReadTail(logPath, 1024 * 1024);

                // ASA writes UTC times: "[2026.12.20-00.53.00:087]"
                Match first = Regex.Match(ReadHead(logPath, 4096), @"\[(\d{4})\.(\d{2})\.(\d{2})-(\d{2})\.(\d{2})\.(\d{2}):\d+\]");
                if (first.Success)
                {
                    try
                    {
                        var utc = new DateTime(int.Parse(first.Groups[1].Value), int.Parse(first.Groups[2].Value), int.Parse(first.Groups[3].Value),
                                               int.Parse(first.Groups[4].Value), int.Parse(first.Groups[5].Value), int.Parse(first.Groups[6].Value), DateTimeKind.Utc);
                        logStart = utc.ToLocalTime();
                    }
                    catch (Exception) { }
                }
                if (!justCrashed && logStart.HasValue && e.LastRunLength == null && e.LogLastWrite > logStart) e.LastRunLength = e.LogLastWrite - logStart;
            }

            // ARK's crash report written by this run (".crashstack" is UTF-16, crashcallstack.txt UTF-8)
            if (Directory.Exists(logsDir) && e.LogLastWrite.HasValue)
            {
                DateTime from = (logStart ?? e.LogLastWrite.Value.AddHours(-12)).AddMinutes(-1);
                DateTime to = e.LogLastWrite.Value.AddMinutes(3);
                FileInfo? report = new DirectoryInfo(logsDir).GetFiles("*.crashstack")
                    .Concat(new DirectoryInfo(logsDir).GetFiles("crashcallstack.txt"))
                    .Where(f => f.LastWriteTime >= from && f.LastWriteTime <= to)
                    .OrderByDescending(f => f.LastWriteTime)
                    .FirstOrDefault();
                if (report != null)
                {
                    e.CrashReportFile = report.FullName;
                    e.CrashReport = ReadText(report.FullName, 256 * 1024);
                }
            }

            // When did Windows start? (a PC restart or power cut explains a log that just stops)
            try { e.PcStartedAt = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64); } catch (Exception) { }

            // Disk space
            try
            {
                string? root = Path.GetPathRoot(Path.GetFullPath(gameDir));
                if (!string.IsNullOrEmpty(root)) e.DiskFreeGb = new DriveInfo(root).AvailableFreeSpace / 1024d / 1024 / 1024;
            }
            catch (Exception) { }

            // Memory (RAM and RAM + page file)
            try
            {
                var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref status))
                {
                    e.PcRamGb = status.ullTotalPhys / 1024d / 1024 / 1024;
                    e.PcCommitLimitGb = status.ullTotalPageFile / 1024d / 1024 / 1024;
                }
            }
            catch (Exception) { }

            // Is something else on the game port now?
            try
            {
                if (!e.IsRunning && e.GamePort > 0 &&
                    IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == e.GamePort))
                {
                    e.PortTakenBy = "another program (possibly an old copy of this server still running)";
                }
            }
            catch (Exception) { }

            // What changed on this server in the day before?
            DateTime until = e.LogLastWrite ?? DateTime.Now;
            e.RecentActivity = history.Where(h => h.time <= until.AddMinutes(1) && until - h.time < TimeSpan.FromHours(24)).ToList();

            // How many times did it crash in the 30 minutes up to this crash? (when called on demand)
            if (!justCrashed && e.CrashesRecently == 0)
            {
                e.CrashesRecently = history.Count(h => IsCrashEntry(h.message) &&
                                                       h.time <= until.AddMinutes(2) && until - h.time < TimeSpan.FromMinutes(30));
            }

            // Save files a damaged save could be replaced with (ARK's own timestamped copies), newest first
            try
            {
                if (Directory.Exists(e.SaveFolder))
                {
                    DateTime before = e.LogLastWrite ?? DateTime.Now;
                    string main = (e.Map ?? "") + ".ark";
                    e.RestoreCandidates = new DirectoryInfo(e.SaveFolder).GetFiles()
                        .Where(f => (f.Extension.Equals(".ark", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".arkrbf", StringComparison.OrdinalIgnoreCase))
                                    && !f.Name.Equals(main, StringComparison.OrdinalIgnoreCase)
                                    && f.Length > 1024 * 1024
                                    && f.LastWriteTime <= before.AddSeconds(5))
                        .OrderByDescending(f => f.LastWriteTime)
                        .Take(6)
                        .Select(f => (f.Name, f.LastWriteTime, f.Extension.Equals(".arkrbf", StringComparison.OrdinalIgnoreCase) ? "rollback copy" : "timed backup"))
                        .ToList();

                    FileInfo? anti = new DirectoryInfo(e.SaveFolder).GetFiles("*AntiCorruptionBackup.bak").OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                    if (anti != null && e.LogLastWrite.HasValue && anti.LastWriteTime >= e.LogLastWrite.Value.AddMinutes(-2)) e.AntiCorruptionBackup = anti.Name;
                }
            }
            catch (Exception) { }
        }

        /// <summary>The map's save folder, e.g. ...\SavedArks\Dragontopia_WP (ASA keeps each map in its own folder).</summary>
        public static string SaveFolderFor(ASCTServerConfig server)
        {
            string savedArks = BackupManager.GetSavedArksFolder(server);
            string mapFolder = Path.Combine(savedArks, server.Map ?? "");
            return !string.IsNullOrEmpty(server.Map) && Directory.Exists(mapFolder) ? mapFolder : savedArks;
        }

        private static readonly Regex CrashSignature = new Regex(
            @"SQL database is corrupt|save game is compromised|Fatal error|Ran out of memory|paging file is too small|Handshake verify mods failed|Unhandled Exception|ERROR!!!|EXCEPTION_ACCESS_VIOLATION",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CleanEnd = new Regex(@"Log file closed|DestroyASAClustersFolderMutex|LogExit: Exiting", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>An activity entry ServerMonitor writes when a server crashes.</summary>
        private static bool IsCrashEntry(string message) =>
            message.Contains("stopped unexpectedly", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(message, @"^ERROR: The server crashed \d+ times", RegexOptions.IgnoreCase);

        /// <summary>An activity entry for a stop someone asked for (Stop button, daily restart, update, phone, Discord...).</summary>
        private static bool IsIntentionalStop(string message) =>
            !IsCrashEntry(message) &&
            Regex.IsMatch(message, @"Server stopped|Server shut down|Asking server to shut down|Stopping|shutting down|Restart (?:starting|finished)|Updating|Exit", RegexOptions.IgnoreCase);

        /// <summary>
        /// Did the run that wrote this log crash? Yes if the log shows an error, or ASCT+ saw it crash. No if the log
        /// ends with a normal shutdown, or ASCT+ stopped it on purpose around that time. Otherwise (the log just stops
        /// and ASCT+ has no record of it) it was closed from outside or the PC went down: count that as a crash too.
        /// </summary>
        private static bool RunCrashed(FileInfo log, List<(DateTime time, string message)> history)
        {
            string tail;
            try { tail = ReadTail(log.FullName, 96 * 1024); } catch (Exception) { return false; }

            if (CrashSignature.IsMatch(tail)) return true;

            DateTime end = log.LastWriteTime;
            if (history.Any(h => IsCrashEntry(h.message) && h.time >= end.AddMinutes(-1) && h.time <= end.AddMinutes(2))) return true;
            if (CleanEnd.IsMatch(LastLinesOf(tail, 3))) return false;
            if (history.Any(h => IsIntentionalStop(h.message) && h.time >= end.AddMinutes(-3) && h.time <= end.AddMinutes(3))) return false;
            return true;
        }

        private static string LastLinesOf(string text, int count)
        {
            string[] lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToArray();
            return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - count)));
        }

        private static string ReadTail(string path, int maxBytes)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
            using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        private static string ReadHead(string path, int maxBytes)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Math.Min(maxBytes, (int)Math.Min(int.MaxValue, fs.Length))];
            int read = fs.Read(buffer, 0, buffer.Length);
            return Encoding.UTF8.GetString(buffer, 0, read);
        }

        /// <summary>Reads a text file whatever its encoding (ARK's .crashstack files are UTF-16).</summary>
        internal static string ReadText(string path, int maxBytes)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Math.Min(maxBytes, (int)Math.Min(int.MaxValue, fs.Length))];
            int read = fs.Read(buffer, 0, buffer.Length);
            if (read >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE) return Encoding.Unicode.GetString(buffer, 2, read - 2);
            if (read >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(buffer, 2, read - 2);
            if (read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF) return Encoding.UTF8.GetString(buffer, 3, read - 3);
            // UTF-16 without a BOM: every other byte is 0
            if (read >= 4 && buffer[1] == 0 && buffer[3] == 0) return Encoding.Unicode.GetString(buffer, 0, read);
            return Encoding.UTF8.GetString(buffer, 0, read);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);
    }
}
