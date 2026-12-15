using System.IO;
using System.Windows;
using System.Windows.Media;

namespace BatchPrintStudio.App.Services;

/// <summary>
/// Cambia el tema de toda la app (oscuro o claro). Los controles usan {DynamicResource} para los colores de tema,
/// así que al reemplazar los pinceles en los recursos de la app se actualizan sin reiniciar.
/// La preferencia se guarda en %LocalAppData%\PrintStation\theme.txt.
/// </summary>
public static class ThemeService
{
    // Clave del pincel -> (color oscuro, color claro). El oscuro debe coincidir con Theme.xaml.
    private static readonly (string Key, string Dark, string Light)[] Palette =
    {
        ("BgWindow", "#0B1016", "#EEF2F7"),
        ("BgTitle", "#0D1219", "#FFFFFF"),
        ("BgToolbar", "#171E27", "#FFFFFF"),
        ("BgSidebar", "#10161E", "#F8FAFC"),
        ("BgCenter", "#131A23", "#FFFFFF"),
        ("BgConfig", "#171E27", "#FFFFFF"),
        ("BgPreview", "#090E14", "#E2E8F0"),
        ("BgInput", "#0E141C", "#FFFFFF"),
        ("BgHover", "#1F2A37", "#E2E8F0"),
        ("BgButton", "#1B2531", "#F1F5F9"),
        ("BgButtonAlt", "#1B2736", "#E8EEF5"),
        ("BgItem", "#101820", "#FFFFFF"),
        ("BgAlt", "#141C26", "#F5F8FC"),
        ("BorderBrush", "#303A47", "#CBD5E1"),
        ("TextPrimary", "#F1F5F9", "#0F172A"),
        ("TextSecondary", "#94A3B8", "#475569"),
        ("SelectionBrush", "#123D6B", "#BFDBFE"),
    };

    public static bool IsLight { get; private set; }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrintStation", "theme.txt");

    /// <summary>Carga la preferencia guardada y aplica el tema. Llamar al arrancar, antes de crear ventanas.</summary>
    public static void Load()
    {
        try
        {
            IsLight = File.Exists(SettingsPath) && File.ReadAllText(SettingsPath).Trim() == "light";
        }
        catch
        {
            IsLight = false;
        }
        Apply(IsLight);
    }

    public static void SetLight(bool light)
    {
        IsLight = light;
        Apply(light);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, light ? "light" : "dark");
        }
        catch
        {
            // Si no se puede guardar, el tema sigue aplicado en esta sesión.
        }
    }

    private static void Apply(bool light)
    {
        foreach (var (key, dark, lightHex) in Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(light ? lightHex : dark);
            // Reemplazo en los recursos de la app: tiene prioridad sobre Theme.xaml y actualiza los {DynamicResource}.
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }
    }
}
