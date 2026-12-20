using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ARKServerCreationTool
{
    /// <summary>
    /// "Why did it crash?": shows a <see cref="CrashDiagnosis"/> in ASCT+'s style, with what to do and
    /// buttons for the save and log folders.
    /// </summary>
    internal class CrashDiagnosisWindow : Window
    {
        public static void ShowFor(ASCTServerConfig server, CrashDiagnosis diagnosis)
        {
            try
            {
                new CrashDiagnosisWindow(server, diagnosis).ShowDialog();
            }
            catch (Exception)
            {
                MessageBox.Show(diagnosis.ToLongText(server.Name), "Why did it crash?", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private CrashDiagnosisWindow(ASCTServerConfig server, CrashDiagnosis d)
        {
            Title = $"{server.Name}: {d.Title}";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false;
            FontSize = 13;

            Window? owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != this && w.IsVisible && w.IsActive);
            if (owner != null) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else { WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = true; }

            var card = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(24, 20, 24, 18),
                Margin = new Thickness(18),
                Width = 640,
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Opacity = 0.28, Color = Colors.Black }
            };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            var root = new DockPanel();

            // ---- Buttons (bottom) ----
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);

            var copy = MakeButton("Copy", false);
            copy.ToolTip = "Copies all of this, e.g. to ask for help in the ASCT+ Discord";
            copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(d.ToLongText(server.Name)); copy.Content = "Copied ✓"; } catch (Exception) { }
            };
            buttons.Children.Add(copy);

            if (!string.IsNullOrEmpty(d.LogFile) && File.Exists(d.LogFile))
            {
                var logs = MakeButton("Open logs folder", false);
                logs.Click += (s, e) => OpenFolder(d.LogFile, select: true);
                buttons.Children.Add(logs);
            }

            if (d.Cause == "corrupt-save" && Directory.Exists(d.SaveFolder))
            {
                var saves = MakeButton("Open save folder", false);
                saves.Click += (s, e) => OpenFolder(d.SaveFolder, select: false);
                buttons.Children.Add(saves);
            }

            var close = MakeButton("Close", true);
            close.IsCancel = true;
            close.IsDefault = true;
            close.Click += (s, e) => Close();
            buttons.Children.Add(close);
            root.Children.Add(buttons);

            // ---- Content (scrolls if long) ----
            var body = new StackPanel();

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            (string glyph, string brush) = d.Cause switch
            {
                "no-crash" or "online" => ("✓", "SuccessBrush"),
                "stuck-loading" => ("…", "WarningBrush"),
                _ when d.RestartWontHelp => ("✕", "DangerBrush"),
                _ => ("!", "WarningBrush")
            };
            var circle = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
            circle.SetResourceReference(Border.BackgroundProperty, brush);
            circle.Child = new TextBlock { Text = glyph, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(circle, Dock.Left);
            header.Children.Add(circle);

            var titles = new StackPanel();
            titles.Children.Add(Text(server.Name, 12, FontWeights.SemiBold, "MutedTextBrush"));
            titles.Children.Add(Text(d.Title, 18, FontWeights.Bold, "TextBrush"));
            string meta = (d.CrashTime.HasValue ? $"{(d.IsStuckLoading ? "Checked" : "Crashed")} {d.CrashTime.Value:MMM d, h:mm tt} · " : "") + $"How sure: {d.Confidence}";
            titles.Children.Add(Text(meta, 12, FontWeights.Normal, "MutedTextBrush", top: 2));
            header.Children.Add(titles);
            body.Children.Add(header);

            body.Children.Add(Text(d.Summary, 14, FontWeights.Normal, "TextBrush", top: 12, lineHeight: 21));

            if (d.Steps.Count > 0)
            {
                body.Children.Add(Section("What to do"));
                for (int i = 0; i < d.Steps.Count; i++)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                    var number = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
                    number.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                    number.Child = Text((i + 1).ToString(), 12, FontWeights.Bold, "TextBrush");
                    ((TextBlock)number.Child).HorizontalAlignment = HorizontalAlignment.Center;
                    ((TextBlock)number.Child).VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(number, Dock.Left);
                    row.Children.Add(number);
                    var step = Text(d.Steps[i], 13, FontWeights.Normal, "TextBrush", lineHeight: 19);
                    step.Margin = new Thickness(0, 2, 0, 0);
                    row.Children.Add(step);
                    body.Children.Add(row);
                }
            }

            if (d.RecentChanges.Count > 0)
            {
                body.Children.Add(Section("Changed recently (in case it's related)"));
                foreach (string change in d.RecentChanges) body.Children.Add(Text("• " + change, 13, FontWeights.Normal, "TextBrush", lineHeight: 19));
            }

            if (d.Evidence.Count > 0)
            {
                var evidence = new StackPanel();
                foreach (string line in d.Evidence)
                {
                    var t = Text(line, 12, FontWeights.Normal, "MutedTextBrush", lineHeight: 17);
                    t.FontFamily = new FontFamily("Consolas");
                    t.Margin = new Thickness(0, 0, 0, 4);
                    evidence.Children.Add(t);
                }
                if (!string.IsNullOrEmpty(d.CrashReportFile))
                {
                    var t = Text("Crash report: " + Path.GetFileName(d.CrashReportFile), 12, FontWeights.Normal, "MutedTextBrush");
                    t.FontFamily = new FontFamily("Consolas");
                    evidence.Children.Add(t);
                }
                var box = new Border { Padding = new Thickness(12, 10, 12, 8), CornerRadius = new CornerRadius(8), Child = evidence };
                box.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                body.Children.Add(Section("From the logs"));
                body.Children.Add(box);
            }

            var scroll = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 220)
            };
            root.Children.Add(scroll);

            card.Child = root;
            Content = card;
            Loaded += (s, e) => close.Focus();
        }

        private Button MakeButton(string text, bool accent)
        {
            var button = new Button { Content = text, MinWidth = 90, Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0) };
            if (accent) button.Style = (Style)FindResource("AccentButton");
            return button;
        }

        private static TextBlock Text(string text, double size, FontWeight weight, string brush, double top = 0, double lineHeight = double.NaN)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
            if (!double.IsNaN(lineHeight)) t.LineHeight = lineHeight;
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static TextBlock Section(string text)
        {
            var t = Text(text.ToUpperInvariant(), 11, FontWeights.Bold, "MutedTextBrush", top: 18);
            t.Margin = new Thickness(0, 18, 0, 8);
            return t;
        }

        private static void OpenFolder(string path, bool select)
        {
            try
            {
                string args = select ? $"/select,\"{path}\"" : $"\"{path}\"";
                Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
            }
            catch (Exception) { }
        }
    }
}
