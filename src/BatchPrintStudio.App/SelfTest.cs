using System.IO;
using System.Text;
using BatchPrintStudio.Core.Models;
using BatchPrintStudio.Core.Services;

namespace BatchPrintStudio.App;

/// <summary>
/// Comprobación sin interfaz para validar análisis, vista previa y origen de páginas con archivos reales.
/// Uso: PrintStation.exe --selftest &lt;archivo.pdf|imagen&gt; [imagen-extra]
/// Escribe el resultado en %TEMP%\BatchPrintStudio.selftest.txt
/// </summary>
internal static class SelfTest
{
    /// <summary>
    /// Imprime archivos reales con el motor de la aplicación en la impresora indicada.
    /// Uso: PrintStation.exe --printtest "&lt;impresora&gt;" &lt;archivo1&gt; [archivo2 ...]
    /// Resultado en %TEMP%\BatchPrintStudio.printtest.txt. Envía trabajos reales: ejecutar solo con confirmación.
    /// </summary>
    public static void RunPrint(string printerName, IReadOnlyList<string> files)
    {
        var log = new StringBuilder();
        log.AppendLine($"Impresora: {printerName}");
        log.AppendLine($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        try
        {
            var images = new ImageDocumentService();
            var items = new List<PrintItem>();
            foreach (var f in files)
            {
                var item = new PrintItem(f) { Status = PrintItemStatus.Analyzing };
                try
                {
                    var a = images.Analyze(f, withThumbnail: false);
                    item.Pages = a.Pages;
                    item.Status = PrintItemStatus.Ready;
                }
                catch (Exception ex)
                {
                    item.Status = PrintItemStatus.Error;
                    item.ErrorMessage = ex.Message;
                }
                log.AppendLine($"  {Path.GetFileName(f)}: estado={item.StatusText} páginas={item.Pages} {item.ErrorMessage}");
                items.Add(item);
            }

            var options = new PrintOptions
            {
                PrinterName = printerName,
                Color = ColorMode.Color,
                Duplex = DuplexMode.Simplex,
                Orientation = OrientationMode.Auto,
                Scaling = ScalingMode.FitToPrintableArea,
                CopiesPerBatch = 1,
                Collate = false,
                ConfirmBeforePrint = false,
                OrderMode = PrintOrderMode.QueueOrder,
            };

            var engine = new PrintEngine(new NativePrinterSettingsService(), images);
            var result = engine.PrintAsync(items, options, null, CancellationToken.None).GetAwaiter().GetResult();
            log.AppendLine($"Resultado: enviados={result.Sent} errores={result.Failed} cancelados={result.Cancelled} páginas={result.TotalPagesSent}");
            foreach (var item in items)
                log.AppendLine($"  {item.Name}: {item.StatusText} {item.ErrorMessage}");
        }
        catch (Exception ex)
        {
            log.AppendLine($"ERROR: {ex.GetType().Name}: {ex.Message}");
        }

        File.WriteAllText(Path.Combine(Path.GetTempPath(), "BatchPrintStudio.printtest.txt"), log.ToString(), Encoding.UTF8);
    }

    public static void Run(string file, string? extraImage)
    {
        var log = new StringBuilder();
        string outDir = Path.Combine(Path.GetTempPath(), "BatchPrintStudio.selftest");
        Directory.CreateDirectory(outDir);

        void Step(string name, Action action)
        {
            try
            {
                action();
                log.AppendLine($"[OK]   {name}");
            }
            catch (Exception ex)
            {
                log.AppendLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var images = new ImageDocumentService();

        Step("Analyze " + Path.GetFileName(file), () =>
        {
            var a = images.Analyze(file, withThumbnail: true);
            log.AppendLine($"       pages={a.Pages} size={a.PixelWidth}x{a.PixelHeight} thumb={(a.Thumbnail is null ? "no" : "si")}");
        });

        Step("LoadPreview page 1 width 800", () =>
        {
            var img = ImageDocumentService.LoadPreview(file, 0, 800);
            log.AppendLine($"       preview={img.PixelWidth}x{img.PixelHeight}");
        });

        Step("PageSource open + render pages", () =>
        {
            using var src = PageSourceFactory.Open(file);
            log.AppendLine($"       PageCount={src.PageCount}");
            var first = src.GetPage(0);
            log.AppendLine($"       page0 render={first.Width}x{first.Height} px at print resolution");
            first.Save(Path.Combine(outDir, "page0.png"), System.Drawing.Imaging.ImageFormat.Png);
            if (src.PageCount > 1)
            {
                var last = src.GetPage(src.PageCount - 1);
                log.AppendLine($"       last page render={last.Width}x{last.Height}");
            }
        });

        if (!string.IsNullOrEmpty(extraImage))
        {
            Step("Analyze image " + Path.GetFileName(extraImage), () =>
            {
                var a = images.Analyze(extraImage, withThumbnail: true);
                log.AppendLine($"       pages={a.Pages} size={a.PixelWidth}x{a.PixelHeight}");
                using var src = PageSourceFactory.Open(extraImage);
                log.AppendLine($"       PageCount={src.PageCount} render={src.GetPage(0).Width}x{src.GetPage(0).Height}");
            });
        }

        File.WriteAllText(Path.Combine(Path.GetTempPath(), "BatchPrintStudio.selftest.txt"), log.ToString());
    }
}
