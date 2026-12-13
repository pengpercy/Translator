using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Controls;

namespace Translator.Converters;

public static class ViewConverters
{
    public static IMultiValueConverter MatchesItem { get; } = new MatchesItemConverter();
    public static IValueConverter InputPaneHeight { get; } = new InputPaneHeightConverter();
    public static IValueConverter LeftInset { get; } = new InsetConverter(left: true);
    public static IValueConverter RightInset { get; } = new InsetConverter(left: false);
    public static IValueConverter BoolToOpacity { get; } = new BoolToOpacityConverter();

    private sealed class BoolToOpacityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is true ? 1.0 : 0.0;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class MatchesItemConverter : IMultiValueConverter
    {
        public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
            values is [object selected, object item] && ReferenceEquals(selected, item);
    }

    private sealed class InputPaneHeightConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is true ? new GridLength(156) : GridLength.Star;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class InsetConverter(bool left) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is double inset
                ? left ? new Thickness(inset, 0, 0, 0) : new Thickness(0, 0, inset, 0)
                : default(Thickness);

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
