using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Live rates ("dynamic config", the way official servers change rates without a restart).
    ///
    /// ARK reads a DynamicConfig.ini from the URL in GameUserSettings.ini → [ServerSettings] CustomDynamicConfigUrl
    /// when the server is started with -UseDynamicConfig. It reads it again on every world save, or straight away
    /// when an admin runs ForceUpdateDynamicConfig (ASCT sends that over RCON when you save changes).
    ///
    /// This is a tiny web server that only answers this PC (127.0.0.1), separate from the phone web app,
    /// so live rates keep working even if the phone app is turned off. It also hands out the admin and ban lists (PlayerLists).
    /// </summary>
    internal static class DynamicConfigServer
    {
        /// <summary>The settings ARK accepts in a dynamic config that make sense to change live, with a friendly label.</summary>
        public static readonly (string Key, string Label)[] SupportedRates =
        {
            ("TamingSpeedMultiplier", "Taming speed"),
            ("HarvestAmountMultiplier", "Harvest amount"),
            ("XPMultiplier", "XP"),
            ("MatingIntervalMultiplier", "Mating interval"),
            ("MatingSpeedMultiplier", "Mating speed"),
            ("EggHatchSpeedMultiplier", "Egg hatch speed"),
            ("BabyMatureSpeedMultiplier", "Baby mature speed"),
            ("BabyCuddleIntervalMultiplier", "Baby cuddle interval"),
            ("BabyImprintAmountMultiplier", "Imprint amount"),
            ("BabyFoodConsumptionSpeedMultiplier", "Baby food use"),
            ("CropGrowthSpeedMultiplier", "Crop growth speed"),
            ("GlobalSpoilingTimeMultiplier", "Spoiling time"),
            ("DinoCharacterFoodDrainMultiplier", "Dino food drain"),
            ("StructureDamageMultiplier", "Structure damage"),
            ("HexagonRewardMultiplier", "Hexagon rewards"),
        };

        private const string UrlPathPrefix = "/dynamic/";

        private static TcpListener? listener;
        private static CancellationTokenSource? cancel;
        private static readonly object sync = new object();

        public static bool IsRunning { get { lock (sync) return listener != null; } }

        private static ushort Port => ASCTGlobalConfig.Instance.DynamicConfigPort;

        /// <summary>The address a server's GameUserSettings.ini points at.</summary>
        public static string UrlFor(ASCTServerConfig server) =>
            $"http://127.0.0.1:{Port}{UrlPathPrefix}{server.ID}.ini";

        /// <summary>The DynamicConfig.ini ARK downloads: one Key=Value per line, no section header.
        /// Settings left blank are not sent, so ARK keeps whatever it had.</summary>
        public static string BuildIni(ASCTServerConfig server)
        {
            var sb = new StringBuilder();
            foreach (var (key, _) in SupportedRates)
            {
                if (server.DynamicConfigValues != null && server.DynamicConfigValues.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value))
                {
                    sb.Append(key).Append('=').Append(value.Trim()).Append("\r\n");
                }
            }
            return sb.ToString();
        }

        /// <summary>Starts listening if any server uses live rates, or there's an admin or ban list. Safe to call again; does nothing if already running.</summary>
        public static void StartIfNeeded()
        {
            if (!ASCTGlobalConfig.Instance.Servers.Any(s => s.DynamicConfigEnabled) && !PlayerLists.InUse) return;
            EnsureStarted();
        }

        /// <summary>Makes sure the listener is running. Returns false (and logs why) if the port couldn't be used.</summary>
        public static bool EnsureStarted()
        {
            lock (sync)
            {
                if (listener != null) return true;

                try
                {
                    var l = new TcpListener(IPAddress.Loopback, Port);
                    l.Start();
                    listener = l;
                    cancel = new CancellationTokenSource();
                    CancellationToken token = cancel.Token;
                    _ = Task.Run(() => AcceptLoopAsync(l, token));
                    return true;
                }
                catch (Exception ex)
                {
                    listener = null;
                    ActivityLog.Write("ASCT", $"WARNING: Live rates and the admin and ban lists couldn't start on port {Port} ({ex.Message}). Another program may be using that port.");
                    return false;
                }
            }
        }

        public static void Stop()
        {
            lock (sync)
            {
                try { cancel?.Cancel(); } catch (Exception) { }
                try { listener?.Stop(); } catch (Exception) { }
                listener = null;
                cancel = null;
            }
        }

        /// <summary>
        /// Called just before a server starts: points GameUserSettings.ini at our address when live rates are on,
        /// and removes our address again when they're off (a URL the user put there themselves is left alone).
        /// </summary>
        public static void PrepareServer(ASCTServerConfig server)
        {
            try
            {
                string path = server.GUSConfigPath;
                IniFile gus = IniFile.Load(path);
                string? current = gus.Get("ServerSettings", "CustomDynamicConfigUrl")?.Trim('"');

                if (server.DynamicConfigEnabled)
                {
                    EnsureStarted();
                    string wanted = UrlFor(server);
                    if (!string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        gus.Set("ServerSettings", "CustomDynamicConfigUrl", $"\"{wanted}\"");
                        gus.Save();
                    }
                }
                else if (current != null && IsOurUrl(current))
                {
                    gus.Remove("ServerSettings", "CustomDynamicConfigUrl");
                    gus.Save();
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't set up live rates in GameUserSettings.ini ({ex.Message}).");
            }
        }

        private static bool IsOurUrl(string url) =>
            url.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase) && url.Contains(UrlPathPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>Tells a running server to download its live rates now instead of waiting for the next world save.</summary>
        public static async Task ApplyNowAsync(ASCTServerConfig server)
        {
            if (!server.DynamicConfigEnabled || !server.IsRunning) return;

            if (!server.RconEnabled)
            {
                ActivityLog.Write(server.Name, "Live rates saved. They'll apply at the next world save (turn on RCON to apply them straight away).");
                return;
            }

            try
            {
                EnsureStarted();
                await server.ProcessManager.SendRconCommandAsync("ForceUpdateDynamicConfig", 15000);
                ActivityLog.Write(server.Name, "Live rates applied.");
            }
            catch (Exception ex)
            {
                ActivityLog.Write(server.Name, $"WARNING: Couldn't apply live rates now ({ex.Message}). They'll apply at the next world save.");
            }
        }

        /// <summary>Turns what was typed into a number ARK understands (always a dot, never a comma). Blank stays blank.</summary>
        public static bool TryNormalize(string? text, out string normalized)
        {
            normalized = string.Empty;
            string t = (text ?? string.Empty).Trim();
            if (t.Length == 0) return true;

            if (double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 0 && !double.IsInfinity(value))
            {
                normalized = value.ToString("0.######", CultureInfo.InvariantCulture);
                return true;
            }
            return false;
        }

        // ---------------- Minimal HTTP ----------------

        private static async Task AcceptLoopAsync(TcpListener l, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await l.AcceptTcpClientAsync(token);
                }
                catch (Exception)
                {
                    break; // stopped
                }

                _ = Task.Run(() => HandleAsync(client));
            }
        }

        private static async Task HandleAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 5000;
                    NetworkStream stream = client.GetStream();

                    // Only the request line matters ("GET /dynamic/3.ini HTTP/1.1")
                    var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                    string? requestLine = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                    string[] parts = (requestLine ?? string.Empty).Split(' ');

                    int status = 404;
                    string body = "Not found";

                    if (parts.Length >= 2 && (parts[0] == "GET" || parts[0] == "HEAD") && parts[1].StartsWith(UrlPathPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        string file = parts[1].Substring(UrlPathPrefix.Length).Split('?')[0];
                        if (file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) &&
                            int.TryParse(file.Substring(0, file.Length - 4), out int id))
                        {
                            ASCTServerConfig? server = ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == id);
                            if (server != null && server.DynamicConfigEnabled)
                            {
                                status = 200;
                                body = BuildIni(server);
                            }
                        }
                    }

                    else if (parts.Length >= 2 && (parts[0] == "GET" || parts[0] == "HEAD") && await PlayerLists.AnswerAsync(parts[1].Split('?')[0]) is string list)
                    {
                        status = 200;
                        body = list;
                    }

                    byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                    string header =
                        $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\n" +
                        "Content-Type: text/plain; charset=utf-8\r\n" +
                        $"Content-Length: {bodyBytes.Length}\r\n" +
                        "Cache-Control: no-cache\r\n" +
                        "Connection: close\r\n\r\n";

                    byte[] headerBytes = Encoding.ASCII.GetBytes(header);
                    await stream.WriteAsync(headerBytes);
                    if (parts.Length > 0 && parts[0] != "HEAD") await stream.WriteAsync(bodyBytes);
                    await stream.FlushAsync();
                }
                catch (Exception)
                {
                    // Bad or slow request; ignore
                }
            }
        }
    }
}
