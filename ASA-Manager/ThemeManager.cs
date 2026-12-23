using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Switches between the light and dark colour palettes. All windows use DynamicResource brushes,
    /// so swapping the brushes in the application resources recolours everything immediately.
    /// </summary>
    internal static class ThemeManager
    {
        public static bool IsDark { get; private set; }

        private static readonly Dictionary<string, string> Light = new Dictionary<string, string>
        {
            ["WindowBrush"] = "#E6E4E0",
            ["SurfaceBrush"] = "#FBFAF8",
            ["BorderBrush"] = "#E3E0DA",
            ["TextBrush"] = "#0C0C0C",
            ["MutedTextBrush"] = "#6B6964",
            ["HoverBrush"] = "#F0EDE8",
            ["PressedBrush"] = "#E7E3DD",
            ["AccentBrush"] = "#2563EB",
            ["AccentHoverBrush"] = "#1D4ED8",
            ["AccentPressedBrush"] = "#1E40AF",
            ["AccentSoftBrush"] = "#DBEAFE",
            ["WarningBrush"] = "#8F6A00",
            ["DangerBrush"] = "#C9302C",
            ["DangerHoverBrush"] = "#A92622",
            ["SubtleTextBrush"] = "#A3A09A",
            ["HeaderBrush"] = "#F3F1ED",
            ["GridLineBrush"] = "#EEEBE6",
            ["AltRowBrush"] = "#F7F5F2",
            ["BorderHoverBrush"] = "#CFCAC2",
            ["DisabledBrush"] = "#EFECE7",
            ["ConsoleBrush"] = "#1A1917",
            ["ConsoleTextBrush"] = "#EDE9E3",
            ["Surface2Brush"] = "#EFECE7",
            ["BarBrush"] = "#E2DCD2",
            ["TrackOffBrush"] = "#CFCBC4",
            ["WarningSoftBrush"] = "#FBEFB8",
            ["DangerSoftBrush"] = "#F8DEDB",
            ["DangerTextBrush"] = "#A82124",
            ["MenuBrush"] = "#FFFFFF",
            ["SelectedPillBrush"] = "#FFFFFF",
            ["ScrollThumbBrush"] = "#33000000",
            ["OverlayBrush"] = "#66000000",
        };

        private static readonly Dictionary<string, string> Dark = new Dictionary<string, string>
        {
            ["WindowBrush"] = "#0F0E0D",
            ["SurfaceBrush"] = "#1A1917",
            ["BorderBrush"] = "#2C2A26",
            ["TextBrush"] = "#F3F0EB",
            ["MutedTextBrush"] = "#A9A59D",
            ["HoverBrush"] = "#262421",
            ["PressedBrush"] = "#2E2C28",
            ["AccentBrush"] = "#3B82F6",
            ["AccentHoverBrush"] = "#2563EB",
            ["AccentPressedBrush"] = "#1D4ED8",
            ["AccentSoftBrush"] = "#1E3A5F",
            ["WarningBrush"] = "#FFD23F",
            ["DangerBrush"] = "#E5534B",
            ["DangerHoverBrush"] = "#C9302C",
            ["SubtleTextBrush"] = "#8F8B84",
            ["HeaderBrush"] = "#1F1E1B",
            ["GridLineBrush"] = "#2A2825",
            ["AltRowBrush"] = "#1D1C1A",
            ["BorderHoverBrush"] = "#44413B",
            ["DisabledBrush"] = "#1A1917",
            ["ConsoleBrush"] = "#0B0A09",
            ["ConsoleTextBrush"] = "#EDE9E3",
            ["Surface2Brush"] = "#262421",
            ["BarBrush"] = "#34302B",
            ["TrackOffBrush"] = "#3E3B37",
            ["WarningSoftBrush"] = "#38311A",
            ["DangerSoftBrush"] = "#3A2220",
            ["DangerTextBrush"] = "#FF8D88",
            ["MenuBrush"] = "#24221F",
            ["SelectedPillBrush"] = "#3A3733",
            ["ScrollThumbBrush"] = "#40FFFFFF",
            ["OverlayBrush"] = "#88000000",
        };

        private static bool classHandlerRegistered;

        /// <summary>Accent colours: normal, hover, pressed, soft (light theme), soft (dark theme).</summary>
        public static readonly Dictionary<string, string[]> Accents = new Dictionary<string, string[]>
        {
            ["Amber"] = new[] { "#D48E1F", "#BD7C14", "#A06810", "#F7E6C4", "#4A3A1E" },
            ["Blue"] = new[] { "#2563EB", "#1D4ED8", "#1E40AF", "#DBEAFE", "#1E3A5F" },
            ["Purple"] = new[] { "#7C3AED", "#6D28D9", "#5B21B6", "#EDE9FE", "#3B2A63" },
            ["Teal"] = new[] { "#0D9488", "#0F766E", "#115E59", "#CCFBF1", "#134E4A" },
            ["Green"] = new[] { "#16A34A", "#15803D", "#166534", "#DCFCE7", "#14532D" },
            ["Orange"] = new[] { "#EA580C", "#C2410C", "#9A3412", "#FFEDD5", "#5C2E12" },
            ["Red"] = new[] { "#E5383B", "#C92A2D", "#A82124", "#FBE0DF", "#4F1D1D" },
            ["Pink"] = new[] { "#DB2777", "#BE185D", "#9D174D", "#FCE7F3", "#5B1E3D" },
        };

        public static void Apply(bool dark) => Apply(dark, ASCTGlobalConfig.Instance?.AccentColor ?? "Blue");

        public static void Apply(bool dark, string accent)
        {
            IsDark = dark;
            ResourceDictionary resources = Application.Current.Resources;

            var colors = new Dictionary<string, string>(dark ? Dark : Light);
            if (Accents.TryGetValue(accent ?? "Blue", out string[]? a))
            {
                colors["AccentBrush"] = a[0];
                colors["AccentHoverBrush"] = a[1];
                colors["AccentPressedBrush"] = a[2];
                colors["AccentSoftBrush"] = dark ? a[4] : a[3];
                // Text in the accent colour: lighter on dark backgrounds, deeper on light ones, so it stays readable
                colors["AccentTextBrush"] = dark ? Mix(a[0], "#FFFFFF", 0.38) : a[2];
            }
            else
            {
                colors["AccentTextBrush"] = colors["AccentBrush"];
            }

            // "All good" uses the chosen theme colour; yellow (Warning) is kept for crashes, problems and updates
            colors["SuccessBrush"] = colors["AccentTextBrush"];
            colors["SuccessSoftBrush"] = colors["AccentSoftBrush"];
            // Dots are small, so their yellow can be brighter than the yellow used for text on a light background
            colors["AttentionBrush"] = dark ? colors["WarningBrush"] : "#E3B100";

            foreach (var pair in colors)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
                brush.Freeze();
                resources[pair.Key] = brush;
            }

            if (!classHandlerRegistered)
            {
                // Give every window that opens from now on a matching title bar
                EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => ApplyTitleBar((Window)s)));
                classHandlerRegistered = true;
            }

            foreach (Window window in Application.Current.Windows)
            {
                ApplyTitleBar(window);
            }
        }

        /// <summary>Blends two #RRGGBB colours; amount 0 = first, 1 = second.</summary>
        private static string Mix(string from, string to, double amount)
        {
            Color a = (Color)ColorConverter.ConvertFromString(from);
            Color b = (Color)ColorConverter.ConvertFromString(to);
            byte Blend(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
            return $"#{Blend(a.R, b.R):X2}{Blend(a.G, b.G):X2}{Blend(a.B, b.B):X2}";
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private static void ApplyTitleBar(Window window)
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;

                int useDark = IsDark ? 1 : 0;
                // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1+ / Windows 11), 19 on older builds
                if (DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, 19, ref useDark, sizeof(int));
                }
            }
            catch (Exception)
            {
                // Older Windows, title bar just stays light
            }
        }
    }
}
