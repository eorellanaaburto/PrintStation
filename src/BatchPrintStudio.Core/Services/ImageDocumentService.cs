using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BatchPrintStudio.Core.Models;

namespace BatchPrintStudio.Core.Services;

/// <summary>Resultado del análisis de un archivo (imagen o PDF).</summary>
public sealed record ImageAnalysis(int Pages, int PixelWidth, int PixelHeight, double DpiX, double DpiY, ImageSource? Thumbnail);

/// <summary>
/// Análisis y vista previa de imágenes (WIC mediante WPF BitmapDecoder) y de PDF (Windows.Data.Pdf).
/// Limita las dimensiones decodificadas para no consumir memoria con archivos grandes.
/// </summary>
public sealed class ImageDocumentService
{
    public const long MaxFileBytes = 2L * 1024 * 1024 * 1024;
    public const int MaxPixels = 300_000_000;
    public const int ThumbnailWidth = 96;

    public ImageAnalysis Analyze(string path, bool withThumbnail = true, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (OfficeConverter.IsOffice(path)) return AnalyzePdf(OfficeConverter.ToPdf(path), withThumbnail);
        if (IsPdf(path)) return AnalyzePdf(path, withThumbnail);
        if (IsWebp(path)) return AnalyzeWebp(path, withThumbnail);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.None);
        if (decoder.Frames.Count == 0) throw new InvalidDataException("La imagen no contiene fotogramas.");

        BitmapFrame first = decoder.Frames[0];
        long pixels = (long)first.PixelWidth * first.PixelHeight;
        if (pixels > MaxPixels)
            throw new InvalidDataException($"Dimensiones demasiado grandes ({first.PixelWidth} × {first.PixelHeight}).");

        ImageSource? thumb = withThumbnail ? CreateThumbnail(path) : null;
        return new ImageAnalysis(decoder.Frames.Count, first.PixelWidth, first.PixelHeight, first.DpiX, first.DpiY, thumb);
    }

    private static ImageAnalysis AnalyzeWebp(string path, bool withThumbnail)
    {
        var (w, h) = SkiaImageDecoder.Size(path);
        ImageSource? thumb = withThumbnail ? PngToImage(SkiaImageDecoder.DecodeToPng(path), ThumbnailWidth) : null;
        return new ImageAnalysis(1, w, h, 96, 96, thumb);
    }

    private static ImageAnalysis AnalyzePdf(string path, bool withThumbnail)
    {
        var result = PdfService.RunSync(() => PdfService.AnalyzeAsync(path, withThumbnail));
        // Tamaño en píxeles a 96 ppp, equivalente a DIP, para mantener la misma convención que las imágenes.
        int w = (int)Math.Round(result.WidthDip);
        int h = (int)Math.Round(result.HeightDip);
        ImageSource? thumb = result.ThumbnailPng is null ? null : PngToImage(result.ThumbnailPng, ThumbnailWidth);
        return new ImageAnalysis(result.Pages, w, h, 96, 96, thumb);
    }

    /// <summary>Imagen para la vista previa de una página (1 = primera), con ancho máximo en píxeles.</summary>
    public static BitmapSource LoadPreview(string path, int pageIndex, int width)
    {
        if (OfficeConverter.IsOffice(path)) path = OfficeConverter.ToPdf(path);
        if (IsPdf(path))
        {
            var png = PdfService.RunSync(async () =>
            {
                var doc = await PdfService.OpenAsync(path);
                int index = Math.Clamp(pageIndex, 0, (int)doc.PageCount - 1);
                var (wDip, _) = PdfService.PageSize(doc, index);
                double dpi = width / (wDip / 96.0);
                return await PdfService.RenderPageAsync(doc, index, dpi, 6000);
            });
            return PngToImage(png, 0);
        }
        if (IsWebp(path)) return PngToImage(SkiaImageDecoder.DecodeToPng(path), width);
        return LoadFrame(path, pageIndex, width);
    }

    public static bool IsWebp(string path) =>
        string.Equals(Path.GetExtension(path), ".webp", StringComparison.OrdinalIgnoreCase);

    public static BitmapSource LoadFrame(string path, int frameIndex, int decodePixelWidth = 0)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapFrame frame = decoder.Frames[Math.Clamp(frameIndex, 0, decoder.Frames.Count - 1)];
        BitmapSource source = frame;
        if (decodePixelWidth > 0 && frame.PixelWidth > decodePixelWidth)
        {
            var scale = (double)decodePixelWidth / frame.PixelWidth;
            source = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        }
        source.Freeze();
        return source;
    }

    public static ImageSource? CreateThumbnail(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = ThumbnailWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage PngToImage(byte[] png, int decodePixelWidth)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(png, writable: false);
        if (decodePixelWidth > 0) bmp.DecodePixelWidth = decodePixelWidth;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public static bool IsPdf(string path) =>
        string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
}
