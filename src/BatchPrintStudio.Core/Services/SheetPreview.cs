using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BatchPrintStudio.Core.Models;

namespace BatchPrintStudio.Core.Services;

/// <summary>
/// Dibuja la vista previa tal como quedaría sobre la hoja: tamaño de papel, orientación, márgenes y escala.
/// Usa las mismas reglas de escala que el motor de impresión (PrintEngine.DrawPage).
/// Limitación: los márgenes mínimos físicos del controlador no se conocen aquí; se usan los márgenes configurados.
/// </summary>
public static class SheetPreview
{
    private const double MmPerInch = 25.4;

    /// <param name="page">Página a mostrar (ya renderizada).</param>
    /// <param name="paperWidthMm">Ancho del papel en vertical, en mm.</param>
    /// <param name="paperHeightMm">Alto del papel en vertical, en mm.</param>
    /// <param name="landscape">True si la hoja se imprime apaisada.</param>
    /// <param name="margins">Márgenes configurados, en mm.</param>
    /// <param name="scaling">Modo de escala efectivo para este archivo.</param>
    /// <param name="widthPx">Ancho de la imagen resultante en píxeles.</param>
    public static BitmapSource Render(
        BitmapSource page,
        double paperWidthMm,
        double paperHeightMm,
        bool landscape,
        MarginsMm margins,
        ScalingMode scaling,
        int widthPx)
    {
        double sheetW = landscape ? paperHeightMm : paperWidthMm;
        double sheetH = landscape ? paperWidthMm : paperHeightMm;

        bool fullPage = scaling == ScalingMode.FullPage;
        double ml = fullPage ? 0 : Math.Max(0, margins.Left);
        double mr = fullPage ? 0 : Math.Max(0, margins.Right);
        double mt = fullPage ? 0 : Math.Max(0, margins.Top);
        double mb = fullPage ? 0 : Math.Max(0, margins.Bottom);

        // Área imprimible; si los márgenes dejan una caja sin tamaño, se usa la hoja completa.
        double areaW = sheetW - ml - mr;
        double areaH = sheetH - mt - mb;
        if (areaW <= 0 || areaH <= 0)
        {
            ml = mt = mr = mb = 0;
            areaW = sheetW;
            areaH = sheetH;
        }
        var area = new Rect(ml, mt, areaW, areaH);

        double pw = page.PixelWidth;
        double ph = page.PixelHeight;
        double w, h;
        switch (scaling)
        {
            case ScalingMode.Original:
                // Tamaño físico a 96 ppp, igual que el respaldo de PrintEngine cuando la imagen no declara resolución.
                w = pw / 96.0 * MmPerInch;
                h = ph / 96.0 * MmPerInch;
                break;
            case ScalingMode.Fill:
            case ScalingMode.FullPage:
                {
                    double s = Math.Max(areaW / pw, areaH / ph);
                    w = pw * s;
                    h = ph * s;
                    break;
                }
            default:
                {
                    double s = Math.Min(areaW / pw, areaH / ph);
                    w = pw * s;
                    h = ph * s;
                    break;
                }
        }

        var target = new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        double pxPerMm = widthPx / sheetW;
        int heightPx = Math.Max(1, (int)Math.Round(sheetH * pxPerMm));

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(pxPerMm, pxPerMm));

            // Hoja blanca.
            dc.DrawRectangle(Brushes.White, new Pen(Brushes.DimGray, 0.25), new Rect(0, 0, sheetW, sheetH));

            // Imagen recortada al área imprimible (para Rellenar y Ocupar toda la hoja el excedente no se ve).
            dc.PushClip(new RectangleGeometry(area));
            dc.DrawImage(page, target);
            dc.Pop();

            // Límites de márgenes.
            var dashed = new Pen(Brushes.SteelBlue, 0.2)
            {
                DashStyle = new DashStyle(new double[] { 2, 2 }, 0),
            };
            dc.DrawRectangle(null, dashed, area);

            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(widthPx, heightPx, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
