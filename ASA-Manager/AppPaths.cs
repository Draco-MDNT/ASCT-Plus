using System;
using System.IO;
using System.Linq;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Where ASCT+ keeps its settings and activity log: %AppData%\ASCTPlus.
    /// Keeping them outside the app folder means an update unzipped into a different folder
    /// still finds your servers and settings.
    /// Older versions kept them next to the exe; those are moved here the first time.
    /// </summary>
    internal static class AppPaths
    {
        public const string ConfigFileName = "ASCTGlobalConfig.json";
        public const string ActivityLogFileName = "ASCT_RestartLog.txt";

        private static string? dataDir;

        public static string DataDir
        {
            get
            {
                if (dataDir != null) return dataDir;

                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ASCTPlus");
                try
                {
                    Directory.CreateDirectory(dir);
                    MoveOldFiles(dir);
                }
                catch (Exception)
                {
                    // If AppData can't be used for some reason, fall back to the app folder like before
                    dir = AppContext.BaseDirectory;
                }

                dataDir = dir;
                return dir;
            }
        }

        public static string ConfigPath => Path.Combine(DataDir, ConfigFileName);
        public static string ActivityLogPath => Path.Combine(DataDir, ActivityLogFileName);

        /// <summary>Moves settings and the activity log from the app folder (older versions) into AppData.</summary>
        private static void MoveOldFiles(string dir)
        {
            string appDir = AppContext.BaseDirectory;
            string oldConfig = Path.Combine(appDir, ConfigFileName);
            string newConfig = Path.Combine(dir, ConfigFileName);
            if (!File.Exists(oldConfig) || Path.GetFullPath(appDir).TrimEnd('\\').Equals(Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;

            // Use the old file if there's nothing in AppData yet, or AppData only has an empty setup
            // (for example a copy that was opened from another folder before this one)
            bool useOld = !File.Exists(newConfig) || (CountServers(newConfig) == 0 && CountServers(oldConfig) > 0);
            if (!useOld) return;

            if (File.Exists(newConfig)) File.Copy(newConfig, newConfig + ".empty-backup", true);
            File.Copy(oldConfig, newConfig, true);

            foreach (string name in new[] { ActivityLogFileName, ActivityLogFileName + ".old" })
            {
                string oldLog = Path.Combine(appDir, name);
                string newLog = Path.Combine(dir, name);
                if (File.Exists(oldLog) && !File.Exists(newLog)) File.Copy(oldLog, newLog);
            }

            // Leave the old copy renamed, with a note, so nobody wonders where the settings went
            File.Move(oldConfig, oldConfig + ".moved", true);
            File.WriteAllText(Path.Combine(appDir, "WHERE-ARE-MY-SETTINGS.txt"),
                "ASCT+ now keeps its settings and activity log in:" + Environment.NewLine +
                "    " + dir + Environment.NewLine + Environment.NewLine +
                "That way updating ASCT+, or moving it to another folder, never loses your servers." + Environment.NewLine +
                "ASCTGlobalConfig.json.moved in this folder is the old copy, kept just in case." + Environment.NewLine);
        }

        private static int CountServers(string configPath)
        {
            try
            {
                var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(configPath));
                return json["Servers"] is Newtonsoft.Json.Linq.JArray servers ? servers.Count : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
