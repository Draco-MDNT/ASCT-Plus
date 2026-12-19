using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Runs as soon as the app's code loads (before App.xaml), so even a crash while the window is being
    /// built is written to ASCTPlus-crash.txt next to the exe.
    /// </summary>
    internal static class StartupDiagnostics
    {
        [ModuleInitializer]
        internal static void Init()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, a) => App.WriteCrashReport("unhandled", a.ExceptionObject as Exception);
            if (AppUpdater.IsTestInstall) Note("started");
        }

        /// <summary>Test installs only: a one-line trail of start-up steps in ASCTPlus-startup.txt.</summary>
        internal static void Note(string step)
        {
            try
            {
                if (!File.Exists(Path.Combine(AppContext.BaseDirectory, AppUpdater.TestChannelFileName))) return;
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "ASCTPlus-startup.txt"), $"{DateTime.Now:HH:mm:ss.fff}  {step}\r\n");
            }
            catch (Exception) { }
        }
    }
}
