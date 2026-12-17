using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Small INI reader/writer that keeps every other line of the file exactly as it was.
    /// </summary>
    internal class IniFile
    {
        private readonly string path;
        private readonly List<string> lines;

        private IniFile(string path, List<string> lines)
        {
            this.path = path;
            this.lines = lines;
        }

        public static IniFile Load(string path)
        {
            List<string> lines = new List<string>();
            if (File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs);
                string? line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
            }
            return new IniFile(path, lines);
        }

        private (int headerIndex, int endIndex) FindSection(string section)
        {
            int header = lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
            if (header < 0) return (-1, -1);

            int end = header + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith("[")) end++;
            return (header, end);
        }

        public string? Get(string section, string key)
        {
            var (header, end) = FindSection(section);
            if (header < 0) return null;

            for (int i = header + 1; i < end; i++)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(eq + 1).Trim();
                }
            }
            return null;
        }

        public void Set(string section, string key, string value)
        {
            var (header, end) = FindSection(section);

            if (header < 0)
            {
                if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add(string.Empty);
                lines.Add($"[{section}]");
                lines.Add($"{key}={value}");
                return;
            }

            for (int i = header + 1; i < end; i++)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = $"{key}={value}";
                    return;
                }
            }

            // Add after the last non-empty line of the section
            int insertAt = end;
            while (insertAt > header + 1 && lines[insertAt - 1].Trim().Length == 0) insertAt--;
            lines.Insert(insertAt, $"{key}={value}");
        }

        /// <summary>A copy of these lines that saves to a different file.</summary>
        public IniFile WithPath(string newPath) => new IniFile(newPath, new List<string>(lines));

        /// <summary>Removes every line for this key in the section.</summary>
        public void Remove(string section, string key)
        {
            var (header, end) = FindSection(section);
            if (header < 0) return;

            for (int i = end - 1; i > header; i--)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    lines.RemoveAt(i);
                }
            }
        }

        public void Save()
        {
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

            if (File.Exists(path))
            {
                File.Copy(path, path + ".bak", true); // previous version, just in case
            }

            File.WriteAllLines(path, lines);
        }
    }
}
