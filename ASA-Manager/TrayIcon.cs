using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using Forms = System.Windows.Forms;

namespace ARKServerCreationTool
{
    internal enum NotifyKind { Info, Warning, Error }

    /// <summary>
    /// Icon next to the clock so ASCT can keep running (daily restarts, crash restarts, Discord bot)
    /// while its windows are closed. The icon gets a coloured dot for server status, its menu has
    /// quick actions for each server, and it shows Windows notifications.
    /// </summary>
    internal static class TrayIcon
    {
        private static Forms.NotifyIcon? icon;
        private static Icon? baseIcon;
        private static IntPtr currentIconHandle = IntPtr.Zero;
        private static string currentStatus = "";
        private static bool tipShown;

        /// <summary>Set when the user really wants to quit, so closing the main window doesn't just hide it.</summary>
        public static bool ExitRequested { get; private set; }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        public static void Create()
        {
            if (icon != null) return;

            try
            {
                baseIcon = AppIcon.LoadDrawingIcon();
                if (baseIcon == null && Environment.ProcessPath != null) baseIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            }
            catch (Exception)
            {
            }

            var menu = new Forms.ContextMenuStrip();
            menu.Opening += (s, e) => BuildMenu(menu);
            BuildMenu(menu);

            icon = new Forms.NotifyIcon
            {
                Icon = baseIcon ?? SystemIcons.Application,
                Text = "ASCT+",
                ContextMenuStrip = menu,
                Visible = true
            };
            icon.DoubleClick += (s, e) => ShowMainWindow();
            icon.BalloonTipClicked += (s, e) => ShowMainWindow();

            ServerMonitor.Checked += UpdateStatus;
        }

        // ---------------- Menu ----------------

