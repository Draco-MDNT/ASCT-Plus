using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Interaction logic for ASCTConfigWindow.xaml
    /// </summary>
    public partial class ASCTConfigWindow : Window
    {
        private bool firstLaunch = false;

        public ASCTConfigWindow(bool firstLaunch = false)
        {
            InitializeComponent();

            txt_InstallPath.Text = ASCTGlobalConfig.Instance.ServersInstallationPath;
            txt_defaultPort.Text = ASCTGlobalConfig.Instance.StartingGamePort.ToString();
            txt_portIncrement.Text = ASCTGlobalConfig.Instance.PortIncrement.ToString();
            chk_autoFirewallRules.IsChecked = ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule;
            chk_AllowAutoLaunch.IsChecked = ASCTGlobalConfig.Instance.AllowAutomaticStart;
            chk_PromptStartAllServers.IsChecked = ASCTGlobalConfig.Instance.PromptStartAllServersInCluster;
            txt_clusterDir.Text = ASCTGlobalConfig.Instance.GlobalClusterDir;
            txt_backupsToKeep.Text = ASCTGlobalConfig.Instance.BackupsToKeep.ToString();
            txt_curseForgeKey.Text = ASCTGlobalConfig.Instance.CurseForgeApiKey;
            chk_discordEnabled.IsChecked = ASCTGlobalConfig.Instance.DiscordBotEnabled;
            chk_darkMode.IsChecked = ASCTGlobalConfig.Instance.DarkMode;
            chk_animations.IsChecked = ASCTGlobalConfig.Instance.Animations;
            chk_minimizeToTray.IsChecked = ASCTGlobalConfig.Instance.MinimizeToTray;
            chk_notifications.IsChecked = ASCTGlobalConfig.Instance.ShowNotifications;
            foreach (string accent in ThemeManager.Accents.Keys) cmbo_accent.Items.Add(accent);
            cmbo_discordButton.Items.Add("Discord blue");
            cmbo_discordButton.Items.Add("Match accent colour");
            cmbo_discordButton.Items.Add("Hidden");
            cmbo_discordButton.SelectedIndex = (ASCTGlobalConfig.Instance.DiscordButtonStyle ?? "Discord") switch
            {
                "Accent" => 1,
                "Hidden" => 2,
                _ => 0
            };
            cmbo_accent.SelectedItem = ThemeManager.Accents.ContainsKey(ASCTGlobalConfig.Instance.AccentColor) ? ASCTGlobalConfig.Instance.AccentColor : "Blue";
            txt_discordToken.Password = ASCTGlobalConfig.Instance.DiscordBotToken;
            txt_discordAllowedIds.Text = ASCTGlobalConfig.Instance.DiscordAllowedIds;
            txt_discordChannel.Text = ASCTGlobalConfig.Instance.DiscordNotifyChannelId;

            // Phone web app
            chk_webEnabled.IsChecked = ASCTGlobalConfig.Instance.WebPanelEnabled;
            txt_webPort.Text = ASCTGlobalConfig.Instance.WebPanelPort.ToString();
            txt_webPassword.Text = ASCTGlobalConfig.Instance.WebPanelPassword;
            chk_webLocalOnly.IsChecked = ASCTGlobalConfig.Instance.WebPanelLocalOnly;
            txt_webAddresses.Text = string.Join(Environment.NewLine, WebPanel.GetAddresses());

            // Show the bot's and web app's status while this window is open
            lbl_discordStatus.Text = $"Status: {DiscordBot.Status}";
            lbl_webStatus.Text = $"Status: {WebPanel.Status}";
            statusTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            statusTimer.Tick += (s, e) =>
            {
                lbl_discordStatus.Text = $"Status: {DiscordBot.Status}";
                lbl_webStatus.Text = $"Status: {WebPanel.Status}";
            };
            statusTimer.Start();
            Closed += (s, e) => statusTimer.Stop();

            this.firstLaunch = firstLaunch;
        }

        private System.Windows.Threading.DispatcherTimer statusTimer;

        /// <summary>Set when Settings is shown as a page inside the main window; called after Save.</summary>
        public Action? EmbeddedDone;

        /// <summary>Stops the status timer when this page is thrown away.</summary>
        public void Discard() => statusTimer?.Stop();

        public ASCTConfigWindow() : this(false)
        {
        }

        private void btn_saveConfig_Click(object sender, RoutedEventArgs e)
        {
            ASCTGlobalConfig.Instance.ServersInstallationPath = txt_InstallPath.Text.Trim();
            ASCTGlobalConfig.Instance.StartingGamePort = ushort.Parse(txt_defaultPort.Text.Trim());
            ASCTGlobalConfig.Instance.PortIncrement = ushort.Parse(txt_portIncrement.Text.Trim());
            ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule = chk_autoFirewallRules.IsChecked.Value;
            ASCTGlobalConfig.Instance.GlobalClusterDir = txt_clusterDir.Text;
            ASCTGlobalConfig.Instance.AllowAutomaticStart = chk_AllowAutoLaunch.IsChecked.Value;
            ASCTGlobalConfig.Instance.PromptStartAllServersInCluster = chk_PromptStartAllServers.IsChecked.Value;
            if (int.TryParse(txt_backupsToKeep.Text.Trim(), out int backupsToKeep))
            {
                ASCTGlobalConfig.Instance.BackupsToKeep = Math.Clamp(backupsToKeep, 1, 500);
            }
            ASCTGlobalConfig.Instance.CurseForgeApiKey = txt_curseForgeKey.Text.Trim();

            var config = ASCTGlobalConfig.Instance;
            bool discordChanged = config.DiscordBotEnabled != chk_discordEnabled.IsChecked.Value
                                  || config.DiscordBotToken != txt_discordToken.Password.Trim();
            config.DiscordBotEnabled = chk_discordEnabled.IsChecked.Value;
            config.DiscordBotToken = txt_discordToken.Password.Trim();
            config.DiscordAllowedIds = txt_discordAllowedIds.Text.Trim();
            config.DiscordNotifyChannelId = txt_discordChannel.Text.Trim();
            config.MinimizeToTray = chk_minimizeToTray.IsChecked.Value;
            config.ShowNotifications = chk_notifications.IsChecked.Value;
            config.Animations = chk_animations.IsChecked.Value;
            config.DiscordButtonStyle = cmbo_discordButton.SelectedIndex switch { 1 => "Accent", 2 => "Hidden", _ => "Discord" };

            string accentChoice = cmbo_accent.SelectedItem as string ?? "Blue";
            if (config.DarkMode != chk_darkMode.IsChecked.Value || config.AccentColor != accentChoice)
            {
                config.DarkMode = chk_darkMode.IsChecked.Value;
                config.AccentColor = accentChoice;
                ThemeManager.Apply(config.DarkMode, config.AccentColor);
            }

            // Phone web app
            bool webWasEnabled = config.WebPanelEnabled;
            ushort webPort = ushort.TryParse(txt_webPort.Text.Trim(), out ushort parsedPort) && parsedPort > 0 ? parsedPort : (ushort)8080;
            string webPassword = txt_webPassword.Text.Trim();
            if (chk_webEnabled.IsChecked.Value && webPassword.Length == 0) webPassword = WebPanel.GeneratePassword();
            bool webChanged = webWasEnabled != chk_webEnabled.IsChecked.Value
                              || config.WebPanelPort != webPort
                              || config.WebPanelPassword != webPassword
                              || config.WebPanelLocalOnly != chk_webLocalOnly.IsChecked.Value;
            if (config.WebPanelPassword != webPassword)
            {
                config.WebPanelSessionKey = string.Empty; // new password = every phone has to log in again
            }
            config.WebPanelEnabled = chk_webEnabled.IsChecked.Value;
            config.WebPanelPort = webPort;
            config.WebPanelPassword = webPassword;
            config.WebPanelLocalOnly = chk_webLocalOnly.IsChecked.Value;

            ASCTGlobalConfig.Instance.Save();

            if (discordChanged)
            {
                _ = DiscordBot.StartAsync();
            }

            if (webChanged)
            {
                WebPanel.Start();

                if (config.WebPanelEnabled && !webWasEnabled)
                {
                    MessageBox.Show(
                        "The phone web app is on.\n\n" +
                        "On your iPhone (with Tailscale connected), open this in Safari:\n" +
                        string.Join("\n", WebPanel.GetAddresses().Take(2)) + "\n\n" +
                        $"Password: {config.WebPanelPassword}\n\n" +
                        "Then tap Share → Add to Home Screen to get an app icon.\n\n" +
                        $"Status: {WebPanel.Status}",
                        "Phone App", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }

            if (EmbeddedDone != null)
            {
                firstLaunch = false;
                EmbeddedDone();
                return;
            }

            ASCTTools.FindOrCreateWindow<ServerList>();

            if (firstLaunch)
            {
                //UpdaterWindow update = new UpdaterWindow(true);

                //update.Show();
            }

            firstLaunch = false;

            this.Close();
        }

        private void WindowClose(object sender, CancelEventArgs e)
        {
            if (firstLaunch)
            {
                MessageBoxResult result = MessageBox.Show(
                    "Are you sure you wish to exit, no config has been created?", "Are you sure?",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    Environment.Exit(0);
                }
                else
                {
                    e.Cancel = true;
                }
            }
        }


        private void btn_transfer_Click(object sender, RoutedEventArgs e) => TransferWindow.ShowTransfer();

        private void btn_backupSettings_Click(object sender, RoutedEventArgs e)
        {
            // Keep the number box in step with the window (both edit BackupsToKeep)
            if (int.TryParse(txt_backupsToKeep.Text.Trim(), out int keep)) ASCTGlobalConfig.Instance.BackupsToKeep = Math.Clamp(keep, 1, 500);
            BackupSettingsWindow.ShowSettings();
            txt_backupsToKeep.Text = ASCTGlobalConfig.Instance.BackupsToKeep.ToString();
        }

        private void btn_gameDirBrowse_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.InitialDirectory = txt_InstallPath.Text;

                System.Windows.Forms.DialogResult result = dialog.ShowDialog();

                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    txt_InstallPath.Text = dialog.SelectedPath;
                }
            }
        }

        /// <summary>Opens the web app in this PC's browser. The page lays itself out for a big screen.</summary>
        private void btn_webOpen_Click(object sender, RoutedEventArgs e)
        {
            if (!ASCTGlobalConfig.Instance.WebPanelEnabled)
            {
                MessageBox.Show("Turn on the phone and web app first, then click Save.", "Web App", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"http://localhost:{ASCTGlobalConfig.Instance.WebPanelPort}/") { UseShellExecute = true });
            }
            catch (System.Exception ex)
            {
                MessageBox.Show("Couldn't open the browser: " + ex.Message, "Web App", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>Warns before turning off the phone web app, since anyone using it (maybe you, remotely) loses access.</summary>
        private void chk_webEnabled_Click(object sender, RoutedEventArgs e)
        {
            var config = ASCTGlobalConfig.Instance;

            // Only when turning it off while it's actually running, and only if they haven't hidden this warning
            if (chk_webEnabled.IsChecked == true || !config.WebPanelEnabled || config.HideWebPanelOffWarning) return;

            var (result, dontShowAgain) = DontShowAgainDialog.Show(
                "Turning off the phone web app stops ASCT+ Mobile as soon as you click Save.\n\n" +
                "• Anyone using it on their phone will be disconnected.\n" +
                "• If you're controlling this PC remotely (for example over Tailscale), you won't be able to start, stop or save your servers from your phone until it's turned back on here.\n\n" +
                "Turn off the phone web app?",
                "Turn Off Phone App?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            if (dontShowAgain)
            {
                config.HideWebPanelOffWarning = true;
                config.Save(); // nothing else in this window has been applied yet, so this only stores the choice
            }

            if (result != MessageBoxResult.Yes)
            {
                chk_webEnabled.IsChecked = true;
            }
        }

        private void btn_webNewPassword_Click(object sender, RoutedEventArgs e)
        {
            txt_webPassword.Text = WebPanel.GeneratePassword();
        }

        private void NumberValidationTextBox(object sender, TextCompositionEventArgs e)
        {
            Regex regex = new Regex("[0-9]+");

            e.Handled = !regex.IsMatch(e.Text);
        }

        private void btn_clusterDirBrowse_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.InitialDirectory = txt_clusterDir.Text;

                System.Windows.Forms.DialogResult result = dialog.ShowDialog();

                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    txt_clusterDir.Text = dialog.SelectedPath;
                }
            }
        }
    }
}