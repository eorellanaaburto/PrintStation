using System.Drawing.Printing;
using System.Runtime.InteropServices;
using BatchPrintStudio.Core.Native;

namespace BatchPrintStudio.Core.Services;

/// <summary>
/// Abre las preferencias nativas del controlador (DocumentProperties con DM_IN_PROMPT) y
/// guarda el DEVMODE resultante por impresora dentro de la aplicación. No modifica las
/// preferencias globales de impresión de Windows.
/// </summary>
public sealed class NativePrinterSettingsService
{
    private readonly Dictionary<string, byte[]> _devModes = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    /// <summary>DEVMODE guardado para la impresora, o null si el usuario no configuró propiedades nativas.</summary>
    public byte[]? GetDevMode(string printerName)
    {
        lock (_lock)
        {
            return _devModes.TryGetValue(printerName, out var bytes) ? bytes : null;
        }
    }

    public void SetDevMode(string printerName, byte[]? devMode)
    {
        lock (_lock)
        {
            if (devMode is null) _devModes.Remove(printerName);
            else _devModes[printerName] = devMode;
        }
    }

    /// <summary>
    /// Muestra el cuadro de propiedades del controlador, partiendo del DEVMODE guardado (o el actual de Windows).
    /// Devuelve true si el usuario aceptó y el DEVMODE fue guardado.
    /// </summary>
    public bool ShowNativeProperties(IntPtr ownerHwnd, string printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName)) return false;

        if (!NativeMethods.OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero) || hPrinter == IntPtr.Zero)
            throw new InvalidOperationException(
                $"No se pudo abrir la impresora '{printerName}' (código {Marshal.GetLastWin32Error()}).");

        try
        {
            byte[] input = GetDevMode(printerName) ?? ReadCurrentDevMode(printerName);
            int size = NativeMethods.DocumentProperties(ownerHwnd, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (size <= 0) size = input.Length;
            size = Math.Max(size, input.Length);

            IntPtr outBuf = Marshal.AllocHGlobal(size);
            IntPtr inBuf = Marshal.AllocHGlobal(input.Length);
            try
            {
                Marshal.Copy(input, 0, inBuf, input.Length);
                int result = NativeMethods.DocumentProperties(
                    ownerHwnd,
                    hPrinter,
                    printerName,
                    outBuf,
                    inBuf,
                    NativeMethods.DM_IN_BUFFER | NativeMethods.DM_IN_PROMPT | NativeMethods.DM_OUT_BUFFER);

                if (result != NativeMethods.IDOK) return false;

                var bytes = new byte[size];
                Marshal.Copy(outBuf, bytes, 0, size);
                SetDevMode(printerName, bytes);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(outBuf);
                Marshal.FreeHGlobal(inBuf);
            }
        }
        finally
        {
            NativeMethods.ClosePrinter(hPrinter);
        }
    }

    /// <summary>Lee el DEVMODE actual que Windows entrega para la impresora (sin mostrar diálogos).</summary>
    public byte[] ReadCurrentDevMode(string printerName)
    {
        var settings = new PrinterSettings { PrinterName = printerName };
        IntPtr hg = settings.GetHdevmode();
        if (hg == IntPtr.Zero) throw new InvalidOperationException("La impresora no devolvió un DEVMODE válido.");
        try
        {
            IntPtr ptr = NativeMethods.GlobalLock(hg);
            UIntPtr size = NativeMethods.GlobalSize(hg);
            var bytes = new byte[(int)size];
            Marshal.Copy(ptr, bytes, 0, bytes.Length);
            NativeMethods.GlobalUnlock(hg);
            return bytes;
        }
        finally
        {
            NativeMethods.GlobalFree(hg);
        }
    }

    /// <summary>Aplica el DEVMODE guardado a un PrinterSettings de trabajo.</summary>
    public static void ApplyDevMode(PrinterSettings settings, byte[] devMode)
    {
        IntPtr hg = NativeMethods.GlobalAlloc(NativeMethods.GMEM_MOVEABLE | NativeMethods.GMEM_ZEROINIT, (UIntPtr)devMode.Length);
        if (hg == IntPtr.Zero) throw new OutOfMemoryException("No se pudo reservar memoria para el DEVMODE.");
        IntPtr ptr = NativeMethods.GlobalLock(hg);
        Marshal.Copy(devMode, 0, ptr, devMode.Length);
        NativeMethods.GlobalUnlock(hg);
        settings.SetHdevmode(hg);
    }
}
