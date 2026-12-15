using System.IO;
using SkiaSharp;

namespace BatchPrintStudio.Core.Services;

/// <summary>
/// Decodificador de WebP con SkiaSharp (licencia MIT, incluido en el paquete, sin depender de
/// extensiones de la Microsoft Store). Solo se usa para formatos que WIC no cubre de forma fiable.
/// </summary>
public static class SkiaImageDecoder
{
    public const long MaxPixels = 300_000_000;

    public static (int Width, int Height) Size(string path)
    {
        using var codec = SKCodec.Create(path)
            ?? throw new InvalidDataException("El archivo no es una imagen WebP válida.");
        var info = codec.Info;
        if ((long)info.Width * info.Height > MaxPixels)
            throw new InvalidDataException($"Dimensiones demasiado grandes ({info.Width} × {info.Height}).");
        return (info.Width, info.Height);
    }

    /// <summary>Decodifica el primer fotograma y lo devuelve como PNG en memoria.</summary>
    public static byte[] DecodeToPng(string path)
    {
        using var bitmap = SKBitmap.Decode(path)
            ?? throw new InvalidDataException("No se pudo decodificar la imagen WebP.");
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
