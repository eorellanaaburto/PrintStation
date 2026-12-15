using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace BatchPrintStudio.Core.Models;

/// <summary>Elemento de la cola de impresión. Representa un archivo original (nunca se modifica).</summary>
public sealed class PrintItem : INotifyPropertyChanged
{
    private PrintItemStatus _status = PrintItemStatus.Pending;
    private bool _isSelected = true;
    private int _copies = 1;
    private int _order;
    private string? _errorMessage;
    private int _pages = 1;
    private ImageSource? _thumbnail;

    public PrintItem(string fullPath)
    {
        FullPath = fullPath;
        Id = Guid.NewGuid();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; }
    public string FullPath { get; }
    public string Name => Path.GetFileName(FullPath);
    public string Format => SupportedFormats.FormatOf(FullPath);
    public long SizeBytes { get; set; }
    public DateTime ModifiedUtc { get; set; }

    public int Order
    {
        get => _order;
        set => Set(ref _order, value);
    }

    public int Pages
    {
        get => _pages;
        set { if (Set(ref _pages, value)) OnPropertyChanged(nameof(PagesText)); }
    }

    public string PagesText => Pages.ToString();

    public int Copies
    {
        get => _copies;
        set => Set(ref _copies, Math.Clamp(value, 1, 999));
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public PrintItemStatus Status
    {
        get => _status;
        set
        {
            if (Set(ref _status, value)) OnPropertyChanged(nameof(StatusText));
        }
    }

    public string StatusText => Status.ToText();

    // Seguimiento en la cola de Windows (solo informativo; no confirma salida física).
    public string? SpoolName { get; set; }
    public string? SpoolPrinter { get; set; }
    public DateTime? SentUtc { get; set; }
    public bool SeenInSpooler { get; set; }

    public string? ErrorMessage
    {
        get => _errorMessage;
        set => Set(ref _errorMessage, value);
    }

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set => Set(ref _thumbnail, value);
    }

    public string SizeText => FormatSize(SizeBytes);

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : $"{size:0.0} {units[unit]}";
    }

    // Configuración individual: null significa "usar la del lote".
    private ScalingMode? _scaling;
    private OrientationMode? _orientation;
    private int? _paperRawKind;

    public ScalingMode? Scaling
    {
        get => _scaling;
        set { if (Set(ref _scaling, value)) OnPropertyChanged(nameof(ConfigText)); }
    }

    public OrientationMode? Orientation
    {
        get => _orientation;
        set
        {
            if (!Set(ref _orientation, value)) return;
            OnPropertyChanged(nameof(ConfigText));
            OnPropertyChanged(nameof(OrientationChoice));
        }
    }

    /// <summary>Opciones de orientación para la columna de la cola (null = la del lote).</summary>
    public static IReadOnlyList<OrientationChoice> OrientationChoices { get; } = new[]
    {
        new OrientationChoice("Del lote", null),
        new OrientationChoice("Automática", OrientationMode.Auto),
        new OrientationChoice("Vertical", OrientationMode.Portrait),
        new OrientationChoice("Horizontal", OrientationMode.Landscape),
    };

    /// <summary>Selección de orientación de esta fila, enlazada a la columna de la cola.</summary>
    public OrientationChoice OrientationChoice
    {
        get => OrientationChoices.First(c => c.Value == _orientation);
        set => Orientation = value.Value;
    }

    /// <summary>Código RawKind del papel elegido para este archivo, o null para el del lote.</summary>
    public int? PaperRawKind
    {
        get => _paperRawKind;
        set { if (Set(ref _paperRawKind, value)) OnPropertyChanged(nameof(ConfigText)); }
    }

    public bool HasCustomSettings => Scaling is not null || Orientation is not null || PaperRawKind is not null;

    public string ConfigText => HasCustomSettings ? "Personalizada" : "Predeterminada";

    public void ResetCustomSettings()
    {
        Scaling = null;
        Orientation = null;
        PaperRawKind = null;
    }

    /// <summary>Un archivo se imprime solo si está marcado, listo y existe.</summary>
    public bool CanPrint => IsSelected && Status is PrintItemStatus.Ready or PrintItemStatus.Cancelled or PrintItemStatus.Error
        && Status != PrintItemStatus.FileNotFound;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Opción de orientación con texto visible; Value null significa "usar la del lote".</summary>
public sealed record OrientationChoice(string Display, OrientationMode? Value)
{
    public override string ToString() => Display;
}
