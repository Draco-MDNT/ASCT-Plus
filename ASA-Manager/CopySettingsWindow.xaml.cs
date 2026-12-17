using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Lets the user pick where to copy GameUserSettings.ini / Game.ini from: another ASCT server,
    /// or .ini files anywhere on the PC. Only chooses; the copying is done by IniCopier.
    /// </summary>
    public partial class CopySettingsWindow : Window
    {
        private sealed class ServerChoice
        {
            public ASCTServerConfig Server = null!;
            public string Label { get; set; } = string.Empty;
        }

        private readonly ASCTServerConfig target;

        /// <summary>Source GameUserSettings.ini to copy, or null to leave this server's alone.</summary>
        public string? SourceGus { get; private set; }

        /// <summary>Source Game.ini to copy, or null to leave this server's alone.</summary>
        public string? SourceGame { get; private set; }

        public bool KeepIdentity => chk_keep.IsChecked == true;

        public string SourceDescription { get; private set; } = string.Empty;

        public CopySettingsWindow(ASCTServerConfig target)
        {
            InitializeComponent();
            this.target = target;

            lbl_target.Text = $"Copy settings into {target.Name}";

            var choices = ASCTGlobalConfig.Instance.Servers
                .Where(s => s.ID != target.ID)
                .Select(s => new ServerChoice { Server = s, Label = $"{s.Name}   ({s.Map})" })
                .ToList();

            cb_servers.ItemsSource = choices;
            if (choices.Count > 0)
            {
                cb_servers.SelectedIndex = 0;
            }
            else
            {
                rb_files.IsChecked = true;
                rb_server.IsEnabled = false;
                lbl_serverFiles.Text = "You don't have any other servers yet.";
            }
        }

        private static string GusPathOf(ASCTServerConfig s) => s.GUSConfigPath;
        private static string GamePathOf(ASCTServerConfig s) => Path.Combine(s.GameDirectory, @"ShooterGame\Saved\Config\WindowsServer\Game.ini");

        private void Source_Changed(object sender, RoutedEventArgs e)
        {
            if (cb_servers == null || grid_files == null) return; // still loading

            bool fromServer = rb_server.IsChecked == true;
            cb_servers.IsEnabled = fromServer;
            grid_files.IsEnabled = !fromServer;
        }

        private void cb_servers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cb_servers.SelectedItem is not ServerChoice choice) return;

            static string State(string path) => File.Exists(path) ? $"saved {File.GetLastWriteTime(path):MMM d, h:mm tt}" : "missing";
            lbl_serverFiles.Text = $"GameUserSettings.ini: {State(GusPathOf(choice.Server))}     Game.ini: {State(GamePathOf(choice.Server))}";
        }

        private static string? Browse(string fileName, string current)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Choose a {fileName} to copy",
                Filter = "INI files (*.ini)|*.ini|All files (*.*)|*.*",
                FileName = fileName,
            };

            string? folder = string.IsNullOrWhiteSpace(current) ? null : Path.GetDirectoryName(current);
            if (folder != null && Directory.Exists(folder)) dialog.InitialDirectory = folder;

            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private void btn_browseGus_Click(object sender, RoutedEventArgs e)
        {
            string? path = Browse("GameUserSettings.ini", txt_gus.Text);
            if (path == null) return;
            txt_gus.Text = path;

            // Most of the time Game.ini sits right next to it
            string sibling = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, "Game.ini");
            if (string.IsNullOrWhiteSpace(txt_game.Text) && File.Exists(sibling)) txt_game.Text = sibling;
        }

        private void btn_browseGame_Click(object sender, RoutedEventArgs e)
        {
            string? path = Browse("Game.ini", txt_game.Text);
            if (path == null) return;
            txt_game.Text = path;

            string sibling = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, "GameUserSettings.ini");
            if (string.IsNullOrWhiteSpace(txt_gus.Text) && File.Exists(sibling)) txt_gus.Text = sibling;
        }

        private void btn_copy_Click(object sender, RoutedEventArgs e)
        {
            bool copyGus = chk_gus.IsChecked == true;
            bool copyGame = chk_game.IsChecked == true;

            if (!copyGus && !copyGame)
            {
                MessageBox.Show("Tick at least one of the two files to copy.", "Copy Game Settings");
                return;
            }

            string gusSource, gameSource;

            if (rb_server.IsChecked == true)
            {
                if (cb_servers.SelectedItem is not ServerChoice choice)
                {
                    MessageBox.Show("Pick the server to copy from.", "Copy Game Settings");
                    return;
                }

                gusSource = GusPathOf(choice.Server);
                gameSource = GamePathOf(choice.Server);
                SourceDescription = choice.Server.Name;
            }
            else
            {
                gusSource = txt_gus.Text.Trim().Trim('"');
                gameSource = txt_game.Text.Trim().Trim('"');
                SourceDescription = "files on this PC";
            }

            var problems = new List<string>();

            void Check(bool wanted, string source, string targetPath, string label)
            {
                if (!wanted) return;
                if (string.IsNullOrWhiteSpace(source)) problems.Add($"Choose a {label} to copy.");
                else if (!File.Exists(source)) problems.Add($"{label} doesn't exist:\n{source}");
                else if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
                    problems.Add($"That {label} is this server's own file.");
            }

            Check(copyGus, gusSource, GusPathOf(target), "GameUserSettings.ini");
            Check(copyGame, gameSource, GamePathOf(target), "Game.ini");

            if (problems.Count > 0)
            {
                MessageBox.Show(string.Join("\n\n", problems) + "\n\nUntick a file to skip it.", "Copy Game Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SourceGus = copyGus ? gusSource : null;
            SourceGame = copyGame ? gameSource : null;
            DialogResult = true;
        }
    }

    /// <summary>Copies ARK .ini files from one place to another.</summary>
    internal static class IniCopier
    {
        // Settings that belong to one particular server and shouldn't come along with a copy
        private static readonly (string section, string key)[] Identity =
        {
            ("SessionSettings", "SessionName"),
            ("SessionSettings", "Port"),
            ("SessionSettings", "QueryPort"),
            ("SessionSettings", "MultiHome"),
            ("ServerSettings", "ServerPassword"),
            ("ServerSettings", "ServerAdminPassword"),
            ("ServerSettings", "SpectatorPassword"),
            ("ServerSettings", "RCONEnabled"),
            ("ServerSettings", "RCONPort"),
            ("/Script/Engine.GameSession", "MaxPlayers"),
        };

        /// <summary>
        /// Replaces targetPath with a copy of sourcePath. With keepIdentity the target keeps its own
        /// name, passwords and ports. The previous target file is kept as targetPath + ".bak".
        /// </summary>
        public static void CopyGameUserSettings(string sourcePath, string targetPath, bool keepIdentity)
        {
            IniFile current = IniFile.Load(targetPath);
            IniFile copy = IniFile.Load(sourcePath).WithPath(targetPath);

            if (keepIdentity)
            {
                foreach (var (section, key) in Identity)
                {
                    string? own = current.Get(section, key);
                    if (own != null) copy.Set(section, key, own);
                    else copy.Remove(section, key);
                }
            }

            copy.Save();
        }

        /// <summary>Replaces targetPath with an exact copy of sourcePath (previous file kept as .bak).</summary>
        public static void CopyWhole(string sourcePath, string targetPath)
        {
            IniFile.Load(sourcePath).WithPath(targetPath).Save();
        }
    }
}
