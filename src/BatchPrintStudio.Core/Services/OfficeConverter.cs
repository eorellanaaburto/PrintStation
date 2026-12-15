using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace BatchPrintStudio.Core.Services;

/// <summary>
/// Convierte Word, Excel y PowerPoint a PDF usando la aplicación de Office que ya esté instalada
/// en el equipo (automatización COM). El archivo original nunca se modifica. El PDF queda en caché en
/// %LocalAppData%\PrintStation\cache y la impresión se hace sobre ese PDF.
/// Requisito: Microsoft Office (Word, Excel o PowerPoint, según el archivo). No se distribuye Office.
/// </summary>
public static class OfficeConverter
{
    private static readonly string[] Extensions = { ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx" };
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(180);

    public static bool IsOffice(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Caché de PDF convertidos. Va en la carpeta temporal: Office no puede escribir en una carpeta nueva creada directamente en %LocalAppData%.</summary>
    public static string CacheDir => Path.Combine(Path.GetTempPath(), "PrintStation", "office-cache");

    /// <summary>Devuelve la ruta de un PDF equivalente al archivo de Office, convirtiéndolo si hace falta.</summary>
    public static string ToPdf(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("El archivo ya no existe.", path);

        string key = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}"))).Substring(0, 32);
        Directory.CreateDirectory(CacheDir);
        string target = Path.Combine(CacheDir, key + ".pdf");
        if (File.Exists(target) && new FileInfo(target).Length > 0) return target;

        // Office elige el formato por la extensión: el temporal debe terminar en .pdf.
        string tmp = Path.Combine(CacheDir, key + ".part.pdf");
        string ext = info.Extension.ToLowerInvariant();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (ext is ".doc" or ".docx") ConvertWord(info.FullName, tmp);
                else if (ext is ".xls" or ".xlsx") ConvertExcel(info.FullName, tmp);
                else ConvertPowerPoint(info.FullName, tmp);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true,
            Name = "BatchPrint-Office",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(Timeout))
            throw new TimeoutException("Office tardó demasiado en convertir el archivo (¿tiene una ventana de contraseña abierta?).");
        if (error is not null)
        {
            TryDelete(tmp);
            throw new InvalidOperationException("No se pudo convertir con Office: " + error.Message, error);
        }
        if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0)
            throw new InvalidOperationException("Office no generó el PDF.");

        File.Move(tmp, target, overwrite: true);
        return target;
    }

    private static void ConvertWord(string source, string pdfOut)
    {
        var type = Type.GetTypeFromProgID("Word.Application")
                   ?? throw new InvalidOperationException("Microsoft Word no está instalado.");
        dynamic app = Activator.CreateInstance(type)!;
        dynamic? doc = null;
        try
        {
            app.Visible = false;
            app.DisplayAlerts = 0; // wdAlertsNone
            doc = app.Documents.Open(source, ReadOnly: true, AddToRecentFiles: false, ConfirmConversions: false, Visible: false);
            doc.ExportAsFixedFormat(pdfOut, 17); // wdExportFormatPDF
        }
        finally
        {
            try { doc?.Close(0); } catch { /* wdDoNotSaveChanges */ }
            try { app.Quit(0); } catch { }
            ReleaseCom(doc);
            ReleaseCom(app);
        }
    }

    private static void ConvertExcel(string source, string pdfOut)
    {
        var type = Type.GetTypeFromProgID("Excel.Application")
                   ?? throw new InvalidOperationException("Microsoft Excel no está instalado.");
        dynamic app = Activator.CreateInstance(type)!;
        dynamic? book = null;
        try
        {
            app.Visible = false;
            app.DisplayAlerts = false;
            book = app.Workbooks.Open(source, ReadOnly: true);
            book.ExportAsFixedFormat(0, pdfOut); // xlTypePDF
        }
        finally
        {
            try { book?.Close(false); } catch { }
            try { app.Quit(); } catch { }
            ReleaseCom(book);
            ReleaseCom(app);
        }
    }

    private static void ConvertPowerPoint(string source, string pdfOut)
    {
        var type = Type.GetTypeFromProgID("PowerPoint.Application")
                   ?? throw new InvalidOperationException("Microsoft PowerPoint no está instalado.");
        dynamic app = Activator.CreateInstance(type)!;
        dynamic? pres = null;
        try
        {
            pres = app.Presentations.Open(source, ReadOnly: -1, Untitled: 0, WithWindow: 0); // msoTrue, msoFalse, msoFalse
            pres.SaveAs(pdfOut, 32); // ppSaveAsPDF
        }
        finally
        {
            try { pres?.Close(); } catch { }
            try { app.Quit(); } catch { }
            ReleaseCom(pres);
            ReleaseCom(app);
        }
    }

    private static void ReleaseCom(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj))
            Marshal.ReleaseComObject(obj);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
