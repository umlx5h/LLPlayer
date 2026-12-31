using System.Globalization;
using System.Windows.Data;
using LLPlayer.Services;

namespace LLPlayer.Converters;

public sealed class PlaybackErrorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        PlaybackFeedback.DescribeError(value as string, operation: parameter as string == "operation");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
