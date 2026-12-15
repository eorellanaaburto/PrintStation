namespace BatchPrintStudio.Core.Models;

/// <summary>
/// Estados de un elemento de la cola. Solo "SentToSpooler" indica envío al spooler;
/// nunca se marca como impreso físicamente sin confirmación del spooler.
/// </summary>
public enum PrintItemStatus
{
    Pending,
    Analyzing,
    Converting,
    GeneratingPreview,
    Ready,
    Sending,
    SentToSpooler,
    Printed,
    SentUnconfirmed,
    Paused,
    Cancelled,
    Error,
    FileNotFound,
    UnsupportedFormat,
    Protected
}

public static class PrintItemStatusText
{
    public static string ToText(this PrintItemStatus status) => status switch
    {
        PrintItemStatus.Pending => "Pendiente",
        PrintItemStatus.Analyzing => "Analizando",
        PrintItemStatus.Converting => "Convirtiendo",
        PrintItemStatus.GeneratingPreview => "Generando vista previa",
        PrintItemStatus.Ready => "Listo",
        PrintItemStatus.Sending => "Enviando a impresión",
        PrintItemStatus.SentToSpooler => "En cola de Windows",
        PrintItemStatus.Printed => "Impreso (salió de la cola)",
        PrintItemStatus.SentUnconfirmed => "Enviado (no visible en cola)",
        PrintItemStatus.Paused => "Pausado",
        PrintItemStatus.Cancelled => "Cancelado",
        PrintItemStatus.Error => "Error",
        PrintItemStatus.FileNotFound => "Archivo no encontrado",
        PrintItemStatus.UnsupportedFormat => "Formato no compatible",
        PrintItemStatus.Protected => "Documento protegido",
        _ => status.ToString()
    };
}
