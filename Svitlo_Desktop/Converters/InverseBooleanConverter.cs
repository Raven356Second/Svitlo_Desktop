using System.Globalization;
using System.Windows.Data;

namespace Svitlo_Desktop.Converters
{
    /// <summary>Negates a boolean, for example to disable controls while connecting.</summary>
    public sealed class InverseBooleanConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return !(value is bool flag && flag);
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return !(value is bool flag && flag);
        }
    }
}
