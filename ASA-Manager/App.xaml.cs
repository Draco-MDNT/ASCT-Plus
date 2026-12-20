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
                StartupDiagnostics.Note("another copy of ASCT+ is already running: asked it to show its window, then quit");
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

        /// <summary>Writes a crash report next to the exe and in the settings folder, so a silent crash can be diagnosed.</summary>
        internal static void WriteCrashReport(string where, Exception? ex)
        {
            string text = $"ASCT+ {System.Reflection.Assembly.GetExecutingAssembly().GetName().Version} crashed ({where}) at {DateTime.Now}\r\n{ex}\r\n";
            foreach (string dir in new[] { AppContext.BaseDirectory, SafeDataDir() })
            {
                try { if (!string.IsNullOrEmpty(dir)) System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "ASCTPlus-crash.txt"), text + "\r\n"); } catch (Exception) { }
            }
        }

        private static string SafeDataDir() { try { return AppPaths.DataDir; } catch (Exception) { return ""; } }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // Always work from the app's own folder. After an update ASCT+ is started by the update script, which used to
            // leave it "inside" the temp update folder: that locked the folder (so the next update failed) and made
            // default paths that use the current folder point into Temp.
            try { Environment.CurrentDirectory = AppContext.BaseDirectory; } catch (Exception) { }

            AppDomain.CurrentDomain.UnhandledException += (s, a) => WriteCrashReport("background", a.ExceptionObject as Exception);
            DispatcherUnhandledException += (s, a) =>
            {
                WriteCrashReport("window", a.Exception);
                MessageBox.Show($"ASCT+ hit an error:\n\n{a.Exception.Message}\n\nDetails were saved to ASCTPlus-crash.txt next to the app.", "ASCT+", MessageBoxButton.OK, MessageBoxImage.Error);
                a.Handled = true;
            };
            StartupDiagnostics.Note("Application_Startup");
            try { StartupCore(e); StartupDiagnostics.Note("start-up finished"); }
            catch (Exception ex)
            {
                WriteCrashReport("startup", ex);
                MessageBox.Show($"ASCT+ couldn't start:\n\n{ex.Message}\n\nDetails were saved to ASCTPlus-crash.txt next to the app.", "ASCT+", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }

        private void StartupCore(StartupEventArgs e)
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
            TimedBackupManager.Start();

            // Starting/Online status, CPU/RAM and crash auto-restart
            ServerMonitor.Start();

            // Discord bot (only connects if turned on in Settings)
            _ = DiscordBot.StartAsync();

            // Players / RAM / CPU history for the charts (desktop and phone)
            WebPanel.StartHistory();

            // Phone web app (only listens if turned on in Settings)
            WebPanel.Start();

            // Live rates for servers that use them (local only, separate from the phone app)
            DynamicConfigServer.StartIfNeeded();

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
            DynamicConfigServer.Stop();
            TrayIcon.Dispose();
        }
    }
}
