using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Windows.Data.Pdf;

namespace BatchPrintStudio.Core.Services;

/// <summary>Origen de páginas para impresión: imagen (fotogramas) o PDF (renderizado a 300 ppp).</summary>
public interface IPageSource : IDisposable
{
    int PageCount { get; }

    /// <summary>Devuelve la imagen de la página indicada. La instancia es válida hasta pedir otra página.</summary>
    Image GetPage(int index);
}

public sealed class ImagePageSource : IPageSource
{
    private readonly MemoryStream _stream;
    private readonly Image _image;

    public ImagePageSource(string path) : this(File.ReadAllBytes(path))
    {
        // Se copia en memoria para no bloquear el archivo original durante la impresión.
    }

    public ImagePageSource(byte[] data)
    {
        _stream = new MemoryStream(data, writable: false);
        _image = Image.FromStream(_stream, useEmbeddedColorManagement: false, validateImageData: true);
        PageCount = Math.Max(1, _image.GetFrameCount(FrameDimension.Page));
    }

    public int PageCount { get; }

    public Image GetPage(int index)
    {
        _image.SelectActiveFrame(FrameDimension.Page, index);
        return _image;
    }

    public void Dispose()
    {
        _image.Dispose();
        _stream.Dispose();
    }
}

public sealed class PdfPageSource : IPageSource
{
    private readonly PdfDocument _doc;
    private int _cachedIndex = -1;
    private Image? _cachedImage;
    private MemoryStream? _cachedStream;

    public PdfPageSource(PdfDocument doc)
    {
        _doc = doc;
        PageCount = (int)doc.PageCount;
    }

    public int PageCount { get; }

    public Image GetPage(int index)
    {
        if (index == _cachedIndex && _cachedImage is not null) return _cachedImage;
        DisposeCached();

        byte[] png = PdfService.RunSync(() => PdfService.RenderPageAsync(_doc, index, PdfService.PrintDpi, PdfService.MaxSidePixels));
        _cachedStream = new MemoryStream(png, writable: false);
        _cachedImage = Image.FromStream(_cachedStream, useEmbeddedColorManagement: false, validateImageData: true);
        _cachedIndex = index;
        return _cachedImage;
    }

    private void DisposeCached()
    {
        _cachedImage?.Dispose();
        _cachedStream?.Dispose();
        _cachedImage = null;
        _cachedStream = null;
        _cachedIndex = -1;
    }

    public void Dispose() => DisposeCached();
}

public static class PageSourceFactory
{
    public static IPageSource Open(string path)
    {
        // Word, Excel y PowerPoint se imprimen desde su PDF convertido (caché); el original no se toca.
        if (OfficeConverter.IsOffice(path)) path = OfficeConverter.ToPdf(path);
        if (string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var doc = PdfService.RunSync(() => PdfService.OpenAsync(path));
            return new PdfPageSource(doc);
        }
        if (string.Equals(Path.GetExtension(path), ".webp", StringComparison.OrdinalIgnoreCase))
        {
            return new ImagePageSource(SkiaImageDecoder.DecodeToPng(path));
        }
        return new ImagePageSource(path);
    }
}
