using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Shows the server's ShooterGame.log live, like "tail -f", with a simple filter.
    /// </summary>
    public partial class LogView : UserControl
    {
        private const int MaxLines = 5000;
        private const long InitialReadBytes = 300 * 1024;

        public int ServerID { get; }

        private readonly DispatcherTimer timer;
        private readonly List<string> lines = new List<string>();
        private long position = 0;
        private string partialLine = string.Empty;
        private bool errorsOnly = false;

        private ASCTServerConfig? Server => ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == ServerID);

        private string LogPath => Path.Combine(Server?.GameDirectory ?? string.Empty, @"ShooterGame\Saved\Logs\ShooterGame.log");

        public LogView(int serverID)
        {
            InitializeComponent();
            ServerID = serverID;

            lbl_title.Text = "Server Log";
            lbl_path.Text = LogPath;

            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => ReadNewText();
        }

        // Only follow the log while this tab is on screen
        private void View_Loaded(object sender, RoutedEventArgs e)
        {
            ReadNewText();
            timer.Start();
        }

        private void View_Unloaded(object sender, RoutedEventArgs e)
        {
            timer.Stop();
        }

        private void ReadNewText()
        {
            try
            {
                if (!File.Exists(LogPath))
                {
                    if (lines.Count == 0) txt_log.Text = "No log yet. It appears once the server has been started.";
                    return;
                }

                using var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

                // The server starts a new log each time it starts
                if (fs.Length < position)
                {
                    position = 0;
                    partialLine = string.Empty;
                    lines.Clear();
                    lines.Add("──────── New log (server restarted) ────────");
                }

                if (position == 0 && fs.Length > InitialReadBytes)
                {
                    position = fs.Length - InitialReadBytes; // only show the end of a big log
                }

                if (fs.Length == position) return;

                fs.Seek(position, SeekOrigin.Begin);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                string newText = reader.ReadToEnd();
                position = fs.Length;

                string[] newLines = (partialLine + newText).Split('\n');
                partialLine = newLines[^1]; // last piece may be an unfinished line

                foreach (string line in newLines.Take(newLines.Length - 1))
                {
                    lines.Add(line.TrimEnd('\r'));
                }

                if (lines.Count > MaxLines) lines.RemoveRange(0, lines.Count - MaxLines);

                Render();
            }
            catch (IOException)
            {
                // Log busy for a moment, try again next tick
            }
        }

        private void Render()
        {
            string filter = txt_filter.Text.Trim();
            IEnumerable<string> visible = lines;

            if (errorsOnly)
            {
                visible = visible.Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase)
                                          || l.Contains("warning", StringComparison.OrdinalIgnoreCase)
                                          || l.Contains("fatal", StringComparison.OrdinalIgnoreCase)
                                          || l.Contains("failed", StringComparison.OrdinalIgnoreCase));
            }

            if (filter.Length > 0)
            {
                visible = visible.Where(l => l.Contains(filter, StringComparison.OrdinalIgnoreCase));
            }

            txt_log.Text = string.Join(Environment.NewLine, visible);

            if (chk_autoScroll.IsChecked == true)
            {
                txt_log.ScrollToEnd();
            }
        }

        private void txt_filter_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) Render();
        }

        private void btn_errorsOnly_Click(object sender, RoutedEventArgs e)
        {
            errorsOnly = !errorsOnly;
            btn_errorsOnly.Content = errorsOnly ? "Show Everything" : "Errors & Warnings";
            Render();
        }

        private void btn_clear_Click(object sender, RoutedEventArgs e)
        {
            lines.Clear();
            Render();
        }

        private void btn_openNotepad_Click(object sender, RoutedEventArgs e)
        {
            if (File.Exists(LogPath))
            {
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{LogPath}\"") { UseShellExecute = true });
            }
        }

        private void btn_openLogFolder_Click(object sender, RoutedEventArgs e)
        {
            string? folder = Path.GetDirectoryName(LogPath);
            if (folder != null && Directory.Exists(folder))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
        }
    }
}
