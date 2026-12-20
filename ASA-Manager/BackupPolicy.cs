using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ARKServerCreationTool
{
    /// <summary>One backup zip, as far as the keep rules are concerned.</summary>
    public class BackupFile
    {
        public string Name = "";
        public DateTime Time;
        public long Size;
        public string Reason = "";
        /// <summary>Flagged when it was made (save looked damaged or much smaller than before): "-CHECK" in the name.</summary>
        public bool Suspicious;
        /// <summary>Made right before an update or a restore. Kept separately so frequent timed backups can't push them out.</summary>
        public bool Safety;
    }

    /// <summary>
    /// The rules for which backups to keep, and when timed backups are due. No file access here, so it can be tested.
    /// </summary>
    public static class BackupPolicy
    {
        // ---------------------------------------------------------------- presets

        /// <summary>Timed backup presets shown in Configure and the phone app (minutes, label). 0 = off.</summary>
        public static readonly (int minutes, string label)[] Presets =
        {
            (0, "Off"),
            (30, "Every 30 minutes"),
            (60, "Every hour"),
            (120, "Every 2 hours"),
            (180, "Every 3 hours"),
            (360, "Every 6 hours"),
            (720, "Every 12 hours"),
            (1440, "Once a day")
        };

        public const int MinIntervalMinutes = 10;
        public const int MaxIntervalMinutes = 7 * 24 * 60;

        /// <summary>"Every 2 hours", "Every 45 minutes", "Every 1 h 30 min", "Off".</summary>
        public static string DescribeInterval(int minutes)
        {
            if (minutes <= 0) return "Off";
            var preset = Presets.FirstOrDefault(p => p.minutes == minutes);
            if (preset.label != null) return preset.label;
            if (minutes % 60 == 0) return $"Every {minutes / 60} hours";
            if (minutes < 60) return $"Every {minutes} minutes";
            return $"Every {minutes / 60} h {minutes % 60} min";
        }

        /// <summary>
        /// Reads what someone typed as a custom interval: "45", "45m", "90 min", "1.5h", "2 hours", "1h30m", "1:30".
        /// Plain numbers are minutes. Returns false if it's not a time.
        /// </summary>
        public static bool TryParseInterval(string text, out int minutes)
        {
            minutes = 0;
            string t = (text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (t.Length == 0) return false;

            Match hm = Regex.Match(t, @"^(\d{1,3}):(\d{1,2})$");
            if (hm.Success) { minutes = int.Parse(hm.Groups[1].Value) * 60 + int.Parse(hm.Groups[2].Value); return Valid(minutes); }

            Match both = Regex.Match(t, @"^(\d+(?:\.\d+)?)h(?:ours?|rs?)?(\d+)m(?:in(?:utes?|s)?)?$");
            if (both.Success)
            {
                minutes = (int)Math.Round(double.Parse(both.Groups[1].Value, CultureInfo.InvariantCulture) * 60) + int.Parse(both.Groups[2].Value);
                return Valid(minutes);
            }

            Match one = Regex.Match(t, @"^(\d+(?:\.\d+)?)(m|min|mins|minute|minutes|h|hr|hrs|hour|hours|d|day|days)?$");
            if (!one.Success) return false;
            double value = double.Parse(one.Groups[1].Value, CultureInfo.InvariantCulture);
            string unit = one.Groups[2].Value;
            double factor = unit.StartsWith("h") ? 60 : unit.StartsWith("d") ? 1440 : 1;
            minutes = (int)Math.Round(value * factor);
            return Valid(minutes);

            static bool Valid(int m) => m >= MinIntervalMinutes && m <= MaxIntervalMinutes;
        }

        // ---------------------------------------------------------------- time window

        /// <summary>Is <paramref name="now"/> between from and to? Works across midnight (e.g. 18:00 to 02:00). from == to means all day.</summary>
        public static bool IsWithinWindow(TimeSpan now, TimeSpan from, TimeSpan to)
        {
            if (from == to) return true;
            return from < to ? now >= from && now < to : now >= from || now < to;
        }

        /// <summary>
        /// When the next timed backup is due: last backup + interval, moved to the start of the window if that's outside it.
        /// Null when timed backups are off.
        /// </summary>
        public static DateTime? NextDue(DateTime? lastBackup, int intervalMinutes, bool windowEnabled, TimeSpan from, TimeSpan to, DateTime now)
        {
            if (intervalMinutes <= 0) return null;
            DateTime due = lastBackup.HasValue ? lastBackup.Value.AddMinutes(intervalMinutes) : now;
            if (due < now) due = now;

            if (windowEnabled && from != to && !IsWithinWindow(due.TimeOfDay, from, to))
            {
                DateTime start = due.Date + from;
                if (start < due) start = start.AddDays(1);
                due = start;
            }
            return due;
        }

        // ---------------------------------------------------------------- names

        private static readonly Regex NamePattern = new Regex(@"^(\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2})_(.+?)\.zip$", RegexOptions.IgnoreCase);

        /// <summary>Reads "2026-12-19_22-00-00_timed-CHECK.zip" into time, reason and flags.</summary>
        public static BackupFile Describe(string name, DateTime fileTime, long size)
        {
            var b = new BackupFile { Name = name, Time = fileTime, Size = size };
            Match m = NamePattern.Match(name);
            string rest = name;
            if (m.Success)
            {
                if (DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t)) b.Time = t;
                rest = m.Groups[2].Value;
            }
            else
            {
                rest = System.IO.Path.GetFileNameWithoutExtension(name);
            }

            b.Suspicious = Regex.IsMatch(rest, @"-CHECK(?:-\d+)?$", RegexOptions.IgnoreCase);
            rest = Regex.Replace(rest, @"-CHECK(?=$|-\d+$)", "", RegexOptions.IgnoreCase);
            rest = Regex.Replace(rest, @"-\d+$", "");
            b.Reason = rest.ToLowerInvariant();
            b.Safety = b.Reason.StartsWith("before-update") || b.Reason.StartsWith("before-restore");
            return b;
        }

        /// <summary>Short label for the Backups tab and phone: "Every 2 hours (timed)" → "Timed".</summary>
        public static string ReasonLabel(string reason) => reason switch
        {
            "timed" => "Timed",
            "manual" => "Made by you",
            "phone" => "From the phone app",
            "discord" => "From Discord",
            "before-update" => "Before an update",
            "before-restore" => "Before a restore",
            _ => reason.Length == 0 ? "Backup" : char.ToUpperInvariant(reason[0]) + reason.Substring(1).Replace('-', ' ')
        };

        // ---------------------------------------------------------------- keeping

        /// <summary>
        /// Which backups to delete. Keeps:
        /// - the newest <paramref name="keep"/> normal backups (timed, manual, phone, Discord...),
        /// - the newest <paramref name="keep"/> safety backups (before an update or a restore), counted separately,
        /// - the newest backup of each of the last <paramref name="dailyDays"/> days,
        /// - every flagged ("-CHECK") backup from the last 30 days,
        /// and deletes nothing at all while the newest backup is flagged, so a bad save can't push out the good ones.
        /// </summary>
        public static List<BackupFile> ToDelete(IEnumerable<BackupFile> backups, int keep, int dailyDays, DateTime now)
        {
            List<BackupFile> all = backups.OrderByDescending(b => b.Time).ThenByDescending(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (all.Count == 0) return new List<BackupFile>();

            // Newest one looks wrong: keep everything until someone checks it
            if (all[0].Suspicious) return new List<BackupFile>();

            keep = Math.Max(1, keep);
            var kept = new HashSet<BackupFile>();

            foreach (BackupFile b in all.Where(b => !b.Safety && !b.Suspicious).Take(keep)) kept.Add(b);
            foreach (BackupFile b in all.Where(b => b.Safety && !b.Suspicious).Take(keep)) kept.Add(b);

            if (dailyDays > 0)
            {
                DateTime firstDay = now.Date.AddDays(-(dailyDays - 1));
                foreach (var day in all.Where(b => !b.Suspicious && b.Time.Date >= firstDay).GroupBy(b => b.Time.Date))
                {
                    kept.Add(day.First()); // newest of that day
                }
            }

            foreach (BackupFile b in all.Where(b => b.Suspicious && now - b.Time < TimeSpan.FromDays(30))) kept.Add(b);

            return all.Where(b => !kept.Contains(b)).ToList();
        }

        /// <summary>
        /// Is a new backup suspicious compared with the last good one? Returns the reason, or null if it looks fine.
        /// </summary>
        public static string? CheckNewBackup(long newSize, long? previousGoodSize, bool saveHeaderOk, bool saveFound)
        {
            if (!saveFound) return "the world save file wasn't found";
            if (!saveHeaderOk) return "the world save file doesn't look like a valid ARK save";
            if (previousGoodSize is long prev && prev > 5L * 1024 * 1024 && newSize < prev * 0.5)
            {
                return $"it's much smaller than the last backup ({newSize / 1048576} MB, was {prev / 1048576} MB)";
            }
            return null;
        }
    }
}
