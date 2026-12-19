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
            public int TestBuild;          // > 0 for a test build from the test folder
            public bool IsLocal;           // DownloadUrl is a zip on this PC (test builds)
        }

        // ---------- Test builds ----------
        // A test PC gets builds from a folder instead of GitHub. The test build's zip contains test-channel.txt
        // (one line: the folder to watch), so only test installs use it. Public releases never include it.
        public const string TestChannelFileName = "test-channel.txt";

        /// <summary>The folders test builds come from (test-channel.txt, one per line, %VARS% allowed), or null on a normal install.</summary>
        public static string[]? TestFolders
        {
            get
            {
                try
                {
                    string file = Path.Combine(AppContext.BaseDirectory, TestChannelFileName);
                    if (!File.Exists(file)) return null;
                    string[] folders = File.ReadAllLines(file).Select(l => Environment.ExpandEnvironmentVariables(l.Trim()))
                                           .Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();
                    return folders.Length == 0 ? null : folders;
                }
                catch (Exception) { return null; }
            }
        }

        public static string? TestFolder => TestFolders is string[] f ? string.Join(" or ", f) : null;

        public static bool IsTestInstall => TestFolder != null;

        /// <summary>The test build number of this copy (from "0.9.3-test.4"), or 0.</summary>
        public static int CurrentTestBuild
        {
            get
            {
                string? info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var m = info == null ? null : System.Text.RegularExpressions.Regex.Match(info, @"test\.(\d+)");
                return m != null && m.Success ? int.Parse(m.Groups[1].Value) : 0;
            }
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
        public static string CurrentVersionText => Pretty(CurrentVersion) + (CurrentTestBuild > 0 ? $" test {CurrentTestBuild}" : "");

        public static string Pretty(ReleaseInfo r) => Pretty(r.Version) + (r.TestBuild > 0 ? $" test {r.TestBuild}" : "");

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
            if (TestFolders is string[] testFolders)
            {
                try { return Available = CheckTestFolders(testFolders); }
                finally { IsChecking = false; Raise(); }
            }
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

        private static readonly System.Text.RegularExpressions.Regex TestZipName =
            new System.Text.RegularExpressions.Regex(@"^ASCTPlus-(\d+\.\d+\.\d+)-test\.(\d+)\.zip$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>Finds the newest ASCTPlus-0.9.3-test.4.zip in the test folders.</summary>
        private static ReleaseInfo? CheckTestFolders(string[] folders)
        {
            try
            {
                ReleaseInfo? best = null;
                foreach (string folder in folders.Where(Directory.Exists))
                {
                    foreach (string zip in Directory.GetFiles(folder, "ASCTPlus-*-test.*.zip"))
                    {
                        var m = TestZipName.Match(Path.GetFileName(zip));
                        if (!m.Success || !Version.TryParse(m.Groups[1].Value, out Version? v)) continue;
                        int build = int.Parse(m.Groups[2].Value);
                        if (best == null || v > best.Version || (v == best.Version && build > best.TestBuild))
                            best = new ReleaseInfo { Version = v, TestBuild = build, Tag = $"v{v} test {build}", DownloadUrl = zip, IsLocal = true };
                    }
                }
                LastError = null;
                if (best == null) return null;
                bool newer = best.Version > CurrentVersion || (best.Version == CurrentVersion && best.TestBuild > CurrentTestBuild);
                if (!newer) return null;

                try
                {
                    using ZipArchive archive = ZipFile.OpenRead(best.DownloadUrl);
                    ZipArchiveEntry? notes = archive.Entries.FirstOrDefault(e => e.Name.Equals("TEST-NOTES.txt", StringComparison.OrdinalIgnoreCase));
                    if (notes != null) { using var r = new StreamReader(notes.Open()); best.Notes = r.ReadToEnd().Trim(); }
                }
                catch (Exception) { } // still copying in, or not a zip yet: notes are optional
                return best;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return null;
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
                MessageBox.Show((IsTestInstall ? "Couldn't read the test builds folder.\n\n" : "Couldn't reach GitHub to check for updates.\n\n") + LastError, "ASCT+ Update",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (release == null)
            {
                MessageBox.Show(IsTestInstall ? $"You have the newest test build ({CurrentVersionText})." : $"You have the latest ASCT+ ({CurrentVersionText}).", "ASCT+ Update",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string notes = string.IsNullOrWhiteSpace(release.Notes) ? "" : $"What's new:\n{Shorten(release.Notes, 900)}\n\n";

            MessageBoxResult answer = MessageBox.Show(
                (release.IsLocal ? $"Test build {Pretty(release)} is ready. You have {CurrentVersionText}.\n\n{notes}"
                                 : $"ASCT+ {Pretty(release.Version)} is available. You have {CurrentVersionText}.\n\n{notes}") +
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
                // A fresh folder for every update, so a leftover one that's still in use can never block it
                CleanOldUpdateFolders();
                string work = Path.Combine(Path.GetTempPath(), "ASCTPlus_Update_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                string zipPath = Path.Combine(work, AssetName);
                string staged = Path.Combine(work, "files");

                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(staged);

                if (release.IsLocal)
                {
                    await Task.Run(() => File.Copy(release.DownloadUrl, zipPath, true));
                }
                else
                {
                    using HttpResponseMessage response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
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

                ActivityLog.Write("ASCT+", $"Updating ASCT+ from {CurrentVersionText} to {Pretty(release)}");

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

        /// <summary>Deletes update folders left from earlier updates. Ones that are still in use are skipped.</summary>
        private static void CleanOldUpdateFolders()
        {
            try
            {
                foreach (string dir in Directory.GetDirectories(Path.GetTempPath(), "ASCTPlus_Update*"))
                {
                    try { Directory.Delete(dir, true); } catch (Exception) { } // in use: try again next time
                }
            }
            catch (Exception) { }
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
rem Start ASCT+ from its own folder, not from this temp folder (which would keep it locked)
cd /d ""{target}""
start """" /D ""{target}"" ""{exePath}""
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
