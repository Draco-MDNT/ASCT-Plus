using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Windows folder-name rules, so a server name like "*My Server*" or "PvP: 2x" can't produce an install folder
    /// Windows refuses to create (which made installing the server fail in DepotDownloader).
    /// Written out explicitly instead of using Path.GetInvalid*Chars, which differ between Windows and other systems.
    /// </summary>
    public static class PathSafety
    {
        /// <summary>Characters Windows doesn't allow in a file or folder name.</summary>
        public static readonly char[] InvalidNameChars = "<>:\"/\\|?*".ToCharArray();

        private static readonly HashSet<string> ReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// <summary>Longest install path allowed. ARK's own files sit deep inside it, and Windows paths stop at 260 characters.</summary>
        public const int MaxInstallPathLength = 150;

        /// <summary>
        /// Turns a server name into a folder name Windows accepts: "*ASA Server 0*" → "ASA Server 0", "PvP: 2x" → "PvP 2x".
        /// Returns <paramref name="fallback"/> if nothing usable is left.
        /// </summary>
        public static string SafeFolderName(string? name, string fallback)
        {
            var text = new StringBuilder();
            foreach (char c in name ?? string.Empty)
            {
                if (c < 32 || InvalidNameChars.Contains(c)) text.Append(' ');
                else text.Append(c);
            }

            // Tidy the spaces left behind, and Windows drops trailing dots and spaces anyway
            string result = Regex.Replace(text.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (result.Length > 60) result = result.Substring(0, 60).TrimEnd('.', ' ');
            if (result.Length == 0) return fallback;
            if (ReservedNames.Contains(result) || ReservedNames.Contains(result.Split('.')[0])) result += "_";
            return result;
        }

        /// <summary>
        /// Checks an install folder path. Returns null if it's fine, otherwise a plain-English reason.
        /// </summary>
        public static string? CheckFolderPath(string? path)
        {
            path = (path ?? string.Empty).Trim();
            if (path.Length == 0) return "Choose an install folder.";

            // Must start with a drive (C:\...) or a network share (\\server\share\...)
            Match root = Regex.Match(path, @"^(?:[A-Za-z]:\\|\\\\[^\\/]+\\[^\\/]+\\?)");
            if (!root.Success) return "The install folder must be a full path, like D:\\ARK Servers\\My Server.";
            if (path.Length > MaxInstallPathLength) return $"The install folder path is too long ({path.Length} characters). Keep it under {MaxInstallPathLength}: ARK's own files go deep inside it.";

            string rest = path.Substring(root.Length);
            foreach (string part in rest.Split('\\', '/'))
            {
                if (part.Length == 0) continue;
                char[] bad = part.Where(c => c < 32 || InvalidNameChars.Contains(c)).Distinct().ToArray();
                if (bad.Length > 0)
                {
                    string shown = string.Join(" ", bad.Select(c => c < 32 ? "(control character)" : c.ToString()));
                    return $"The folder name \"{part}\" has characters Windows doesn't allow in folder names: {shown}";
                }
                if (part != part.TrimEnd('.', ' ') && part != "." && part != "..") return $"The folder name \"{part}\" can't end with a dot or a space.";
                string stem = part.Split('.')[0].Trim();
                if (ReservedNames.Contains(stem)) return $"\"{part}\" is a name Windows reserves. Pick another folder name.";
            }
            return null;
        }
    }
}
