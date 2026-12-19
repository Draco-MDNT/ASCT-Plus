using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WindowsFirewallHelper;

namespace ARKServerCreationTool
{
    internal class GameProcessManager
    {
        static Random rng = new Random();

        private static Dictionary<int, GameProcessManager> managers = new Dictionary<int, GameProcessManager>();
        private Dictionary<int, string> serverLocks = new Dictionary<int, string>();

        public int targetServerID { get; private set; }

        private ASCTServerConfig targetServer { get { return ASCTGlobalConfig.Instance.Servers.Where(s => s.ID == targetServerID).First(); } }

        private GameProcessManager(int targetServerID)
        {
            this.targetServerID = targetServerID;
        }

        public static GameProcessManager GetGameProcessManager(int targetServerID)
        {
            if (!managers.Keys.Contains(targetServerID))
            {
                managers.Add(targetServerID, new GameProcessManager(targetServerID));
            }
            return managers[targetServerID];
        }

        private Process gameProcess;
        private DateTime lastProcessScan = DateTime.MinValue;

        // ---- State used by ServerMonitor ----

        /// <summary>True when ASCT (or the user through ASCT) asked the server to stop, so an exit isn't a crash.</summary>
        public bool ExpectedStop { get; private set; } = true;

        /// <summary>Set once the server answers RCON or logs that it finished starting.</summary>
        public bool OnlineDetected { get; private set; }

        public DateTime StartedAt { get; private set; } = DateTime.MinValue;

        public void MarkOnline() => OnlineDetected = true;

        /// <summary>When ASCT last asked this server to stop (MinValue = never).</summary>
        public DateTime StopRequestedAt { get; private set; } = DateTime.MinValue;

        /// <summary>
        /// Called when the monitor first sees the server running (including servers started before ASCT opened).
        /// A server that's still shutting down after a stop request must NOT be treated as a fresh start,
        /// otherwise its final exit would look like a crash and it would be restarted.
        /// </summary>
        public void MarkObservedRunning(DateTime? processStartTime)
        {
            if (StopRequestedAt != DateTime.MinValue)
            {
                bool newProcess = processStartTime.HasValue && processStartTime.Value > StopRequestedAt;
                if (!newProcess) return; // same process we asked to stop, still closing
            }

            ExpectedStop = false;
            if (StartedAt == DateTime.MinValue) StartedAt = processStartTime ?? DateTime.Now;
        }

        /// <summary>After a crash has been dealt with, so the same exit isn't reported twice.</summary>
        public void MarkCrashHandled()
        {
            ExpectedStop = true;
            OnlineDetected = false;
            StartedAt = DateTime.MinValue;
        }

        public void MarkExpectedStop()
        {
            ExpectedStop = true;
            StopRequestedAt = DateTime.Now;
            OnlineDetected = false;
            StartedAt = DateTime.MinValue;
        }

        public string StatusKind
        {
            get
            {
                if (!IsRunning) return "Stopped";
                return OnlineDetected ? "Online" : "Starting";
            }
        }

        public string StatusText
        {
            get
            {
                if (!IsRunning) return "Stopped";
                if (OnlineDetected) return "Online";
                return StartedAt != DateTime.MinValue && DateTime.Now - StartedAt > TimeSpan.FromMinutes(20) ? "Starting (slow)" : "Starting…";
            }
        }

