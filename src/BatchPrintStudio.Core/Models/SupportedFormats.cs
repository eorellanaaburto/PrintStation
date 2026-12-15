namespace BatchPrintStudio.Core.Models;

/// <summary>
/// Formatos que la aplicación puede procesar realmente (decodificador GDI+/WIC incluido en Windows).
/// Solo aparecen como disponibles los formatos listados aquí.
/// </summary>
public static class SupportedFormats
{
    public static readonly IReadOnlyDictionary<string, string> Extensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "JPG",
            [".jpeg"] = "JPG",
            [".jfif"] = "JPG",
            [".png"] = "PNG",
            [".bmp"] = "BMP",
            [".tif"] = "TIFF",
            [".tiff"] = "TIFF",
            [".gif"] = "GIF",
            [".ico"] = "ICO",
            [".pdf"] = "PDF",
            [".webp"] = "WEBP",
            [".doc"] = "DOC",
            [".docx"] = "DOCX",
            [".xls"] = "XLS",
            [".xlsx"] = "XLSX",
            [".ppt"] = "PPT",
            [".pptx"] = "PPTX",
        };

    public static bool IsSupported(string path) =>
        Extensions.ContainsKey(Path.GetExtension(path));

    public static string FormatOf(string path) =>
        Extensions.TryGetValue(Path.GetExtension(path), out var f) ? f : "?";

    /// <summary>Formatos mostrados en el panel lateral (nombre, color de etiqueta).</summary>
    public static readonly (string Name, string Color)[] Badges =
    {
        ("JPG", "#0879E8"),
        ("PNG", "#18B83E"),
        ("TIFF", "#F59E0B"),
        ("BMP", "#18B83E"),
        ("GIF", "#8B5CF6"),
        ("ICO", "#F97316"),
        ("PDF", "#EF4444"),
        ("WEBP", "#22C55E"),
        ("DOCX", "#2B579A"),
        ("XLSX", "#217346"),
        ("PPTX", "#D24726"),
    };
}
