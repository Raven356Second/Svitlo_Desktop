using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Svitlo_Desktop.Converters
{
    /// <summary>
    /// Shows an element when the bound enum value's name is one of the comma-separated names in the converter parameter,
    /// for example <c>ConverterParameter=Register,ChangePassword</c>.
    /// </summary>
    public sealed class EnumToVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null || parameter is not string names)
            {
                return Visibility.Collapsed;
            }

            string current = value.ToString() ?? string.Empty;
            bool match = names.Split(',').Any(name => string.Equals(name.Trim(), current, StringComparison.Ordinal));
            return match ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
