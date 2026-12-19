using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Replaces Windows' built-in message boxes with ones that match ASCT's look (and dark mode).
    /// Because this class lives in the ARKServerCreationTool namespace, every existing
    /// MessageBox.Show(...) call in the app uses it automatically. Same signatures and results as
    /// System.Windows.MessageBox, and safe to call from any thread.
    /// </summary>
    internal static class MessageBox
    {
        public static MessageBoxResult Show(string text) =>
            Show(text, "ASCT", MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.None);

        public static MessageBoxResult Show(string text, string caption) =>
            Show(text, caption, MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.None);

        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button) =>
            Show(text, caption, button, MessageBoxImage.None, MessageBoxResult.None);

        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon) =>
            Show(text, caption, button, icon, MessageBoxResult.None);

        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult)
        {
            Application? app = Application.Current;
            if (app == null)
            {
                return System.Windows.MessageBox.Show(text, caption, button, icon, defaultResult);
            }

            if (!app.Dispatcher.CheckAccess())
            {
                return app.Dispatcher.Invoke(() => Show(text, caption, button, icon, defaultResult));
            }

            try
            {
                var dialog = new DialogWindow(text, string.IsNullOrWhiteSpace(caption) ? "ASCT" : caption, button, icon, defaultResult);
                dialog.ShowDialog();
                return dialog.Result;
            }
            catch (Exception)
            {
                // If anything goes wrong showing our dialog, fall back to the Windows one
                return System.Windows.MessageBox.Show(text, caption, button, icon, defaultResult);
            }
        }
    }

    internal static class DontShowAgainDialog
    {
        /// <summary>
        /// Shows an ASCT-style message with a "Don't show this again" checkbox under the text.
        /// Returns which button was clicked and whether the box was ticked. Call from the UI thread.
        /// </summary>
        public static (MessageBoxResult result, bool dontShowAgain) Show(string text, string caption, MessageBoxButton button,
            MessageBoxImage icon, MessageBoxResult defaultResult = MessageBoxResult.None, string checkboxText = "Don't show this again")
        {
            Application? app = Application.Current;
            if (app != null && !app.Dispatcher.CheckAccess())
            {
                return app.Dispatcher.Invoke(() => Show(text, caption, button, icon, defaultResult, checkboxText));
            }

            try
            {
                var dialog = new DialogWindow(text, string.IsNullOrWhiteSpace(caption) ? "ASCT" : caption, button, icon, defaultResult, checkboxText);
                dialog.ShowDialog();
                return (dialog.Result, dialog.CheckboxChecked);
            }
            catch (Exception)
            {
                // Windows' own message box has no checkbox, so it will just ask again next time
                return (System.Windows.MessageBox.Show(text, caption, button, icon, defaultResult), false);
            }
        }
    }

    internal class DialogWindow : Window
    {
        public MessageBoxResult Result { get; private set; }

        /// <summary>Whether the optional checkbox (e.g. "Don't show this again") was ticked.</summary>
        public bool CheckboxChecked { get; private set; }

        public DialogWindow(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult defaultResult,
                            string? checkboxText = null)
        {
            Title = caption;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false;
            FontSize = 13;

            Window? owner = Application.Current.Windows.OfType<Window>()
                .FirstOrDefault(w => w != this && w.IsVisible && w.IsActive && w is not DialogWindow);
            if (owner != null)
            {
                Owner = owner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                // e.g. a question from the tray icon while all windows are hidden
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                Topmost = true;
                ShowInTaskbar = true;
            }

            // What we return if the dialog is closed without clicking a button
            Result = buttons switch
            {
                MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
                MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
                MessageBoxButton.YesNo => MessageBoxResult.No,
                _ => MessageBoxResult.OK
            };

            if (defaultResult == MessageBoxResult.None)
            {
                defaultResult = buttons switch
                {
                    MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel => MessageBoxResult.Yes,
                    _ => MessageBoxResult.OK
                };
            }

            // ---- Card ----
            var card = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(22, 18, 22, 16),
                Margin = new Thickness(18),
                MinWidth = 360,
                MaxWidth = 560,
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Opacity = 0.28, Color = Colors.Black }
            };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- Icon ----
            (string glyph, string brushKey)? iconInfo = icon switch
            {
                MessageBoxImage.Warning => ("!", "WarningBrush"),
                MessageBoxImage.Error => ("✕", "DangerBrush"),
                MessageBoxImage.Question => ("?", "AccentBrush"),
                MessageBoxImage.Information => ("i", "AccentBrush"),
                _ => null
            };

            if (iconInfo.HasValue)
            {
                var circle = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 2, 14, 0), VerticalAlignment = VerticalAlignment.Top };
                circle.SetResourceReference(Border.BackgroundProperty, iconInfo.Value.brushKey);
                circle.Child = new TextBlock
                {
                    Text = iconInfo.Value.glyph,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 17,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                layout.Children.Add(circle);
            }

            // ---- Text ----
            var textPanel = new StackPanel();
            Grid.SetColumn(textPanel, 1);

            var title = new TextBlock { Text = caption, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            textPanel.Children.Add(title);

            var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 460, LineHeight = 19 };
            message.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            textPanel.Children.Add(message);

            if (!string.IsNullOrEmpty(checkboxText))
            {
                var checkbox = new CheckBox { Content = checkboxText, Margin = new Thickness(0, 14, 0, 0) };
                checkbox.Checked += (s, e) => CheckboxChecked = true;
                checkbox.Unchecked += (s, e) => CheckboxChecked = false;
                textPanel.Children.Add(checkbox);
            }

            layout.Children.Add(textPanel);

            // ---- Buttons ----
            var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            Grid.SetRow(buttonRow, 1);
            Grid.SetColumnSpan(buttonRow, 2);

            MessageBoxResult[] choices = buttons switch
            {
                MessageBoxButton.OKCancel => new[] { MessageBoxResult.OK, MessageBoxResult.Cancel },
                MessageBoxButton.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
                MessageBoxButton.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
                _ => new[] { MessageBoxResult.OK }
            };

            Button? focusButton = null;
            foreach (MessageBoxResult choice in choices)
            {
                bool isDefault = choice == defaultResult;
                var button = new Button
                {
                    Content = choice.ToString(),
                    MinWidth = 90,
                    Height = 34,
                    Margin = new Thickness(8, 0, 0, 0),
                    IsDefault = isDefault,
                    IsCancel = choice == MessageBoxResult.Cancel || (choice == MessageBoxResult.No && buttons == MessageBoxButton.YesNo)
                               || (choice == MessageBoxResult.OK && buttons == MessageBoxButton.OK)
                };
                if (isDefault)
                {
                    button.Style = (Style)FindResource("AccentButton");
                    focusButton = button;
                }

                MessageBoxResult captured = choice;
                button.Click += (s, e) =>
                {
                    Result = captured;
                    Close();
                };
                buttonRow.Children.Add(button);
            }

            layout.Children.Add(buttonRow);
            card.Child = layout;
            Content = card;

            Loaded += (s, e) => focusButton?.Focus();
        }
    }
}
