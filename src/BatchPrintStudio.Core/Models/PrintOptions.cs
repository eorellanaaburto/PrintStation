using System.Drawing.Printing;

namespace BatchPrintStudio.Core.Models;

public enum ColorMode
{
    Color,
    Grayscale,
    Monochrome,
}

public enum DuplexMode
{
    Simplex,
    DuplexLongEdge,
    DuplexShortEdge,
}

public enum OrientationMode
{
    Auto,
    Portrait,
    Landscape,
}

public enum ScalingMode
{
    FitToPrintableArea,
    Original,
    Fill,
    /// <summary>Cubre toda el área imprimible del controlador (sin márgenes), recortando el excedente.</summary>
    FullPage,
}

public enum PrintOrderMode
{
    QueueOrder,
    NameAscending,
    NameDescending,
    ModifiedDate,
    FileType,
    Reverse,
}

/// <summary>Márgenes en milímetros.</summary>
public sealed record MarginsMm(double Top, double Bottom, double Left, double Right)
{
    public static MarginsMm Default => new(10, 10, 10, 10);
}

/// <summary>
/// Configuración de impresión del lote. Se aplica a cada trabajo sobre la base de las
/// propiedades nativas del controlador (DEVMODE) cuando el usuario las haya configurado.
/// </summary>
public sealed class PrintOptions
{
    public string PrinterName { get; set; } = "";
    public PaperSize? PaperSize { get; set; }
    public PaperSource? PaperSource { get; set; }
    public PrinterResolution? Resolution { get; set; }
    public ColorMode Color { get; set; } = ColorMode.Color;
    public DuplexMode Duplex { get; set; } = DuplexMode.Simplex;
    public OrientationMode Orientation { get; set; } = OrientationMode.Auto;
    public ScalingMode Scaling { get; set; } = ScalingMode.FitToPrintableArea;
    public bool Collate { get; set; } = true;
    public int CopiesPerBatch { get; set; } = 1;
    public MarginsMm Margins { get; set; } = MarginsMm.Default;
    public PrintOrderMode OrderMode { get; set; } = PrintOrderMode.QueueOrder;
    public bool ConfirmBeforePrint { get; set; } = true;
}
