using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
//using System.Windows.Forms;
using System.IO.Compression;
using System.Diagnostics;
using System.Printing;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Interaction logic for Window1.xaml
    /// </summary>
    public partial class UpdaterWindow : Window
    {
        private ASCTGlobalConfig config => ASCTGlobalConfig.Instance;

        List<UpdatableServerListEntry> updatableServers = new List<UpdatableServerListEntry>();

        public UpdaterWindow(HashSet<int> preselectServerIDs = null, bool startImmediately = false)
        {
            InitializeComponent();

            UpdateUI(preselectServerIDs);

            // Keep the Version / Updates columns current (they change while servers update)
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (s, e) =>
            {
                if (dg_updatableServers.IsVisible) dg_updatableServers.Items.Refresh();
                btn_runUpdate.IsEnabled = !IsUpdating && dg_updatableServers.SelectedItems.Count > 0;
            };
            timer.Start();

            if (startImmediately)
            {
                Loaded += (s, e) => StartUpdate();
            }
        }

        /// <summary>Re-reads the server list (used when the Updater page is shown).</summary>
        public void Refresh() => UpdateUI();

        /// <summary>Selects just these servers, without starting.</summary>
        public void Preselect(HashSet<int> serverIDs)
        {
            dg_updatableServers.SelectedItems.Clear();
            foreach (UpdatableServerListEntry entry in dg_updatableServers.Items)
            {
                if (serverIDs.Contains(entry.targetServerID)) dg_updatableServers.SelectedItems.Add(entry);
            }
            UpdateButtons();
        }

        public static bool UpdateRunning => IsUpdating;

        /// <summary>Selects the given servers and starts updating them (used by "Update All Servers").</summary>
        public void SelectAndStartUpdate(HashSet<int> serverIDs)
        {
            if (IsUpdating) return;

            dg_updatableServers.SelectedItems.Clear();
            foreach (UpdatableServerListEntry entry in dg_updatableServers.Items)
            {
                if (serverIDs.Contains(entry.targetServerID)) dg_updatableServers.SelectedItems.Add(entry);
            }

            StartUpdate();
        }

        private void StartUpdate()
        {
            if (!IsUpdating && dg_updatableServers.SelectedItems.Count > 0)
            {
                btn_runUpdate_Click(this, new RoutedEventArgs());
            }
        }

        private void btn_selectAll_Click(object sender, RoutedEventArgs e)
        {
            dg_updatableServers.SelectAll();
            dg_updatableServers.Focus();
        }

        private void Window_Activated(object sender, EventArgs e)
        {
            UpdateUI();
        }

        private void UpdateUI(HashSet<int> preselectServerIDs = null)
        {
            RefreshUpdateableServerList(preselectServerIDs);

            UpdateButtons();
        }

        private void UpdateButtons()
        {
            btn_runUpdate.IsEnabled = !IsUpdating && dg_updatableServers.SelectedItems.Count > 0;
            txt_updateConsole.Text = updateLog;
            chk_validate.IsChecked = config.validateUpdates;
        }

        private static bool IsUpdating => updateTask != null && updateTask.Status is TaskStatus.Running or TaskStatus.WaitingToRun;

        private void RefreshUpdateableServerList(HashSet<int> preselectServerIDs = null)
        {
            if (dg_updatableServers.SelectedItems != null)
            {
                if (preselectServerIDs == null)
                {
                    preselectServerIDs = new HashSet<int>();
                }
                for (int i = 0; i < dg_updatableServers.SelectedItems.Count; i++)
                {
                    preselectServerIDs.Add(((UpdatableServerListEntry)dg_updatableServers.SelectedItems[i]).targetServerID);
                }
            }

            updatableServers.Clear();

            foreach (ASCTServerConfig item in config.Servers)
            {
                updatableServers.Add(new UpdatableServerListEntry(item.ID));
            }

            dg_updatableServers.ItemsSource = updatableServers;

            if (preselectServerIDs != null)
            {

                for (int i = 0; i < dg_updatableServers.Items.Count; i++)
                {
                    if (preselectServerIDs.Contains(((UpdatableServerListEntry)dg_updatableServers.Items[i]).targetServerID))
                    {
                        dg_updatableServers.SelectedItems.Add(dg_updatableServers.Items[i]);
                    }
                }
            }
            dg_updatableServers.Items.Refresh();

            if (dg_updatableServers.IsEnabled)
            {
                dg_updatableServers.Focus();
            }
        }

        /// <summary>New servers made while an update was running; each is installed when that one is done.</summary>
        private static readonly Queue<int> installNext = new Queue<int>();

        /// <summary>Installs this server as soon as the update that's running has finished. UI thread only.</summary>
        public static void InstallNext(int serverID)
        {
            installNext.Enqueue(serverID);
            ServerVersionInfo.SetLiveStatus(serverID, "Waiting to install");
        }

        private static Task updateTask = null;
        private static string updateLog = string.Empty;

        private async void btn_runUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (config.validateUpdates != chk_validate.IsChecked.Value)
            {
                config.validateUpdates = chk_validate.IsChecked.Value;
                config.Save();
            }

            if (updateTask == null || updateTask.Status is not TaskStatus.Running or TaskStatus.WaitingToRun)
            {
                HashSet<int> serverIDsToUpdate = dg_updatableServers.SelectedItems.Cast<UpdatableServerListEntry>().Select(s => s.targetServerID).ToHashSet();
                
                updateTask = Task.Factory.StartNew(() => { UpdateButtonTask(serverIDsToUpdate); });

                btn_runUpdate.IsEnabled = false;
            }
        }

        private void UpdateButtonTask(HashSet<int> serverIDsToUpdate)
        {
            try
            {
                UpdateMultipleServers(serverIDsToUpdate);

            }
            catch (Exception e)
            {
                WriteToUpdateOutput(e.ToString());
            }
            finally
            {
                Dispatcher.Invoke(() =>
                {
                    btn_runUpdate.IsEnabled = true;

                    var next = installNext.Where(id => config.Servers.Any(s => s.ID == id)).ToHashSet();
                    installNext.Clear();
                    if (next.Count > 0)
                    {
                        updateTask = Task.Factory.StartNew(() => { UpdateButtonTask(next); });
                        btn_runUpdate.IsEnabled = false;
                    }
                });
            }
        }

        private void UpdateMultipleServers(HashSet<int> serverIDsToUpdate)
        {
            if (serverIDsToUpdate == null)
            {
                throw new ArgumentNullException();
            }

            WriteToUpdateOutput($"Updating {serverIDsToUpdate.Count} servers");
            foreach (int id in serverIDsToUpdate) ServerVersionInfo.SetLiveStatus(id, "Waiting to update");
            int i = 0;
            int erroredUpdates = 0;
            foreach (int serverID in serverIDsToUpdate)
            {
                i++;
                WriteToUpdateOutput($"Updating server {i} of {serverIDsToUpdate.Count}");
                int updaterExitCode;
                try
                {
                    updaterExitCode = UpdateSingleServer(serverID);
                }
                finally
                {
                    ServerVersionInfo.SetLiveStatus(serverID, null);
                }

                if (updaterExitCode != 0)
                {
                    erroredUpdates++;
                }
            }

            WriteToUpdateOutput($"Finished updating servers");
            if (erroredUpdates > 0)
            {
                WriteToUpdateOutput("Some servers may have failed to update. Please check the above log.");
            }
        }

        private int UpdateSingleServer(int targetServerID)
        {
            string depotDownloaderExePath = Path.Combine(config.depotDownloaderFolder, config.depotDownloaderExe);
            if (!File.Exists(depotDownloaderExePath))
            {
                MessageBoxResult boxResult = MessageBox.Show("DepotDownloader has not yet been downloaded. This tool is required to perform updates. \n Would you like to download it to continue with the update?", "Unable to locate DepotDownloader", MessageBoxButton.YesNo);

                if (boxResult == MessageBoxResult.Yes)
                {
                    DownloadAndExtractDepotDownloader();
                }
            }

            ASCTServerConfig targetServer = config.Servers.Where(s => s.ID == targetServerID).FirstOrDefault();

            WriteToUpdateOutput($"Updating: \"{targetServer.Name}\" in {targetServer.GameDirectory} ");

            // A folder Windows can't create (e.g. a "*" from the server name) would make DepotDownloader fail
            if (!Directory.Exists(targetServer.GameDirectory) && PathSafety.CheckFolderPath(targetServer.GameDirectory) is string pathProblem)
            {
                WriteToUpdateOutput($"ERROR: Can't install this server: {pathProblem} Change the install folder in Setup, then try again.");
                ActivityLog.Write(targetServer.Name, $"ERROR: Can't install: {pathProblem}");
                return -1;
            }

            bool serverWasRunning = targetServer.IsRunning;

            int serverLockId = targetServer.ProcessManager.LockServer("Update in progress");

            if (serverWasRunning)
            {
                // Save the world and shut down cleanly instead of just killing the server
                WriteToUpdateOutput($"Saving world and stopping server...");
                ServerVersionInfo.SetLiveStatus(targetServerID, "Saving and stopping");
                targetServer.ProcessManager.GracefulStopAsync(WriteToUpdateOutput).GetAwaiter().GetResult();
            }

            ServerVersionInfo.SetLiveStatus(targetServerID, "Backing up");
            try
            {
                BackupManager.CreateBackup(targetServer, "before-update", WriteToUpdateOutput);
            }
            catch (Exception ex)
            {
                WriteToUpdateOutput($"Backup skipped: {ex.Message}");
            }

            Process updateProcess = new Process();
            updateProcess.StartInfo = new ProcessStartInfo
            {
                FileName = depotDownloaderExePath,
                Arguments = $"-app {config.serverAppID} -dir \"{targetServer.GameDirectory}\" {(config.validateUpdates ? "-validate" : string.Empty)}",
                RedirectStandardOutput = false,
                CreateNoWindow = false,
                UseShellExecute = false
            };

            ServerVersionInfo.SetLiveStatus(targetServerID, "Downloading update");
            ActivityLog.Write(targetServer.Name, "Updating: downloading the latest server files");
            updateProcess.Start();
            updateProcess.WaitForExit();

            if (updateProcess.ExitCode != 0)
            {
                WriteToUpdateOutput($"Update may have failed, exit code: {updateProcess.ExitCode}");

                MessageBoxResult boxResult = MessageBox.Show("DepotDownloader exited with an error code. Updating it may resolve this. Would you like to update it and try to update again?", "Updater exited with an error", MessageBoxButton.YesNo);

                if (boxResult == MessageBoxResult.Yes)
                {
                    DownloadAndExtractDepotDownloader();

                    UpdateSingleServer(targetServerID);
                }
            }

            targetServer.ProcessManager.UnlockServer(serverLockId);

            if (serverWasRunning)
            {
                WriteToUpdateOutput($"Starting server...");
                ServerVersionInfo.SetLiveStatus(targetServerID, "Starting");
                targetServer.ProcessManager.Start();
                WriteToUpdateOutput($"Started server.");
            }

            return updateProcess.ExitCode;
        }

        private void DownloadAndExtractDepotDownloader()
        {
            WriteToUpdateOutput("Downloading DepotDownloader");

            if (Directory.Exists(config.depotDownloaderFolder))
            {
                Directory.Delete(config.depotDownloaderFolder, true);
            }

            Directory.CreateDirectory(config.depotDownloaderFolder);

            string zipFilePath = Path.Combine(config.depotDownloaderFolder, "DepotDownloader.zip");
            using (WebClient wc = new WebClient())
            {
                wc.DownloadFile(config.depotDownloaderURL, zipFilePath);
            }
            WriteToUpdateOutput("Extracting DepotDownloader");
            ZipFile.ExtractToDirectory(zipFilePath, config.depotDownloaderFolder);
        }

        private void WriteToUpdateOutput(string message)
        {
            Dispatcher.Invoke(() =>
            {
                updateLog += message + Environment.NewLine;

                txt_updateConsole.Text = updateLog;
                ConsoleScrollViewer.ScrollToBottom();
            });
        }

        private void dg_updatableServers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateButtons();
        }
    }

    class UpdatableServerListEntry
    {
        public UpdatableServerListEntry(int serverID)
        {
            targetServerID = serverID;
        }

        private ASCTServerConfig targetServer
        {
            get
            {
                return ASCTGlobalConfig.Instance.Servers.Where(s => s.ID == targetServerID).DefaultIfEmpty(null).FirstOrDefault();
            }
        }

        public int targetServerID { get; private set; }

        public string serverName => targetServer.Name;
        public string serverCluster => targetServer.ClusterKey;
        public string serverRunning => targetServer.IsRunningToString;
        public string updateStatus => targetServer.UpdateStatusText;
    }
}

