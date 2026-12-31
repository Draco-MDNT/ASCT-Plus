using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>A player on the shared admin or ban list. ARK only looks at the ID, the name is for people.</summary>
    public class ListedPlayer
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>
    /// One admin list and one ban list for every server. ARK downloads them from the addresses in GameUserSettings.ini
    /// ([ServerSettings] AdminListURL and BanListURL) about every 10 minutes. DynamicConfigServer answers those requests,
    /// on this PC only. Idea and first version by elitemaster866.
    /// </summary>
    internal static class PlayerLists
    {
        public const string PathPrefix = "/lists/";
        private const string AdminKey = "AdminListURL", BanKey = "BanListURL";
        private const string AdminCheckKey = "UpdateAllowedCheatersInterval";   // seconds; despite the name it works for AdminListURL too

        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 20_000_000 };
        private static readonly ConcurrentDictionary<string, (DateTime when, string text)> cache = new ConcurrentDictionary<string, (DateTime, string)>();

        private static ASCTGlobalConfig Config => ASCTGlobalConfig.Instance;

        public static bool InUse => Config.AdminPlayers.Count > 0 || Config.BannedPlayers.Count > 0;

        /// <summary>ASA player IDs (EOS) are 32 hex digits.</summary>
        public static bool IsValidId(string? id) => id != null && Regex.IsMatch(id.Trim(), "^[0-9a-fA-F]{32}$");

        public static bool IsAdmin(string id) => Config.AdminPlayers.Any(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

        /// <summary>Adds a player, or updates the name of one that's already there.</summary>
        public static void Add(bool ban, string id, string name)
        {
            List<ListedPlayer> list = ban ? Config.BannedPlayers : Config.AdminPlayers;
            id = id.Trim().ToLowerInvariant();
            name = name.Trim();
            ListedPlayer? existing = list.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (existing != null) { if (name.Length > 0) existing.Name = name; }
            else list.Add(new ListedPlayer { Id = id, Name = name });
            Config.Save();
            DynamicConfigServer.EnsureStarted();
            ActivityLog.Write("ASCT+", $"{(name.Length > 0 ? name : id)} added to the {(ban ? "ban" : "admin")} list.");
        }

        public static void Remove(bool ban, string id)
        {
            List<ListedPlayer> list = ban ? Config.BannedPlayers : Config.AdminPlayers;
            ListedPlayer? player = list.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (player == null) return;
            list.Remove(player);
            Config.Save();
            ActivityLog.Write("ASCT+", $"{(player.Name.Length > 0 ? player.Name : player.Id)} removed from the {(ban ? "ban" : "admin")} list.");
        }

        /// <summary>True when a running server was started before it was told where the list is, so it needs a restart to use it.</summary>
        public static bool NeedsRestart(ASCTServerConfig server, bool ban)
        {
            if (!server.IsRunning) return false;
            try { return !IsOurUrl(CurrentUrl(IniFile.Load(server.GUSConfigPath), ban ? BanKey : AdminKey)); }
            catch (Exception) { return false; }
        }

        private static string UrlFor(ASCTServerConfig server, string key) =>
            $"http://127.0.0.1:{Config.DynamicConfigPort}{PathPrefix}{server.ID}/{(key == BanKey ? "bans" : "admins")}.txt";

        private static bool IsOurUrl(string? url) =>
            url != null && url.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(url, @"/lists/\d+/(admins|bans)\.txt$", RegexOptions.IgnoreCase);

        private static string? CurrentUrl(IniFile gus, string key) => gus.Get("ServerSettings", key)?.Trim().Trim('"');

        /// <summary>Just before a server starts: points it at the lists, or puts back what was there once a list is empty.
        /// An address that was already set is remembered, and its players are added to ours.</summary>
        public static void PrepareServer(ASCTServerConfig server)
        {
            try
            {
                IniFile gus = IniFile.Load(server.GUSConfigPath);
                bool fileChanged = false, configChanged = false;
                foreach (var (key, list) in new[] { (AdminKey, Config.AdminPlayers), (BanKey, Config.BannedPlayers) })
                {
                    string? current = CurrentUrl(gus, key);
                    if (list.Count > 0)
                    {
                        string wanted = UrlFor(server, key);
                        if (!string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase))
                        {
                            if (!string.IsNullOrWhiteSpace(current) && !IsOurUrl(current)) { server.OtherListUrls[key] = current; configChanged = true; }
                            else if (string.IsNullOrWhiteSpace(current)) configChanged |= server.OtherListUrls.Remove(key);
                            gus.Set("ServerSettings", key, $"\"{wanted}\"");
                            fileChanged = true;
                        }
                        if (server.OtherListUrls.TryGetValue(key, out string? other)) _ = ReadOtherAsync(other);   // ready before ARK asks
                    }
                    else if (IsOurUrl(current))
                    {
                        if (server.OtherListUrls.Remove(key, out string? before)) { gus.Set("ServerSettings", key, $"\"{before}\""); configChanged = true; }
                        else gus.Remove("ServerSettings", key);
                        fileChanged = true;
                    }
                }
                if (Config.AdminPlayers.Count > 0 && Config.AdminCheckMinutes is int minutes)
                {
                    string seconds = (minutes * 60).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (gus.Get("ServerSettings", AdminCheckKey)?.Trim() != seconds)
                    {
                        gus.Set("ServerSettings", AdminCheckKey, seconds);
                        fileChanged = true;
                    }
                    if (server.AdminCheckWritten != seconds) { server.AdminCheckWritten = seconds; configChanged = true; }
                }
                else if (server.AdminCheckWritten is string written)
                {
                    if (gus.Get("ServerSettings", AdminCheckKey)?.Trim() == written) { gus.Remove("ServerSettings", AdminCheckKey); fileChanged = true; }
                    server.AdminCheckWritten = null;
                    configChanged = true;
                }
                if (fileChanged) gus.Save();
                if (configChanged) Config.Save();
                if (InUse) DynamicConfigServer.EnsureStarted();
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't set up the admin and ban lists in GameUserSettings.ini ({ex.Message}).");
            }
        }

        /// <summary>The answer to "/lists/3/admins.txt", or null if there's no such list.</summary>
        public static async Task<string?> AnswerAsync(string path)
        {
            Match m = Regex.Match(path, @"^/lists/(\d+)/(admins|bans)\.txt$", RegexOptions.IgnoreCase);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int id)) return null;
            ASCTServerConfig? server = Config.Servers.FirstOrDefault(s => s.ID == id);
            if (server == null) return null;

            bool ban = m.Groups[2].Value.Equals("bans", StringComparison.OrdinalIgnoreCase);
            // Admins: one ID per line. Bans: "ID,0", like ARK's official ban list.
            string text = string.Concat((ban ? Config.BannedPlayers : Config.AdminPlayers).ToList().Select(p => p.Id + (ban ? ",0\n" : "\n")));
            if (server.OtherListUrls.TryGetValue(ban ? BanKey : AdminKey, out string? other)) text += await ReadOtherAsync(other);
            return text;
        }

        /// <summary>The list the server used before (e.g. ARK's official ban list). Kept for 10 minutes; the last good copy is used if it can't be reached.</summary>
        private static async Task<string> ReadOtherAsync(string url)
        {
            if (cache.TryGetValue(url, out var known) && DateTime.UtcNow - known.when < TimeSpan.FromMinutes(10)) return known.text;
            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return string.Empty;
                string text = uri.IsFile ? await File.ReadAllTextAsync(uri.LocalPath) : await http.GetStringAsync(uri);
                cache[url] = (DateTime.UtcNow, text);
                return text;
            }
            catch (Exception)
            {
                return known.text ?? string.Empty;
            }
        }
    }
}
