using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace SecFilings.Wpf;

/// <summary>Asigna un fondo pastel según tipo de fila (noticia, evento, formulario SEC).</summary>
public sealed class FilingRowBackgroundConverter : IValueConverter
{
    private static Brush Resolve(string key, byte r, byte g, byte b)
    {
        if (Application.Current?.TryFindResource(key) is Brush br)
            return br;

        var fb = new SolidColorBrush(Color.FromRgb(r, g, b));
        fb.Freeze();
        return fb;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not FilingRowView row)
            return Resolve("BrushRowDefault", 0xF5, 0xF7, 0xFA);

        if (row.IsNewsRow)
            return Resolve("BrushRowNews", 0xF3, 0xE8, 0xFF);

        if (row.IsImportantDate)
            return row.IsUserOwnedEvent
                ? Resolve("BrushRowEventUser", 0xFF, 0xF3, 0xE0)
                : Resolve("BrushRowEvent", 0xE8, 0xF5, 0xE9);

        var f = (row.Form ?? string.Empty).Trim().ToUpperInvariant();
        if (f.Length == 0)
            return Resolve("BrushRowDefault", 0xF5, 0xF7, 0xFA);

        if (f.StartsWith("8-K", StringComparison.Ordinal) || f == "8-K")
            return Resolve("BrushRow8K", 0xFF, 0xF8, 0xE6);

        if (f.StartsWith("10-Q", StringComparison.Ordinal))
            return Resolve("BrushRow10Q", 0xE3, 0xF2, 0xFD);

        if (f.StartsWith("10-K", StringComparison.Ordinal))
            return Resolve("BrushRow10K", 0xE8, 0xEE, 0xFB);

        if (f.Contains("DEF 14A", StringComparison.Ordinal) ||
            f.Contains("DEF14A", StringComparison.Ordinal) ||
            f.Contains("PRE 14A", StringComparison.Ordinal) ||
            f.Contains("DEFM14A", StringComparison.Ordinal))
            return Resolve("BrushRowProxy", 0xFF, 0xE8, 0xEF);

        if (f.StartsWith("S-1", StringComparison.Ordinal) ||
            f.StartsWith("S-3", StringComparison.Ordinal) ||
            f.StartsWith("F-1", StringComparison.Ordinal) ||
            f.StartsWith("424", StringComparison.Ordinal))
            return Resolve("BrushRowRegistration", 0xF3, 0xE5, 0xF5);

        if (f is "3" or "4" or "5" ||
            f.StartsWith("3/", StringComparison.Ordinal) ||
            f.StartsWith("4/", StringComparison.Ordinal) ||
            f.StartsWith("5/", StringComparison.Ordinal) ||
            f.StartsWith("3 ", StringComparison.Ordinal) ||
            f.StartsWith("4 ", StringComparison.Ordinal) ||
            f.StartsWith("5 ", StringComparison.Ordinal))
            return Resolve("BrushRowInsider", 0xE0, 0xF7, 0xFA);

        if (f.Contains("13F", StringComparison.Ordinal) ||
            f.Contains("13G", StringComparison.Ordinal) ||
            f.Contains("13D", StringComparison.Ordinal))
            return Resolve("BrushRow13F", 0xE1, 0xF5, 0xFE);

        return Resolve("BrushRowDefault", 0xF5, 0xF7, 0xFA);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
