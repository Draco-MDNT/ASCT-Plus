using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ARKServerCreationTool
{
    /// <summary>Equal-width columns, as many as fit (each at least MinItemWidth wide), so cards suit small and big windows.</summary>
    public class AutoGrid : Panel
    {
        public double MinItemWidth { get; set; } = 300;
        public double ColumnGap { get; set; } = 14;
        public double RowGap { get; set; } = 14;
        public int MaxColumns { get; set; } = 6;

        private int Columns(double width) =>
            double.IsInfinity(width) || width <= 0 ? 1 : Math.Clamp((int)((width + ColumnGap) / (MinItemWidth + ColumnGap)), 1, MaxColumns);

        private UIElement[] Shown => InternalChildren.OfType<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToArray();

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? MinItemWidth : available.Width;
            int columns = Columns(width);
            double item = Math.Max(0, (width - ColumnGap * (columns - 1)) / columns);
            double height = 0, row = 0;
            UIElement[] shown = Shown;
            for (int i = 0; i < shown.Length; i++)
            {
                shown[i].Measure(new Size(item, double.PositiveInfinity));
                row = Math.Max(row, shown[i].DesiredSize.Height);
                if ((i + 1) % columns == 0 || i == shown.Length - 1) { height += row + (i >= columns ? RowGap : 0); row = 0; }
            }
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            int columns = Columns(final.Width);
            double item = Math.Max(0, (final.Width - ColumnGap * (columns - 1)) / columns);
            double y = 0;
            UIElement[] shown = Shown;
            for (int start = 0; start < shown.Length; start += columns)
            {
                UIElement[] row = shown.Skip(start).Take(columns).ToArray();
                double height = row.Max(c => c.DesiredSize.Height);
                for (int i = 0; i < row.Length; i++) row[i].Arrange(new Rect(i * (item + ColumnGap), y, item, height));
                y += height + RowGap;
            }
            return final;
        }
    }
}
