using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace WpfSignalRBridge.Converters;

public sealed class ChangePercentToBrushConverter : IValueConverter
{
    private static readonly Brush PositiveBrush = new SolidColorBrush(Color.FromRgb(196, 240, 200));
    private static readonly Brush NegativeBrush = new SolidColorBrush(Color.FromRgb(247, 199, 199));
    private static readonly Brush NeutralBrush = new SolidColorBrush(Color.FromRgb(236, 236, 236));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is decimal changePercent)
        {
            if (changePercent > 0)
            {
                return PositiveBrush;
            }

            if (changePercent < 0)
            {
                return NegativeBrush;
            }
        }

        return NeutralBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
