using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Updates game files without any pop-ups, for use by the scheduled restart.
    /// DepotDownloader only downloads files that changed, so if there's no update it finishes quickly.
    /// </summary>
    internal static class ServerUpdater
    {
        public static async Task<int> UpdateServerFilesAsync(ASCTServerConfig server, bool validate, Action<string> log)
        {
            var config = ASCTGlobalConfig.Instance;
            string depotDownloaderExePath = Path.Combine(config.depotDownloaderFolder, config.depotDownloaderExe);

            // A folder Windows can't create (e.g. a "*" from the server name) would make DepotDownloader fail
            if (!Directory.Exists(server.GameDirectory) && PathSafety.CheckFolderPath(server.GameDirectory) is string pathProblem)
            {
                log($"ERROR: Can't install \"{server.Name}\": {pathProblem} Change the install folder in Configure, then try again.");
                return -1;
            }

            if (!File.Exists(depotDownloaderExePath))
            {
                await DownloadDepotDownloaderAsync(log);
            }

            log($"Checking for updates for \"{server.Name}\"...");

            int exitCode = await RunDepotDownloaderAsync(depotDownloaderExePath, server, validate);

            if (exitCode == 0)
            {
                log("Game files are up to date.");
            }
            else
            {
                log($"WARNING: DepotDownloader exited with code {exitCode}. Trying again with a fresh copy of DepotDownloader...");

                await DownloadDepotDownloaderAsync(log);
                exitCode = await RunDepotDownloaderAsync(depotDownloaderExePath, server, validate);

                log(exitCode == 0
                    ? "Game files are up to date."
                    : $"WARNING: Update failed again (exit code {exitCode}). The server will start on its current version.");
            }

            return exitCode;
        }

        private static async Task<int> RunDepotDownloaderAsync(string exePath, ASCTServerConfig server, bool validate)
        {
            var config = ASCTGlobalConfig.Instance;

            using Process updateProcess = new Process();
            updateProcess.StartInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"-app {config.serverAppID} -dir \"{server.GameDirectory}\" {(validate ? "-validate" : string.Empty)}",
                CreateNoWindow = false,
                UseShellExecute = false
            };

            updateProcess.Start();
            await updateProcess.WaitForExitAsync();

            return updateProcess.ExitCode;
        }

        private static async Task DownloadDepotDownloaderAsync(Action<string> log)
        {
            var config = ASCTGlobalConfig.Instance;

            log("Downloading DepotDownloader...");

            if (Directory.Exists(config.depotDownloaderFolder))
            {
                Directory.Delete(config.depotDownloaderFolder, true);
            }
            Directory.CreateDirectory(config.depotDownloaderFolder);

            string zipFilePath = Path.Combine(config.depotDownloaderFolder, "DepotDownloader.zip");

            using (var http = new HttpClient())
            {
                byte[] zip = await http.GetByteArrayAsync(config.depotDownloaderURL);
                await File.WriteAllBytesAsync(zipFilePath, zip);
            }

            ZipFile.ExtractToDirectory(zipFilePath, config.depotDownloaderFolder);
        }
    }
}
