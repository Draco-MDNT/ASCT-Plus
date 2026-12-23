using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using static ARKServerCreationTool.GameSettingsCatalog;

namespace ARKServerCreationTool
{
    /// <summary>
    /// The phone app's Game Settings screen. Same settings as the page on the PC (GameSettingsCatalog).
    /// Passwords are never sent to the phone: it's only told whether one is set, and can replace it.
    /// </summary>
    internal static class PhoneGameSettings
    {
        private static string GameIniPath(ASCTServerConfig server) =>
            Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer\Game.ini");

        public static object Get(ASCTServerConfig server)
        {
            IniFile gus = IniFile.Load(server.GUSConfigPath);
            IniFile gameIni = IniFile.Load(GameIniPath(server));

            return new
            {
                running = server.IsRunning,
                groups = GroupsFor(server.Map).Select(g => new
                {
                    title = g.title,
                    settings = g.settings.Select(d => ForPhone(server, d, ReadValue(server, d, gus, gameIni))).ToList()
                }).ToList()
            };
        }

        private static object ForPhone(ASCTServerConfig server, SettingDef d, string? inFile)
        {
            string value = inFile ?? d.Default;
            bool password = IsPassword(d);
            string kind = password ? "password" : d.Kind switch
            {
                SettingKind.Toggle => d.OnText == null ? "toggle" : "choice",
                SettingKind.Number => "number",
                _ => "text"
            };
            if (d.Kind == SettingKind.Toggle) value = bool.TryParse(value, out bool on) && on ? "True" : "False";
            if (d.Kind == SettingKind.Number) value = FormatNumber(ParseNumber(value) ?? ParseNumber(d.Default) ?? 1);

            return new
            {
                key = d.Key,
                label = d.Label,
                help = d.Help,
                kind,
                value = password ? string.Empty : value,
                isSet = password && (value.Trim().Length > 0 || (d.Key == "ServerAdminPassword" && !string.IsNullOrWhiteSpace(server.AdminPassword))),
                min = d.Min,
                max = d.Max,
                normal = d.Kind == SettingKind.Number ? d.Default : string.Empty,
                off = d.OffText ?? string.Empty,
                on = d.OnText ?? string.Empty
            };
        }

        /// <summary>
        /// Checks what the phone sent. Returns the settings to change, or an error to show.
        /// </summary>
        internal static (List<(SettingDef def, string value)> values, string? error) Parse(string? map, JsonElement? body)
        {
            var values = new List<(SettingDef, string)>();
            if (body is not JsonElement root || root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("values", out JsonElement sent) || sent.ValueKind != JsonValueKind.Object) return (values, "Nothing sent.");

            Dictionary<string, SettingDef> known = GroupsFor(map).SelectMany(g => g.settings).ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

            foreach (JsonProperty p in sent.EnumerateObject())
            {
                if (!known.TryGetValue(p.Name, out SettingDef? def)) return (values, $"This server doesn't have a setting called {p.Name}. Close Game Settings and open it again.");
                if (p.Value.ValueKind != JsonValueKind.String) return (values, $"{def.Label}: that value isn't valid.");
                string value = p.Value.GetString()!.Trim();

                switch (def.Kind)
                {
                    case SettingKind.Number:
                        double? number = ParseNumber(value);
                        if (number == null || !double.IsFinite(number.Value) || number < 0) return (values, $"{def.Label} needs to be a number, 0 or higher.");
                        break;

                    case SettingKind.Toggle:
                        if (!bool.TryParse(value, out bool on)) return (values, $"{def.Label}: that value isn't valid.");
                        value = on ? "True" : "False";
                        break;

                    default:
                        // One line only: a line break would add extra lines to the .ini
                        if (value.Any(char.IsControl)) return (values, $"{def.Label} has to be one line of text.");
                        if (value.Length > 1000) return (values, $"{def.Label} is too long.");
                        if (IsPassword(def))
                        {
                            if (value.Length == 0) continue;     // blank = keep the one it has
                            if (value.Any(c => char.IsWhiteSpace(c) || c == '?' || c == '"')) return (values, $"{def.Label} can't have spaces, ? or \" in it.");
                        }
                        break;
                }
                values.Add((def, value));
            }
            return (values, values.Count == 0 ? "You haven't changed anything yet." : null);
        }

