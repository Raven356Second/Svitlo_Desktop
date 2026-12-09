using System.Globalization;
using System.Windows.Data;
using Svitlo_Desktop.Models;

namespace Svitlo_Desktop.Converters
{
    /// <summary>Shows a schedule date as "03.12.2026 (Thu)".</summary>
    public sealed class DateOnlyToTextConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return value is DateOnly date ? DisplayFormat.Date(date) : string.Empty;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
