using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ClickStat.Presentation.Converters;

public class CountToColorConverter : IMultiValueConverter
{
    private Color _baseColor = Color.FromRgb(34, 35, 51);
    private SolidColorBrush _baseBrush = Frozen(Color.FromRgb(34, 35, 51));
    private static readonly SolidColorBrush Red = Frozen(Color.FromRgb(255, 85, 85));
    private static readonly SolidColorBrush Orange = Frozen(Color.FromRgb(255, 153, 85));
    private static readonly SolidColorBrush Yellow = Frozen(Color.FromRgb(255, 221, 85));
    private static readonly SolidColorBrush Green = Frozen(Color.FromRgb(102, 221, 85));
    private static readonly SolidColorBrush Blue = Frozen(Color.FromRgb(85, 153, 255));

    public Color BaseColor
    {
        get => _baseColor;
        set { if (_baseColor == value) return; _baseColor = value; _baseBrush = Frozen(value); }
    }
    public Color HighlightColor { get; set; } = Color.FromRgb(170, 112, 255);

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is null || values.Length < 2 || values[0] is null || values[1] is null
            || !int.TryParse(values[0].ToString(), out var count)
            || !int.TryParse(values[1].ToString(), out var maxCount) || maxCount == 0)
            return _baseBrush;
        var intensity = (double)count / maxCount;
        return intensity switch
        {
            > 0.8 => Red, > 0.6 => Orange, > 0.4 => Yellow,
            > 0.2 => Green, > 0 => Blue, _ => _baseBrush
        };
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotImplementedException();

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
