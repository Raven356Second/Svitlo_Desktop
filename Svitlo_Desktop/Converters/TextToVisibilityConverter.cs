using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Svitlo_Desktop.Converters
{
    /// <summary>Shows an element only when the bound text is not empty.</summary>
    public sealed class TextToVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
