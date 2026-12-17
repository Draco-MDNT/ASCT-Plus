using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Works out which ARK server build is installed and whether Steam has a newer one.
    ///  - Latest build: public Steam info from api.steamcmd.net
    ///  - Installed build: the manifest ID DepotDownloader records in &lt;server&gt;\.DepotDownloader\depot.config
    ///  - Game version (e.g. v83.21): read from the server's ShooterGame.log when available
    /// </summary>
    internal static class ServerVersionInfo
    {
        public const uint ServerDepotID = 2430931;

        public static string? LatestBuildId { get; private set; }
        public static ulong LatestManifestId { get; private set; }
        public static DateTime? LatestUpdated { get; private set; }
        public static string? LastError { get; private set; }
        public static DateTime LastChecked { get; private set; } = DateTime.MinValue;

        private static Task? refreshTask;

        private static readonly Dictionary<string, (DateTime stamp, ulong manifest)> manifestCache = new Dictionary<string, (DateTime, ulong)>();
        private static readonly Dictionary<string, (DateTime stamp, string? version)> gameVersionCache = new Dictionary<string, (DateTime, string?)>();
        private static readonly object cacheLock = new object();

        /// <summary>Gets the latest build from Steam. Cached for 15 minutes unless forced.</summary>
        public static Task RefreshLatestAsync(bool force = false)
        {
            if (!force && DateTime.Now - LastChecked < TimeSpan.FromMinutes(15)) return Task.CompletedTask;
            if (refreshTask != null && !refreshTask.IsCompleted) return refreshTask;

            refreshTask = DoRefreshAsync();
            return refreshTask;
        }

        private static async Task DoRefreshAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ASCT");

                ulong appID = ASCTGlobalConfig.Instance.serverAppID;
                string json = await http.GetStringAsync($"https://api.steamcmd.net/v1/info/{appID}");

                JToken? depots = JObject.Parse(json)["data"]?[appID.ToString()]?["depots"];
                JToken? publicBranch = depots?["branches"]?["public"];

                string? buildId = publicBranch?["buildid"]?.ToString();
                if (long.TryParse(publicBranch?["timeupdated"]?.ToString(), out long unixTime))
                {
                    LatestUpdated = DateTimeOffset.FromUnixTimeSeconds(unixTime).LocalDateTime;
                }

                JToken? manifest = depots?[ServerDepotID.ToString()]?["manifests"]?["public"];
                string? gid = manifest is JObject ? manifest["gid"]?.ToString() : manifest?.ToString();

                if (!string.IsNullOrEmpty(buildId)) LatestBuildId = buildId;
                if (ulong.TryParse(gid, out ulong manifestId)) LatestManifestId = manifestId;

                LastError = null;
                LastChecked = DateTime.Now;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                LastChecked = DateTime.Now - TimeSpan.FromMinutes(10); // try again in ~5 minutes
            }
        }

        // ---------------- Live update progress (shown in the updater, dashboard and phone app) ----------------

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> liveStatus = new System.Collections.Concurrent.ConcurrentDictionary<int, string>();

        /// <summary>Sets what the updater is doing to a server right now ("Downloading update..."); null clears it.</summary>
        public static void SetLiveStatus(int serverID, string? status)
        {
            if (status == null) liveStatus.TryRemove(serverID, out _);
            else liveStatus[serverID] = status;
        }

        public static string? GetLiveStatus(int serverID) => liveStatus.TryGetValue(serverID, out string? status) ? status : null;

        public static bool IsBeingUpdated(int serverID) => liveStatus.ContainsKey(serverID);

        // ---------------- Which build is the latest ----------------

        private static ulong effectiveLatest;
        private static DateTime effectiveLatestAt = DateTime.MinValue;

        /// <summary>
        /// The newest server build we know of. Steam's public info (api.steamcmd.net) can lag behind,
        /// so if one of your servers downloaded a build from Steam AFTER that info was published,
        /// that download is newer and counts as the latest.
        /// </summary>
        public static ulong GetLatestManifestId()
        {
            if (DateTime.Now - effectiveLatestAt < TimeSpan.FromSeconds(20)) return effectiveLatest;

            ulong latest = LatestManifestId;
            DateTime newest = LatestUpdated.HasValue ? LatestUpdated.Value.ToUniversalTime().AddMinutes(5) : DateTime.MinValue;
            try
            {
                foreach (ASCTServerConfig server in ASCTGlobalConfig.Instance.Servers)
                {
                    string path = Path.Combine(server.GameDirectory, ".DepotDownloader", "depot.config");
                    if (!File.Exists(path)) continue;
                    DateTime written = File.GetLastWriteTimeUtc(path);
                    ulong installed = GetInstalledManifestId(server);
                    if (installed != 0 && written > newest)
                    {
                        newest = written;
                        latest = installed;
                    }
                }
            }
            catch (Exception)
            {
            }

            effectiveLatest = latest;
            effectiveLatestAt = DateTime.Now;
            return latest;
        }

        /// <summary>true = update available, false = up to date, null = can't tell.</summary>
        public static bool? IsUpdateAvailable(ASCTServerConfig server)
        {
            ulong installed = GetInstalledManifestId(server);
            ulong latest = GetLatestManifestId();
            if (installed == 0 || latest == 0) return null;
            return installed != latest;
        }

        public static string GetUpdateStatusText(ASCTServerConfig server)
        {
            string? live = GetLiveStatus(server.ID);
            if (live != null) return live;

            if (!File.Exists(server.EXEPath)) return "Not installed";

            bool? update = IsUpdateAvailable(server);
            if (update == true) return "Update available";
            if (update == false) return "Up to date";
            if (GetLatestManifestId() == 0) return LastError != null ? "Can't reach Steam" : "Checking...";
            return "Unknown";
        }

        public static string GetVersionText(ASCTServerConfig server)
        {
            if (!File.Exists(server.EXEPath)) return "—";

            // The version players see in game (from the server log); the Steam build number isn't meaningful to people
            string? gameVersion = GetGameVersion(server);
            string text = gameVersion != null ? $"v{gameVersion}" : "Version unknown";
            if (IsUpdateAvailable(server) == true) text += " (older)";
            return text;
        }

        public static string GetLatestText()
        {
            if (LatestBuildId == null)
            {
                return LastError != null ? "Couldn't check Steam for the latest version" : "Checking Steam for the latest version...";
            }

            string when = LatestUpdated.HasValue ? $", released {LatestUpdated.Value:MMM d, h:mm tt}" : string.Empty;
            return $"Steam build {LatestBuildId}{when}";
        }

        // ---------------- Installed build ----------------

        public static ulong GetInstalledManifestId(ASCTServerConfig server)
        {
            try
            {
                string path = Path.Combine(server.GameDirectory, ".DepotDownloader", "depot.config");
                if (!File.Exists(path)) return 0;

                DateTime stamp = File.GetLastWriteTimeUtc(path);
                lock (cacheLock)
                {
                    if (manifestCache.TryGetValue(path, out var cached) && cached.stamp == stamp) return cached.manifest;
                }

                byte[] raw = File.ReadAllBytes(path);
                Dictionary<uint, ulong> manifests = ParseDepotConfig(TryInflate(raw));
                if (manifests.Count == 0) manifests = ParseDepotConfig(raw);

                manifests.TryGetValue(ServerDepotID, out ulong manifestId);

                lock (cacheLock)
                {
                    manifestCache[path] = (stamp, manifestId);
                }
                return manifestId;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static byte[] TryInflate(byte[] data)
        {
            try
            {
                using var input = new MemoryStream(data);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                deflate.CopyTo(output);
                return output.ToArray();
            }
            catch (Exception)
            {
                return Array.Empty<byte>();
            }
        }

        /// <summary>
        /// DepotDownloader saves a protobuf message whose field 1 is a map of depot ID -> manifest ID.
        /// </summary>
        private static Dictionary<uint, ulong> ParseDepotConfig(byte[] data)
        {
            var result = new Dictionary<uint, ulong>();
            try
            {
                int pos = 0;
                while (pos < data.Length)
                {
                    ulong tag = ReadVarint(data, ref pos);
                    int field = (int)(tag >> 3);
                    int wireType = (int)(tag & 7);

                    if (wireType == 2)
                    {
                        int length = checked((int)ReadVarint(data, ref pos));
                        int end = checked(pos + length);
                        if (end > data.Length) break;

                        if (field == 1)
                        {
                            uint key = 0;
                            ulong value = 0;
                            while (pos < end)
                            {
                                ulong innerTag = ReadVarint(data, ref pos);
                                int innerField = (int)(innerTag >> 3);
                                int innerType = (int)(innerTag & 7);

                                if (innerType != 0) { pos = end; break; }

                                ulong v = ReadVarint(data, ref pos);
                                if (innerField == 1) key = (uint)v;
                                else if (innerField == 2) value = v;
                            }
                            if (key != 0) result[key] = value;
                        }

                        pos = end;
                    }
                    else if (wireType == 0) ReadVarint(data, ref pos);
                    else if (wireType == 1) pos += 8;
                    else if (wireType == 5) pos += 4;
                    else break;
                }
            }
            catch (Exception)
            {
                // Not valid data, return whatever we got
            }
            return result;
        }

        private static ulong ReadVarint(byte[] data, ref int pos)
        {
            ulong result = 0;
            int shift = 0;
            while (true)
            {
                if (pos >= data.Length || shift > 63) throw new InvalidDataException();
                byte b = data[pos++];
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
            }
        }

        // ---------------- Game version from the log ----------------

        private static readonly Regex VersionRegex = new Regex(@"(?:ARK|Game)\s+Version[:\s]+v?(\d{1,4}\.\d{1,4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string? GetGameVersion(ASCTServerConfig server)
        {
            try
            {
                string path = Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Logs\ShooterGame.log");
                if (!File.Exists(path)) return null;

                DateTime stamp = File.GetLastWriteTimeUtc(path);
                lock (cacheLock)
                {
                    if (gameVersionCache.TryGetValue(path, out var cached) && cached.stamp == stamp) return cached.version;
                }

                string? version = null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs))
                {
                    // The version is logged near the start, no need to read a huge log
                    for (int i = 0; i < 400; i++)
                    {
                        string? line = reader.ReadLine();
                        if (line == null) break;

                        Match match = VersionRegex.Match(line);
                        if (match.Success)
                        {
                            version = match.Groups[1].Value;
                            break;
                        }
                    }
                }

                lock (cacheLock)
                {
                    gameVersionCache[path] = (stamp, version);
                }
                return version;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
