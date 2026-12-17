using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        // Only one ASCT per install folder may run, otherwise two copies would both manage (and start) the servers
        private static Mutex? singleInstanceMutex;
        private static EventWaitHandle? showWindowEvent;

        private bool EnsureSingleInstance()
        {
            // Settings are shared by every copy of ASCT+ for this Windows user, so only one copy may run at a time
            string folderHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.DataDir.ToLowerInvariant())))[..16];
            string name = $@"Local\ASCT_{folderHash}";

            singleInstanceMutex = new Mutex(true, name, out bool isFirstInstance);
            if (!isFirstInstance)
            {
                // Ask the copy that's already running to show its window, then quit
                try
                {
                    EventWaitHandle.OpenExisting(name + "_show").Set();
                }
                catch (Exception)
                {
                    MessageBox.Show("ASCT is already running. Look for its icon next to the clock.", "ASCT");
                }
                return false;
            }

            showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, name + "_show");
            var listener = new Thread(() =>
            {
                while (showWindowEvent.WaitOne())
                {
                    TrayIcon.ShowMainWindow();
                }
            })
            { IsBackground = true };
            listener.Start();

            return true;
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            if (!EnsureSingleInstance())
            {
                Shutdown();
                return;
            }

            bool newConfig = false;

            if (newConfig = (ASCTGlobalConfig.Instance == null))
            {
                ASCTGlobalConfig.NewConfig();
                ASCTConfiguration legacyConfig = ASCTConfiguration.LoadConfig();
                if (legacyConfig != null)
                {
                    ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule = legacyConfig.AutomaticallyCreateFirewallRule;

                    ASCTServerConfig legacyServer = new ASCTServerConfig(ASCTGlobalConfig.Instance.NextAvailableID(), ASCTGlobalConfig.Instance.NextAvailablePort());
                    legacyServer.IPAddress = legacyConfig.IPAddress;
                    legacyServer.GamePort = legacyConfig.GamePort;
                    legacyServer.GameDirectory = legacyConfig.GameDirectory;
                    legacyServer.customLaunchArgs = legacyConfig.customLaunchArgs;
                    legacyServer.useCustomLaunchArgs = legacyConfig.useCustomLaunchArgs;
                    legacyServer.UseMultihome = legacyConfig.UseMultihome;

                    ASCTGlobalConfig.Instance.Servers.Add(legacyServer);

                    MessageBox.Show("Existing settings have been imported to the new format successfully");
                }
            }

            // Inter everywhere (bundled with ASCT), like the redesign; falls back to Segoe UI if it can't load
            UseInterFont();

            // Colours (light/dark + accent) must be set before any window opens
            ThemeManager.Apply(ASCTGlobalConfig.Instance.DarkMode, ASCTGlobalConfig.Instance.AccentColor);

            // App icon on every window, and remembered window positions/sizes + shortcuts
            AppIcon.Init();
            WindowMemory.Init();

            // Smooth window, page and tab transitions
            Motion.Init();

            // Tray icon keeps ASCT reachable while its windows are hidden
            TrayIcon.Create();

            if (newConfig)
            {
                ASCTConfigWindow configWindow = new ASCTConfigWindow(true);
                configWindow.Show();
            }
            else
            {
                ServerList list = new ServerList();

                list.Show();

                if (ASCTGlobalConfig.Instance.AllowAutomaticStart)
                {
                    foreach (ASCTServerConfig server in ASCTGlobalConfig.Instance.Servers.Where(s => s.StartAutomatically))
                    {
                        server.ProcessManager.Start();
                    }
                }
            }

            // Watches for each server's daily restart time while ASCT is open
            ScheduledRestartManager.Start();

            // Starting/Online status, CPU/RAM and crash auto-restart
            ServerMonitor.Start();

            // Discord bot (only connects if turned on in Settings)
            _ = DiscordBot.StartAsync();

            // Players / RAM / CPU history for the charts (desktop and phone)
            WebPanel.StartHistory();

            // Phone web app (only listens if turned on in Settings)
            WebPanel.Start();

            // Checks GitHub for a newer ASCT+ (shows in the sidebar; never installs without asking)
            AppUpdater.StartBackgroundChecks();
        }

        private static void UseInterFont()
        {
            try
            {
                var inter = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Inter, Segoe UI");
                foreach (Type type in new[] { typeof(Window), typeof(System.Windows.Controls.ContextMenu), typeof(System.Windows.Controls.ToolTip) })
                {
                    System.Windows.Documents.TextElement.FontFamilyProperty.OverrideMetadata(type,
                        new FrameworkPropertyMetadata(inter, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.Inherits));
                }
            }
            catch (Exception)
            {
                // Keep the Windows font
            }
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            WebPanel.Stop();
            TrayIcon.Dispose();
        }
    }
}