        /// <summary>
        /// Saves the settings. ARK rewrites GameUserSettings.ini when it shuts down, so a running server is stopped first,
        /// changed, and started again. That can take minutes, so it carries on by itself after the phone gets its answer.
        /// Must be called on the UI thread.
        /// </summary>
        public static (bool ok, bool needsRestart, string message) Save(ASCTServerConfig server, JsonElement? body)
        {
            var (values, error) = Parse(server.Map, body);
            if (error != null) return (false, false, error);

            GameProcessManager pm = server.ProcessManager;
            if (ScheduledRestartManager.IsRestartInProgress(server.ID)) return (false, false, $"A restart is in progress on {server.Name}. Cancel it first or wait.");
            if (pm.IsLocked || ServerVersionInfo.IsBeingUpdated(server.ID)) return (false, false, $"{server.Name} is busy. Try again when it's done.");

            foreach (string path in new[] { server.GUSConfigPath, GameIniPath(server) })
            {
                if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                    return (false, false, $"{Path.GetFileName(path)} is set to read-only. Save once from ASCT+ on the PC to fix that.");
            }

            if (!pm.IsRunning)
            {
                try
                {
                    int count = Write(server, values);
                    return (true, false, count == 0 ? "The server already had those settings." : $"Saved {count} setting{(count == 1 ? "" : "s")}. Used the next time {server.Name} starts.");
                }
                catch (Exception ex)
                {
                    return (false, false, $"Couldn't save: {ex.Message}");
                }
            }

            // The phone may not have known it was running, so it has to agree to the restart
            bool agreed = body!.Value.TryGetProperty("restart", out JsonElement r) && r.ValueKind == JsonValueKind.True;
            if (!agreed) return (false, true, $"{server.Name} has to restart to use the new settings.");

            _ = RestartWithAsync(server, values);
            return (true, false, $"{server.Name} is saving the world and restarting with the new settings. Check Activity if it doesn't come back.");
        }

        private static async Task RestartWithAsync(ASCTServerConfig server, List<(SettingDef def, string value)> values)
        {
            GameProcessManager pm = server.ProcessManager;
            // Keeps anything else from starting or updating the server while its files are being changed
            int lockId = pm.LockServer("Saving game settings from the phone app");
            bool stopped = false;
            try
            {
                ActivityLog.Write(server.Name, "Phone app: restarting to use new game settings");
                await pm.BroadcastAsync("Server restarting in a moment to apply new settings. Your progress is being saved.");
                await Task.Delay(3000);
                await pm.GracefulStopAsync(_ => { });
                if (pm.IsRunning) throw new InvalidOperationException("the server didn't stop, so nothing was changed");
                stopped = true;
                Write(server, values);
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't save game settings from the phone app: {ex.Message}.");
            }
            finally
            {
                pm.UnlockServer(lockId);
            }

            // Start it again even if saving failed, so the server isn't left off
            if (stopped) pm.Start();
        }

        /// <summary>Writes what's different from the files as they are right now. Returns how many settings changed.</summary>
        internal static int Write(ASCTServerConfig server, List<(SettingDef def, string value)> values)
        {
            IniFile gus = IniFile.Load(server.GUSConfigPath);
            IniFile gameIni = IniFile.Load(GameIniPath(server));

            var changes = values.Select(v => (v.def, value: ValueToWrite(v.def, ReadValue(server, v.def, gus, gameIni), v.value)))
                                .Where(v => v.value != null).Select(v => (v.def, value: v.value!)).ToList();
            if (changes.Count == 0) return 0;

            bool configChanged = false;
            foreach (var (def, value) in changes) configChanged |= GameSettingsCatalog.Write(server, def, value, gus, gameIni);

            if (changes.Any(c => c.def.File == IniTarget.GameUserSettings)) gus.Save();
            if (changes.Any(c => c.def.File == IniTarget.GameIni)) gameIni.Save();
            if (configChanged) ASCTGlobalConfig.Instance.Save();

            ActivityLog.Write(server.Name, "Phone app: game settings changed: " + Describe(changes));
            return changes.Count;
        }
    }
}
