using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Remembers where each kind of window was and how big it was, and adds keyboard shortcuts
    /// (Ctrl+S save world, Ctrl+B back up, Ctrl+L log, Ctrl+G game settings, F5 refresh...).
    /// </summary>
    internal static class WindowMemory
    {
        private static bool registered;

        public static void Init()
        {
            if (registered) return;
            registered = true;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        }

        private static void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is not Window window || window is DialogWindow) return;
            if (window.Tag as string == "asct-remembered") return; // Loaded can fire again
            window.Tag = "asct-remembered";

            Restore(window);
            window.Closing += (s, args) => Save(window);
        }

        private static string PlacementKey(Window window) => window.GetType().Name;

        private static void Restore(Window window)
        {
            try
            {
                var config = ASCTGlobalConfig.Instance;
                if (config == null || !config.WindowPlacements.TryGetValue(PlacementKey(window), out string? saved)) return;

                double[] parts = saved.Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
                if (parts.Length != 4) return;

                double left = parts[0], top = parts[1], width = parts[2], height = parts[3];

                // Only restore if it would still be on a screen (monitors can change)
                Rect screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                       SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (!screen.IntersectsWith(new Rect(left + 40, top + 10, Math.Max(80, width - 80), 40))) return;

                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = left;
                window.Top = top;

                if (window.ResizeMode == ResizeMode.CanResize || window.ResizeMode == ResizeMode.CanResizeWithGrip)
                {
                    if (window.SizeToContent == SizeToContent.Manual || window.SizeToContent == SizeToContent.Height)
                    {
                        window.Width = Math.Max(window.MinWidth, width);
                    }
                    if (window.SizeToContent == SizeToContent.Manual)
                    {
                        window.Height = Math.Max(window.MinHeight, height);
                    }
                }
            }
            catch (Exception)
            {
                // Bad saved value, just use the default position
            }
        }

        private static void Save(Window window)
        {
            try
            {
                var config = ASCTGlobalConfig.Instance;
                if (config == null || window.WindowState != WindowState.Normal) return;

                config.WindowPlacements[PlacementKey(window)] = string.Join(",",
                    new[] { window.Left, window.Top, window.ActualWidth, window.ActualHeight }.Select(v => v.ToString("0", CultureInfo.InvariantCulture)));
                config.Save();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>True for a plain key press with the given modifiers, ignoring typing in text boxes for unmodified keys.</summary>
        public static bool IsShortcut(KeyEventArgs e, Key key, ModifierKeys modifiers)
        {
            Key pressed = e.Key == Key.System ? e.SystemKey : e.Key;
            return pressed == key && Keyboard.Modifiers == modifiers;
        }
    }
}
