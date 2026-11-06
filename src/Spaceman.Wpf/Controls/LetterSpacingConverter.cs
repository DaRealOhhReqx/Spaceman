using System.Globalization;
using System.Windows.Data;

namespace Spaceman.Wpf.Controls;

/// <summary>Puts a thin space between the letters of a text ("ORDNER" → "O R D N E R"), for titles in the space look.</summary>
public sealed class LetterSpacingConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string text ? string.Join(" ", text.Select(c => c.ToString())) : value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
