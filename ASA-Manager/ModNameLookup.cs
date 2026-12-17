using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Finds friendly names for CurseForge mod IDs:
    ///  1. From the mod info files the ARK server writes when it downloads mods (no setup needed, after the server has run once with the mod)
    ///  2. From the CurseForge API, if a CurseForge API key is set in ASCT Config
    /// Names found are saved in ASCTGlobalConfig.ModNames.
    /// </summary>
    internal static class ModNameLookup
    {
        /// <summary>Looks up names for the given IDs. Returns how many new names were found.</summary>
        public static async Task<int> LookupAsync(IEnumerable<ulong> modIDs, IEnumerable<ASCTServerConfig> servers)
        {
            var config = ASCTGlobalConfig.Instance;
            var wanted = modIDs.Distinct().ToList();
            var found = new Dictionary<ulong, string>();

            // 1. Mod info the ARK server already downloaded
            await Task.Run(() =>
            {
                foreach (ASCTServerConfig server in servers)
                {
                    foreach (var pair in ReadInstalledModNames(server))
                    {
                        if (wanted.Contains(pair.Key) && !found.ContainsKey(pair.Key)) found[pair.Key] = pair.Value;
                    }
                }
            });

            // 2. CurseForge API (optional)
            if (!string.IsNullOrWhiteSpace(config.CurseForgeApiKey))
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.Add("x-api-key", config.CurseForgeApiKey.Trim());
                http.DefaultRequestHeaders.Add("Accept", "application/json");

                foreach (ulong id in wanted.Where(id => !found.ContainsKey(id)))
                {
                    try
                    {
                        string json = await http.GetStringAsync($"https://api.curseforge.com/v1/mods/{id}");
                        string? name = JObject.Parse(json)["data"]?["name"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(name)) found[id] = name.Trim();
                    }
                    catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden || ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    {
                        throw new InvalidOperationException("CurseForge rejected the API key. Check it in ASCT Config.");
                    }
                    catch (Exception)
                    {
                        // Unknown ID or network problem, skip this one
                    }
                }
            }

            int newNames = 0;
            foreach (var pair in found)
            {
                if (config.GetModDisplayName(pair.Key) != pair.Value)
                {
                    config.ModNames[pair.Key] = pair.Value;
                    newNames++;
                }
            }

            return newNames;
        }

        /// <summary>
        /// The ARK server keeps JSON files describing downloaded mods (e.g. ModsUserData\83374\library.json).
        /// Rather than rely on an exact format, look for any JSON object with a numeric id and a name.
        /// </summary>
        private static Dictionary<ulong, string> ReadInstalledModNames(ASCTServerConfig server)
        {
            var result = new Dictionary<ulong, string>();
            string root = Path.Combine(server.GameDirectory, @"ShooterGame\Binaries\Win64\ShooterGame");
            if (!Directory.Exists(root)) return result;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
                    .Where(f => new FileInfo(f).Length < 20 * 1024 * 1024)
                    .Take(200)
                    .ToList();
            }
            catch (Exception)
            {
                return result;
            }

            foreach (string file in files)
            {
                try
                {
                    string text;
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var reader = new StreamReader(fs))
                    {
                        text = reader.ReadToEnd();
                    }

                    CollectNames(JToken.Parse(text), result);
                }
                catch (Exception)
                {
                    // Not JSON we understand
                }
            }

            return result;
        }

        private static void CollectNames(JToken token, Dictionary<ulong, string> result)
        {
            if (token is JObject obj)
            {
                JToken? idToken = obj.Properties().FirstOrDefault(p => p.Name.Equals("id", StringComparison.OrdinalIgnoreCase)
                                                                     || p.Name.Equals("modId", StringComparison.OrdinalIgnoreCase))?.Value;
                JToken? nameToken = obj.Properties().FirstOrDefault(p => p.Name.Equals("name", StringComparison.OrdinalIgnoreCase))?.Value;

                if (idToken != null && nameToken != null && nameToken.Type == JTokenType.String
                    && ulong.TryParse(idToken.ToString(), out ulong id) && id > 0)
                {
                    string name = nameToken.ToString().Trim();
                    if (name.Length > 0 && !result.ContainsKey(id)) result[id] = name;
                }

                foreach (JProperty property in obj.Properties()) CollectNames(property.Value, result);
            }
            else if (token is JArray array)
            {
                foreach (JToken item in array) CollectNames(item, result);
            }
        }
    }
}
