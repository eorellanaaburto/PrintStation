using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.IO;
using BatchPrintStudio.Core.Models;
using ColorMode = BatchPrintStudio.Core.Models.ColorMode;

namespace BatchPrintStudio.Core.Services;

/// <summary>Progreso del lote. SheetsDone/SheetsTotal cuentan hojas enviadas al spooler (0 si no aplica).</summary>
public sealed record PrintProgress(int Index, int Total, string CurrentName, PrintItemStatus Status, string? Message, int SheetsDone = 0, int SheetsTotal = 0);

public sealed record PrintBatchResult(int Sent, int Failed, int Cancelled, int TotalPagesSent);

/// <summary>
/// Motor de impresión continua. Envía cada archivo como un trabajo independiente al spooler
/// de Windows usando GDI+ (System.Drawing.Printing). No abre aplicaciones asociadas a las extensiones
/// ni usa ShellExecute con el verbo print. Se ejecuta en un hilo STA dedicado, fuera de la UI.
/// </summary>
public sealed class PrintEngine
{
    private readonly NativePrinterSettingsService _native;
    private readonly ImageDocumentService _imageService;

    public PrintEngine(NativePrinterSettingsService native, ImageDocumentService imageService)
    {
        _native = native;
        _imageService = imageService;
    }

    /// <summary>Hojas físicas estimadas del lote (una hoja por página, dos por hoja en dúplex).</summary>
    public static int EstimateSheets(IEnumerable<PrintItem> items, PrintOptions options)
    {
        long sheets = 0;
        foreach (var item in items.Where(i => i.IsSelected))
            sheets += SheetsForItem(item, options);
        return (int)Math.Min(int.MaxValue, sheets);
    }

    /// <summary>Hojas físicas de un archivo: páginas (en dúplex, dos páginas por hoja) por copias.</summary>
    public static int SheetsForItem(PrintItem item, PrintOptions options)
    {
        bool duplex = options.Duplex != DuplexMode.Simplex;
        long pages = Math.Max(1, item.Pages);
        long copies = Math.Clamp(item.Copies * Math.Max(1, options.CopiesPerBatch), 1, 999);
        long sheets = duplex ? (pages + 1) / 2 : pages;
        return (int)Math.Min(int.MaxValue, sheets * copies);
    }

    public Task<PrintBatchResult> PrintAsync(
        IReadOnlyList<PrintItem> items,
        PrintOptions options,
        IProgress<PrintProgress>? progress,
        CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<PrintBatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                tcs.SetResult(Run(items, options, progress, ct));
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "BatchPrint-Engine",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    private PrintBatchResult Run(IReadOnlyList<PrintItem> items, PrintOptions options, IProgress<PrintProgress>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.PrinterName))
            throw new InvalidOperationException("No hay impresora seleccionada.");

        // La selección ya fue decidida por quien llama; aquí solo se descartan estados no imprimibles.
        var toPrint = items
            .Where(i => i.Status is PrintItemStatus.Ready or PrintItemStatus.Cancelled or PrintItemStatus.Error)
            .ToList();
        int sent = 0, failed = 0, cancelled = 0, pagesSent = 0;
        int sheetsTotal = toPrint.Sum(i => SheetsForItem(i, options));
        int sheetsDone = 0;

        for (int i = 0; i < toPrint.Count; i++)
        {
            var item = toPrint[i];
            if (ct.IsCancellationRequested)
            {
                // Los elementos restantes quedan cancelados sin enviarse.
                for (int k = i; k < toPrint.Count; k++)
                {
                    toPrint[k].Status = PrintItemStatus.Cancelled;
                    cancelled++;
                }
                break;
            }

            int sheetsBefore = sheetsDone;
            int ii = i;
            void OnSheet(int inItem) => progress?.Report(new PrintProgress(ii + 1, toPrint.Count, item.Name, PrintItemStatus.Sending,
                null, sheetsBefore + inItem, sheetsTotal));

            progress?.Report(new PrintProgress(i + 1, toPrint.Count, item.Name, PrintItemStatus.Sending, null, sheetsDone, sheetsTotal));
            item.Status = PrintItemStatus.Sending;
            item.ErrorMessage = null;

            try
            {
                int pages = PrintSingle(item, options, ct, OnSheet);
                item.Pages = pages;
                item.Status = PrintItemStatus.SentToSpooler;
                item.SpoolPrinter = options.PrinterName;
                item.SentUtc = DateTime.UtcNow;
                item.SeenInSpooler = false;
                sent++;
                pagesSent += pages;
                sheetsDone = sheetsBefore + SheetsForItem(item, options);
                progress?.Report(new PrintProgress(i + 1, toPrint.Count, item.Name, PrintItemStatus.SentToSpooler,
                    "Enviado al spooler de Windows", sheetsDone, sheetsTotal));
            }
            catch (OperationCanceledException)
            {
                item.Status = PrintItemStatus.Cancelled;
                cancelled++;
            }
            catch (PasswordProtectedException)
            {
                item.Status = PrintItemStatus.Protected;
                item.ErrorMessage = "Documento PDF protegido con contraseña.";
                failed++;
                progress?.Report(new PrintProgress(i + 1, toPrint.Count, item.Name, PrintItemStatus.Protected, item.ErrorMessage, sheetsDone, sheetsTotal));
            }
            catch (Exception ex)
            {
                item.Status = PrintItemStatus.Error;
                item.ErrorMessage = ex.Message;
                failed++;
                progress?.Report(new PrintProgress(i + 1, toPrint.Count, item.Name, PrintItemStatus.Error, ex.Message, sheetsDone, sheetsTotal));
            }
        }

