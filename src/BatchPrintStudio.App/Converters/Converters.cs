using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BatchPrintStudio.Core.Models;

namespace BatchPrintStudio.App.Converters;

/// <summary>Color de la etiqueta de formato (JPG azul, PNG verde, TIFF amarillo, etc.).</summary>
public sealed class FormatBadgeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string format = value as string ?? "";
        var entry = SupportedFormats.Badges.FirstOrDefault(b => b.Name == format);
        string hex = string.IsNullOrEmpty(entry.Name) ? "#64748B" : entry.Color;
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Color del indicador de estado de cada elemento.</summary>
public sealed class StatusBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var status = value is PrintItemStatus s ? s : PrintItemStatus.Pending;
        string hex = status switch
        {
            PrintItemStatus.Ready or PrintItemStatus.SentToSpooler or PrintItemStatus.Printed => "#22C55E",
            PrintItemStatus.SentUnconfirmed => "#F59E0B",
            PrintItemStatus.Error or PrintItemStatus.FileNotFound or PrintItemStatus.UnsupportedFormat or PrintItemStatus.Protected => "#EF4444",
            PrintItemStatus.Cancelled or PrintItemStatus.Paused => "#F59E0B",
            PrintItemStatus.Sending or PrintItemStatus.Analyzing or PrintItemStatus.Converting or PrintItemStatus.GeneratingPreview => "#0879E8",
            _ => "#94A3B8",
        };
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
