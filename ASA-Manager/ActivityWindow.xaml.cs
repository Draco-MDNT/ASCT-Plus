using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Readable history of what happened to the servers (from ASCT_RestartLog.txt), refreshed live.
    /// </summary>
    public partial class ActivityWindow : Window
    {
        private const string AllServers = "All servers";

        private readonly DispatcherTimer timer;
        private List<ActivityLog.Entry> entries = new List<ActivityLog.Entry>();
        private long lastLength = -1;
        private bool loading = true;

        public static void ShowWindow()
        {
            // Activity is a page inside the main window now
            ServerList.OpenPage("activity");
        }

        public ActivityWindow()
        {
            InitializeComponent();

            cmbo_server.Items.Add(AllServers);
            foreach (ASCTServerConfig server in ASCTGlobalConfig.Instance.Servers)
            {
                cmbo_server.Items.Add(server.Name);
            }
            cmbo_server.SelectedIndex = 0;
            loading = false;

            Reload();

            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += (s, e) => Reload();
            timer.Start();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            timer.Stop();
        }

        private void Reload()
        {
            long length = ActivityLog.FileLength();
            if (length == lastLength) return;
            lastLength = length;

            entries = ActivityLog.Read();

            // Add any server names found in the log (e.g. deleted servers)
            foreach (string name in entries.Select(e => e.Server).Distinct())
            {
                if (!cmbo_server.Items.Contains(name)) cmbo_server.Items.Add(name);
            }

            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (loading) return;

            string server = cmbo_server.SelectedItem as string ?? AllServers;
            string search = txt_search.Text.Trim();
            bool problemsOnly = chk_problemsOnly.IsChecked == true;

            IEnumerable<ActivityLog.Entry> visible = entries;
            if (server != AllServers) visible = visible.Where(e => e.Server == server);
            if (search.Length > 0) visible = visible.Where(e => e.Message.Contains(search, StringComparison.OrdinalIgnoreCase));
            if (problemsOnly) visible = visible.Where(e => e.Kind == "Error" || e.Kind == "Warning");

            dg_activity.ItemsSource = visible.ToList();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            ApplyFilter();
        }

        private void btn_openFile_Click(object sender, RoutedEventArgs e)
        {
            string path = Path.GetFullPath(ActivityLog.FileName);
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else
            {
                MessageBox.Show("Nothing has been logged yet.", "Activity");
            }
        }
    }
}
