using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Turns an element's height into a corner radius of half that height, so buttons and pills are
    /// long with fully round ends. (WPF draws a radius bigger than the element as an oval instead.)
    /// </summary>
    public class PillRadius : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double h = value is double d && !double.IsNaN(d) ? d : 0;
            return new CornerRadius(Math.Max(0, h / 2));
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
