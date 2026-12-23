using System;
using System.Collections.Generic;
using System.Linq;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Players per clock hour for the dashboard chart: how many different people were on at any time in that hour,
    /// not how many were on at once. Someone who moves between servers, or leaves and comes back, counts once.
    /// </summary>
    internal static class PlayerHours
    {
        public sealed class Seen
        {
            public DateTime Time;
            public int Players;                                      // on at that moment, -1 = unknown
            public IReadOnlyCollection<string> Ids = Array.Empty<string>();   // everyone seen since the last sample
        }

        public sealed class Hour
        {
            public DateTime From;
            public bool HasData;
            public int Players;
            public string Label => $"{From:h tt} to {From.AddHours(1):h tt}";
        }

        public static List<Hour> Count(IEnumerable<Seen> samples, DateTime now, int hours = 24)
        {
            DateTime thisHour = now.Date.AddHours(now.Hour);
            var byHour = samples.GroupBy(s => s.Time.Date.AddHours(s.Time.Hour)).ToDictionary(g => g.Key, g => g.ToList());
            var result = new List<Hour>();

            for (int i = hours - 1; i >= 0; i--)
            {
                var hour = new Hour { From = thisHour.AddHours(-i) };
                if (byHour.TryGetValue(hour.From, out List<Seen>? list))
                {
                    int different = list.SelectMany(s => s.Ids).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                    // If names couldn't be read, at least the most that were on at once
                    int atOnce = list.GroupBy(s => new DateTime(s.Time.Year, s.Time.Month, s.Time.Day, s.Time.Hour, s.Time.Minute, 0))
                                     .Max(minute => minute.Sum(s => Math.Max(0, s.Players)));
                    hour.HasData = true;
                    hour.Players = Math.Max(different, atOnce);
                }
                result.Add(hour);
            }
            return result;
        }
    }
}
