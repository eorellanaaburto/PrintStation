using System.IO;
using System.Text;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace BatchPrintStudio.Core.Services;

/// <summary>Documento PDF protegido con contraseña: no se abre ni se imprime sin contraseña.</summary>
public sealed class PasswordProtectedException : Exception
{
    public PasswordProtectedException() : base("Documento PDF protegido con contraseña.")
    {
    }
}

/// <summary>
/// Renderizado de PDF con Windows.Data.Pdf (motor del sistema, sin dependencias NuGet).
/// Las operaciones WinRT se ejecutan siempre en hilos del pool (MTA), nunca en un hilo STA bloqueado.
/// </summary>
public static class PdfService
{
    /// <summary>Resolución de impresión (ppp). Páginas grandes se limitan por MaxSidePixels.</summary>
    public const double PrintDpi = 300;
    public const int MaxSidePixels = 5000;
    public const double ThumbnailDpi = 12;

    /// <summary>Ejecuta una operación asíncrona WinRT de forma síncrona fuera de cualquier hilo STA.</summary>
    public static T RunSync<T>(Func<Task<T>> operation) => Task.Run(operation).GetAwaiter().GetResult();

    public static async Task<PdfDocument> OpenAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        try
        {
            var doc = await PdfDocument.LoadFromFileAsync(file);
            if (doc.IsPasswordProtected) throw new PasswordProtectedException();
            return doc;
        }
        catch (PasswordProtectedException)
        {
            throw;
        }
        catch (Exception) when (HasEncryptionDictionary(path))
        {
            // El motor no pudo abrirlo y el archivo declara cifrado: se trata como protegido.
            throw new PasswordProtectedException();
        }
    }

    private static bool HasEncryptionDictionary(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            return bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes("/Encrypt")) >= 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Tamaño de la página en unidades DIP (1/96 de pulgada).</summary>
    public static (double WidthDip, double HeightDip) PageSize(PdfDocument doc, int index)
    {
        using var page = doc.GetPage((uint)index);
        var size = page.Size;
        return (size.Width, size.Height);
    }

    /// <summary>Renderiza una página a PNG con la resolución indicada, limitando el lado mayor.</summary>
    public static async Task<byte[]> RenderPageAsync(PdfDocument doc, int index, double dpi, int maxSide)
    {
        using var page = doc.GetPage((uint)index);
        double w = page.Size.Width / 96.0 * dpi;
        double h = page.Size.Height / 96.0 * dpi;
        double max = Math.Max(w, h);
        if (max > maxSide)
        {
            double k = maxSide / max;
            w *= k;
            h *= k;
        }

        var options = new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, Math.Round(w)),
            DestinationHeight = (uint)Math.Max(1, Math.Round(h)),
        };

        using var ras = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(ras, options);
        ras.Seek(0);
        using var net = ras.AsStreamForRead();
        using var ms = new MemoryStream();
        await net.CopyToAsync(ms);
        return ms.ToArray();
    }

    /// <summary>Análisis: número de páginas, tamaño de la primera y miniatura opcional.</summary>
    public static async Task<PdfAnalysis> AnalyzeAsync(string path, bool withThumbnail)
    {
        var doc = await OpenAsync(path);
        int pages = (int)doc.PageCount;
        if (pages == 0) throw new InvalidDataException("El PDF no contiene páginas.");
        var (w, h) = PageSize(doc, 0);
        byte[]? thumb = withThumbnail ? await RenderPageAsync(doc, 0, ThumbnailDpi, 256) : null;
        return new PdfAnalysis(pages, w, h, thumb);
    }

    public sealed record PdfAnalysis(int Pages, double WidthDip, double HeightDip, byte[]? ThumbnailPng);
}
