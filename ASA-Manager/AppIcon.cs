using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ARKServerCreationTool
{
    /// <summary>
    /// The app's icon (taskbar, title bars, tray). ASCT ships with its own icon (Assets\ASCT.ico).
    /// To use a different one, put a file named custom-icon.ico next to the ASCT exe and restart ASCT.
    /// </summary>
    internal static class AppIcon
    {
        public static string CustomIconPath => Path.Combine(AppContext.BaseDirectory, "custom-icon.ico");

        private static readonly Uri BuiltInIconUri = new Uri("pack://application:,,,/Assets/ASCT.ico", UriKind.Absolute);

        private static ImageSource? windowIcon;
        private static bool registered;

        /// <summary>Gives every window the app icon (the custom one if present).</summary>
        public static void Init()
        {
            try
            {
                windowIcon = File.Exists(CustomIconPath)
                    ? BitmapFrame.Create(new Uri(CustomIconPath, UriKind.Absolute), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                    : BitmapFrame.Create(BuiltInIconUri);
            }
            catch (Exception)
            {
                windowIcon = null; // fall back to the exe's own icon
            }

            if (windowIcon == null || registered) return;
            registered = true;

            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is Window w && w.Icon == null) w.Icon = windowIcon;
            }));
        }

        /// <summary>The icon as a System.Drawing.Icon for the tray.</summary>
        public static System.Drawing.Icon? LoadDrawingIcon()
        {
            try
            {
                if (File.Exists(CustomIconPath)) return new System.Drawing.Icon(CustomIconPath);

                var resource = Application.GetResourceStream(BuiltInIconUri);
                if (resource != null)
                {
                    using Stream stream = resource.Stream;
                    return new System.Drawing.Icon(stream);
                }
            }
            catch (Exception)
            {
            }
            return null;
        }
    }
}
