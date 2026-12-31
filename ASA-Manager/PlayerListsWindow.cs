using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ARKServerCreationTool
{
    /// <summary>Players &amp; Console → Admins &amp; bans: the two lists every server shares (see PlayerLists).</summary>
    internal class PlayerListsWindow : Window
    {
        public PlayerListsWindow(Window? owner)
        {
            Title = "ASCT+ - Admins & bans";
            Width = 860;
            Height = 600;
            MinWidth = 700;
            MinHeight = 420;
            Owner = owner;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "WindowBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            ShowInTaskbar = false;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            var root = new DockPanel { Margin = new Thickness(20, 16, 20, 18) };
            var close = new Button { Content = "Done", Width = 110, Height = 34, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Style = (Style)FindResource("AccentButton") };
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Bottom);
            root.Children.Add(close);
            var note = CardParts.Hint("ASCT+ has to be open for servers to read these lists. A server that was already running when you add the first player needs one restart. " +
                                      "To find an ID, use the player list while they're on, or have them type whoami in the game's console.");
            note.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(note, Dock.Bottom);
            root.Children.Add(note);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var admins = new PlayerListCard(false);
            var bans = new PlayerListCard(true);
            Grid.SetColumn(bans, 2);
            grid.Children.Add(admins);
            grid.Children.Add(bans);
            root.Children.Add(grid);
            Content = root;
        }
    }

    internal class PlayerListCard : Border
    {
        private readonly bool ban;
        private readonly StackPanel rows = new StackPanel();
        private readonly TextBox txtId = new TextBox { Height = 34, FontFamily = new System.Windows.Media.FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Center, Tag = "Player ID (32 letters and numbers)" };
        private readonly TextBox txtName = new TextBox { Height = 34, VerticalContentAlignment = VerticalAlignment.Center, Tag = "Name, so you know who it is" };
        private readonly TextBlock lblProblem = CardParts.Hint("");

        public PlayerListCard(bool ban)
        {
            this.ban = ban;
            SetResourceReference(StyleProperty, "Card");
            var root = new DockPanel();
            void Top(FrameworkElement e) { DockPanel.SetDock(e, Dock.Top); root.Children.Add(e); }

            Top(CardParts.Title(ban ? "Banned players" : "Admins", "All servers"));
            var hint = CardParts.Hint(ban ? "Can't join any of your servers." : "Can use admin commands straight away, without typing enablecheats and the password. Only add people you trust.");
            hint.Margin = new Thickness(0, 0, 0, 12);
            Top(hint);
            Top(txtId);
            var add = new Button { Content = ban ? "Ban" : "Add", Height = 34, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(8, 0, 0, 0), Style = (Style)Application.Current.FindResource("AccentButton") };
            add.Click += (s, e) => Add();
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(add, Dock.Right);
            line.Children.Add(add);
            line.Children.Add(txtName);
            Top(line);
            lblProblem.Margin = new Thickness(0, 6, 0, 6);
            Top(lblProblem);
            if (!ban)
            {
                FrameworkElement check = CheckTimeRow();
                DockPanel.SetDock(check, Dock.Bottom);
                root.Children.Add(check);
            }
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);   // ID, name, button
            txtId.TabIndex = 0; txtName.TabIndex = 1; add.TabIndex = 2;
            foreach (TextBox box in new[] { txtId, txtName }) box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
            root.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Child = root;
            Show();
        }

        /// <summary>How often servers check the admin list (UpdateAllowedCheatersInterval).</summary>
        private FrameworkElement CheckTimeRow()
        {
            var choices = new List<(int minutes, string label)> { (0, "Normal (10 minutes)"), (1, "Every minute"), (5, "Every 5 minutes"), (10, "Every 10 minutes"), (30, "Every 30 minutes"), (60, "Every hour"), (120, "Every 2 hours") };
            int now = ASCTGlobalConfig.Instance.AdminCheckMinutes ?? 0;
            if (choices.All(c => c.minutes != now)) choices.Add((now, $"Every {now} minutes"));

            var combo = new ComboBox { Height = 34, Width = 210, ItemsSource = choices.Select(c => c.label).ToList(), SelectedIndex = choices.FindIndex(c => c.minutes == now),
                ToolTip = "Normal leaves UpdateAllowedCheatersInterval in GameUserSettings.ini as it is, which is 10 minutes unless you changed it there." };
            combo.SelectionChanged += (s, e) =>
            {
                if (combo.SelectedIndex < 0) return;
                ASCTGlobalConfig.Instance.AdminCheckMinutes = choices[combo.SelectedIndex].minutes is int m and > 0 ? m : null;
                ASCTGlobalConfig.Instance.Save();
                CardParts.SetProblem(lblProblem, "Saved. Each server uses the new time after its next restart.", false);
            };
            var label = new TextBlock { Text = "Check for changes", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            var line = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(combo, Dock.Right);
            line.Children.Add(combo);
            line.Children.Add(label);
            var hint = CardParts.Hint("Someone who's already online has to leave and rejoin after the check to become an admin.");
            hint.Margin = new Thickness(0, 6, 0, 0);
            return new StackPanel { Children = { line, hint } };
        }

        private void Add()
        {
            if (!PlayerLists.IsValidId(txtId.Text))
            {
                CardParts.SetProblem(lblProblem, "An ID is 32 letters and numbers (0-9 and a-f), like 0002ab12…", true);
                txtId.Focus();
                return;
            }
            PlayerLists.Add(ban, txtId.Text, txtName.Text);
            txtId.Clear();
            txtName.Clear();
            List<string> restart = ASCTGlobalConfig.Instance.Servers.Where(s => PlayerLists.NeedsRestart(s, ban)).Select(s => s.Name).ToList();
            CardParts.SetProblem(lblProblem, restart.Count > 0 ? $"Added. Restart once to use the list: {string.Join(", ", restart)}." : ban ? "Added." : "Added. They become an admin the next time they join after the server has checked the list.", false);
            Show();
        }

        private async void Remove(ListedPlayer player)
        {
            string name = player.Name.Length > 0 ? player.Name : player.Id;
            if (MessageBox.Show(ban ? $"Let {name} join your servers again?" : $"Remove {name} from the admins? They can still use the admin password if they know it.",
                    ban ? "Remove Ban" : "Remove Admin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            PlayerLists.Remove(ban, player.Id);
            CardParts.SetProblem(lblProblem, ban ? "Removed. If a server still keeps them out, run UnbanPlayer with their ID in its console." : "Removed. Running servers may only notice after a restart.", false);
            Show();
            if (!ban) return;
            // Ban on the player list also bans on that server itself, so lift that too where we can
            foreach (ASCTServerConfig server in ASCTGlobalConfig.Instance.Servers.Where(s => s.IsRunning && s.RconEnabled).ToList())
            {
                try { await server.ProcessManager.SendRconCommandAsync($"UnbanPlayer {player.Id}", 8000); }
                catch (Exception) { }   // still starting; the message above says what to do
            }
        }

        private void Show()
        {
            rows.Children.Clear();
            List<ListedPlayer> list = ban ? ASCTGlobalConfig.Instance.BannedPlayers : ASCTGlobalConfig.Instance.AdminPlayers;
            if (list.Count == 0) rows.Children.Add(CardParts.Hint(ban ? "Nobody is banned." : "No admins yet."));
            foreach (ListedPlayer player in list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var remove = new Button { Content = "Remove", Height = 30, Padding = new Thickness(14, 0, 14, 0), FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                remove.Click += (s, e) => Remove(player);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                var id = CardParts.Hint(player.Id);
                id.Margin = new Thickness(0);
                id.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                id.TextWrapping = TextWrapping.NoWrap;
                id.TextTrimming = TextTrimming.CharacterEllipsis;
                id.ToolTip = player.Id;
                row.Children.Add(new StackPanel { Children = { new TextBlock { Text = player.Name.Length > 0 ? player.Name : "No name", FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, id } });
                rows.Children.Add(row);
            }
        }
    }
}