        /// <summary>Start time, total CPU time and memory of the server process, or null if it isn't running.</summary>
        public (DateTime startTime, TimeSpan cpuTime, long memoryBytes)? GetProcessStats()
        {
            try
            {
                if (!IsRunning || gameProcess == null) return null;
                gameProcess.Refresh();
                return (gameProcess.StartTime, gameProcess.TotalProcessorTime, gameProcess.WorkingSet64);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public int LockServer(string LockMessage)
        {
            int lockID = rng.Next();

            serverLocks.Add(lockID, LockMessage);

            return lockID;
        }

        public void UnlockServer(int lockID)
        {
            serverLocks.Remove(lockID);
        }

        public bool IsRunning
        {
            get
            {
                string exePath = targetServer.EXEPath;

                if (gameProcess != null && gameProcess.Id > 0 && !gameProcess.HasExited)
                {
                    return true;
                }
                else
                {
                    // Searching all processes is slow and the UI asks often, so only re-check every 2 seconds
                    if (gameProcess == null && DateTime.Now - lastProcessScan < TimeSpan.FromSeconds(2))
                    {
                        return false;
                    }
                    lastProcessScan = DateTime.Now;

                    string fileName = Path.GetFileNameWithoutExtension(targetServer.EXEPath);
                    Process[] processes = Process.GetProcessesByName(fileName);

                    gameProcess = null;

                    for (int i = 0; i < processes.Length; i++)
                    {
                        string? path = GetProcessPath(processes[i]);
                        if (path != null && path.Equals(exePath, StringComparison.OrdinalIgnoreCase))
                        {
                            gameProcess = processes[i];
                            break;
                        }
                    }

                    return gameProcess != null;
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int access, bool inheritHandle, int processId);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// Full exe path of a process. MainModule often fails (access denied, or while the process is closing),
        /// which used to make a running server briefly look stopped, so fall back to QueryFullProcessImageName.
        /// </summary>
        // A process's exe path never changes, so remember it (looking it up on a big ARK server is slow)
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> processPathCache = new System.Collections.Concurrent.ConcurrentDictionary<int, string>();

        private static string? GetProcessPath(Process process)
        {
            int pid;
            try { pid = process.Id; } catch (Exception) { return null; }
            if (processPathCache.TryGetValue(pid, out string? known)) return known;

            string? path = null;

            // Fast: ask Windows for the image name directly (MainModule walks every loaded module, which is very slow on a modded server)
            IntPtr handle = IntPtr.Zero;
            try
            {
                const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
                handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (handle != IntPtr.Zero)
                {
                    var buffer = new StringBuilder(1024);
                    int size = buffer.Capacity;
                    if (QueryFullProcessImageName(handle, 0, buffer, ref size)) path = buffer.ToString();
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                if (handle != IntPtr.Zero) CloseHandle(handle);
            }

            if (path == null)
            {
                try { path = process.MainModule?.FileName; } catch (Exception) { }
            }

            if (path != null)
            {
                if (processPathCache.Count > 500) processPathCache.Clear();
                processPathCache[pid] = path;
            }
            return path;
        }

        public bool Start()
        {
            try
            {
                bool success = false;
                if (IsRunning)
                {
                    success = true; ;
                }
                else if (serverLocks.Count != 0)
                {
                    MessageBox.Show($"{targetServer.Name} is locked: \n{string.Join("\n", serverLocks.Select(l => l.Value))}", "Unable to start locked server");
                }
                else
                {
                    // RCON needs an admin password to log in with. If none is set anywhere, generate one and remember it.
                    if (!targetServer.useCustomLaunchArgs && targetServer.EnsureAdminPassword())
                    {
                        ASCTGlobalConfig.Instance.Save();
                    }

                    // Live rates: point GameUserSettings.ini at ASCT's local dynamic config address (or remove it when off)
                    DynamicConfigServer.PrepareServer(targetServer);

                    gameProcess = new Process();
                    ProcessStartInfo si = new ProcessStartInfo();
                    si.UseShellExecute = false;
                    si.FileName = targetServer.EXEPath;
                    si.Arguments = targetServer.LaunchArguments;
                    si.WorkingDirectory = targetServer.GameDirectory;

                    gameProcess.StartInfo = si;

                    success = gameProcess.Start();

                    if (!success)
                    {
                        gameProcess = null;
                    }
                    else
                    {
                        ActivityLog.Write(targetServer.Name, "Server started.");
                        ExpectedStop = false;
                        StopRequestedAt = DateTime.MinValue;
                        OnlineDetected = false;
                        StartedAt = DateTime.Now;
                    }

                    if (ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule && !FirewallManager.Instance.Rules.Any(r => r.IsEnable && r.Direction ==  FirewallDirection.Inbound && r.Action == FirewallAction.Allow && r.ApplicationName != null && r.ApplicationName.Equals(targetServer.EXEPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            var rule = FirewallManager.Instance.CreateApplicationRule(
                                @"Rule for ARK SA (Created by ASCT)",
                                FirewallAction.Allow,
                                targetServer.EXEPath
                            );
                            rule.Direction = FirewallDirection.Inbound;
                            FirewallManager.Instance.Rules.Add(rule);

                            ActivityLog.Write(targetServer.Name, "Added a Windows Firewall rule so players can connect.");
                        }
                        catch (Exception ex)
                        {
                            ActivityLog.Write(targetServer.Name, $"WARNING: Couldn't add the Windows Firewall rule ({ex.Message}). Players outside this PC may not be able to connect.");
                            TrayIcon.Notify(targetServer.Name, "Couldn't add the Windows Firewall rule. Players may not be able to connect.", NotifyKind.Warning);
                        }
                    }
                }

                return success;
            }
            catch (Exception e)
            {
                gameProcess = null;
                ActivityLog.Write(targetServer.Name, $"ERROR: Couldn't start the server: {e.Message}");
                MessageBox.Show($"Couldn't start {targetServer.Name}:\n\n{e.Message}", "Couldn't start the server", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }            
        }


        public bool Stop()
        {
            if (IsRunning)
            {
                ActivityLog.Write(targetServer.Name, "Server stopped.");
            }
            MarkExpectedStop();

            // Kill the process and wait (briefly) for it to really be gone, so the UI doesn't still say Running.
            // If it exits by itself in the meantime, Kill throws: that's fine, it's stopped.
            for (int tries = 0; tries < 3 && IsRunning; tries++)
            {
                try
                {
                    Process? process = gameProcess;
                    if (process == null) break;
                    process.Kill();
                    process.WaitForExit(4000);
                }
                catch (Exception)
                {
                    Thread.Sleep(250);
                }
                gameProcess = null;
                lastProcessScan = DateTime.MinValue;
            }

            return IsRunning;
        }

        public bool IsLocked => serverLocks.Count != 0;

        // ---------------- RCON based controls ----------------

        /// <summary>
        /// Sends a console command to the running server over RCON and returns its reply.
        /// </summary>
        public async Task<string> SendRconCommandAsync(string command, int timeoutMs = 10000)
        {
            ASCTServerConfig server = targetServer;

            if (!server.RconEnabled)
            {
                throw new InvalidOperationException("RCON is turned off for this server. Turn it on in Server Configuration, then restart the server.");
            }

            string password = server.GetAdminPassword();
            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("No admin password is set for this server. Restart the server from ASCT so one can be generated, or set one in Server Configuration.");
            }

            // With MultiHome the server only listens on that address, otherwise localhost works.
            string host = server.UseMultihome && !string.IsNullOrWhiteSpace(server.IPAddress) ? server.IPAddress.Trim() : "127.0.0.1";

            try
            {
                return await RconClient.SendCommandAsync(host, server.EffectiveRconPort, password, command, timeoutMs);
            }
            catch (SocketException)
            {
                throw new InvalidOperationException(
                    $"Nothing is answering on RCON port {server.EffectiveRconPort}.\n\n" +
                    "The server only answers once it has fully started (a few minutes). If it has been running a while, " +
                    "another program may be using this port, or Windows may have reserved it (common with Hyper-V, WSL or Docker). " +
                    "Pick a different RCON port in Configure → Admin & RCON (for example 32330) and restart the server.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Something answered on RCON port {server.EffectiveRconPort} but refused ASCT+'s admin password. " +
                    "The admin password in Configure → Admin & RCON must match ServerAdminPassword in GameUserSettings.ini " +
                    "(leave it blank to use the file's), or another program is using that port.");
            }
            catch (TimeoutException)
            {
                throw new InvalidOperationException(
                    $"The server on RCON port {server.EffectiveRconPort} didn't reply in time. " +
                    "It may still be starting, or very busy. If this keeps happening, another program may be using that port.");
            }
        }

        /// <summary>
        /// Saves the world on each running server (used before stopping). Errors are ignored.
        /// </summary>
        public static async Task TrySaveWorldsAsync(IEnumerable<ASCTServerConfig> servers)
        {
            await Task.WhenAll(servers.Where(s => s.IsRunning && s.RconEnabled && s.ProcessManager.OnlineDetected).Select(async s =>
            {
                try
                {
                    // Stopping shouldn't hang for minutes if the save can't get through
                    await s.ProcessManager.SendRconCommandAsync("SaveWorld", 45000);
                }
                catch (Exception)
                {
                    // RCON not reachable (e.g. server started before RCON was set up). Stop anyway like before.
                }
            }));
        }

        /// <summary>Names of the players currently on the server (empty list if nobody is on).</summary>
        public async Task<List<string>> GetPlayersAsync()
        {
            string reply = await SendRconCommandAsync("ListPlayers", 8000);
            var players = new List<string>();

            foreach (string rawLine in reply.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0
                    || line.StartsWith("No Players", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("Server received", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Lines look like "0. PlayerName, 0002a1b2c3d4..." - keep just the name
                System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(line, @"^\d+\.\s*(.+?)(?:,\s*[0-9A-Za-z]{16,})?$");
                players.Add(match.Success ? match.Groups[1].Value.Trim() : line);
            }

            return players;
        }

        /// <summary>Players currently on the server, with their IDs (needed to kick or ban).</summary>
        public async Task<List<(string Name, string Id)>> GetPlayerEntriesAsync()
        {
            string reply = await SendRconCommandAsync("ListPlayers", 8000);
            var players = new List<(string Name, string Id)>();

            foreach (string rawLine in reply.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0
                    || line.StartsWith("No Players", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("Server received", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // "0. PlayerName, 0002a1b2c3d4..."
                System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(line, @"^\d+\.\s*(.+?)(?:,\s*([0-9A-Za-z]{16,}))?$");
                if (match.Success) players.Add((match.Groups[1].Value.Trim(), match.Groups[2].Value.Trim()));
                else players.Add((line, string.Empty));
            }

            return players;
        }

        public Task<string> SaveWorldAsync()
        {
            // Saving a big world can take a while before the server replies.
            return SendRconCommandAsync("SaveWorld", 120000);
        }

        /// <summary>
        /// Shows a message to everyone on the server, both on screen and in chat. Errors are ignored.
        /// </summary>
        /// <summary>
        /// Commands that crash ARK: Survival Ascended's server when sent over RCON (there's no player behind an RCON
        /// command, and these expect one). They work fine from the in-game admin console.
        /// </summary>
        public static bool IsCrashingRconCommand(string command, out string reason)
        {
            string first = command.Trim().Split(' ', 2)[0];
            if (first.Equals("cheat", StringComparison.OrdinalIgnoreCase) || first.Equals("admincheat", StringComparison.OrdinalIgnoreCase))
            {
                string[] rest = command.Trim().Split(' ', 3);
                first = rest.Length > 1 ? rest[1] : string.Empty;
            }

            if (first.Equals("slomo", StringComparison.OrdinalIgnoreCase))
            {
                reason = "slomo crashes the ARK server when it's sent over RCON. Run it in game instead: open the console (Tab), " +
                         "type enablecheats <admin password>, then admincheat slomo 1.";
                return true;
            }

            reason = string.Empty;
            return false;
        }

        /// <summary>"Broadcast hello" / "ServerChat hello" typed as a command → the message text.</summary>
        public static bool TryGetBroadcastText(string command, out string text)
        {
            text = string.Empty;
            string[] parts = command.Trim().Split(' ', 2);
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1])) return false;
            if (!parts[0].Equals("Broadcast", StringComparison.OrdinalIgnoreCase) && !parts[0].Equals("ServerChat", StringComparison.OrdinalIgnoreCase)) return false;
            text = parts[1].Trim();
            return true;
        }

        public async Task<bool> BroadcastAsync(string message)
        {
            bool anySucceeded = false;

            foreach (string command in new[] { $"ServerChat {message}" })
            {
                try
                {
                    await SendRconCommandAsync(command);
                    anySucceeded = true;
                }
                catch (Exception)
                {
                }
            }

            return anySucceeded;
        }

        /// <summary>
        /// Saves the world, asks the server to exit cleanly, waits for it to close and only kills it as a last resort.
        /// Returns true if the world save succeeded.
        /// </summary>
        public async Task<bool> GracefulStopAsync(Action<string> log)
        {
            if (!IsRunning) return true;

            bool saved = false;
            if (!OnlineDetected)
            {
                log("The server hasn't finished starting, so there's nothing new to save.");
            }
            else try
            {
                log("Saving world...");
                string reply = await SaveWorldAsync();
                log($"Save complete. {reply}".Trim());
                saved = true;
            }
            catch (Exception ex)
            {
                log($"WARNING: World save failed: {ex.Message}");
            }

            // From here on, the server closing is expected (not a crash)
            MarkExpectedStop();

            bool exitRequested;
            try
            {
                log("Asking server to shut down...");
                await SendRconCommandAsync("DoExit", 15000);
                exitRequested = true;
            }
            catch (InvalidOperationException)
            {
                // Couldn't connect at all (e.g. started before RCON was set up), so there's no point waiting
                exitRequested = false;
            }
            catch (Exception)
            {
                // The server often closes the connection while exiting, so an error here is expected.
                exitRequested = true;
            }

            if (!exitRequested)
            {
                log("Couldn't reach the server over RCON, stopping it directly.");
                Stop();
                return saved;
            }

            DateTime giveUpAt = DateTime.Now.AddMinutes(3);
            while (IsRunning && DateTime.Now < giveUpAt)
            {
                await Task.Delay(2000);
            }

            if (IsRunning)
            {
                log("Server didn't close by itself after 3 minutes, forcing it to stop.");
                Stop();
            }
            else
            {
                log("Server shut down.");
            }

            return saved;
        }
    }
}
