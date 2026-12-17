using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ARKServerCreationTool
{
    /// <summary>
    /// One history of everything that happens to the servers (starts, stops, restarts, crashes,
    /// backups, updates...). Kept in ASCT_RestartLog.txt so older entries carry over.
    /// </summary>
    internal static class ActivityLog
    {
        public static string FileName => AppPaths.ActivityLogPath;
        private const long MaxBytes = 5 * 1024 * 1024;
        private static readonly object fileLock = new object();

        private static readonly Regex LineRegex = new Regex(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}) \[(.*?)\] (.*)$", RegexOptions.Compiled);

        public class Entry
        {
            public DateTime Time { get; set; }
            public string Server { get; set; } = "";
            public string Message { get; set; } = "";
            public string TimeText => Time.ToString("MMM d  h:mm:ss tt");

            /// <summary>"Error", "Warning", "Good" or "Normal", used for colours.</summary>
            public string Kind
            {
                get
                {
                    if (Message.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase)) return "Error";
                    if (Message.StartsWith("WARNING", StringComparison.OrdinalIgnoreCase) || Message.Contains("crash", StringComparison.OrdinalIgnoreCase)) return "Warning";
                    if (Message.Contains("online", StringComparison.OrdinalIgnoreCase) || Message.Contains("finished", StringComparison.OrdinalIgnoreCase)
                        || Message.StartsWith("Backup saved", StringComparison.OrdinalIgnoreCase) || Message.Contains("up to date", StringComparison.OrdinalIgnoreCase)) return "Good";
                    return "Normal";
                }
            }
        }

        public static void Write(string serverName, string message)
        {
            try
            {
                lock (fileLock)
                {
                    // Keep the file from growing forever: start a new one and keep the previous as .old
                    var info = new FileInfo(FileName);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        File.Copy(FileName, FileName + ".old", true);
                        File.WriteAllText(FileName, string.Empty);
                    }

                    File.AppendAllText(FileName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{serverName}] {message}{Environment.NewLine}");
                }
            }
            catch (Exception)
            {
                // Logging must never break anything
            }
        }

        /// <summary>Newest entries first.</summary>
        public static List<Entry> Read(int max = 3000)
        {
            var entries = new List<Entry>();
            try
            {
                if (!File.Exists(FileName)) return entries;

                string[] lines;
                lock (fileLock)
                {
                    using var fs = new FileStream(FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(fs);
                    lines = reader.ReadToEnd().Split('\n');
                }

                foreach (string raw in lines.Reverse())
                {
                    Match match = LineRegex.Match(raw.TrimEnd('\r'));
                    if (!match.Success) continue;

                    entries.Add(new Entry
                    {
                        Time = DateTime.TryParse(match.Groups[1].Value, out DateTime t) ? t : DateTime.MinValue,
                        Server = match.Groups[2].Value,
                        Message = match.Groups[3].Value
                    });

                    if (entries.Count >= max) break;
                }
            }
            catch (Exception)
            {
            }
            return entries;
        }

        public static long FileLength()
        {
            try { return File.Exists(FileName) ? new FileInfo(FileName).Length : 0; }
            catch (Exception) { return 0; }
        }
    }
}
