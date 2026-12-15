using System.Printing;

namespace BatchPrintStudio.Core.Services;

/// <summary>Consulta los trabajos pendientes en la cola de una impresora de Windows.</summary>
public static class SpoolMonitor
{
    /// <summary>Nombres de los trabajos que todavía están en la cola de la impresora.</summary>
    public static HashSet<string> JobNames(string printerName)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(printerName);
        queue.Refresh();
        foreach (PrintSystemJobInfo job in queue.GetPrintJobInfoCollection())
        {
            if (!string.IsNullOrEmpty(job.Name)) names.Add(job.Name);
        }
        return names;
    }
}
