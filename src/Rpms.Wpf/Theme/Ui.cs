using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Rpms.Wpf.Theme;

/// <summary>
/// Presentation-only helpers for the theme (Theme.xaml). Nothing here touches business logic or ViewModels.
/// </summary>
public static class Ui
{
    /// <summary>Segoe MDL2 Assets glyph shown next to the content of a Button (and on the KPI cards).</summary>
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.RegisterAttached("Glyph", typeof(string), typeof(Ui), new PropertyMetadata(string.Empty));

    public static string GetGlyph(DependencyObject element) => (string)element.GetValue(GlyphProperty);

    public static void SetGlyph(DependencyObject element, string value) => element.SetValue(GlyphProperty, value);
}

/// <summary>Maps a status text (DRAFT, UNDER_REVIEW, PENDING_RO…) to the colours of its badge.</summary>
public sealed class StatusBrushConverter : IValueConverter
{
    private static readonly (Brush Back, Brush Fore) Gray = Make("#F1F5F9", "#475569");
    private static readonly (Brush Back, Brush Fore) Blue = Make("#DBEAFE", "#1D4ED8");
    private static readonly (Brush Back, Brush Fore) Green = Make("#DCFCE7", "#166534");
    private static readonly (Brush Back, Brush Fore) Amber = Make("#FEF3C7", "#B45309");
    private static readonly (Brush Back, Brush Fore) Red = Make("#FEE2E2", "#B91C1C");

    /// <summary>ConverterParameter: "Back" for the pastel background, anything else for the bold text colour.</summary>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var colours = Pick(Normalize(value?.ToString()));
        return parameter as string == "Back" ? colours.Back : colours.Fore;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string Normalize(string? status) =>
        (status ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_').Replace('-', '_');

    private static (Brush Back, Brush Fore) Pick(string status)
    {
        if (status.StartsWith("PENDING", StringComparison.Ordinal))
        {
            return Amber;
        }

        return status switch
        {
            "APPROVED" or "COMPLETED" or "ACTIVE" or "ACCEPTED" or "VERIFIED" or "CONFIRMED" => Green,
            "SUBMITTED" or "PUBLISHED" or "IN_PROGRESS" or "OPEN" or "PLANNED" or "ASSIGNED" => Blue,
            "UNDER_REVIEW" or "REVISION_REQUIRED" => Amber,
            "REJECTED" or "CANCELLED" or "CANCELED" or "OVERDUE" or "DECLINED" or "WITHDRAWN" => Red,
            _ => Gray,
        };
    }

    private static (Brush Back, Brush Fore) Make(string back, string fore) => (Frozen(back), Frozen(fore));

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Icon (Segoe MDL2 Assets glyph) of each menu entry, by screen id.</summary>
public sealed class ScreenIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value?.ToString() switch
    {
        "SCR-01" => "", // Contact
        "SCR-02" => "", // Calendar
        "SCR-03" => "", // Document
        "SCR-04" => "", // People
        "SCR-05" => "", // Completed
        "SCR-06" => "", // Folder
        "SCR-07" => "", // Calculator
        "SCR-08" => "", // Chart
        _ => "", // Home
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
