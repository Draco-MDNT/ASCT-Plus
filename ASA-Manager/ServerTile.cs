using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Live view of one server for the sidebar and dashboard cards. Only values that change are
    /// pushed to the screen, so the cards don't flicker or lose clicks while refreshing.
    /// </summary>
    public class ServerTile : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public ASCTServerConfig Server { get; }
        public int ID => Server.ID;

        public ServerTile(ASCTServerConfig server)
        {
            Server = server;
            Update();
        }

        private readonly Dictionary<string, string> values = new Dictionary<string, string>();

        private string Get([CallerMemberName] string name = "") => values.TryGetValue(name, out string? v) ? v : string.Empty;

        private void Set(string value, [CallerMemberName] string name = "")
        {
            if (values.TryGetValue(name, out string? old) && old == value) return;
            values[name] = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public string Name { get => Get(); private set => Set(value); }
        public string StatusKind { get => Get(); private set => Set(value); }
        public string IsRunningToString { get => Get(); private set => Set(value); }
        public string PlayersText { get => Get(); private set => Set(value); }
        public string SidebarText { get => Get(); private set => Set(value); }
        public string MapAndPortText { get => Get(); private set => Set(value); }
        public string StatsOrStoppedText { get => Get(); private set => Set(value); }
        public string VersionText { get => Get(); private set => Set(value); }
        public string UpdateStatusText { get => Get(); private set => Set(value); }
        public string NextRestartText { get => Get(); private set => Set(value); }
        public string ShortName { get => Get(); private set => Set(value); }
        public string Number { get => Get(); private set => Set(value); }
        public string PlayersBig { get => Get(); private set => Set(value); }
        public string PlayersSub { get => Get(); private set => Set(value); }
        public string PlayersShort { get => Get(); private set => Set(value); }
        public string CardSubText { get => Get(); private set => Set(value); }

        public void Update()
        {
            Name = Server.Name;
            StatusKind = Server.StatusKind;
            IsRunningToString = Server.IsRunningToString;
            PlayersText = Server.PlayersText;
            SidebarText = Server.SidebarText;
            MapAndPortText = Server.MapAndPortText;
            StatsOrStoppedText = Server.StatsOrStoppedText;
            VersionText = Server.VersionText;
            UpdateStatusText = Server.UpdateStatusText;
            NextRestartText = Server.NextRestartText;

            // "ASA Server 2 The Island" -> number "2" and "The Island" for the sidebar
            var match = System.Text.RegularExpressions.Regex.Match(Server.Name ?? string.Empty, @"^\s*(?:ASA\s+)?Server\s+(\d+)\s+(.+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Number = match.Success ? match.Groups[1].Value : string.Empty;
            ShortName = match.Success ? match.Groups[2].Value : Server.Name ?? string.Empty;

            int players = ServerMonitor.GetPlayerCount(Server.ID);
            bool online = Server.StatusKind == "Online";
            bool starting = Server.StatusKind == "Starting";
            PlayersBig = online && players >= 0 ? players.ToString() : online ? "…" : "0";
            PlayersSub = online ? $"of {Server.Slots} players" : starting ? "starting up" : "server is off";
            PlayersShort = online && players >= 0 ? $"{players}/{Server.Slots}" : starting ? "…" : string.Empty;

            string uptime = ServerMonitor.GetUptimeText(Server.ID);
            CardSubText = $"Port {Server.GamePort} · " + (online && uptime.Length > 0 ? $"up {uptime}" : starting ? "loading the world" : Server.IsRunning ? "running" : "stopped");
        }

        /// <summary>Makes the collection match the configured servers (same order), updating existing tiles in place.</summary>
        public static void Sync(ObservableCollection<ServerTile> tiles, IList<ASCTServerConfig> servers)
        {
            // Remove tiles for servers that no longer exist (or were replaced)
            foreach (ServerTile stale in tiles.Where(t => !servers.Contains(t.Server)).ToList())
            {
                tiles.Remove(stale);
            }

            for (int i = 0; i < servers.Count; i++)
            {
                int existing = -1;
                for (int j = 0; j < tiles.Count; j++)
                {
                    if (ReferenceEquals(tiles[j].Server, servers[i])) { existing = j; break; }
                }

                if (existing == -1)
                {
                    tiles.Insert(i, new ServerTile(servers[i]));
                }
                else
                {
                    if (existing != i) tiles.Move(existing, i);
                    tiles[i].Update();
                }
            }
        }
    }
}
