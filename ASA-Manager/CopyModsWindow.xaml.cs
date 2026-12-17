using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;

namespace ARKServerCreationTool
{
    /// <summary>Picks which servers the ticked mods are copied to, and how.</summary>
    public partial class CopyModsWindow : Window
    {
        public class ServerChoice : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;
            public int ID { get; init; }
            public string Name { get; init; } = string.Empty;
            public string Status { get; init; } = string.Empty;

            private bool picked;
            public bool Picked
            {
                get => picked;
                set { picked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Picked))); }
            }
        }

        private readonly List<ServerChoice> choices;

        public List<int> TargetServerIDs { get; private set; } = new List<int>();
        public bool KeepOnOff => chk_keep.IsChecked == true;
        public bool SkipExisting => chk_skip.IsChecked == true;

        public CopyModsWindow(ASCTServerConfig source, List<string> modNames)
        {
            InitializeComponent();

            lbl_title.Text = modNames.Count == 1 ? "Copy 1 mod to other servers" : $"Copy {modNames.Count} mods to other servers";
            lbl_from.Text = $"From {source.Name}";
            ic_mods.ItemsSource = modNames;

            choices = ASCTGlobalConfig.Instance.Servers
                .Where(s => s.ID != source.ID)
                .Select(s => new ServerChoice
                {
                    ID = s.ID,
                    Name = s.Name,
                    Status = s.IsRunning ? $"{s.StatusKind} · applies on restart" : "Stopped"
                })
                .ToList();
            ic_servers.ItemsSource = choices;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            int count = choices.Count(c => c.Picked);
            btn_copy.IsEnabled = count > 0;
            btn_copy.Content = count == 0 ? "Pick a server" : count == 1 ? "Copy to 1 server" : $"Copy to {count} servers";
            btn_all.Content = choices.Count > 0 && count == choices.Count ? "Clear all" : "Select all";
        }

        private void server_Click(object sender, RoutedEventArgs e) => UpdateButtons();

        private void btn_all_Click(object sender, RoutedEventArgs e)
        {
            bool pickAll = choices.Any(c => !c.Picked);
            foreach (ServerChoice c in choices) c.Picked = pickAll;
            UpdateButtons();
        }

        private void btn_copy_Click(object sender, RoutedEventArgs e)
        {
            TargetServerIDs = choices.Where(c => c.Picked).Select(c => c.ID).ToList();
            DialogResult = TargetServerIDs.Count > 0;
        }
    }
}
