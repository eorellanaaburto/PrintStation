using System.Runtime.InteropServices;

namespace BatchPrintStudio.Core.Services;

/// <summary>Orden natural de Windows (Imagen2 &lt; Imagen10), usando StrCmpLogicalW.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string x, string y);

    public int Compare(string? x, string? y) => StrCmpLogicalW(x ?? string.Empty, y ?? string.Empty);
}
