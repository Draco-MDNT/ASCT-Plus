using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ARKServerCreationTool
{
    /// <summary>The list down the left of a long page (Game Settings, Setup): click a section to jump to it, and it shows where you are.</summary>
    internal class SectionNav : StackPanel
    {
        private readonly ScrollViewer scroll;
        private readonly List<(string title, FrameworkElement section, Button button)> items = new List<(string, FrameworkElement, Button)>();

        // The last sections can't always reach the top of the page, so a clicked one stays marked until you scroll away
        private FrameworkElement? clicked;
        private double clickedOffset;
        private bool arrived;

        public SectionNav(ScrollViewer scroll)
        {
            this.scroll = scroll;
            Width = 168;
            Margin = new Thickness(0, 0, 16, 0);
            VerticalAlignment = VerticalAlignment.Top;
            scroll.ScrollChanged += (s, e) => ShowWhere();
        }

        public void SetSections(IEnumerable<(string title, FrameworkElement section)> sections)
        {
            Children.Clear();
            items.Clear();
            foreach (var (title, section) in sections)
            {
                var button = new Button { Content = title };
                button.SetResourceReference(StyleProperty, "SectionNavButton");
                button.Click += (s, e) => GoTo(section);
                items.Add((title, section, button));
                Children.Add(button);
            }
            UpdateVisible();
            ShowWhere();
        }

        /// <summary>Hides entries whose section is hidden (e.g. while searching).</summary>
        public void UpdateVisible()
        {
            foreach (var (_, section, button) in items) button.Visibility = section.Visibility == Visibility.Collapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        public bool GoTo(string title)
        {
            FrameworkElement? section = items.FirstOrDefault(i => i.title.StartsWith(title, StringComparison.OrdinalIgnoreCase)).section;
            if (section == null) return false;
            // The page may only just have been opened: wait until it has a size
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => GoTo(section)));
            return true;
        }

        private void GoTo(FrameworkElement section)
        {
            if (Top(section) is not double top) return;
            clicked = section;
            arrived = false;
            clickedOffset = Math.Min(Math.Max(0, top), scroll.ScrollableHeight);
            scroll.ScrollToVerticalOffset(top);
            ShowWhere();
        }

        private double? Top(FrameworkElement section)
        {
            if (scroll.Content is not UIElement content || !section.IsVisible) return null;
            try { return section.TranslatePoint(new Point(0, 0), content).Y; } catch (InvalidOperationException) { return null; }
        }

        private void ShowWhere()
        {
            if (clicked != null && !clicked.IsVisible) clicked = null;
            if (clicked != null && Math.Abs(scroll.VerticalOffset - clickedOffset) > 2)
            {
                // Still on its way there right after the click, so only let go once it has arrived and moved on
                if (arrived) { clicked = null; }
            }
            else if (clicked != null) arrived = true;

            Button? current = null;
            bool atEnd = scroll.ScrollableHeight > 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 1;
            foreach (var (_, section, button) in items)
            {
                if (Top(section) is not double top) continue;
                if (current == null || top <= scroll.VerticalOffset + 40 || (atEnd && top < scroll.VerticalOffset + scroll.ViewportHeight / 2)) current = button;
            }
            if (clicked != null) current = items.FirstOrDefault(i => i.section == clicked).button ?? current;
            foreach (var (_, _, button) in items) button.Tag = button == current ? "active" : null;
        }
    }
}
