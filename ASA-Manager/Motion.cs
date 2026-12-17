using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Smooth, Apple-style motion for ASCT: windows and pages fade in while gliding up a little,
    /// tab contents slide in, and the dashboard cards ripple in one after another.
    /// Turned off by the "Smooth animations" setting, or by Windows' own "Animation effects" setting.
    /// </summary>
    internal static class Motion
    {
        private static bool registered;

        // Curves close to the ones macOS and iOS use: quick start, long soft landing
        private static readonly IEasingFunction Glide = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        private static readonly IEasingFunction Settle = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 };

        // Only ASCT's own "Animations" setting decides. (Windows' animation setting is usually off over
        // Remote Desktop, which used to switch every animation off.)
        public static bool Enabled => ASCTGlobalConfig.Instance?.Animations ?? true;

        public static void Init()
        {
            if (registered) return;
            registered = true;

            // Every window glides in when it opens
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is Window w && ReferenceEquals(e.OriginalSource, w) && w.Content is UIElement content)
                {
                    AnimateIn(content, fromY: 10, scaleFrom: 0.985, ms: 420);
                }
            }));

            // Tab contents slide in when you switch tabs, and the tab's pill glides across
            EventManager.RegisterClassHandler(typeof(TabControl), Selector.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) =>
            {
                if (s is not TabControl tabs || !ReferenceEquals(e.OriginalSource, tabs) || !tabs.IsLoaded) return;
                tabs.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    GlideTabPill(tabs, animate: true);
                    if (tabs.SelectedContent is UIElement page) AnimateIn(page, fromY: 0, fromX: 18, ms: 360);
                }));
            }));

            // Put the pill under the selected tab when a tab strip first appears or changes size
            EventManager.RegisterClassHandler(typeof(TabControl), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is TabControl tabs && ReferenceEquals(e.OriginalSource, tabs))
                {
                    tabs.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => GlideTabPill(tabs, animate: false)));
                }
            }));
            EventManager.RegisterClassHandler(typeof(TabControl), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, e) =>
            {
                if (s is TabControl tabs && ReferenceEquals(e.OriginalSource, tabs)) GlideTabPill(tabs, animate: false);
            }));
        }

        /// <summary>Moves the white pill of a tab strip under the selected tab (sliding, like iOS).</summary>
        public static void GlideTabPill(TabControl tabs, bool animate)
        {
            try
            {
                if (tabs.Template?.FindName("PART_Glide", tabs) is not FrameworkElement pill) return;
                if (tabs.Template.FindName("PART_TabArea", tabs) is not FrameworkElement area) return;
                if (tabs.ItemContainerGenerator.ContainerFromItem(tabs.SelectedItem) is not FrameworkElement tab || !tab.IsVisible)
                {
                    pill.Opacity = 0;
                    return;
                }

                Point at = tab.TranslatePoint(new Point(0, 0), area);
                double width = Math.Max(0, tab.ActualWidth - 2);
                pill.Opacity = 1;
                pill.Height = tab.ActualHeight;
                pill.VerticalAlignment = VerticalAlignment.Top;
                pill.Margin = new Thickness(0, at.Y, 0, 0);
                if (pill.RenderTransform is not TranslateTransform move)
                {
                    move = new TranslateTransform();
                    pill.RenderTransform = move;
                }

                if (animate && Enabled && pill.Width > 0)
                {
                    Duration d = new Duration(TimeSpan.FromMilliseconds(420));
                    move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(at.X, d) { EasingFunction = Glide });
                    pill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(width, d) { EasingFunction = Glide });
                }
                else
                {
                    move.BeginAnimation(TranslateTransform.XProperty, null);
                    pill.BeginAnimation(FrameworkElement.WidthProperty, null);
                    move.X = at.X;
                    pill.Width = width;
                }
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Slides an element to a new vertical position (the sidebar's selection pill).</summary>
        public static void GlideY(FrameworkElement element, double y, double height, bool animate = true)
        {
            if (element.RenderTransform is not TranslateTransform move)
            {
                move = new TranslateTransform();
                element.RenderTransform = move;
            }
            if (animate && Enabled && element.Opacity > 0)
            {
                Duration d = new Duration(TimeSpan.FromMilliseconds(420));
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, d) { EasingFunction = Glide });
                element.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(height, d) { EasingFunction = Glide });
            }
            else
            {
                move.BeginAnimation(TranslateTransform.YProperty, null);
                element.BeginAnimation(FrameworkElement.HeightProperty, null);
                move.Y = y;
                element.Height = height;
            }
        }

        /// <summary>Animates a bar (or anything) to a new height.</summary>
        public static void GrowTo(FrameworkElement element, double height, int delayMs = 0)
        {
            if (!Enabled || double.IsNaN(element.Height))
            {
                element.BeginAnimation(FrameworkElement.HeightProperty, null);
                element.Height = height;
                return;
            }
            var grow = new DoubleAnimation(height, new Duration(TimeSpan.FromMilliseconds(700)))
            {
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = Glide
            };
            element.BeginAnimation(FrameworkElement.HeightProperty, grow);
        }

        /// <summary>Animates a bar's width (progress bars).</summary>
        public static void WidthTo(FrameworkElement element, double width)
        {
            if (!Enabled || double.IsNaN(element.Width))
            {
                element.BeginAnimation(FrameworkElement.WidthProperty, null);
                element.Width = width;
                return;
            }
            element.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(width, new Duration(TimeSpan.FromMilliseconds(600))) { EasingFunction = Glide });
        }

        /// <summary>Fades an element in while it glides into place.</summary>
        public static void AnimateIn(UIElement? element, double fromY = 14, double fromX = 0, double scaleFrom = 1, int ms = 380, int delayMs = 0)
        {
            if (element == null) return;
            if (!Enabled)
            {
                element.Opacity = 1;
                return;
            }

            try
            {
                var translate = new TranslateTransform(fromX, fromY);
                var scale = new ScaleTransform(scaleFrom, scaleFrom);
                var group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(translate);

                // Keep whatever transform the element already had out of the way while animating
                Transform? previous = element.RenderTransform;
                bool hadTransform = previous != null && previous != Transform.Identity;
                if (hadTransform) return; // never fight an element's own transform

                element.RenderTransformOrigin = new Point(0.5, 0.5);
                element.RenderTransform = group;
                element.Opacity = 0;

                TimeSpan begin = TimeSpan.FromMilliseconds(delayMs);
                Duration duration = new Duration(TimeSpan.FromMilliseconds(ms));

                var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(ms * 0.7))) { BeginTime = begin, EasingFunction = Glide };
                var moveX = new DoubleAnimation(fromX, 0, duration) { BeginTime = begin, EasingFunction = Glide };
                var moveY = new DoubleAnimation(fromY, 0, duration) { BeginTime = begin, EasingFunction = Glide };
                var grow = new DoubleAnimation(scaleFrom, 1, duration) { BeginTime = begin, EasingFunction = Settle };

                fade.Completed += (s, e) =>
                {
                    // Hand the element back clean, so nothing stays half-faded
                    element.BeginAnimation(UIElement.OpacityProperty, null);
                    element.Opacity = 1;
                };
                moveY.Completed += (s, e) => element.RenderTransform = Transform.Identity;

                element.BeginAnimation(UIElement.OpacityProperty, fade);
                translate.BeginAnimation(TranslateTransform.XProperty, moveX);
                translate.BeginAnimation(TranslateTransform.YProperty, moveY);
                if (scaleFrom != 1)
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                }
            }
            catch (Exception)
            {
                element.Opacity = 1;
            }
        }

        /// <summary>Ripples the items of a list or card grid in, one after another.</summary>
        public static void Stagger(ItemsControl? items, int stepMs = 40, int maxItems = 24)
        {
            if (items == null || !Enabled) return;

            items.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                for (int i = 0; i < Math.Min(items.Items.Count, maxItems); i++)
                {
                    if (items.ItemContainerGenerator.ContainerFromIndex(i) is UIElement container)
                    {
                        AnimateIn(container, fromY: 16, scaleFrom: 0.97, ms: 460, delayMs: 60 + i * stepMs);
                    }
                }
            }));
        }
    }
}
