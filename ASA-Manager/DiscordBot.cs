using Discord;
using Discord.WebSocket;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Discord bot that runs inside ASCT and controls the servers with slash commands:
    /// /status /players /start /stop /restart /save /update /backup /broadcast
    ///
    /// Only people with Administrator or Manage Server permission, or whose user/role ID is listed in
    /// ASCT Settings, can use the commands. ASCT has to be open for the bot to be online.
    /// </summary>
    internal static class DiscordBot
    {
        private static DiscordSocketClient? client;

        public static string Status { get; private set; } = "Off";

        // ---------------- Start / stop ----------------

        public static async Task StartAsync()
        {
            await StopAsync();

            var config = ASCTGlobalConfig.Instance;
            if (!config.DiscordBotEnabled)
            {
                Status = "Off";
                return;
            }

            if (string.IsNullOrWhiteSpace(config.DiscordBotToken))
            {
                Status = "No bot token set";
                return;
            }

            try
            {
                Status = "Connecting...";

                client = new DiscordSocketClient(new DiscordSocketConfig
                {
                    GatewayIntents = GatewayIntents.Guilds // slash commands don't need any privileged intents
                });

                client.Log += message =>
                {
                    if (message.Severity <= LogSeverity.Warning && message.Exception != null)
                    {
                        Status = $"Problem: {message.Exception.Message}";
                    }
                    return Task.CompletedTask;
                };

                client.Ready += async () =>
                {
                    Status = $"Online as {client.CurrentUser.Username} in {client.Guilds.Count} server(s)";
                    foreach (SocketGuild guild in client.Guilds)
                    {
                        await RegisterCommandsAsync(guild);
                    }
                };

                client.JoinedGuild += RegisterCommandsAsync;
                client.Disconnected += ex =>
                {
                    Status = "Disconnected, reconnecting...";
                    return Task.CompletedTask;
                };

                client.SlashCommandExecuted += command =>
                {
                    // Don't block Discord's event loop, handle the command in the background
                    _ = Task.Run(() => HandleCommandAsync(command));
                    return Task.CompletedTask;
                };

                await client.LoginAsync(TokenType.Bot, config.DiscordBotToken.Trim());
                await client.StartAsync();
            }
            catch (Exception ex)
            {
                Status = $"Couldn't start: {ex.Message}";
                await StopAsync(keepStatus: true);
            }
        }

        public static async Task StopAsync(bool keepStatus = false)
        {
            DiscordSocketClient? old = client;
            client = null;

            if (old != null)
            {
                try
                {
                    await old.StopAsync();
                    await old.LogoutAsync();
                }
                catch (Exception)
                {
                }
                old.Dispose();
            }

            if (!keepStatus) Status = "Off";
        }

        /// <summary>Posts a message in the notification channel, if one is set. Never throws.</summary>
        public static void Notify(string message)
        {
            DiscordSocketClient? current = client;
            if (current == null || current.ConnectionState != ConnectionState.Connected) return;
            if (!ulong.TryParse(ASCTGlobalConfig.Instance.DiscordNotifyChannelId.Trim(), out ulong channelId)) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    if (current.GetChannel(channelId) is IMessageChannel channel)
                    {
                        await channel.SendMessageAsync(Truncate(message));
                    }
                }
                catch (Exception)
                {
                }
            });
        }

        // ---------------- Commands ----------------

        /// <summary>Re-sends the command list (e.g. after a server is added or renamed so the server choices are right).</summary>
        public static void RefreshCommands()
        {
            DiscordSocketClient? current = client;
            if (current == null || current.ConnectionState != ConnectionState.Connected) return;

            _ = Task.Run(async () =>
            {
                foreach (SocketGuild guild in current.Guilds)
                {
                    await RegisterCommandsAsync(guild);
                }
            });
        }

        private static async Task RegisterCommandsAsync(SocketGuild guild)
        {
            try
            {
                await guild.BulkOverwriteApplicationCommandAsync(BuildCommands());
            }
            catch (Exception ex)
            {
                Status = $"Couldn't add commands to {guild.Name}: {ex.Message}";
            }
        }

        private static ApplicationCommandProperties[] BuildCommands()
        {
            List<ASCTServerConfig> servers = ASCTGlobalConfig.Instance.Servers.ToList();

            SlashCommandBuilder Command(string name, string description, bool withServer = true)
            {
                var builder = new SlashCommandBuilder()
                    .WithName(name)
                    .WithDescription(description)
                    .WithDefaultMemberPermissions(GuildPermission.ManageGuild);

                if (withServer && servers.Count > 0)
                {
                    var option = new SlashCommandOptionBuilder()
                        .WithName("server")
                        .WithDescription(servers.Count == 1 ? "Which server (optional, you only have one)" : "Which server")
                        .WithType(ApplicationCommandOptionType.String)
                        .WithRequired(false);

                    foreach (ASCTServerConfig server in servers.Take(25))
                    {
                        option.AddChoice(Truncate(server.Name, 100), server.ID.ToString());
                    }

                    builder.AddOption(option);
                }

                return builder;
            }

            var broadcast = new SlashCommandBuilder()
                .WithName("broadcast")
                .WithDescription("Send a message to everyone in the game")
                .WithDefaultMemberPermissions(GuildPermission.ManageGuild)
                .AddOption("message", ApplicationCommandOptionType.String, "What to say", isRequired: true);

            if (servers.Count > 0)
            {
                var option = new SlashCommandOptionBuilder()
                    .WithName("server")
                    .WithDescription("Which server")
                    .WithType(ApplicationCommandOptionType.String)
                    .WithRequired(false);
                foreach (ASCTServerConfig server in servers.Take(25))
                {
                    option.AddChoice(Truncate(server.Name, 100), server.ID.ToString());
                }
                broadcast.AddOption(option);
            }

            return new[]
            {
                Command("status", "Show whether the servers are running, players online and version"),
                Command("players", "List the players who are online"),
                Command("start", "Start the server"),
                Command("stop", "Save the world and stop the server"),
                Command("restart", "Warn players, save, restart (and update if set)"),
                Command("save", "Save the world now"),
                Command("update", "Check for an ARK update and install it (warns players first)"),
                Command("backup", "Save the world and make a backup of the saved game"),
                Command("whycrash", "Explain in plain English why the server crashed or won't start"),
                broadcast
            }.Select(b => (ApplicationCommandProperties)b.Build()).ToArray();
        }

        private static bool IsAllowed(SocketSlashCommand command)
        {
            if (command.User is not SocketGuildUser member) return false;

            if (member.GuildPermissions.Administrator || member.GuildPermissions.ManageGuild) return true;

            HashSet<ulong> allowed = ASCTGlobalConfig.Instance.DiscordAllowedIds
                .Split(new[] { ',', ' ', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => ulong.TryParse(s.Trim(), out ulong id) ? id : 0)
                .Where(id => id != 0)
                .ToHashSet();

            return allowed.Contains(member.Id) || member.Roles.Any(r => allowed.Contains(r.Id));
        }

        private static async Task HandleCommandAsync(SocketSlashCommand command)
        {
            try
            {
                if (!IsAllowed(command))
                {
                    await command.RespondAsync("⛔ You don't have permission to control the ARK server.", ephemeral: true);
                    return;
                }

                await command.DeferAsync();

                // Server control has to happen on ASCT's main (UI) thread
                string reply = await System.Windows.Application.Current.Dispatcher
                    .InvokeAsync(() => RunCommandAsync(command)).Task.Unwrap();

                await command.FollowupAsync(Truncate(reply));
            }
            catch (Exception ex)
            {
                try
                {
                    if (command.HasResponded) await command.FollowupAsync(Truncate($"⚠️ {ex.Message}"));
                    else await command.RespondAsync(Truncate($"⚠️ {ex.Message}"), ephemeral: true);
                }
                catch (Exception)
                {
                }
            }
        }

        private static async Task<string> RunCommandAsync(SocketSlashCommand command)
        {
            var config = ASCTGlobalConfig.Instance;
            string name = command.Data.Name;
            string? serverValue = command.Data.Options.FirstOrDefault(o => o.Name == "server")?.Value?.ToString();
            string? message = command.Data.Options.FirstOrDefault(o => o.Name == "message")?.Value?.ToString();

            ASCTServerConfig? server = null;
            if (int.TryParse(serverValue, out int id)) server = config.Servers.FirstOrDefault(s => s.ID == id);
            else if (config.Servers.Count == 1) server = config.Servers[0];

            if (name == "status") return await StatusAsync(server != null ? new List<ASCTServerConfig> { server } : config.Servers.ToList());

            if (server == null)
            {
                return config.Servers.Count == 0 ? "There are no servers set up in ASCT." : "Pick a server with the `server` option.";
            }

            GameProcessManager pm = server.ProcessManager;
            bool restartInProgress = ScheduledRestartManager.IsRestartInProgress(server.ID);

            if (name == "whycrash")
            {
                CrashDiagnosis? latest = CrashDiagnosisService.GetLatest(server.ID);
                CrashDiagnosis diagnosis = !server.IsRunning && latest != null ? latest : await CrashDiagnosisService.DiagnoseAsync(server);
                return diagnosis.ToDiscord(server.Name);
            }

            switch (name)
            {
                case "players":
                {
                    if (!pm.IsRunning) return $"**{server.Name}** isn't running.";
                    List<string> players = await pm.GetPlayersAsync();
                    return players.Count == 0
                        ? $"Nobody is on **{server.Name}** right now."
                        : $"**{players.Count}/{server.Slots}** online on **{server.Name}**:\n" + string.Join("\n", players.Select(p => $"• {p}"));
                }

                case "start":
                    if (pm.IsRunning) return $"**{server.Name}** is already running.";
                    if (pm.IsLocked || restartInProgress) return $"**{server.Name}** is busy (restart or update in progress).";
                    return pm.Start()
                        ? $"▶️ Starting **{server.Name}**. It can take a few minutes before it shows up in the server list."
                        : $"⚠️ **{server.Name}** didn't start. Check ASCT on the host PC.";

                case "stop":
                    if (!pm.IsRunning) return $"**{server.Name}** is already stopped.";
                    if (restartInProgress) return $"A restart is in progress on **{server.Name}**. Try again in a few minutes.";
                    await pm.BroadcastAsync("Server is shutting down now. Your progress has been saved.");
                    bool saved = await pm.GracefulStopAsync(_ => { });
                    return saved ? $"⏹️ Saved and stopped **{server.Name}**." : $"⏹️ Stopped **{server.Name}** (the world save didn't confirm).";

                case "restart":
                case "update":
                {
                    if (restartInProgress) return $"A restart is already in progress on **{server.Name}**.";
                    if (pm.IsLocked) return $"**{server.Name}** is busy (update in progress).";

                    bool isUpdate = name == "update";
                    if (isUpdate)
                    {
                        await ServerVersionInfo.RefreshLatestAsync(force: true);
                        if (ServerVersionInfo.IsUpdateAvailable(server) == false)
                        {
                            return $"✅ **{server.Name}** is already up to date (build {ServerVersionInfo.LatestBuildId}).";
                        }
                    }

                    int minutes = Math.Clamp((int)server.RestartWarningMinutes, 1, 60);
                    ScheduledRestartManager.RestartNow(server.ID, forceUpdate: isUpdate);

                    if (!pm.IsRunning)
                    {
                        return isUpdate ? $"⬇️ Updating **{server.Name}** (it's not running, so it will stay off)." : $"**{server.Name}** isn't running.";
                    }

                    return isUpdate
                        ? $"⬇️ Update started for **{server.Name}**: players get a {minutes} minute warning, then it saves, backs up, updates and starts again."
                        : $"🔄 Restart started for **{server.Name}**: players get a {minutes} minute warning, then it saves and starts again.";
                }

                case "save":
                    if (!pm.IsRunning) return $"**{server.Name}** isn't running.";
                    await pm.SaveWorldAsync();
                    return $"💾 World saved on **{server.Name}**.";

                case "backup":
                {
                    if (pm.IsRunning)
                    {
                        try { await pm.SaveWorldAsync(); } catch (Exception) { }
                    }
                    string zip = await BackupManager.CreateBackupAsync(server, "discord");
                    return $"🗄️ Backup saved for **{server.Name}**: `{System.IO.Path.GetFileName(zip)}`";
                }

                case "broadcast":
                    if (!pm.IsRunning) return $"**{server.Name}** isn't running.";
                    if (string.IsNullOrWhiteSpace(message)) return "Add a message to send.";
                    return await pm.BroadcastAsync(message)
                        ? $"📢 Sent to **{server.Name}**: {message}"
                        : $"⚠️ Couldn't send the message to **{server.Name}**.";
            }

            return "Unknown command.";
        }

        private static async Task<string> StatusAsync(List<ASCTServerConfig> servers)
        {
            if (servers.Count == 0) return "There are no servers set up in ASCT.";

            await ServerVersionInfo.RefreshLatestAsync();

            var text = new StringBuilder();
            foreach (ASCTServerConfig server in servers)
            {
                bool running = server.IsRunning;
                string kind = server.StatusKind;
                text.AppendLine($"{(kind == "Online" ? "🟢" : kind == "Starting" ? "🟡" : "🔴")} **{server.Name}** ({server.Map}) — {server.IsRunningToString}");
                if (running && server.StatsText != string.Empty) text.AppendLine($"   {server.StatsText}");

                if (running)
                {
                    try
                    {
                        List<string> players = await server.ProcessManager.GetPlayersAsync();
                        text.AppendLine($"   Players: {players.Count}/{server.Slots}{(players.Count > 0 ? " — " + string.Join(", ", players) : string.Empty)}");
                    }
                    catch (Exception)
                    {
                        text.AppendLine("   Players: unknown (still starting up?)");
                    }
                }

                text.AppendLine($"   Version: {server.VersionText} · {server.UpdateStatusText}");

                string restartStatus = ScheduledRestartManager.GetStatus(server.ID);
                if (ScheduledRestartManager.IsRestartInProgress(server.ID) && restartStatus != string.Empty)
                {
                    text.AppendLine($"   Restart: {restartStatus}");
                }
                else if (ScheduledRestartManager.GetNextScheduledRestart(server) is DateTime next)
                {
                    text.AppendLine($"   Next daily restart: {next:h:mm tt}");
                }
            }

            return text.ToString();
        }

        private static string Truncate(string text, int max = 1900)
        {
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }
    }
}
