using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Small built-in web server for the phone web app (open it in Safari and "Add to Home Screen").
    /// It serves one page plus a JSON API, and does the same things as the Discord bot:
    /// status, players, start/stop/restart/update/save/backup, broadcast, RCON commands and kick.
    ///
    /// Password protected (signed cookie), and by default only answers Tailscale and home-network
    /// addresses. ASCT has to be open for it to work.
    /// </summary>
    internal static class WebPanel
    {
        public const string FirewallRuleName = "ASCT Phone Web App";
        private const string CookieName = "asct_session";
        private static readonly TimeSpan SessionLength = TimeSpan.FromDays(90);

        private static TcpListener? listener;
        private static CancellationTokenSource? cts;
        private static System.Threading.Timer? sampler;
        private static readonly ConcurrentDictionary<string, (int Failures, DateTime LockedUntil)> loginFailures = new();

        public static string Status { get; private set; } = "Off";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        // ---------------- Start / stop ----------------

        public static void Start()
        {
            Stop();

            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            if (config == null || !config.WebPanelEnabled)
            {
                Status = "Off";
                return;
            }

            bool changed = false;
            if (string.IsNullOrWhiteSpace(config.WebPanelPassword))
            {
                config.WebPanelPassword = GeneratePassword();
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(config.WebPanelSessionKey))
            {
                config.WebPanelSessionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                changed = true;
            }
            if (config.WebPanelPort == 0) { config.WebPanelPort = 8080; changed = true; }
            if (changed)
            {
                try { config.Save(); } catch (Exception) { }
            }

            int port = config.WebPanelPort;

            try
            {
                var newListener = new TcpListener(IPAddress.Any, port);
                newListener.Start();
                listener = newListener;
                cts = new CancellationTokenSource();
                CancellationToken token = cts.Token;
                _ = Task.Run(() => AcceptLoopAsync(newListener, token));

                Status = $"Running on port {port}";

            }
            catch (Exception ex)
            {
                Status = $"Couldn't start on port {port}: {ex.Message}";
                listener = null;
                return;
            }

            // Opening the firewall can take a second, don't hold up ASCT starting
            bool localOnly = config.WebPanelLocalOnly;
            if (config.AutomaticallyCreateFirewallRule)
            {
                _ = Task.Run(() => UpdateFirewallRule(port, localOnly));
            }
        }

        /// <summary>Records players / RAM / CPU every minute for the charts (kept for 24 hours, in memory).
        /// Runs whether or not the phone app is on, because the desktop charts use it too.</summary>
        public static void StartHistory()
        {
            if (sampler != null) return;
            sampler = new System.Threading.Timer(_ => _ = SampleAsync(), null, TimeSpan.FromSeconds(3), TimeSpan.FromMinutes(1));
        }

        /// <summary>One bar of a chart.</summary>
        public sealed class ChartPoint
        {
            public string Label = string.Empty;
            public bool HasData;
            public int Players;
            public double Ram;
            public double Cpu;
            public double PcUsed;
        }

        /// <summary>Chart data for one server's ID (or "all"), for "1h", "6h" or "24h".</summary>
        public static List<ChartPoint> GetSeries(string serverParam, string range, int? bucketCount = null)
        {
            TimeSpan span = range switch { "6h" => TimeSpan.FromHours(6), "24h" => TimeSpan.FromHours(24), _ => TimeSpan.FromHours(1) };
            int buckets = bucketCount ?? (range == "1h" ? 30 : range == "6h" ? 36 : 48);
            DateTime end = DateTime.Now;
            DateTime start = end - span;
            TimeSpan step = TimeSpan.FromTicks(span.Ticks / buckets);

            List<Sample> samples;
            List<PcSample> pc;
            lock (historyLock)
            {
                if (serverParam == "all")
                {
                    samples = history.Values.SelectMany(l => l)
                        .Where(s => s.Time >= start)
                        .GroupBy(s => new DateTime(s.Time.Year, s.Time.Month, s.Time.Day, s.Time.Hour, s.Time.Minute, 0))
                        .Select(g => new Sample
                        {
                            Time = g.Key,
                            Running = g.Any(x => x.Running),
                            Players = g.Sum(x => Math.Max(0, x.Players)),
                            RamGb = g.Sum(x => x.RamGb),
                            Cpu = g.Sum(x => x.Cpu)
                        }).ToList();
                }
                else
                {
                    samples = int.TryParse(serverParam, out int id) && history.TryGetValue(id, out List<Sample>? list)
                        ? list.Where(s => s.Time >= start).ToList()
                        : new List<Sample>();
                }
                pc = pcHistory.Where(s => s.Time >= start).ToList();
            }

            var points = new List<ChartPoint>();
            for (int i = 0; i < buckets; i++)
            {
                DateTime from = start + TimeSpan.FromTicks(step.Ticks * i);
                DateTime to = from + step;
                List<Sample> inBucket = samples.Where(s => s.Time >= from && s.Time < to).ToList();
                List<PcSample> pcBucket = pc.Where(s => s.Time >= from && s.Time < to).ToList();

                points.Add(new ChartPoint
                {
                    Label = to.ToString(span.TotalHours > 6 ? "h tt" : "h:mm"),
                    HasData = inBucket.Count > 0,
                    Players = inBucket.Count > 0 ? inBucket.Max(s => s.Players) : 0,
                    Ram = inBucket.Count > 0 ? Math.Round(inBucket.Average(s => s.RamGb), 1) : 0,
                    Cpu = inBucket.Count > 0 ? Math.Round(inBucket.Average(s => s.Cpu), 1) : 0,
                    PcUsed = pcBucket.Count > 0 ? Math.Round(pcBucket.Average(s => s.UsedGb), 1) : 0
                });
            }
            return points;
        }

        /// <summary>Different players on all servers together, for each of the last 24 clock hours (the last one is this hour).</summary>
        public static List<PlayerHours.Hour> GetPlayersPerHour()
        {
            List<PlayerHours.Seen> samples;
            lock (historyLock) samples = history.Values.SelectMany(l => l).Select(s => new PlayerHours.Seen { Time = s.Time, Players = s.Players, Ids = s.Seen }).ToList();
            return PlayerHours.Count(samples, DateTime.Now);
        }

        /// <summary>The whole PC's memory in GB (used, total), or null.</summary>
        public static (double UsedGb, double TotalGb)? GetPcMemoryGb()
        {
            var mem = GetPcMemory();
            return mem.HasValue ? (mem.Value.UsedGb, mem.Value.TotalGb) : null;
        }

        public static void Stop()
        {
            try { cts?.Cancel(); } catch (Exception) { }
            try { listener?.Stop(); } catch (Exception) { }
            listener = null;
            cts = null;
            Status = "Off";
        }

        /// <summary>Addresses to type on the phone, e.g. "http://100.101.102.103:8080 (Tailscale)".</summary>
        public static List<string> GetAddresses()
        {
            var result = new List<string>();
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            int port = config?.WebPanelPort ?? 8080;

            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = info.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue; // link-local, not useful

                        bool tailscale = b[0] == 100 && b[1] >= 64 && b[1] <= 127;
                        string label = tailscale ? "Tailscale, works anywhere" : "home Wi-Fi only";
                        string line = $"http://{info.Address}:{port}   ({label})";
                        if (tailscale) result.Insert(0, line); else result.Add(line);
                    }
                }
            }
            catch (Exception)
            {
            }

            // With Tailscale MagicDNS the PC's name works too
            result.Insert(Math.Min(1, result.Count), $"http://{Environment.MachineName.ToLowerInvariant()}:{port}   (Tailscale name)");
            return result;
        }

        public static string GeneratePassword()
        {
            const string letters = "abcdefghjkmnpqrstuvwxyz";
            const string digits = "23456789";
            var sb = new StringBuilder();
            for (int i = 0; i < 6; i++) sb.Append(letters[RandomNumberGenerator.GetInt32(letters.Length)]);
            sb.Append('-');
            for (int i = 0; i < 4; i++) sb.Append(digits[RandomNumberGenerator.GetInt32(digits.Length)]);
            return sb.ToString();
        }

        private static void UpdateFirewallRule(int port, bool localOnly)
        {
            try
            {
                RunNetsh($"advfirewall firewall delete rule name=\"{FirewallRuleName}\"");
                string remote = localOnly ? " remoteip=LocalSubnet,100.64.0.0/10" : string.Empty;
                RunNetsh($"advfirewall firewall add rule name=\"{FirewallRuleName}\" dir=in action=allow protocol=TCP localport={port}{remote}");
            }
            catch (Exception)
            {
                // ASCT normally runs as admin. If this fails, the page still works from the PC itself.
            }
        }

        private static void RunNetsh(string args)
        {
            using Process? p = Process.Start(new ProcessStartInfo("netsh", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            p?.WaitForExit(10000);
        }

        // ---------------- HTTP plumbing ----------------

        private sealed class Request
        {
            public string Method = "GET";
            public string Path = "/";
            public string Query = "";
            public Dictionary<string, string> Headers = new(StringComparer.OrdinalIgnoreCase);
            public byte[] Body = Array.Empty<byte>();
            public IPAddress RemoteAddress = IPAddress.None;

            public string? Cookie(string name)
            {
                if (!Headers.TryGetValue("Cookie", out string? header)) return null;
                foreach (string part in header.Split(';'))
                {
                    int eq = part.IndexOf('=');
                    if (eq > 0 && part.Substring(0, eq).Trim() == name) return part.Substring(eq + 1).Trim();
                }
                return null;
            }

            public JsonElement? Json()
            {
                if (Body.Length == 0) return null;
                try { return JsonDocument.Parse(Body).RootElement.Clone(); }
                catch (Exception) { return null; }
            }

            public string? JsonString(string property)
            {
                JsonElement? json = Json();
                if (json is JsonElement root && root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }
                return null;
            }
        }

        private sealed class Response
        {
            public int Status = 200;
            public string ContentType = "application/json; charset=utf-8";
            public byte[] Body = Array.Empty<byte>();
            public List<string> ExtraHeaders = new();
        }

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
                    if (token.IsCancellationRequested) return;
                    await Task.Delay(200);
                    continue;
                }

                _ = Task.Run(() => HandleClientAsync(client));
            }
        }

        private static async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    IPAddress remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
                    if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();

                    ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
                    if (config.WebPanelLocalOnly && !IsTrustedAddress(remote))
                    {
                        return; // just hang up on anything that isn't Tailscale / home network
                    }

                    NetworkStream stream = client.GetStream();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

                    Request? request = await ReadRequestAsync(stream, timeout.Token);
                    if (request == null) return;
                    request.RemoteAddress = remote;

                    Response response;
                    try
                    {
                        response = await RouteAsync(request);
                    }
                    catch (Exception ex)
                    {
                        response = Json(500, new { error = ex.Message });
                    }

                    await WriteResponseAsync(stream, response, timeout.Token);
                }
                catch (Exception)
                {
                    // Dropped connections etc. are normal
                }
            }
        }

        private static bool IsTrustedAddress(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            if (address.AddressFamily != AddressFamily.InterNetwork) return false;

            byte[] b = address.GetAddressBytes();
            return b[0] == 10                                   // 10.0.0.0/8
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)    // 172.16.0.0/12
                || (b[0] == 192 && b[1] == 168)                 // 192.168.0.0/16
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);  // 100.64.0.0/10 (Tailscale)
        }

        private static async Task<Request?> ReadRequestAsync(NetworkStream stream, CancellationToken token)
        {
            const int MaxHeaderBytes = 32 * 1024;
            const int MaxBodyBytes = 64 * 1024;

            var buffer = new byte[8192];
            var data = new MemoryStream();
            int headerEnd = -1;

            while (headerEnd < 0)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
                if (read <= 0) return null;
                data.Write(buffer, 0, read);
                if (data.Length > MaxHeaderBytes + MaxBodyBytes) return null;
                headerEnd = IndexOfHeaderEnd(data.GetBuffer(), (int)data.Length);
                if (headerEnd < 0 && data.Length > MaxHeaderBytes) return null;
            }

            byte[] all = data.ToArray();
            string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
            string[] lines = headerText.Split("\r\n");
            string[] first = lines[0].Split(' ');
            if (first.Length < 2) return null;

            var request = new Request { Method = first[0].ToUpperInvariant() };
            string target = first[1];
            int q = target.IndexOf('?');
            request.Path = Uri.UnescapeDataString(q >= 0 ? target.Substring(0, q) : target);
            request.Query = q >= 0 ? target.Substring(q + 1) : string.Empty;

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0) request.Headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }

            int contentLength = 0;
            if (request.Headers.TryGetValue("Content-Length", out string? lengthText) && !int.TryParse(lengthText, out contentLength)) return null;
            if (contentLength < 0 || contentLength > MaxBodyBytes) return null;

            int bodyStart = headerEnd + 4;
            var body = new MemoryStream();
            body.Write(all, bodyStart, Math.Min(all.Length - bodyStart, contentLength));
            while (body.Length < contentLength)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, contentLength - body.Length)), token);
                if (read <= 0) return null;
                body.Write(buffer, 0, read);
            }
            request.Body = body.ToArray();
            return request;
        }

        private static int IndexOfHeaderEnd(byte[] data, int length)
        {
            for (int i = 0; i + 3 < length; i++)
            {
                if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n') return i;
            }
            return -1;
        }

        private static async Task WriteResponseAsync(NetworkStream stream, Response response, CancellationToken token)
        {
            var head = new StringBuilder();
            head.Append($"HTTP/1.1 {response.Status} {StatusText(response.Status)}\r\n");
            head.Append($"Content-Type: {response.ContentType}\r\n");
            head.Append($"Content-Length: {response.Body.Length}\r\n");
            head.Append("Cache-Control: no-store\r\n");
            head.Append("X-Content-Type-Options: nosniff\r\n");
            head.Append("X-Frame-Options: DENY\r\n");
            head.Append("Referrer-Policy: no-referrer\r\n");
            foreach (string header in response.ExtraHeaders) head.Append(header).Append("\r\n");
            head.Append("Connection: close\r\n\r\n");

            byte[] headBytes = Encoding.ASCII.GetBytes(head.ToString());
            await stream.WriteAsync(headBytes, token);
            if (response.Body.Length > 0) await stream.WriteAsync(response.Body, token);
            await stream.FlushAsync(token);
        }

        private static string StatusText(int status) => status switch
        {
            200 => "OK",
            400 => "Bad Request",
            401 => "Unauthorized",
            403 => "Forbidden",
            404 => "Not Found",
            405 => "Method Not Allowed",
            429 => "Too Many Requests",
            500 => "Internal Server Error",
            _ => "OK"
        };

        private static Response Json(int status, object value) => new Response
        {
            Status = status,
            Body = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions)
        };

        private static Response Ok(object value) => Json(200, value);

        private static Response Message(string message, bool ok = true) => Json(200, new { ok, message });

        // ---------------- Auth ----------------

        private static bool IsLoggedIn(Request request)
        {
            string? cookie = request.Cookie(CookieName);
            if (string.IsNullOrEmpty(cookie)) return false;

            int dot = cookie.IndexOf('.');
            if (dot <= 0 || !long.TryParse(cookie.Substring(0, dot), out long expiry)) return false;
            if (DateTimeOffset.FromUnixTimeSeconds(expiry) < DateTimeOffset.UtcNow) return false;

            byte[] expected = Encoding.ASCII.GetBytes(Sign(expiry));
            byte[] actual = Encoding.ASCII.GetBytes(cookie.Substring(dot + 1));
            return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
        }

        private static string Sign(long expiry)
        {
            byte[] key = Encoding.UTF8.GetBytes(ASCTGlobalConfig.Instance.WebPanelSessionKey + "|" + ASCTGlobalConfig.Instance.WebPanelPassword);
            using var hmac = new HMACSHA256(key);
            byte[] hash = hmac.ComputeHash(Encoding.ASCII.GetBytes(expiry.ToString()));
            return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static Response Login(Request request)
        {
            string ip = request.RemoteAddress.ToString();
            if (loginFailures.TryGetValue(ip, out var state) && state.LockedUntil > DateTime.Now)
            {
                return Json(429, new { error = "Too many wrong passwords. Wait a few minutes and try again." });
            }

            string given = request.JsonString("password") ?? string.Empty;
            byte[] a = SHA256.HashData(Encoding.UTF8.GetBytes(given.Trim()));
            byte[] b = SHA256.HashData(Encoding.UTF8.GetBytes(ASCTGlobalConfig.Instance.WebPanelPassword.Trim()));

            if (!CryptographicOperations.FixedTimeEquals(a, b))
            {
                int failures = state.Failures + 1;
                if (failures >= 5)
                {
                    loginFailures[ip] = (0, DateTime.Now.AddMinutes(5));
                    return Json(429, new { error = "Too many wrong passwords. Wait 5 minutes and try again." });
                }
                loginFailures[ip] = (failures, DateTime.MinValue);
                return Json(401, new { error = "Wrong password." });
            }

            loginFailures.TryRemove(ip, out _);
            long expiry = DateTimeOffset.UtcNow.Add(SessionLength).ToUnixTimeSeconds();
            var response = Ok(new { ok = true });
            response.ExtraHeaders.Add($"Set-Cookie: {CookieName}={expiry}.{Sign(expiry)}; Path=/; Max-Age={(int)SessionLength.TotalSeconds}; HttpOnly; SameSite=Strict");
            return response;
        }

        // ---------------- Routes ----------------

        private static readonly Regex ServerRoute = new Regex(@"^/api/servers/(\d+)/([a-z]+)$", RegexOptions.Compiled);
        private static readonly Regex AllRoute = new Regex(@"^/api/all/([a-z]+)$", RegexOptions.Compiled);

        // ---------------- Phone app: things that used to need the PC ----------------

        /// <summary>Start, stop or update every server at once.</summary>
        private static async Task<Response> RunAllAsync(string action)
        {
            List<ASCTServerConfig> servers = ASCTGlobalConfig.Instance.Servers.ToList();
            switch (action)
            {
                case "start":
                {
                    var stopped = servers.Where(s => !s.IsRunning && !s.ProcessManager.IsLocked && !ScheduledRestartManager.IsRestartInProgress(s.ID)).ToList();
                    if (stopped.Count == 0) return Message("Every server is already running.", false);
                    foreach (ASCTServerConfig server in stopped)
                    {
                        ActivityLog.Write(server.Name, "Phone app: start (start all)");
                        server.ProcessManager.Start();
                    }
                    return Message($"Starting {stopped.Count} server{(stopped.Count == 1 ? "" : "s")}. They take a few minutes to come online.");
                }

                case "stop":
                {
                    var running = servers.Where(s => s.IsRunning && !ScheduledRestartManager.IsRestartInProgress(s.ID)).ToList();
                    if (running.Count == 0) return Message("No servers are running.", false);
                    foreach (ASCTServerConfig server in running)
                    {
                        ActivityLog.Write(server.Name, "Phone app: stop (stop all)");
                        try { await server.ProcessManager.BroadcastAsync("Server is shutting down now. Your progress has been saved."); } catch (Exception) { }
                    }
                    await Task.WhenAll(running.Select(s => s.ProcessManager.GracefulStopAsync(_ => { })));
                    return Message($"Saved and stopped {running.Count} server{(running.Count == 1 ? "" : "s")}.");
                }

                case "update":
                {
                    if (UpdaterWindow.UpdateRunning) return Message("An update is already running. Its progress shows on each server.", false);
                    await ServerVersionInfo.RefreshLatestAsync(force: true);
                    var behind = servers.Where(s => ServerVersionInfo.IsUpdateAvailable(s) != false
                                                    && !ScheduledRestartManager.IsRestartInProgress(s.ID)
                                                    && !s.ProcessManager.IsLocked).ToList();
                    if (behind.Count == 0) return Message("All servers are up to date.");
                    foreach (ASCTServerConfig server in behind) ActivityLog.Write(server.Name, "Phone app: update (update all)");
                    ASCTTools.UpdateServersQuietly(behind.Select(s => s.ID).ToHashSet());
                    return Message($"Updating {behind.Count} server{(behind.Count == 1 ? "" : "s")}, one at a time. Running ones save, stop, update and start again. Each server shows its progress.");
                }
            }
            return Json(404, new { error = "Unknown action." });
        }

        private static object GetSettings(ASCTServerConfig server) => new
        {
            dailyRestart = server.ScheduledRestartEnabled,
            restartTime = server.ScheduledRestartTime,
            warningMinutes = server.RestartWarningMinutes,
            updateOnRestart = server.UpdateOnScheduledRestart,
            autoRestart = server.AutoRestartOnCrash,
            startWithAsct = server.StartAutomatically,
            noBattleye = server.NoBattleye,
            noWildBabies = server.NoWildBabies,
            wipeWildDinos = server.WipeWildDinosOnStart,
            slots = server.Slots,
            timedBackupMinutes = server.TimedBackupMinutes,
            timedWindow = server.TimedBackupWindow,
            timedFrom = server.TimedBackupFrom,
            timedTo = server.TimedBackupTo,
            timedOnlyIfPlayed = server.TimedBackupOnlyIfPlayed,
            backupPresets = BackupPolicy.Presets.Select(p => new { minutes = p.minutes, label = p.label }).ToList()
        };

        private static Response SaveSettings(ASCTServerConfig server, JsonElement? body)
        {
            if (body is not JsonElement root || root.ValueKind != JsonValueKind.Object) return Json(400, new { error = "Nothing sent." });

            bool Flag(string name, bool current) => root.TryGetProperty(name, out JsonElement v) ? v.ValueKind == JsonValueKind.True : current;

            if (root.TryGetProperty("restartTime", out JsonElement timeJson))
            {
                string time = (timeJson.GetString() ?? string.Empty).Trim();
                if (!DateTime.TryParse(time, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.NoCurrentDateDefault, out DateTime parsed))
                {
                    return Message($"\"{time}\" isn't a time. Use something like 03:00 or 4:30 AM.", false);
                }
                server.ScheduledRestartTime = parsed.ToString("HH:mm");
            }
            if (root.TryGetProperty("warningMinutes", out JsonElement warnJson) && warnJson.TryGetInt32(out int warn))
            {
                server.RestartWarningMinutes = (ushort)Math.Clamp(warn, 1, 60);
            }
            if (root.TryGetProperty("slots", out JsonElement slotsJson) && slotsJson.TryGetInt32(out int slots))
            {
                server.Slots = (uint)Math.Clamp(slots, 1, 500);
            }
            if (root.TryGetProperty("timedBackup", out JsonElement timedJson))
            {
                string text = (timedJson.ValueKind == JsonValueKind.Number ? timedJson.GetRawText() : timedJson.GetString() ?? "").Trim();
                if (text == "0" || text.Length == 0) server.TimedBackupMinutes = 0;
                else if (BackupPolicy.TryParseInterval(text, out int minutes)) server.TimedBackupMinutes = minutes;
                else return Message($"\"{text}\" isn't a backup interval. Use something like 45m, 2h or 1.5h (10 minutes or more).", false);
            }
            foreach (string key in new[] { "timedFrom", "timedTo" })
            {
                if (!root.TryGetProperty(key, out JsonElement t)) continue;
                string text = (t.GetString() ?? "").Trim();
                if (!ASCTServerConfig.TryParseRestartTime(text, out TimeSpan parsedTime)) return Message($"\"{text}\" isn't a time. Use something like 08:00.", false);
                if (key == "timedFrom") server.TimedBackupFrom = parsedTime.ToString(@"hh\:mm"); else server.TimedBackupTo = parsedTime.ToString(@"hh\:mm");
            }
            server.TimedBackupWindow = Flag("timedWindow", server.TimedBackupWindow);
            server.TimedBackupOnlyIfPlayed = Flag("timedOnlyIfPlayed", server.TimedBackupOnlyIfPlayed);
            server.ScheduledRestartEnabled = Flag("dailyRestart", server.ScheduledRestartEnabled);
            server.UpdateOnScheduledRestart = Flag("updateOnRestart", server.UpdateOnScheduledRestart);
            server.AutoRestartOnCrash = Flag("autoRestart", server.AutoRestartOnCrash);
            server.StartAutomatically = Flag("startWithAsct", server.StartAutomatically);
            server.NoBattleye = Flag("noBattleye", server.NoBattleye);
            server.NoWildBabies = Flag("noWildBabies", server.NoWildBabies);
            server.WipeWildDinosOnStart = Flag("wipeWildDinos", server.WipeWildDinosOnStart);

            ASCTGlobalConfig.Instance.Save();
            ActivityLog.Write(server.Name, "Phone app: changed restart and backup settings");
            ASCTTools.FindAndUpdateListWindow();
            return Message("Settings saved.");
        }

        // GameUserSettings.ini / Game.ini. Passwords are never sent to the phone: they show as ******** and stay as they are.
        private const string PasswordMask = "********";
        private static readonly Regex PasswordLine = new Regex(@"^(\s*[^=;#\s]*Password[^=]*=)(.*)$", RegexOptions.IgnoreCase | RegexOptions.Multiline);

        private static string? IniPath(ASCTServerConfig server, string file)
        {
            string name = file == "game" ? "Game.ini" : file == "gus" ? "GameUserSettings.ini" : string.Empty;
            return name.Length == 0 ? null : Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer", name);
        }

        private static Response ReadIni(ASCTServerConfig server, string file)
        {
            string? path = IniPath(server, file);
            if (path == null) return Json(400, new { error = "Unknown file." });

            string text = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            text = PasswordLine.Replace(text, m => m.Groups[2].Value.Trim().Length > 0 ? m.Groups[1].Value + PasswordMask : m.Value);
            return Ok(new { file, name = Path.GetFileName(path), exists = File.Exists(path), running = server.IsRunning, text });
        }

        private static Response SaveIni(ASCTServerConfig server, JsonElement? body)
        {
            if (body is not JsonElement root || root.ValueKind != JsonValueKind.Object) return Json(400, new { error = "Nothing sent." });
            string file = root.TryGetProperty("file", out JsonElement f) ? f.GetString() ?? string.Empty : string.Empty;
            string? text = root.TryGetProperty("text", out JsonElement t) ? t.GetString() : null;
            string? path = IniPath(server, file);
            if (path == null || text == null) return Json(400, new { error = "Nothing to save." });
            if (text.Length > 2_000_000) return Message("That's too big for a settings file.", false);

            // Put the real passwords back where the phone shows ********
            var originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(path))
            {
                foreach (Match m in PasswordLine.Matches(File.ReadAllText(path)))
                {
                    originals[m.Groups[1].Value.Trim()] = m.Groups[2].Value.TrimEnd('\r');
                }
            }
            text = PasswordLine.Replace(text, m =>
                m.Groups[2].Value.Trim() == PasswordMask && originals.TryGetValue(m.Groups[1].Value.Trim(), out string? real)
                    ? m.Groups[1].Value + real
                    : m.Value);
            text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path)) File.Copy(path, path + ".before-phone-edit", overwrite: true);
            File.WriteAllText(path, text);

            ActivityLog.Write(server.Name, $"Phone app: edited {Path.GetFileName(path)} (previous copy kept as {Path.GetFileName(path)}.before-phone-edit)");
            return Message(server.IsRunning
                ? $"Saved {Path.GetFileName(path)}. Restart {server.Name} to use the new settings."
                : $"Saved {Path.GetFileName(path)}. It's used the next time {server.Name} starts.");
        }

        private static object GetBackupList(ASCTServerConfig server)
        {
            List<FileInfo> files = BackupManager.GetBackups(server);
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            long total = files.Sum(f => f.Length);
            double free = BackupManager.GetFreeSpaceGb(server.GameDirectory);
            return new
            {
                keep = Math.Max(1, config.BackupsToKeep),
                timed = TimedBackupManager.GetStatusText(server),
                total = total >= 1024L * 1024 * 1024 ? $"{total / 1024d / 1024 / 1024:0.0} GB" : $"{total / 1024d / 1024:0} MB",
                free = free < 0 ? string.Empty : $"{free:0} GB free" + (free < config.BackupMinFreeGb ? " (low)" : string.Empty),
                secondCopy = BackupManager.GetSecondCopyFolder(server) ?? string.Empty,
                backups = files.Take(30).Select(file => new
                {
                    when = ServerPanel.DescribeWhen(file.LastWriteTime),
                    why = ServerPanel.DescribeReason(file.Name),
                    check = file.Name.Contains("-CHECK", StringComparison.OrdinalIgnoreCase),
                    size = file.Length >= 1024L * 1024 * 1024 ? $"{file.Length / 1024d / 1024 / 1024:0.0} GB" : $"{file.Length / 1024d / 1024:0} MB"
                }).ToList()
            };
        }

        private static object GetLogTail(ASCTServerConfig server)
        {
            string path = Path.Combine(server.GameDirectory, @"ShooterGame\Saved\Logs\ShooterGame.log");
            if (!File.Exists(path)) return new { lines = new List<string>(), note = "No log yet. It appears once the server has started." };

            var lines = new LinkedList<string>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                // Only read the end of big logs
                if (fs.Length > 400_000) fs.Seek(-400_000, SeekOrigin.End);
                using var reader = new StreamReader(fs);
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    lines.AddLast(Regex.Replace(line, @"^\[\d{4}\.\d{2}\.\d{2}-(\d{2})\.(\d{2})\.(\d{2}):\d+\]\[\s*\d+\]", "$1:$2:$3 "));
                    if (lines.Count > 200) lines.RemoveFirst();
                }
            }
            return new { lines = lines.ToList(), note = $"Last {lines.Count} lines · times are UTC" };
        }

        private static async Task<Response> LookUpModNamesAsync(ASCTServerConfig server)
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            List<ulong> unnamed = server.modIDs.Where(id => string.IsNullOrWhiteSpace(config.GetModDisplayName(id))).ToList();
            if (unnamed.Count == 0) return Message("All mods already have names.");

            try
            {
                await ModNameLookup.LookupAsync(unnamed, config.Servers);
            }
            catch (Exception ex)
            {
                return Message($"Couldn't look up names: {ex.Message}", false);
            }

            int found = unnamed.Count(id => !string.IsNullOrWhiteSpace(config.GetModDisplayName(id)));
            return found == unnamed.Count
                ? Message($"Found names for all {found} mods.")
                : Message($"Found names for {found} of {unnamed.Count} mods. The rest show up once the server has downloaded them (start it once), or add a free CurseForge API key in ASCT Settings.", found > 0);
        }

        private static async Task<Response> RouteAsync(Request request)
        {
            string path = request.Path;

            // Page and app files (no login needed, the page shows the login form itself)
            if (request.Method == "GET" && !path.StartsWith("/api/"))
            {
                return StaticFile(path);
            }

            // Every API call that changes something must carry this header. Browsers won't send it
            // from another website, so a random page can't push buttons for you.
            if (request.Method == "POST" && !request.Headers.ContainsKey("X-ASCT"))
            {
                return Json(403, new { error = "Missing header." });
            }

            if (path == "/api/login" && request.Method == "POST") return Login(request);

            if (path == "/api/logout" && request.Method == "POST")
            {
                var bye = Ok(new { ok = true });
                bye.ExtraHeaders.Add($"Set-Cookie: {CookieName}=; Path=/; Max-Age=0; HttpOnly; SameSite=Strict");
                return bye;
            }

            if (!IsLoggedIn(request)) return Json(401, new { error = "Please log in." });

            if (path == "/api/me") return Ok(new { ok = true, pc = Environment.MachineName });

            if (path == "/api/servers" && request.Method == "GET")
            {
                return Ok(await OnUi(() => GetServerList()));
            }

            if (path == "/api/system" && request.Method == "GET") return Ok(GetSystem());

            if (path == "/api/history" && request.Method == "GET")
            {
                Dictionary<string, string> query = ParseQuery(request.Query);
                return Ok(GetHistory(query.GetValueOrDefault("server", "all"), query.GetValueOrDefault("range", "1h")));
            }

            if (path == "/api/activity" && request.Method == "GET")
            {
                return Ok(ActivityLog.Read(60).Select(e => new
                {
                    time = e.Time.ToString("MMM d, h:mm tt"),
                    server = e.Server,
                    message = e.Message,
                    kind = e.Kind
                }).ToList());
            }

            Match all = AllRoute.Match(path);
            if (all.Success && request.Method == "POST")
            {
                return await OnUiAsync(() => RunAllAsync(all.Groups[1].Value));
            }

            Match match = ServerRoute.Match(path);
            if (match.Success)
            {
                int id = int.Parse(match.Groups[1].Value);
                string action = match.Groups[2].Value;

                ASCTServerConfig? server = ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == id);
                if (server == null) return Json(404, new { error = "That server doesn't exist anymore." });

                if (action == "players" && request.Method == "GET")
                {
                    return Ok(await OnUiAsync(() => PlayersAsync(server)));
                }

                if (action == "mods" && request.Method == "GET")
                {
                    return Ok(await OnUi(() => GetMods(server)));
                }

                if (action == "settings" && request.Method == "GET") return Ok(await OnUi(() => GetSettings(server)));
                if (action == "gamesettings" && request.Method == "GET") return Ok(await OnUi(() => PhoneGameSettings.Get(server)));
                if (action == "ini" && request.Method == "GET") return ReadIni(server, ParseQuery(request.Query).GetValueOrDefault("file", "gus"));
                if (action == "backups" && request.Method == "GET") return Ok(GetBackupList(server));
                if (action == "log" && request.Method == "GET") return Ok(GetLogTail(server));
                if (action == "diagnose" && request.Method == "GET") return Ok(await OnUiAsync(() => DiagnoseForPhoneAsync(server)));

                if (request.Method != "POST") return Json(405, new { error = "Use POST." });

                if (action == "settings")
                {
                    JsonElement? body = request.Json();
                    return await OnUi(() => SaveSettings(server, body));
                }

                if (action == "gamesettings")
                {
                    JsonElement? body = request.Json();
                    var (ok, needsRestart, message) = await OnUi(() => PhoneGameSettings.Save(server, body));
                    return Json(200, new { ok, needsRestart, message });
                }

                if (action == "ini")
                {
                    JsonElement? body = request.Json();
                    return await OnUi(() => SaveIni(server, body));
                }

                if (action == "modnames")
                {
                    return await OnUiAsync(() => LookUpModNamesAsync(server));
                }

                if (action == "mods")
                {
                    JsonElement? body = request.Json();
                    return await OnUiAsync(() => SaveModsAsync(server, body));
                }

                string? text = request.JsonString("text");
                return await OnUiAsync(() => RunActionAsync(server, action, text));
            }

            return Json(404, new { error = "Not found." });
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) result[Uri.UnescapeDataString(part.Substring(0, eq))] = Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return result;
        }

        private static Response StaticFile(string path)
        {
            (string resource, string type) = path switch
            {
                "/" or "/index.html" => ("ASCT.Web.index.html", "text/html; charset=utf-8"),
                "/manifest.webmanifest" => ("ASCT.Web.manifest.webmanifest", "application/manifest+json"),
                "/icon-180.png" or "/apple-touch-icon.png" => ("ASCT.Web.icon-180.png", "image/png"),
                "/icon-512.png" => ("ASCT.Web.icon-512.png", "image/png"),
                "/favicon.ico" or "/favicon.png" => ("ASCT.Web.icon-180.png", "image/png"),
                _ => (string.Empty, string.Empty)
            };

            if (resource == string.Empty) return Json(404, new { error = "Not found." });

            // A "web" folder next to ASCT overrides the built-in page, so the page can be updated without rebuilding ASCT
            try
            {
                string onDisk = Path.Combine(AppContext.BaseDirectory, "web", resource.Substring("ASCT.Web.".Length));
                if (File.Exists(onDisk)) return new Response { ContentType = type, Body = File.ReadAllBytes(onDisk) };
            }
            catch (Exception)
            {
            }

            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (stream == null) return Json(404, new { error = "Missing page file in this ASCT build." });

            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return new Response { ContentType = type, Body = ms.ToArray() };
        }

        // ---------------- History for the charts ----------------

        private sealed class Sample
        {
            public DateTime Time;
            public bool Running;
            public int Players;     // -1 = unknown
            public double RamGb;
            public double Cpu;      // percent of the whole PC
            public string[] Seen = Array.Empty<string>();   // IDs of everyone on since the last sample
        }

        private sealed class PcSample
        {
            public DateTime Time;
            public double UsedGb;
            public double TotalGb;
        }

        private static readonly object historyLock = new object();
        private static readonly Dictionary<int, List<Sample>> history = new();
        private static readonly List<PcSample> pcHistory = new();
        private static readonly Dictionary<int, (DateTime Wall, TimeSpan Cpu)> lastCpu = new();
        private static readonly TimeSpan HistoryLength = TimeSpan.FromHours(24);

        private static async Task SampleAsync()
        {
            try
            {
                DateTime now = DateTime.Now;
                List<(int Id, bool Running, int Players, string[] Seen, (DateTime startTime, TimeSpan cpuTime, long memoryBytes)? Stats)> rows =
                    await OnUi(() => ASCTGlobalConfig.Instance.Servers.Select(s =>
                        (s.ID, s.IsRunning, ServerMonitor.GetPlayerCount(s.ID), ServerMonitor.TakeSeenPlayers(s.ID), s.IsRunning ? s.ProcessManager.GetProcessStats() : null)).ToList());

                lock (historyLock)
                {
                    foreach (var row in rows)
                    {
                        var sample = new Sample { Time = now, Running = row.Running, Players = row.Running ? row.Players : 0, Seen = row.Seen };

                        if (row.Stats is { } stats)
                        {
                            sample.RamGb = stats.memoryBytes / 1024d / 1024d / 1024d;
                            if (lastCpu.TryGetValue(row.Id, out var last) && stats.cpuTime >= last.Cpu)
                            {
                                double wallMs = (now - last.Wall).TotalMilliseconds;
                                if (wallMs > 0) sample.Cpu = Math.Clamp((stats.cpuTime - last.Cpu).TotalMilliseconds / wallMs / Environment.ProcessorCount * 100, 0, 100);
                            }
                            lastCpu[row.Id] = (now, stats.cpuTime);
                        }
                        else
                        {
                            lastCpu.Remove(row.Id);
                        }

                        if (!history.TryGetValue(row.Id, out List<Sample>? list)) history[row.Id] = list = new List<Sample>();
                        list.Add(sample);
                        list.RemoveAll(x => now - x.Time > HistoryLength);
                    }

                    if (GetPcMemory() is { } mem)
                    {
                        pcHistory.Add(new PcSample { Time = now, UsedGb = mem.UsedGb, TotalGb = mem.TotalGb });
                        pcHistory.RemoveAll(x => now - x.Time > HistoryLength);
                    }
                }
            }
            catch (Exception)
            {
                // A missed sample just leaves a gap in the chart
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        /// <summary>The whole PC's memory (RAM), in GB. Null if it can't be read.</summary>
        private static (double UsedGb, double TotalGb, double CommitUsedGb, double CommitTotalGb)? GetPcMemory()
        {
            const double GB = 1024d * 1024d * 1024d;
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
                    if (!GlobalMemoryStatusEx(ref status)) return null;
                    return ((status.ullTotalPhys - status.ullAvailPhys) / GB, status.ullTotalPhys / GB,
                            (status.ullTotalPageFile - status.ullAvailPageFile) / GB, status.ullTotalPageFile / GB);
                }

                // Not Windows (only used when testing the page)
                var info = File.ReadAllLines("/proc/meminfo").Select(l => l.Split(':')).Where(p => p.Length == 2)
                    .ToDictionary(p => p[0], p => double.Parse(p[1].Trim().Split(' ')[0]) * 1024);
                return ((info["MemTotal"] - info["MemAvailable"]) / GB, info["MemTotal"] / GB, 0, 0);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Chart data for one server (or all of them added up), squeezed into about 30 bars.
        /// </summary>
        private static object GetHistory(string serverParam, string range)
        {
            var points = GetSeries(serverParam, range).Select(p => new
            {
                label = p.Label,
                hasData = p.HasData,
                players = p.Players,
                ram = p.Ram,
                cpu = p.Cpu,
                pcUsed = p.PcUsed
            }).ToList();
            return new { range, points };
        }

        private static object GetSystem()
        {
            var mem = GetPcMemory();
            return new
            {
                pc = Environment.MachineName,
                ramUsed = mem.HasValue ? Math.Round(mem.Value.UsedGb, 1) : (double?)null,
                ramTotal = mem.HasValue ? Math.Round(mem.Value.TotalGb, 1) : (double?)null,
                commitUsed = mem.HasValue ? Math.Round(mem.Value.CommitUsedGb, 1) : (double?)null,
                commitTotal = mem.HasValue ? Math.Round(mem.Value.CommitTotalGb, 1) : (double?)null
            };
        }

        // ---------------- Mods ----------------

        private static object GetMods(ASCTServerConfig server)
        {
            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            int position = 0;
            return new
            {
                running = server.IsRunning,
                serverCount = config.Servers.Count,
                mods = server.modIDs.Select(id => new
                {
                    id = id.ToString(),
                    name = config.GetModDisplayName(id) ?? string.Empty,
                    active = !server.disabledModIDs.Contains(id),
                    position = ++position
                }).ToList()
            };
        }

        /// <summary>Replaces the server's mod list (in order). Takes effect the next time the server starts.</summary>
        private static async Task<Response> SaveModsAsync(ASCTServerConfig server, JsonElement? body)
        {
            if (body is not JsonElement root || root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("mods", out JsonElement modsJson) || modsJson.ValueKind != JsonValueKind.Array)
            {
                return Json(400, new { error = "No mod list sent." });
            }

            var mods = new List<(ulong Id, string Name, bool Active)>();
            foreach (JsonElement item in modsJson.EnumerateArray())
            {
                string idText = item.TryGetProperty("id", out JsonElement idJson) ? idJson.ToString() : string.Empty;
                if (!ulong.TryParse(idText.Trim(), out ulong id) || id == 0) return Json(400, new { error = $"\"{idText}\" isn't a mod ID." });
                if (mods.Any(m => m.Id == id)) continue;

                string name = item.TryGetProperty("name", out JsonElement nameJson) && nameJson.ValueKind == JsonValueKind.String ? nameJson.GetString()!.Trim() : string.Empty;
                bool active = !item.TryGetProperty("active", out JsonElement activeJson) || activeJson.ValueKind != JsonValueKind.False;
                mods.Add((id, name, active));
            }

            bool allServers = root.TryGetProperty("allServers", out JsonElement allJson) && allJson.ValueKind == JsonValueKind.True;

            ASCTGlobalConfig config = ASCTGlobalConfig.Instance;
            List<ASCTServerConfig> targets = allServers ? config.Servers.ToList() : new List<ASCTServerConfig> { server };

            foreach (ASCTServerConfig target in targets)
            {
                target.modIDs = new HashSet<ulong>(mods.Select(m => m.Id));          // keeps the order
                target.disabledModIDs = new HashSet<ulong>(mods.Where(m => !m.Active).Select(m => m.Id));
            }
            foreach (var mod in mods.Where(m => m.Name.Length > 0)) config.ModNames[mod.Id] = mod.Name;
            config.Save();

            int on = mods.Count(m => m.Active);
            foreach (ASCTServerConfig target in targets)
            {
                ActivityLog.Write(target.Name, $"Phone app: mod list changed ({on} on, {mods.Count - on} off). Applies on next start.");
            }

            // Fill in names we don't know yet (from the server's downloaded mod files, or CurseForge if a key is set)
            List<ulong> unnamed = mods.Where(m => string.IsNullOrWhiteSpace(config.GetModDisplayName(m.Id))).Select(m => m.Id).ToList();
            if (unnamed.Count > 0)
            {
                try
                {
                    if (await ModNameLookup.LookupAsync(unnamed, config.Servers) > 0) config.Save();
                }
                catch (Exception)
                {
                }
            }

            string where = targets.Count > 1 ? $"all {targets.Count} servers" : server.Name;
            bool anyRunning = targets.Any(t => t.IsRunning);
            return Ok(new
            {
                ok = true,
                needsRestart = anyRunning,
                message = anyRunning
                    ? $"Saved for {where}. Restart to load the new mods."
                    : $"Saved for {where}. The mods load the next time it starts."
            });
        }

        // ---------------- Server data and actions ----------------

        /// <summary>Server control has to happen on ASCT's main (UI) thread, like the Discord bot does.</summary>
        private static Task<T> OnUiAsync<T>(Func<Task<T>> func)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return func();
            return app.Dispatcher.InvokeAsync(func).Task.Unwrap();
        }

        private static Task<T> OnUi<T>(Func<T> func)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return Task.FromResult(func());
            return app.Dispatcher.InvokeAsync(func).Task;
        }

        private static object GetServerList()
        {
            return ASCTGlobalConfig.Instance.Servers.Select(server =>
            {
                GameProcessManager pm = server.ProcessManager;
                bool restarting = ScheduledRestartManager.IsRestartInProgress(server.ID);
                DateTime? next = ScheduledRestartManager.GetNextScheduledRestart(server);

                return new
                {
                    id = server.ID,
                    name = server.Name,
                    map = server.Map,
                    port = server.GamePort,
                    kind = server.StatusKind,          // Online / Starting / Stopped
                    status = server.IsRunningToString,
                    players = ServerMonitor.GetPlayerCount(server.ID),
                    slots = server.MaxPlayers,
                    stats = server.StatsText,
                    version = Safe(() => server.VersionText),
                    update = Safe(() => server.UpdateStatusText),
                    lastBackup = Safe(() => server.LastBackupText),
                    restarting,
                    restartStatus = restarting ? ScheduledRestartManager.GetStatus(server.ID) : string.Empty,
                    nextRestart = next.HasValue ? next.Value.ToString("ddd h:mm tt") : string.Empty,
                    busy = pm.IsLocked,
                    updating = ServerVersionInfo.IsBeingUpdated(server.ID),
                    updateStep = ServerVersionInfo.GetLiveStatus(server.ID) ?? string.Empty,
                    autoRestart = server.AutoRestartOnCrash,
                    crash = CrashForList(server)
                };
            }).ToList();
        }

        /// <summary>The latest crash explanation for the server list banner (null if none worth showing).</summary>
        private static object? CrashForList(ASCTServerConfig server)
        {
            CrashDiagnosis? d = CrashDiagnosisService.GetLatest(server.ID);
            if (d == null || d.Cause is "no-crash" or "online" or "stuck-loading") return null;
            bool recent = d.CrashTime is DateTime when && DateTime.Now - when < TimeSpan.FromHours(2);
            if (server.StatusKind == "Online" && !recent) return null;
            return new
            {
                title = d.Title,
                when = d.CrashTime.HasValue ? ServerPanel.DescribeWhen(d.CrashTime.Value) : string.Empty,
                serious = d.RestartWontHelp
            };
        }

        /// <summary>"Why did it crash?" for the phone app.</summary>
        private static async Task<object> DiagnoseForPhoneAsync(ASCTServerConfig server)
        {
            CrashDiagnosis? latest = CrashDiagnosisService.GetLatest(server.ID);
            CrashDiagnosis d = await CrashDiagnosisService.DiagnoseAsync(server);
            if (!server.IsRunning && latest != null && string.Equals(d.LogFile, latest.LogFile, StringComparison.OrdinalIgnoreCase) && d.Cause == latest.Cause) d = latest;

            return new
            {
                cause = d.Cause,
                title = d.Title,
                summary = d.Summary,
                steps = d.Steps,
                recentChanges = d.RecentChanges,
                evidence = d.Evidence,
                confidence = d.Confidence,
                when = d.CrashTime.HasValue ? d.CrashTime.Value.ToString("MMM d, h:mm tt") : string.Empty,
                restartWontHelp = d.RestartWontHelp,
                text = d.ToLongText(server.Name)
            };
        }

        private static string Safe(Func<string> get)
        {
            try { return get() ?? string.Empty; }
            catch (Exception) { return string.Empty; }
        }

        private static readonly Regex PlayerLine = new Regex(@"^\d+\.\s*(.+?),\s*([0-9A-Za-z]{16,})\s*$", RegexOptions.Compiled);

        private static async Task<object> PlayersAsync(ASCTServerConfig server)
        {
            if (!server.IsRunning) return new { running = false, players = Array.Empty<object>() };

            string reply;
            try
            {
                reply = await server.ProcessManager.SendRconCommandAsync("ListPlayers", 8000);
            }
            catch (Exception ex)
            {
                return new { running = true, error = ex.Message, players = Array.Empty<object>() };
            }

            var players = new List<object>();
            foreach (string raw in reply.Split('\n'))
            {
                Match m = PlayerLine.Match(raw.Trim());
                if (m.Success) players.Add(new { name = m.Groups[1].Value.Trim(), id = m.Groups[2].Value });
            }
            return new { running = true, players };
        }

        private static async Task<Response> RunActionAsync(ASCTServerConfig server, string action, string? text)
        {
            GameProcessManager pm = server.ProcessManager;
            bool restartInProgress = ScheduledRestartManager.IsRestartInProgress(server.ID);
            string name = server.Name;

            void Log(string what) => ActivityLog.Write(name, $"Phone app: {what}");

            switch (action)
            {
                case "start":
                    if (pm.IsRunning) return Message($"{name} is already running.", false);
                    if (pm.IsLocked || restartInProgress) return Message($"{name} is busy (restart or update in progress).", false);
                    Log("start");
                    return pm.Start()
                        ? Message($"Starting {name}. It can take a few minutes to show up in the server list.")
                        : Message($"{name} didn't start. Check ASCT on the PC.", false);

                case "stop":
                {
                    if (!pm.IsRunning) return Message($"{name} is already stopped.", false);
                    if (restartInProgress) return Message($"A restart is in progress on {name}. Cancel it first or wait.", false);
                    Log("stop");
                    await pm.BroadcastAsync("Server is shutting down now. Your progress has been saved.");
                    bool saved = await pm.GracefulStopAsync(_ => { });
                    return Message(saved ? $"Saved and stopped {name}." : $"Stopped {name} (the world save didn't confirm).");
                }

                case "restart":
                case "update":
                {
                    if (restartInProgress) return Message($"A restart is already in progress on {name}.", false);
                    if (pm.IsLocked) return Message($"{name} is busy (update in progress).", false);

                    bool isUpdate = action == "update";
                    if (!isUpdate && !pm.IsRunning) return Message($"{name} isn't running.", false);

                    if (isUpdate)
                    {
                        await ServerVersionInfo.RefreshLatestAsync(force: true);
                        if (ServerVersionInfo.IsUpdateAvailable(server) == false)
                        {
                            return Message($"{name} is already up to date.");
                        }
                    }

                    int minutes = Math.Clamp((int)server.RestartWarningMinutes, 1, 60);
                    Log(isUpdate ? "update" : "restart");
                    ScheduledRestartManager.RestartNow(server.ID, forceUpdate: isUpdate);

                    if (!pm.IsRunning) return Message($"Updating {name}. It's not running, so it will stay off.");
                    return Message(isUpdate
                        ? $"Update started: players get a {minutes} minute warning, then it saves, backs up, updates and starts again."
                        : $"Restart started: players get a {minutes} minute warning, then it saves and starts again.");
                }

                case "cancel":
                    if (!restartInProgress) return Message("No restart is in progress.", false);
                    ScheduledRestartManager.Cancel(server.ID);
                    Log("cancelled restart");
                    return Message($"Restart cancelled on {name}.");

                case "save":
                    if (!pm.IsRunning) return Message($"{name} isn't running.", false);
                    await pm.SaveWorldAsync();
                    return Message($"World saved on {name}.");

                case "backup":
                {
                    if (pm.IsRunning)
                    {
                        try { await pm.SaveWorldAsync(); } catch (Exception) { }
                    }
                    string zip = await BackupManager.CreateBackupAsync(server, "phone");
                    return Message($"Backup saved: {Path.GetFileName(zip)}");
                }

                case "broadcast":
                    if (!pm.IsRunning) return Message($"{name} isn't running.", false);
                    if (string.IsNullOrWhiteSpace(text)) return Message("Type a message first.", false);
                    return await pm.BroadcastAsync(text.Trim())
                        ? Message($"Sent to {name}: {text.Trim()}")
                        : Message($"Couldn't send the message to {name}.", false);

                case "rcon":
                {
                    if (!pm.IsRunning) return Message($"{name} isn't running.", false);
                    if (string.IsNullOrWhiteSpace(text)) return Message("Type a command first.", false);
                    string command = text.Trim();
                    if (GameProcessManager.TryGetBroadcastText(command, out string broadcastText))
                    {
                        return await pm.BroadcastAsync(broadcastText)
                            ? Message($"Sent to {name}: {broadcastText}")
                            : Message($"Couldn't send the message to {name}.", false);
                    }
                    if (GameProcessManager.IsCrashingRconCommand(command, out string why)) return Message($"Not sent: {why}", false);
                    Log($"command: {command}");
                    string reply = await pm.SendRconCommandAsync(command, 15000);
                    reply = reply.Trim();
                    if (reply.StartsWith("Server received, But no response", StringComparison.OrdinalIgnoreCase)) reply = "Done (no reply from the server, that's normal for this command).";
                    return Ok(new { ok = true, message = reply.Length == 0 ? "(no reply)" : reply });
                }

                case "kick":
                {
                    if (!pm.IsRunning) return Message($"{name} isn't running.", false);
                    if (string.IsNullOrWhiteSpace(text) || !Regex.IsMatch(text.Trim(), "^[0-9A-Za-z]{16,}$")) return Message("Unknown player.", false);
                    Log($"kicked {text.Trim()}");
                    await pm.SendRconCommandAsync($"KickPlayer {text.Trim()}", 10000);
                    return Message("Player kicked.");
                }
            }

            return Json(404, new { error = "Unknown action." });
        }
    }
}
