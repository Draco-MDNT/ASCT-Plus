using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ARKServerCreationTool
{
    /// <summary>
    /// A simple rounded bar chart. Bars grow up from the bottom the first time, and glide to their
    /// new heights when the numbers change. The last bar is drawn in the accent colour ("now").
    /// </summary>
    public class BarChart : Grid
    {
        private readonly List<Border> bars = new List<Border>();
        private double[] values = Array.Empty<double>();
        private double max = 1;
        private bool grownOnce;
        private int? hovered;

        /// <summary>The bar the mouse is on (null = none), so the page can show that bar's numbers.</summary>
        public event Action<int?>? HoverChanged;
        public int? Hovered => hovered;

        public BarChart()
        {
            Background = Brushes.Transparent;   // so the gaps and the space above a bar count as that bar too
            MouseMove += (s, e) =>
            {
                double width = ActualWidth;
                SetHovered(bars.Count == 0 || width <= 0 ? null : Math.Clamp((int)(e.GetPosition(this).X / width * bars.Count), 0, bars.Count - 1));
            };
            MouseLeave += (s, e) => SetHovered(null);
            SizeChanged += (s, e) => Layout(animate: !grownOnce); // first real size: grow in
            IsVisibleChanged += (s, e) =>
            {
                // Grow again every time the chart comes back on screen
                if (!IsVisible || !Motion.Enabled) return;
                foreach (Border bar in bars) { bar.BeginAnimation(HeightProperty, null); bar.Height = 0; }
                grownOnce = false;
                Layout(animate: true);
            };
        }

        /// <summary>Shows new numbers. max is the value that fills the chart's height.</summary>
        public void SetData(IList<double> newValues, double newMax)
        {
            values = newValues.ToArray();
            max = newMax <= 0 ? 1 : newMax;

            if (bars.Count != values.Length)
            {
                Children.Clear();
                ColumnDefinitions.Clear();
                bars.Clear();
                for (int i = 0; i < values.Length; i++)
                {
                    ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var bar = new Border
                    {
                        CornerRadius = new CornerRadius(5),
                        Margin = new Thickness(2.5, 0, 2.5, 0),
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Height = 0
                    };
                    SetColumn(bar, i);
                    Children.Add(bar);
                    bars.Add(bar);
                }
                grownOnce = false;
            }

            for (int i = 0; i < bars.Count; i++)
            {
                Paint(i);
            }

            Layout(animate: true);
        }

        private void Paint(int i) =>
            bars[i].SetResourceReference(Border.BackgroundProperty, i == hovered ? "TextBrush" : i == bars.Count - 1 ? "AccentBrush" : "BarBrush");

        private void SetHovered(int? index)
        {
            if (index == hovered) return;
            int? before = hovered;
            hovered = index;
            if (before is int b && b < bars.Count) Paint(b);
            if (index is int n && n < bars.Count) Paint(n);
            HoverChanged?.Invoke(index);
        }

        private void Layout(bool animate)
        {
            double height = ActualHeight;
            if (height <= 0 || bars.Count == 0) return;

            for (int i = 0; i < bars.Count; i++)
            {
                double target = Math.Max(6, Math.Min(1, values[i] / max) * height);
                if (animate)
                {
                    // First time: ripple up from the left. After that: glide straight to the new height.
                    Motion.GrowTo(bars[i], target, grownOnce ? 0 : 20 * i);
                }
                else
                {
                    bars[i].BeginAnimation(HeightProperty, null);
                    bars[i].Height = target;
                }
            }
            if (animate) grownOnce = true;
        }
    }
}
