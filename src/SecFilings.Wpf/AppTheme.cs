using System.IO;
using System.Windows;
using SecFilings.Core;

namespace SecFilings.Wpf;

/// <summary>Cambia el diccionario de recursos global (claro/oscuro) y persiste la elección.</summary>
public static class AppTheme
{
    private const string LightUri = "pack://application:,,,/Themes/Theme.Light.xaml";
    private const string DarkUri = "pack://application:,,,/Themes/Theme.Dark.xaml";

    private static readonly string SettingsPath =
        Path.Combine(SecFilingsPaths.EnsureAppFolder(), "ui_theme.txt");

    public static bool IsDark { get; private set; }

    public static event EventHandler? ThemeChanged;

    public static void Initialize(Application app)
    {
        IsDark = File.Exists(SettingsPath) &&
                 string.Equals(File.ReadAllText(SettingsPath).Trim(), "Dark", StringComparison.OrdinalIgnoreCase);
        ApplyMergedDictionary(app, IsDark);
    }

    public static void SetDark(bool dark)
    {
        if (Application.Current is not { } app)
            return;

        IsDark = dark;
        try
        {
            File.WriteAllText(SettingsPath, dark ? "Dark" : "Light");
        }
        catch
        {
            // si no se puede guardar, el tema en memoria sigue aplicado
        }

        ApplyMergedDictionary(app, dark);
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void ApplyMergedDictionary(Application app, bool dark)
    {
        var merged = app.Resources.MergedDictionaries;
        ResourceDictionary? existing = null;
        foreach (var d in merged)
        {
            var s = d.Source?.OriginalString ?? "";
            if (s.EndsWith("Theme.Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith("Theme.Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                existing = d;
                break;
            }
        }

        if (existing != null)
            merged.Remove(existing);

        merged.Add(new ResourceDictionary
        {
            Source = new Uri(dark ? DarkUri : LightUri, UriKind.Absolute),
        });
    }
}