        private static void BuildMenu(Forms.ContextMenuStrip menu)
        {
            menu.Items.Clear();

            var open = new Forms.ToolStripMenuItem("Open ASCT", null, (s, e) => ShowMainWindow()) { Font = new Font(Forms.SystemInformation.MenuFont, System.Drawing.FontStyle.Bold) };
            menu.Items.Add(open);
            menu.Items.Add("Activity", null, (s, e) => Application.Current.Dispatcher.Invoke(ActivityWindow.ShowWindow));
            menu.Items.Add(new Forms.ToolStripSeparator());

            var config = ASCTGlobalConfig.Instance;
            if (config != null)
            {
                foreach (ASCTServerConfig server in config.Servers.ToList())
                {
                    int id = server.ID;
                    string players = server.PlayersText;
                    string label = $"{server.Name} — {server.IsRunningToString}{(players != "—" ? $" ({players})" : "")}";

                    var item = new Forms.ToolStripMenuItem(label) { Image = StatusDot(server.Attention.Length > 0 ? "Attention" : server.StatusKind, 12) };
                    bool running = server.IsRunning;
                    bool busy = ScheduledRestartManager.IsRestartInProgress(id) || server.ProcessManager.IsLocked;

                    item.DropDownItems.Add("Open", null, (s, e) => OnUi(() => ASCTTools.FindOrCreateServerWindow(id)));
                    item.DropDownItems.Add(new Forms.ToolStripSeparator());
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem("Start", null, (s, e) => OnUi(() => ServerActions.Start(Find(id)!))) { Enabled = !running && !busy });
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem("Stop (saves first)", null, (s, e) => OnUi(async () => await ServerActions.StopAsync(Find(id)!))) { Enabled = running && !busy });
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem("Restart with warning", null, (s, e) => OnUi(() => ServerActions.RestartWithWarning(Find(id)!))) { Enabled = running && !busy });
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem("Save World", null, (s, e) => OnUi(async () => await ServerActions.SaveWorldAsync(Find(id)!))) { Enabled = running });
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem("Back Up Now", null, (s, e) => OnUi(async () => await ServerActions.BackupAsync(Find(id)!))) { Enabled = !busy });

                    menu.Items.Add(item);
                }

                if (config.Servers.Count > 0) menu.Items.Add(new Forms.ToolStripSeparator());
            }

            string updateLabel = AppUpdater.Available != null
                ? $"Update ASCT+ to {AppUpdater.Pretty(AppUpdater.Available.Version)}"
                : $"Check for ASCT+ updates ({AppUpdater.CurrentVersionText})";
            menu.Items.Add(updateLabel, null, (s, e) => OnUi(async () => await AppUpdater.CheckAndPromptAsync()));
            menu.Items.Add(new Forms.ToolStripSeparator());

            menu.Items.Add("Exit ASCT", null, (s, e) => RequestExit());
        }

        private static ASCTServerConfig? Find(int id) => ASCTGlobalConfig.Instance.Servers.FirstOrDefault(s => s.ID == id);

        private static void OnUi(Action action) => Application.Current.Dispatcher.BeginInvoke(action);

        // ---------------- Status icon ----------------

        /// <summary>Recolours the tray icon and updates its tooltip (called by the server monitor every few seconds).</summary>
        private static void UpdateStatus()
        {
            if (icon == null || ASCTGlobalConfig.Instance == null) return;

            var servers = ASCTGlobalConfig.Instance.Servers;
            int online = servers.Count(s => s.StatusKind == "Online");
            int starting = servers.Count(s => s.StatusKind == "Starting");
            int stopped = servers.Count - online - starting;

            bool attention = servers.Any(s => s.Attention.Length > 0);
            string status = attention ? "Attention" : starting > 0 ? "Starting" : online > 0 ? "Online" : "Stopped";

            string tooltip = $"ASCT · {online} online" + (starting > 0 ? $" · {starting} starting" : "") + (stopped > 0 ? $" · {stopped} stopped" : "");
            icon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;

            string look = status + ASCTGlobalConfig.Instance.AccentColor;   // redraw when the theme colour changes too
            if (look == currentStatus) return;
            currentStatus = look;

            try
            {
                using var bitmap = new Bitmap(32, 32);
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    Icon source = baseIcon ?? SystemIcons.Application;
                    using (Icon sized = new Icon(source, 32, 32))
                    {
                        g.DrawIcon(sized, new Rectangle(0, 0, 32, 32));
                    }

                    using Bitmap dot = StatusDot(status, 15);
                    g.DrawImage(dot, 17, 17, 15, 15);
                }

                IntPtr handle = bitmap.GetHicon();
                icon.Icon = Icon.FromHandle(handle);

                if (currentIconHandle != IntPtr.Zero) DestroyIcon(currentIconHandle);
                currentIconHandle = handle;
            }
            catch (Exception)
            {
                // Keep the plain icon if drawing fails
            }
        }

        private static Color Accent() => ColorTranslator.FromHtml(
            ThemeManager.Accents.TryGetValue(ASCTGlobalConfig.Instance?.AccentColor ?? "Blue", out string[]? a) ? a[0] : ThemeManager.Accents["Blue"][0]);

        private static Bitmap StatusDot(string status, int size)
        {
            Color color = status switch
            {
                "Attention" => Color.FromArgb(255, 210, 63),   // crashed, or an update is available
                "Online" => Accent(),
                "Starting" => Color.FromArgb(150, Accent()),
                _ => Color.FromArgb(148, 163, 184)
            };

            var bitmap = new Bitmap(size, size);
            using Graphics g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = new SolidBrush(Color.White)) g.FillEllipse(outline, 0, 0, size - 1, size - 1);
            using (var fill = new SolidBrush(color)) g.FillEllipse(fill, 2, 2, size - 5, size - 5);
            return bitmap;
        }

        // ---------------- Windows / notifications ----------------

        public static void ShowMainWindow()
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                ServerList list = Application.Current.Windows.OfType<ServerList>().FirstOrDefault() ?? new ServerList();
                list.Show();
                if (list.WindowState == WindowState.Minimized) list.WindowState = WindowState.Normal;
                list.Activate();
            });
        }

        /// <summary>
        /// Shows a Windows notification. With onlyIfHidden, it's skipped while you're looking at ASCT.
        /// </summary>
        public static void Notify(string title, string message, NotifyKind kind, bool onlyIfHidden = false)
        {
            if (ASCTGlobalConfig.Instance?.ShowNotifications == false) return;

            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (icon == null) return;
                if (onlyIfHidden && Application.Current.Windows.OfType<Window>().Any(w => w.IsActive)) return;

                Forms.ToolTipIcon tipIcon = kind switch
                {
                    NotifyKind.Error => Forms.ToolTipIcon.Error,
                    NotifyKind.Warning => Forms.ToolTipIcon.Warning,
                    _ => Forms.ToolTipIcon.Info
                };

                icon.ShowBalloonTip(5000, title, message.Length > 250 ? message.Substring(0, 250) + "…" : message, tipIcon);
            }));
        }

        /// <summary>Shows a one-time balloon the first time ASCT is hidden to the tray.</summary>
        public static void ShowHiddenTip()
        {
            if (icon == null || tipShown) return;
            tipShown = true;

            icon.ShowBalloonTip(4000, "ASCT is still running",
                "Your servers, daily restarts and the Discord bot keep running. Double-click this icon to open ASCT, or right-click for quick actions.",
                Forms.ToolTipIcon.Info);
        }

        /// <summary>Asks for confirmation if servers are running, then quits ASCT. Returns false if the user cancelled.</summary>
        public static bool RequestExit()
        {
            int running = ASCTGlobalConfig.Instance?.Servers.Count(s => s.IsRunning) ?? 0;

            if (running > 0)
            {
                MessageBoxResult answer = MessageBox.Show(
                    $"{running} server(s) are still running. They will keep running, but daily restarts, crash restarts and the Discord bot stop until you open ASCT again.\n\nExit ASCT?",
                    "Exit ASCT", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

                if (answer != MessageBoxResult.Yes) return false;
            }

            ExitRequested = true;
            Dispose();
            Application.Current.Shutdown();
            return true;
        }

        /// <summary>Quits straight away (no questions) so the updater can replace the files. Servers keep running.</summary>
        public static void ExitForUpdate()
        {
            ExitRequested = true;
            Dispose();
            Application.Current.Shutdown();
        }

        public static void Dispose()
        {
            ServerMonitor.Checked -= UpdateStatus;

            if (icon != null)
            {
                icon.Visible = false;
                icon.Dispose();
                icon = null;
            }

            if (currentIconHandle != IntPtr.Zero)
            {
                DestroyIcon(currentIconHandle);
                currentIconHandle = IntPtr.Zero;
            }
        }
    }
}
