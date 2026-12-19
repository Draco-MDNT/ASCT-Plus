using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ARKServerCreationTool
{
    public static class ASCTTools
    {
        public static void FindOrCreateWindow<T>() where T : Window, new()
        {
            T desiredWindow = null;

            desiredWindow = Application.Current.Windows.OfType<T>().FirstOrDefault();

            if (desiredWindow != null)
            {
                desiredWindow.Activate();
            }
            else
            {
                desiredWindow = new T();
                desiredWindow.Show();
            }
        }

        public static void FindAndUpdateListWindow()
        {
            var windows = Application.Current.Windows.OfType<ServerList>().ToArray();

            for (int i = 0; i < windows.Length; i++)
            {
                windows[i].UpdateList();
            }
        }

        /// <summary>Shows the main window with this server's page open (optionally on a tab: overview, players, configure, settings, mods, backups, log).</summary>
        public static void FindOrCreateServerWindow(int serverID, string? tab = null)
        {
            TrayIcon.ShowMainWindow();
            Application.Current.Windows.OfType<ServerList>().FirstOrDefault()?.ShowServer(serverID, tab);
        }

        /// <summary>Opens a server's Configure tab (or, for a new server, the configuration window), optionally on one of its tabs (e.g. "Live Rates").</summary>
        public static void FindOrCreateServerConfigWindow(int? serverID, string? tab = null)
        {
            // An existing server is configured on its page's Configure tab; only a new server gets the window
            if (serverID != null)
            {
                FindOrCreateServerWindow(serverID.Value, tab == null ? "configure" : "configure:" + tab);
                return;
            }

            ServerConfigurationWindow? desiredWindow = Application.Current.Windows.OfType<ServerConfigurationWindow>().Where(w => w.targetServerID == serverID).FirstOrDefault();

            if (desiredWindow != null)
            {
                desiredWindow.Activate();
            }
            else
            {
                desiredWindow = new ServerConfigurationWindow(serverID);
                desiredWindow.Show();
            }

            if (tab != null) desiredWindow.SelectTab(tab);
        }

        // The Updater is a page inside the main window now
        public static void FindOrCreateServerUpdaterWindow(int serverID) => ServerList.OpenPage("updater", new HashSet<int> { serverID });

        public static void FindOrCreateServerUpdaterWindow() => ServerList.OpenPage("updater");

        /// <summary>Opens the Updater page and immediately updates the given servers.</summary>
        public static void UpdateServersNow(HashSet<int> serverIDs) => ServerList.OpenPage("updater", serverIDs, startUpdate: true);

        /// <summary>Starts updating servers without bringing ASCT to the front (used by the phone app and Discord).</summary>
        public static void UpdateServersQuietly(HashSet<int> serverIDs) => ServerList.StartUpdateQuietly(serverIDs);

        public static void OpenLogWindow(int serverID) => FindOrCreateServerWindow(serverID, "log");

        public static void OpenGameSettingsWindow(int serverID) => FindOrCreateServerWindow(serverID, "settings");

        public enum RunButtonStatus
        {
            Unknown, Run, Stop
        }
    }
}
