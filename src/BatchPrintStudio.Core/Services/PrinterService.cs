using System.Drawing.Printing;
using System.Printing;

namespace BatchPrintStudio.Core.Services;

/// <summary>
/// Consulta centralizada del sistema de impresión de Windows (System.Drawing.Printing y System.Printing).
/// No usa listas predefinidas de fabricantes y nunca cambia la impresora predeterminada.
/// </summary>
public sealed class PrinterService
{
    public IReadOnlyList<PrinterInfo> GetPrinters()
    {
        var result = new List<PrinterInfo>();
        string defaultName = GetDefaultPrinterName();

        // Estado y trabajos según System.Printing (puede fallar para impresoras virtuales o sin permisos).
        var queues = new Dictionary<string, PrintQueue>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var server = new LocalPrintServer(
                PrintSystemDesiredAccess.EnumerateServer);
            foreach (var q in server.GetPrintQueues(new[]
                     {
                         EnumeratedPrintQueueTypes.Local,
                         EnumeratedPrintQueueTypes.Connections
                     }))
            {
                queues[q.Name] = q;
            }
        }
        catch (Exception)
        {
            // Si System.Printing falla, la lista se completa solo con System.Drawing.
        }

        foreach (var name in PrinterSettings.InstalledPrinters.Cast<string>().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
        {
            var settings = new PrinterSettings { PrinterName = name };
            queues.TryGetValue(name, out var queue);
            result.Add(BuildInfo(name, settings, queue, string.Equals(name, defaultName, StringComparison.OrdinalIgnoreCase)));
        }
        return result;
    }

    /// <summary>
    /// Comprueba si el puerto TCP/IP de la impresora responde (solo conexión, sin enviar datos de impresión).
    /// Devuelve null si el puerto no es TCP/IP o no tiene dirección registrada.
    /// </summary>
    private static bool? ProbeTcpPort(string portName, int timeoutMs = 1500)
    {
        if (string.IsNullOrEmpty(portName)) return null;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Print\Monitors\Standard TCP/IP Port\Ports\" + portName);
            if (key is null) return null;

            // Windows guarda la dirección en distintos valores según cómo se creó el puerto.
            string host = "";
            foreach (var valueName in new[] { "HostAddress", "IPAddress", "HostName" })
            {
                if (key.GetValue(valueName) is string v && !string.IsNullOrWhiteSpace(v))
                {
                    host = v.Trim();
                    break;
                }
            }
            if (host.Length == 0) return null;

            int port = key.GetValue("PortNumber") is int p && p > 0 ? p : 9100;

            using var client = new System.Net.Sockets.TcpClient();
            var connect = client.ConnectAsync(host, port);
            return connect.Wait(timeoutMs) && client.Connected;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public PrinterInfo? GetPrinter(string name) =>
        GetPrinters().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public string GetDefaultPrinterName()
    {
        try
        {
            return new PrinterSettings().PrinterName ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static PrinterInfo BuildInfo(string name, PrinterSettings settings, PrintQueue? queue, bool isDefault)
    {
        var flags = new List<string>();
        bool offline = false, paused = false;
        string driver = "", port = "", connection = "Desconocida";
        int pending = 0;
        bool network = false, isVirtual = false;

        if (queue is not null)
        {
            try
            {
                driver = queue.QueueDriver?.Name ?? "";
                port = queue.QueuePort?.Name ?? "";
                pending = queue.NumberOfJobs;
                // Las colas remotas (compartidas o de red) tienen nombre completo \\servidor\impresora.
                network = queue.FullName.StartsWith(@"\\", StringComparison.Ordinal);
                isVirtual = port.StartsWith("PORTPROMPT", StringComparison.OrdinalIgnoreCase)
                            || port.StartsWith("nul", StringComparison.OrdinalIgnoreCase)
                            || port.StartsWith("FILE:", StringComparison.OrdinalIgnoreCase)
                            || port.StartsWith("XPSPort", StringComparison.OrdinalIgnoreCase)
                            || port.StartsWith("SHRFAX", StringComparison.OrdinalIgnoreCase);
                offline = queue.IsOffline;
                paused = queue.IsPaused;

                var st = queue.QueueStatus;
                if (st.HasFlag(PrintQueueStatus.PaperOut)) flags.Add("Sin papel");
                if (st.HasFlag(PrintQueueStatus.PaperJam)) flags.Add("Atasco de papel");
                if (st.HasFlag(PrintQueueStatus.DoorOpen)) flags.Add("Puerta abierta");
                if (st.HasFlag(PrintQueueStatus.TonerLow)) flags.Add("Tóner bajo");
                if (st.HasFlag(PrintQueueStatus.NoToner)) flags.Add("Sin tóner");
                if (st.HasFlag(PrintQueueStatus.OutOfMemory)) flags.Add("Memoria insuficiente");
                if (st.HasFlag(PrintQueueStatus.PagePunt)) flags.Add("Página demasiado compleja");
                if (st.HasFlag(PrintQueueStatus.Error)) flags.Add("Error de la impresora");
                if (st.HasFlag(PrintQueueStatus.NotAvailable)) flags.Add("No disponible");
                if (st.HasFlag(PrintQueueStatus.Offline)) flags.Add("Sin conexión");
            }
            catch
            {
                flags.Add("Estado no informado por el controlador");
            }
        }

        if (port.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) connection = "USB";
        else if (port.StartsWith("WSD", StringComparison.OrdinalIgnoreCase)) connection = "WSD (red)";
        else if (port.StartsWith("IP_", StringComparison.OrdinalIgnoreCase) || network) connection = "Red (TCP/IP)";
        else if (port.StartsWith("http", StringComparison.OrdinalIgnoreCase) || port.StartsWith("ipp", StringComparison.OrdinalIgnoreCase)) connection = "IPP";
        else if (port.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || port.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) connection = "Puerto local";
        else if (isVirtual) connection = "Virtual";
        else if (!string.IsNullOrEmpty(port)) connection = "Otro";

        IReadOnlyList<PaperSize> papers = Array.Empty<PaperSize>();
        IReadOnlyList<PaperSource> sources = Array.Empty<PaperSource>();
        IReadOnlyList<PrinterResolution> resolutions = Array.Empty<PrinterResolution>();
        bool color = false, duplex = false;
        try
        {
            if (settings.IsValid)
            {
                papers = settings.PaperSizes.Cast<PaperSize>().ToList();
                sources = settings.PaperSources.Cast<PaperSource>().ToList();
                resolutions = settings.PrinterResolutions.Cast<PrinterResolution>().ToList();
                color = settings.SupportsColor;
                duplex = settings.CanDuplex;
            }
            else
            {
                flags.Add("Controlador no válido o impresora no disponible");
            }
        }
        catch
        {
            flags.Add("No se pudieron leer las capacidades");
        }

        // Solo se comprueba la red si Windows dice "sin conexión" y el puerto es TCP/IP.
        bool? reachable = offline ? ProbeTcpPort(port) : null;

        return new PrinterInfo
        {
            NetworkReachable = reachable,
            Name = name,
            DriverName = driver,
            PortName = port,
            ConnectionType = connection,
            IsDefault = isDefault,
            IsNetwork = network,
            IsVirtual = isVirtual,
            SupportsColor = color,
            SupportsDuplex = duplex,
            PendingJobs = pending,
            StatusFlags = flags,
            IsOffline = offline,
            IsPaused = paused,
            PaperSizes = papers,
            PaperSources = sources,
            Resolutions = resolutions,
        };
    }
}