        return new PrintBatchResult(sent, failed, cancelled, pagesSent);
    }

    /// <summary>Envía un archivo como un único trabajo. Devuelve el número de páginas enviadas.</summary>
    private int PrintSingle(PrintItem item, PrintOptions options, CancellationToken ct, Action<int>? onSheet = null)
    {
        ct.ThrowIfCancellationRequested();
        if (!File.Exists(item.FullPath))
        {
            item.Status = PrintItemStatus.FileNotFound;
            throw new FileNotFoundException("El archivo ya no existe.", item.FullPath);
        }

        // Imágenes y PDF se imprimen con la misma ruta: el origen de páginas decide cómo obtener cada hoja.
        using var source = PageSourceFactory.Open(item.FullPath);
        int frames = source.PageCount;

        var settings = new PrinterSettings { PrinterName = options.PrinterName };
        if (!settings.IsValid)
            throw new InvalidOperationException($"La impresora '{options.PrinterName}' no está disponible.");

        byte[]? devMode = _native.GetDevMode(options.PrinterName);
        if (devMode is not null)
            NativePrinterSettingsService.ApplyDevMode(settings, devMode);

        int copies = Math.Clamp(item.Copies * Math.Max(1, options.CopiesPerBatch), 1, 999);
        settings.Copies = (short)copies;
        settings.Collate = options.Collate && copies > 1;

        bool canDuplex = settings.CanDuplex;
        DuplexMode duplex = canDuplex ? options.Duplex : DuplexMode.Simplex;
        settings.Duplex = duplex switch
        {
            DuplexMode.DuplexLongEdge => Duplex.Vertical,
            DuplexMode.DuplexShortEdge => Duplex.Horizontal,
            _ => Duplex.Simplex,
        };

        // Configuración efectiva de este archivo: la individual tiene prioridad sobre la del lote.
        var scaling = item.Scaling ?? options.Scaling;
        var orientation = item.Orientation ?? options.Orientation;

        var page = settings.DefaultPageSettings;
        int? paperKind = item.PaperRawKind ?? options.PaperSize?.RawKind;
        if (paperKind is int pk)
        {
            var match = settings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.RawKind == pk);
            if (match is not null) page.PaperSize = match;
        }
        if (options.PaperSource is not null)
        {
            var match = settings.PaperSources.Cast<PaperSource>().FirstOrDefault(s => s.RawKind == options.PaperSource.RawKind);
            if (match is not null) page.PaperSource = match;
        }

        if (options.Resolution is not null)
        {
            var res = settings.PrinterResolutions.Cast<PrinterResolution>()
                .FirstOrDefault(r => r.X == options.Resolution.X && r.Y == options.Resolution.Y);
            if (res is not null) page.PrinterResolution = res;
        }

        // Color: solo se puede pedir color o monocromo al controlador; escala de grises se aplica en el dibujo.
        page.Color = options.Color == ColorMode.Color && settings.SupportsColor;

        ApplyMargins(page, options.Margins, scaling == ScalingMode.FullPage);

        using var doc = new PrintDocument
        {
            DocumentName = item.SpoolName = $"BatchPrint - {item.Name}",
            PrinterSettings = settings,
        };

        int pageIndex = 0;
        var grayAttrs = options.Color == ColorMode.Grayscale || options.Color == ColorMode.Monochrome
            ? CreateGrayscaleAttributes()
            : null;

        doc.QueryPageSettings += (_, e) =>
        {
            ct.ThrowIfCancellationRequested();
            var pageImage = source.GetPage(pageIndex);
            e.PageSettings!.Landscape = orientation switch
            {
                OrientationMode.Landscape => true,
                OrientationMode.Portrait => false,
                // Automático: página apaisada en hoja vertical y viceversa.
                _ => pageImage.Width > pageImage.Height,
            };
        };

        doc.PrintPage += (_, e) =>
        {
            ct.ThrowIfCancellationRequested();
            DrawPage(e, source.GetPage(pageIndex), scaling, grayAttrs);
            pageIndex++;
            e.HasMorePages = pageIndex < frames;
            // Hojas de este archivo ya enviadas al spooler (en dúplex, dos páginas por hoja), por copias.
            int sheetsSoFar = duplex != DuplexMode.Simplex ? (pageIndex + 1) / 2 : pageIndex;
            onSheet?.Invoke(sheetsSoFar * copies);
        };

        // Print() es síncrono: devuelve cuando el spooler acepta el trabajo.
        doc.Print();
        return frames;
    }

    private static void ApplyMargins(System.Drawing.Printing.PageSettings page, MarginsMm margins, bool fullPage)
    {
        // Límites físicos del controlador: el área imprimible no puede quedar fuera de la hoja.
        var printable = page.PrintableArea; // hundredths of an inch
        var hard = new Margins(
            left: (int)Math.Round(printable.X),
            right: (int)Math.Round(Math.Max(0, page.PaperSize.Width - printable.Right)),
            top: (int)Math.Round(printable.Y),
            bottom: (int)Math.Round(Math.Max(0, page.PaperSize.Height - printable.Bottom)));

        // Ocupar toda la hoja: sin márgenes configurados, solo los límites físicos del controlador.
        if (fullPage)
        {
            page.Margins = hard;
            return;
        }

        int MmToHundredths(double mm) => (int)Math.Round(mm / 25.4 * 100);

        page.Margins = new Margins(
            left: Math.Max(hard.Left, MmToHundredths(margins.Left)),
            right: Math.Max(hard.Right, MmToHundredths(margins.Right)),
            top: Math.Max(hard.Top, MmToHundredths(margins.Top)),
            bottom: Math.Max(hard.Bottom, MmToHundredths(margins.Bottom)));
    }

    private static void DrawPage(PrintPageEventArgs e, Image image, ScalingMode scaling, ImageAttributes? attrs)
    {
        var g = e.Graphics!;
        // Ocupar toda la hoja usa el área imprimible completa del controlador, sin márgenes.
        Rectangle area = scaling == ScalingMode.FullPage
            ? Rectangle.Round(e.PageSettings!.PrintableArea)
            : e.MarginBounds;
        g.PageUnit = GraphicsUnit.Display;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;

        float dpiX = image.HorizontalResolution > 0 ? image.HorizontalResolution : 96f;
        float dpiY = image.VerticalResolution > 0 ? image.VerticalResolution : 96f;
        float w, h;

        switch (scaling)
        {
            case ScalingMode.Original:
                // 1 unidad = 1/100 pulgada en GraphicsUnit.Display.
                w = image.Width / dpiX * 100f;
                h = image.Height / dpiY * 100f;
                break;
            case ScalingMode.Fill:
            case ScalingMode.FullPage:
                {
                    float s = Math.Max(area.Width / (float)image.Width, area.Height / (float)image.Height);
                    w = image.Width * s;
                    h = image.Height * s;
                    break;
                }
            default:
                {
                    float s = Math.Min(area.Width / (float)image.Width, area.Height / (float)image.Height);
                    w = image.Width * s;
                    h = image.Height * s;
                    break;
                }
        }

        float x = area.X + (area.Width - w) / 2f;
        float y = area.Y + (area.Height - h) / 2f;
        var target = new RectangleF(x, y, w, h);

        var previousClip = g.Clip;
        g.SetClip(area);
        using (var white = new SolidBrush(Color.White))
        {
            g.FillRectangle(white, target);
        }
        if (attrs is null)
        {
            g.DrawImage(image, target);
        }
        else
        {
            g.DrawImage(image, Rectangle.Round(target), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
        }
        g.Clip = previousClip;
    }

    private static ImageAttributes CreateGrayscaleAttributes()
    {
        var matrix = new System.Drawing.Imaging.ColorMatrix(new float[][]
        {
            new float[] { 0.299f, 0.299f, 0.299f, 0, 0 },
            new float[] { 0.587f, 0.587f, 0.587f, 0, 0 },
            new float[] { 0.114f, 0.114f, 0.114f, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 },
            new float[] { 0, 0, 0, 0, 1 },
        });
        var attrs = new ImageAttributes();
        attrs.SetColorMatrix(matrix);
        return attrs;
    }
}
