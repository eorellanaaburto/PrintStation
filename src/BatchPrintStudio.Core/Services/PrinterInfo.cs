using System.Drawing.Printing;

namespace BatchPrintStudio.Core.Services;

/// <summary>Información de una impresora instalada en Windows, obtenida del sistema de impresión.</summary>
public sealed class PrinterInfo
{
    public required string Name { get; init; }
    public string DriverName { get; init; } = "";
    public string PortName { get; init; } = "";
    public string ConnectionType { get; init; } = "";
    public bool IsDefault { get; init; }
    public bool IsNetwork { get; init; }
    public bool IsVirtual { get; init; }
    public bool SupportsColor { get; init; }
    public bool SupportsDuplex { get; init; }
    public int PendingJobs { get; init; }

    /// <summary>Estado informado por Windows. Vacío si el controlador no informa nada: no implica "lista".</summary>
    public IReadOnlyList<string> StatusFlags { get; init; } = Array.Empty<string>();

    public bool IsOffline { get; init; }
    public bool IsPaused { get; init; }

    /// <summary>Para impresoras TCP/IP: true si el puerto de impresión responde. Null si no se comprobó.</summary>
    public bool? NetworkReachable { get; init; }

    /// <summary>Windows marca la cola sin conexión, pero la impresora responde en red: suele ser un estado viejo de la cola.</summary>
    public bool OfflineButReachable => IsOffline && NetworkReachable == true;

    public IReadOnlyList<PaperSize> PaperSizes { get; init; } = Array.Empty<PaperSize>();
    public IReadOnlyList<PaperSource> PaperSources { get; init; } = Array.Empty<PaperSource>();
    public IReadOnlyList<PrinterResolution> Resolutions { get; init; } = Array.Empty<PrinterResolution>();

    public string StatusSummary
    {
        get
        {
            if (OfflineButReachable) return "Windows la marca sin conexión, pero responde en red";
            if (IsOffline) return "Sin conexión";
            if (IsPaused) return "Pausada";
            if (StatusFlags.Count > 0) return string.Join(", ", StatusFlags);
            return "Instalada, sin errores informados";
        }
    }

    public bool HasProblem => IsOffline || IsPaused || StatusFlags.Count > 0;

    public override string ToString() => Name;
}
