using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Newtonsoft.Json.Linq;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Updates ASCT+ itself from the GitHub releases of Draco-MDNT/ASCT-Plus.
    ///
    /// Publishing an update:
    ///   1. Raise &lt;Version&gt; in "ARK Server Creation Tool.csproj" (e.g. 0.9.0 -> 0.9.1)
    ///   2. Run MAKE-RELEASE.bat, which builds and makes ASCTPlus.zip
    ///   3. On GitHub make a new release tagged with that version (e.g. v0.9.1) and attach ASCTPlus.zip
    ///
    /// Installing never touches settings, servers, saves, backups or logs: it only copies the files
    /// that are in the zip over the app's own files, and it skips the files listed in KeepFiles/KeepFolders.
    /// ARK servers keep running while ASCT+ restarts.
    /// </summary>
    public static class AppUpdater
    {
        public const string RepoOwner = "Draco-MDNT";
        public const string RepoName = "ASCT-Plus";
        public const string AssetName = "ASCTPlus.zip";
        public static string RepoUrl => $"https://github.com/{RepoOwner}/{RepoName}";

        // Never overwritten by an update, even if a release zip contains them by mistake
        private static readonly string[] KeepFiles = { ASCTGlobalConfig.configName, "ASCT_RestartLog.txt", "*.log" };
        private static readonly string[] KeepFolders = { "InstalledServers", "ASCT-Backups", "DepotDownloader", "Logs" };

        public class ReleaseInfo
        {
            public Version Version = new Version(0, 0);
            public string Tag = "";
            public string Notes = "";
            public string DownloadUrl = "";
        }

        /// <summary>The newest release found by the last check, if it's newer than this copy.</summary>
        public static ReleaseInfo? Available { get; private set; }

        /// <summary>Error text from the last check, or null.</summary>
        public static string? LastError { get; private set; }

        public static bool IsChecking { get; private set; }
        public static bool IsInstalling { get; private set; }

        /// <summary>Raised on the UI thread whenever the check or install state changes.</summary>
        public static event Action? StateChanged;

        public static Version CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 9);
                return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
            }
        }

        /// <summary>"v0.9" or "v0.9.1".</summary>
        public static string CurrentVersionText => Pretty(CurrentVersion);

        public static string Pretty(Version v) => "v" + (v.Build > 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : $"{v.Major}.{v.Minor}");

        private static readonly HttpClient http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ASCTPlus-Updater"); // GitHub requires a User-Agent
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        /// <summary>Checks once shortly after start, then every 6 hours, without bothering anyone.</summary>
        public static void StartBackgroundChecks()
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            timer.Tick += async (s, e) => await CheckAsync();
            timer.Start();

            _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(_ =>
                Application.Current?.Dispatcher.BeginInvoke(new Action(async () => await CheckAsync())));
        }

        /// <summary>Asks GitHub for the latest release. Returns it if it's newer than this copy.</summary>
        public static async Task<ReleaseInfo?> CheckAsync()
        {
            if (IsChecking || IsInstalling) return Available;

            IsChecking = true;
            Raise();
            try
            {
                string json = await http.GetStringAsync($"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest");
                JObject release = JObject.Parse(json);

                string tag = (string?)release["tag_name"] ?? "";
                string notes = (string?)release["body"] ?? "";
                string? url = release["assets"]?
                    .FirstOrDefault(a => string.Equals((string?)a["name"], AssetName, StringComparison.OrdinalIgnoreCase))?
                    ["browser_download_url"]?.ToString();

                LastError = null;

                if (!Version.TryParse(tag.TrimStart('v', 'V'), out Version? latest) || url == null)
                {
                    Available = null;
                    return null;
                }

                latest = new Version(latest.Major, latest.Minor, Math.Max(latest.Build, 0));
                Available = latest > CurrentVersion
                    ? new ReleaseInfo { Version = latest, Tag = tag, Notes = notes.Trim(), DownloadUrl = url }
                    : null;

                return Available;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // No releases published yet
                LastError = null;
                Available = null;
                return null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return Available;
            }
            finally
            {
                IsChecking = false;
                Raise();
            }
        }

        /// <summary>
        /// What the Update button does: checks, shows what's new, and installs if the user agrees.
        /// </summary>
        public static async Task CheckAndPromptAsync()
        {
            ReleaseInfo? release = await CheckAsync();

            if (LastError != null && release == null)
            {
                MessageBox.Show($"Couldn't reach GitHub to check for updates.\n\n{LastError}", "ASCT+ Update",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (release == null)
            {
                MessageBox.Show($"You have the latest ASCT+ ({CurrentVersionText}).", "ASCT+ Update",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string notes = string.IsNullOrWhiteSpace(release.Notes) ? "" : $"What's new:\n{Shorten(release.Notes, 900)}\n\n";

            MessageBoxResult answer = MessageBox.Show(
                $"ASCT+ {Pretty(release.Version)} is available. You have {CurrentVersionText}.\n\n{notes}" +
                "Update now? ASCT+ will close for a few seconds and open again.\n" +
                "Your ARK servers keep running, and your settings, saves and backups are not touched.",
                "ASCT+ Update", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);

            if (answer == MessageBoxResult.Yes)
            {
                await InstallAsync(release);
            }
        }

        /// <summary>Downloads the release, then hands over to a small script that swaps the files and reopens ASCT+.</summary>
        public static async Task InstallAsync(ReleaseInfo release)
        {
            if (IsInstalling) return;

            IsInstalling = true;
            Raise();

            try
            {
                string appDir = AppContext.BaseDirectory.TrimEnd('\\');
                string exePath = Environment.ProcessPath ?? Path.Combine(appDir, "ARK Server Creation Tool.exe");
                string work = Path.Combine(Path.GetTempPath(), "ASCTPlus_Update");
                string zipPath = Path.Combine(work, AssetName);
                string staged = Path.Combine(work, "files");

                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(staged);

                using (HttpResponseMessage response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    await using FileStream file = File.Create(zipPath);
                    await response.Content.CopyToAsync(file);
                }

                ZipFile.ExtractToDirectory(zipPath, staged);

                // If the zip has everything inside one folder, use that folder
                string[] topDirs = Directory.GetDirectories(staged);
                if (topDirs.Length == 1 && Directory.GetFiles(staged).Length == 0) staged = topDirs[0];

                if (!File.Exists(Path.Combine(staged, Path.GetFileName(exePath))))
                {
                    throw new InvalidOperationException($"The download doesn't contain {Path.GetFileName(exePath)}, so nothing was changed.");
                }

                ActivityLog.Write("ASCT+", $"Updating ASCT+ from {CurrentVersionText} to {Pretty(release.Version)}");

                string script = Path.Combine(work, "update.bat");
                File.WriteAllText(script, BuildScript(staged, appDir, exePath, Environment.ProcessId), Encoding.Default);

                Process.Start(new ProcessStartInfo
                {
                    FileName = script,
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Minimized,
                    WorkingDirectory = work
                });

                TrayIcon.ExitForUpdate();
            }
            catch (Exception ex)
            {
                IsInstalling = false;
                Raise();
                MessageBox.Show($"The update couldn't be installed. ASCT+ was not changed.\n\n{ex.Message}", "ASCT+ Update",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static string BuildScript(string source, string target, string exePath, int pid)
        {
            string xf = string.Join(" ", KeepFiles.Select(f => $"\"{f}\""));
            string xd = string.Join(" ", KeepFolders.Select(d => $"\"{d}\""));

            // Waits for this ASCT+ to close, copies the new files over (never deletes anything), reopens ASCT+.
            // robocopy exit codes below 8 mean success.
            return $@"@echo off
title Updating ASCT+...
echo Updating ASCT+, please wait...
:wait
tasklist /FI ""PID eq {pid}"" 2>nul | find ""{pid}"" >nul
if not errorlevel 1 (
    timeout /t 1 /nobreak >nul
    goto wait
)
robocopy ""{source}"" ""{target}"" /E /R:5 /W:1 /NFL /NDL /NJH /NJS /NP /XF {xf} /XD {xd}
if errorlevel 8 (
    echo.
    echo The update could not copy all files. Close anything using the ASCT+ folder and try again.
    pause
)
start """" ""{exePath}""
exit
";
        }

        private static string Shorten(string text, int max) => text.Length <= max ? text : text.Substring(0, max).TrimEnd() + "…";

        private static void Raise()
        {
            if (Application.Current == null) return;
            if (Application.Current.Dispatcher.CheckAccess()) StateChanged?.Invoke();
            else Application.Current.Dispatcher.BeginInvoke(new Action(() => StateChanged?.Invoke()));
        }
    }
}
