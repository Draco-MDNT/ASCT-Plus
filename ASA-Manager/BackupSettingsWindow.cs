using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ARKServerCreationTool
{
    /// <summary>Settings → Backup settings: the same Storage card as on every server's Backups page.</summary>
    internal class BackupSettingsWindow : Window
    {
        public static void ShowSettings()
        {
            var window = new BackupSettingsWindow();
            Window? owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != window && w.IsActive);
            if (owner != null) { window.Owner = owner; window.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            window.ShowDialog();
        }

        private BackupSettingsWindow()
        {
            Title = "ASCT+ - Backup settings";
            Width = 480;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SetResourceReference(BackgroundProperty, "WindowBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            ShowInTaskbar = false;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            var close = new Button { Content = "Done", Width = 110, Height = 34, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Style = (Style)FindResource("AccentButton") };
            close.Click += (s, e) => { close.Focus(); Close(); };   // leaving a box saves it
            Content = new StackPanel
            {
                Margin = new Thickness(20, 16, 20, 18),
                Children =
                {
                    new BackupStorageCard(),
                    CardParts.Hint("Saved as you change it. How often a server is backed up is on that server's Backups page."),
                    close
                }
            };
        }
    }
}
