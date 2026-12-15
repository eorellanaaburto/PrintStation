using BatchPrintStudio.Core.Models;

namespace BatchPrintStudio.Core.Services;

public sealed record ImportOptions(bool IncludeSubfolders = true, bool ExcludeHidden = true);

/// <summary>
/// Importa archivos y carpetas. Solo acepta formatos realmente procesables, evita duplicados
/// y devuelve elementos en orden alfabético natural. No modifica los archivos originales.
/// </summary>
public sealed class FileImportService
{
    public IReadOnlyList<string> CollectFiles(IEnumerable<string> paths, ImportOptions options, out int skippedUnsupported)
    {
        var files = new List<string>();
        skippedUnsupported = 0;
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                files.AddRange(EnumerateFolder(p, options, out int skippedHere));
                skippedUnsupported += skippedHere;
            }
            else if (File.Exists(p))
            {
                if (SupportedFormats.IsSupported(p)) files.Add(Path.GetFullPath(p));
                else skippedUnsupported++;
            }
        }

        return files
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, NaturalComparer.Instance)
            .ToList();
    }

    private static List<string> EnumerateFolder(string folder, ImportOptions options, out int skipped)
    {
        var enumOptions = new EnumerationOptions
        {
            RecurseSubdirectories = options.IncludeSubfolders,
            IgnoreInaccessible = true,
            AttributesToSkip = options.ExcludeHidden ? FileAttributes.Hidden | FileAttributes.System : FileAttributes.System,
            ReturnSpecialDirectories = false,
        };

        var supported = new List<string>();
        skipped = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*", enumOptions))
        {
            if (SupportedFormats.IsSupported(file)) supported.Add(Path.GetFullPath(file));
            else skipped++;
        }
        return supported;
    }

    public PrintItem CreateItem(string path)
    {
        var info = new FileInfo(path);
        return new PrintItem(path)
        {
            SizeBytes = info.Exists ? info.Length : 0,
            ModifiedUtc = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue,
            Status = info.Exists ? PrintItemStatus.Pending : PrintItemStatus.FileNotFound,
        };
    }
}
