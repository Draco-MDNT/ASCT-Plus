using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Finds the official maps that ship with the installed ARK server files.
    /// Every server update comes with Manifest_UFSFiles_Win64.txt, which lists all game files,
    /// including each map (ShooterGame/Content/Maps/&lt;Map&gt;/&lt;Map&gt;_WP.umap). So when Wildcard
    /// adds a map, it shows up here after the next update, no ASCT update needed.
    /// </summary>
    internal static class OfficialMaps
    {
        private static readonly Regex MapLine = new Regex(@"^ShooterGame/Content/(?:Maps|Mods)/([^/\t]+)/([^/\t]+)_WP\.umap", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static List<string>? cached;
        private static string? cachedFrom;
        private static DateTime cachedStamp;

        /// <summary>The newest manifest among your installed servers, or null if none is installed yet.</summary>
        private static string? FindNewestManifest()
        {
            string? best = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (ASCTServerConfig server in ASCTGlobalConfig.Instance.Servers)
            {
                try
                {
                    string path = Path.Combine(server.GameDirectory, "Manifest_UFSFiles_Win64.txt");
                    if (!File.Exists(path)) continue;
                    DateTime time = File.GetLastWriteTimeUtc(path);
                    if (time > bestTime)
                    {
                        bestTime = time;
                        best = path;
                    }
                }
                catch (Exception)
                {
                }
            }
            return best;
        }

        /// <summary>Map names (like "Genesis_WP") found in the game files. Null if no server is installed.</summary>
        public static Task<List<string>?> FindAsync() => Task.Run(Find);

        public static List<string>? Find()
        {
            string? manifest = FindNewestManifest();
            if (manifest == null) return null;

            DateTime stamp = File.GetLastWriteTimeUtc(manifest);
            if (cached != null && cachedFrom == manifest && cachedStamp == stamp) return cached;

            var maps = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var fs = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
            {
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (!line.StartsWith("ShooterGame/Content/M", StringComparison.OrdinalIgnoreCase)) continue;
                    Match match = MapLine.Match(line);
                    if (!match.Success) continue;

                    string folder = match.Groups[1].Value;
                    string name = match.Groups[2].Value;

                    // The main map has the folder's name (sub-levels like boss arenas and caves don't).
                    // The Island keeps its main map in "TheIslandSubMaps".
                    if (name.Equals(folder, StringComparison.OrdinalIgnoreCase)
                        || (name.Equals("TheIsland", StringComparison.OrdinalIgnoreCase)))
                    {
                        maps.Add(name + "_WP");
                    }
                }
            }

            cached = maps.ToList();
            cachedFrom = manifest;
            cachedStamp = stamp;
            return cached;
        }

        /// <summary>Saves newly found maps so the map list remembers them.</summary>
        public static List<string> Remember(IEnumerable<string> found)
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            var known = new HashSet<string>(ASCTGlobalConfig.maps.Concat(config.ExtraMaps ?? new List<string>()), StringComparer.OrdinalIgnoreCase);
            List<string> added = found.Where(m => !known.Contains(m)).ToList();
            if (added.Count > 0)
            {
                config.ExtraMaps ??= new List<string>();
                config.ExtraMaps.AddRange(added);
                config.Save();
            }
            return added;
        }

        /// <summary>All maps to offer: built-in list, ones found before, and ones your servers already use.</summary>
        public static IEnumerable<string> AllKnown(ASCTGlobalConfig config) =>
            ASCTGlobalConfig.maps.Concat(config.ExtraMaps ?? new List<string>())
                .Concat(config.Servers.Select(s => s.Map))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
