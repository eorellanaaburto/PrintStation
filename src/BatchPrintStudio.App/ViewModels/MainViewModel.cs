using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Media;
using BatchPrintStudio.Core.Models;
using BatchPrintStudio.Core.Services;

namespace BatchPrintStudio.App.ViewModels;

/// <summary>ViewModel de la ventana principal. Toda la lógica de impresión vive en los servicios de Core.</summary>
public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly PrinterService _printerService = new();
    private readonly NativePrinterSettingsService _native = new();
    private readonly FileImportService _import = new();
    private readonly ImageDocumentService _images = new();
    private readonly PrintEngine _engine;
    private readonly SemaphoreSlim _analysisLimit = new(Math.Max(2, Environment.ProcessorCount / 2));
    private CancellationTokenSource? _printCts;
    private int _previewVersion;
    private bool _suppressConfigSync;

    public MainViewModel()
    {
        _engine = new PrintEngine(_native, _images);

        foreach (var m in new[] { OrderOption(PrintOrderMode.QueueOrder, "Usar el orden de la cola (1 → N)"),
                                  OrderOption(PrintOrderMode.NameAscending, "Ordenar por nombre (A → Z)"),
                                  OrderOption(PrintOrderMode.NameDescending, "Ordenar por nombre (Z → A)"),
                                  OrderOption(PrintOrderMode.FileType, "Ordenar por tipo (PDF, DOCX, JPG, ...)"),
                                  OrderOption(PrintOrderMode.ModifiedDate, "Ordenar por fecha de modificación (más antiguo primero)"),
                                  OrderOption(PrintOrderMode.Reverse, "Orden inverso a la cola") })
        {
            OrderOptions.Add(m);
        }
        SelectedOrderMode = OrderOptions[0];

        ScalingOptions.Add(new("Ajustar al área imprimible", ScalingMode.FitToPrintableArea));
        ScalingOptions.Add(new("Tamaño original", ScalingMode.Original));
        ScalingOptions.Add(new("Rellenar (recortar excedente)", ScalingMode.Fill));
        ScalingOptions.Add(new("Ocupar toda la hoja (sin márgenes)", ScalingMode.FullPage));
        SelectedScaling = ScalingOptions[0];

        OrientationOptions.Add(new("Automática por archivo", OrientationMode.Auto));
        OrientationOptions.Add(new("Vertical", OrientationMode.Portrait));
        OrientationOptions.Add(new("Horizontal", OrientationMode.Landscape));
        SelectedOrientation = OrientationOptions[0];

        CommandsInit();
        LoadPrinters();
        Log_Add("Aplicación iniciada.");
    }

    // ----- Colecciones -----
    public ObservableCollection<PrintItem> Items { get; } = new();
    public ObservableCollection<PrinterInfo> Printers { get; } = new();
    public ObservableCollection<ComboOption<PaperSize>> PaperOptions { get; } = new();
    public ObservableCollection<ComboOption<PaperSource>> SourceOptions { get; } = new();
    public ObservableCollection<ComboOption<PrinterResolution>> QualityOptions { get; } = new();
    public ObservableCollection<ComboOption<ColorMode>> ColorOptions { get; } = new();
    public ObservableCollection<ComboOption<DuplexMode>> DuplexOptions { get; } = new();
    public ObservableCollection<ComboOption<ScalingMode>> ScalingOptions { get; } = new();
    public ObservableCollection<ComboOption<OrientationMode>> OrientationOptions { get; } = new();
    public ObservableCollection<ComboOption<PrintOrderMode>> OrderOptions { get; } = new();
    public ObservableCollection<string> LogEntries { get; } = new();

    /// <summary>Elementos resaltados en la tabla (los fija la vista).</summary>
    public List<PrintItem> HighlightedItems { get; set; } = new();

    // ----- Selección y vista previa -----
    private PrintItem? _currentItem;
    public PrintItem? CurrentItem
    {
        get => _currentItem;
        set
        {
            if (Set(ref _currentItem, value))
            {
                PreviewPageIndex = 0;
                _ = LoadPreviewAsync();
                OnPropertyChanged(nameof(PreviewTitle));
                CommandsRefresh();
            }
        }
    }

    private ImageSource? _previewImage;
    public ImageSource? PreviewImage { get => _previewImage; private set => Set(ref _previewImage, value); }

    private int _previewPageIndex;
    public int PreviewPageIndex
    {
        get => _previewPageIndex;
        set
        {
            if (Set(ref _previewPageIndex, Math.Max(0, value)))
            {
                OnPropertyChanged(nameof(PreviewPageText));
                _ = LoadPreviewAsync();
            }
        }
    }

    public int PreviewPageCount => Math.Max(1, CurrentItem?.Pages ?? 1);
    public string PreviewPageText => $"{PreviewPageIndex + 1} / {PreviewPageCount}";
    public string PreviewTitle => CurrentItem is null ? "Vista previa" : $"Vista previa ({CurrentItem.Name})";

    private double _previewZoom = 0.46;
    public double PreviewZoom
    {
        get => _previewZoom;
        set { if (Set(ref _previewZoom, Math.Clamp(value, 0.1, 4.0))) OnPropertyChanged(nameof(PreviewZoomText)); }
    }
    public string PreviewZoomText => $"{PreviewZoom * 100:0}%";

    // ----- Impresora -----
    private PrinterInfo? _selectedPrinter;
    public PrinterInfo? SelectedPrinter
    {
        get => _selectedPrinter;
        set
        {
            if (Set(ref _selectedPrinter, value))
            {
                ReloadPrinterOptions(keepNativeDevMode: true);
                OnPropertyChanged(nameof(PrinterInfoText));
                OnPropertyChanged(nameof(PrinterStatusText));
                OnPropertyChanged(nameof(PrinterHasProblem));
                OnPropertyChanged(nameof(SpoolerRestartVisibility));
                RefreshStats();
                CommandsRefresh();
            }
        }
    }

    public string PrinterInfoText => SelectedPrinter is null
        ? "No hay impresoras instaladas"
        : $"Controlador: {SelectedPrinter.DriverName}\nPuerto: {SelectedPrinter.PortName}  ·  Conexión: {SelectedPrinter.ConnectionType}\nTrabajos pendientes en Windows: {SelectedPrinter.PendingJobs}";

    public string PrinterStatusText => SelectedPrinter?.StatusSummary ?? "Sin impresora";
    public bool PrinterHasProblem => SelectedPrinter?.HasProblem ?? true;

    /// <summary>El botón de reinicio de la cola solo aparece cuando Windows marca la impresora sin conexión.</summary>
    public Visibility SpoolerRestartVisibility =>
        SelectedPrinter?.IsOffline == true ? Visibility.Visible : Visibility.Collapsed;

    // ----- Configuración de impresión -----
    private ComboOption<PaperSize>? _selectedPaper;
    public ComboOption<PaperSize>? SelectedPaper { get => _selectedPaper; set { if (Set(ref _selectedPaper, value)) OnConfigChanged(); } }

    private ComboOption<PaperSource>? _selectedSource;
    public ComboOption<PaperSource>? SelectedSource { get => _selectedSource; set { if (Set(ref _selectedSource, value)) OnConfigChanged(); } }

    private ComboOption<PrinterResolution>? _selectedQuality;
    public ComboOption<PrinterResolution>? SelectedQuality { get => _selectedQuality; set { if (Set(ref _selectedQuality, value)) OnConfigChanged(); } }

    private ComboOption<ColorMode>? _selectedColor;
    public ComboOption<ColorMode>? SelectedColor { get => _selectedColor; set { if (Set(ref _selectedColor, value)) OnConfigChanged(); } }

    private ComboOption<DuplexMode>? _selectedDuplex;
    public ComboOption<DuplexMode>? SelectedDuplex { get => _selectedDuplex; set { if (Set(ref _selectedDuplex, value)) OnConfigChanged(); } }

    private ComboOption<ScalingMode>? _selectedScaling;
    public ComboOption<ScalingMode>? SelectedScaling { get => _selectedScaling; set { if (Set(ref _selectedScaling, value)) OnConfigChanged(); } }

    private ComboOption<OrientationMode>? _selectedOrientation;
    public ComboOption<OrientationMode>? SelectedOrientation { get => _selectedOrientation; set { if (Set(ref _selectedOrientation, value)) OnConfigChanged(); } }

    private ComboOption<PrintOrderMode>? _selectedOrderMode;
    public ComboOption<PrintOrderMode>? SelectedOrderMode
    {
        get => _selectedOrderMode;
        set { if (Set(ref _selectedOrderMode, value)) { OnConfigChanged(); OnPropertyChanged(nameof(IsQueueOrderMode)); } }
    }

    public bool IsQueueOrderMode => SelectedOrderMode?.Value == PrintOrderMode.QueueOrder;

    // Enlaces de los RadioButton del panel "Orden de impresión continua".
    public bool IsOrderQueue { get => OrderIs(PrintOrderMode.QueueOrder); set => SetOrder(value, PrintOrderMode.QueueOrder); }
    public bool IsOrderNameAsc { get => OrderIs(PrintOrderMode.NameAscending); set => SetOrder(value, PrintOrderMode.NameAscending); }
    public bool IsOrderNameDesc { get => OrderIs(PrintOrderMode.NameDescending); set => SetOrder(value, PrintOrderMode.NameDescending); }
    public bool IsOrderType { get => OrderIs(PrintOrderMode.FileType); set => SetOrder(value, PrintOrderMode.FileType); }
    public bool IsOrderDate { get => OrderIs(PrintOrderMode.ModifiedDate); set => SetOrder(value, PrintOrderMode.ModifiedDate); }
    public bool IsOrderReverse { get => OrderIs(PrintOrderMode.Reverse); set => SetOrder(value, PrintOrderMode.Reverse); }

    private bool OrderIs(PrintOrderMode mode) => SelectedOrderMode?.Value == mode;

    private void SetOrder(bool value, PrintOrderMode mode)
    {
        if (!value) return;
        SelectedOrderMode = OrderOptions.First(o => o.Value == mode);
        OnPropertyChanged(nameof(IsOrderQueue));
        OnPropertyChanged(nameof(IsOrderNameAsc));
        OnPropertyChanged(nameof(IsOrderNameDesc));
        OnPropertyChanged(nameof(IsOrderType));
        OnPropertyChanged(nameof(IsOrderDate));
        OnPropertyChanged(nameof(IsOrderReverse));
    }

    /// <summary>Selección de todas las filas de la cola (casilla de la cabecera).</summary>
    public bool AllSelected
    {
        get => Items.Count > 0 && Items.All(i => i.IsSelected);
        set
        {
            foreach (var i in Items) i.IsSelected = value;
            RefreshStats();
            OnPropertyChanged(nameof(AllSelected));
        }
    }

    public RelayCommand ResetMarginsCommand { get; private set; } = null!;

    private int _copiesPerBatch = 1;
    public int CopiesPerBatch
    {
        get => _copiesPerBatch;
        set { if (Set(ref _copiesPerBatch, Math.Clamp(value, 1, 999))) OnConfigChanged(); }
    }

    private bool _collate = true;
    public bool Collate { get => _collate; set { if (Set(ref _collate, value)) OnConfigChanged(); } }

    private double _marginTop = 10, _marginBottom = 10, _marginLeft = 10, _marginRight = 10;
    private bool _lockMargins = true;
    public double MarginTop { get => _marginTop; set => SetMargin(ref _marginTop, value, nameof(MarginTop)); }
    public double MarginBottom { get => _marginBottom; set => SetMargin(ref _marginBottom, value, nameof(MarginBottom)); }
    public double MarginLeft { get => _marginLeft; set => SetMargin(ref _marginLeft, value, nameof(MarginLeft)); }
    public double MarginRight { get => _marginRight; set => SetMargin(ref _marginRight, value, nameof(MarginRight)); }

    public bool LockMargins { get => _lockMargins; set { if (Set(ref _lockMargins, value) && value) SetAllMargins(_marginTop); } }

    // Opciones de la ventana "Opciones"
    public bool ConfirmBeforePrint { get; set; } = true;
    public bool IncludeSubfolders { get; set; } = true;
    public bool ExcludeHidden { get; set; } = true;

    // ----- Estado y contadores -----
    private string _statusText = "Listo para imprimir";
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    private bool _isPrinting;
    public bool IsPrinting
    {
        get => _isPrinting;
        private set { if (Set(ref _isPrinting, value)) { OnPropertyChanged(nameof(CanPrintBatch)); CommandsRefresh(); } }
    }

    private double _progressValue;
    public double ProgressValue { get => _progressValue; private set => Set(ref _progressValue, value); }

    private string _progressText = "";
    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }

    private int _fileCount;
    public int FileCount { get => _fileCount; private set => Set(ref _fileCount, value); }

    private int _pagesTotal;
    public int PagesTotal { get => _pagesTotal; private set => Set(ref _pagesTotal, value); }

    private int _sheetsEstimate;
    public int SheetsEstimate { get => _sheetsEstimate; private set => Set(ref _sheetsEstimate, value); }

    private string _configSummary = "";
    public string ConfigSummary { get => _configSummary; private set => Set(ref _configSummary, value); }

    public bool CanPrintBatch => !IsPrinting && SelectedPrinter is not null && !SelectedPrinter.IsOffline
                                 && Items.Any(i => i.IsSelected && i.CanPrint);

    // ----- Comandos -----
    public RelayCommand AddFilesCommand { get; private set; } = null!;
    public RelayCommand AddFolderCommand { get; private set; } = null!;
    public RelayCommand PasteCommand { get; private set; } = null!;
    public RelayCommand RemoveCommand { get; private set; } = null!;
    public RelayCommand ClearCommand { get; private set; } = null!;
    public RelayCommand MoveUpCommand { get; private set; } = null!;
    public RelayCommand MoveDownCommand { get; private set; } = null!;
    public RelayCommand DuplicateCommand { get; private set; } = null!;
    public RelayCommand SelectAllCommand { get; private set; } = null!;
    public RelayCommand PrintBatchCommand { get; private set; } = null!;
    public RelayCommand PrintCurrentCommand { get; private set; } = null!;
    public RelayCommand CancelPrintCommand { get; private set; } = null!;
    public RelayCommand RefreshPrintersCommand { get; private set; } = null!;
    public RelayCommand RestartSpoolerCommand { get; private set; } = null!;
    public RelayCommand PrevPageCommand { get; private set; } = null!;
    public RelayCommand NextPageCommand { get; private set; } = null!;
    public RelayCommand ZoomInCommand { get; private set; } = null!;
    public RelayCommand ZoomOutCommand { get; private set; } = null!;
    public RelayCommand ZoomFitCommand { get; private set; } = null!;
    public RelayCommand OpenOriginalCommand { get; private set; } = null!;
    public RelayCommand OpenLocationCommand { get; private set; } = null!;

    /// <summary>La ventana atiende estas solicitudes porque los diálogos de archivo son de la vista.</summary>
    public event Action? RequestAddFiles;
    public event Action? RequestAddFolder;

    private void CommandsInit()
    {
        AddFilesCommand = new RelayCommand(() => RequestAddFiles?.Invoke());
        AddFolderCommand = new RelayCommand(() => RequestAddFolder?.Invoke());
        PasteCommand = new RelayCommand(() => _ = PasteFromClipboardAsync());
        RemoveCommand = new RelayCommand(RemoveHighlighted, () => HighlightedItems.Count > 0 && !IsPrinting);
        ClearCommand = new RelayCommand(ClearAll, () => Items.Count > 0 && !IsPrinting);
        MoveUpCommand = new RelayCommand(() => MoveHighlighted(-1), () => HighlightedItems.Count > 0 && !IsPrinting);
        MoveDownCommand = new RelayCommand(() => MoveHighlighted(1), () => HighlightedItems.Count > 0 && !IsPrinting);
        DuplicateCommand = new RelayCommand(DuplicateHighlighted, () => HighlightedItems.Count > 0 && !IsPrinting);
        SelectAllCommand = new RelayCommand(() => { foreach (var i in Items) i.IsSelected = true; RefreshStats(); });
        PrintBatchCommand = new RelayCommand(() => _ = PrintAsync(Items.Where(i => i.IsSelected).ToList(), "lote"), () => CanPrintBatch);
        PrintCurrentCommand = new RelayCommand(() => { if (CurrentItem is not null) _ = PrintAsync(new[] { CurrentItem }, "archivo actual"); },
            () => CurrentItem is not null && !IsPrinting && SelectedPrinter is not null);
        CancelPrintCommand = new RelayCommand(() => _printCts?.Cancel(), () => IsPrinting);
        RefreshPrintersCommand = new RelayCommand(LoadPrinters, () => !IsPrinting);
        RestartSpoolerCommand = new RelayCommand(() => _ = RestartSpoolerAsync(), () => !IsPrinting);
        PrevPageCommand = new RelayCommand(() => PreviewPageIndex--, () => PreviewPageIndex > 0);
        NextPageCommand = new RelayCommand(() => PreviewPageIndex++, () => PreviewPageIndex < PreviewPageCount - 1);
        ZoomInCommand = new RelayCommand(() => PreviewZoom += 0.1);
        ZoomOutCommand = new RelayCommand(() => PreviewZoom -= 0.1);
        ZoomFitCommand = new RelayCommand(() => PreviewZoom = 0.46);
        OpenOriginalCommand = new RelayCommand(() => OpenOriginal(CurrentItem), () => CurrentItem is not null);
        OpenLocationCommand = new RelayCommand(() => OpenLocation(CurrentItem), () => CurrentItem is not null);
        ResetMarginsCommand = new RelayCommand(ResetMargins);
    }

    private void CommandsRefresh()
    {
        foreach (var c in new[] { RemoveCommand, ClearCommand, MoveUpCommand, MoveDownCommand, DuplicateCommand,
                                  PrintBatchCommand, PrintCurrentCommand, CancelPrintCommand, RefreshPrintersCommand, RestartSpoolerCommand,
                                  PrevPageCommand, NextPageCommand, OpenOriginalCommand, OpenLocationCommand })
        {
            c?.NotifyChanged();
        }
    }

    // ----- Importación -----
    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        if (list.Count == 0) return;

        StatusText = "Analizando rutas…";
        IReadOnlyList<string> collected;
        int skipped;
        var options = new ImportOptions(IncludeSubfolders, ExcludeHidden);
        try
        {
            (collected, skipped) = await Task.Run(() =>
            {
                var files = _import.CollectFiles(list, options, out int s);
                return (files, s);
            });
        }
        catch (Exception ex)
        {
            StatusText = "No se pudieron leer las rutas: " + ex.Message;
            return;
        }

        var existing = new HashSet<string>(Items.Select(i => i.FullPath), StringComparer.OrdinalIgnoreCase);
        var added = new List<PrintItem>();
        int duplicates = 0;
        foreach (var file in collected)
        {
            if (!existing.Add(file)) { duplicates++; continue; }
            var item = _import.CreateItem(file);
            Items.Add(item);
            item.PropertyChanged += OnItemPropertyChanged;
            added.Add(item);
        }

        RenumberItems();
        RefreshStats();
        StatusText = $"{added.Count} archivo(s) agregado(s) · {skipped} omitido(s) por formato no compatible · {duplicates} duplicado(s) evitado(s)";
        Log_Add(StatusText);

        foreach (var item in added.Where(i => i.Status == PrintItemStatus.Pending))
        {
            _ = AnalyzeAsync(item);
        }
    }

    private async Task AnalyzeAsync(PrintItem item)
    {
        item.Status = PrintItemStatus.Analyzing;
        await _analysisLimit.WaitAsync();
        try
        {
            var path = item.FullPath;
            var result = await Task.Run<(ImageAnalysis? Analysis, PrintItemStatus Status, string? Error)>(() =>
            {
                try
                {
                    if (!File.Exists(path)) return (null, PrintItemStatus.FileNotFound, "El archivo ya no existe.");
                    var analysis = _images.Analyze(path, withThumbnail: true);
                    return (Analysis: analysis, Status: PrintItemStatus.Ready, Error: (string?)null);
                }
                catch (FileNotFoundException) { return (null, PrintItemStatus.FileNotFound, "El archivo ya no existe."); }
                catch (DirectoryNotFoundException) { return (null, PrintItemStatus.FileNotFound, "El archivo ya no existe."); }
                catch (UnauthorizedAccessException) { return (null, PrintItemStatus.Error, "Sin permisos de lectura."); }
                catch (PasswordProtectedException) { return (null, PrintItemStatus.Protected, "Documento PDF protegido con contraseña."); }
                catch (NotSupportedException) { return (null, PrintItemStatus.UnsupportedFormat, "Formato no compatible."); }
                catch (Exception ex) { return (null, PrintItemStatus.Error, "Archivo dañado o no legible: " + ex.Message); }
            });

            // Continúa en el hilo de la interfaz.
            if (!Items.Contains(item)) return;
            if (result.Analysis is { } a)
            {
                item.Pages = a.Pages;
                item.Thumbnail = a.Thumbnail;
            }
            item.ErrorMessage = result.Error;
            item.Status = result.Status;
            RefreshStats();
        }
        finally
        {
            _analysisLimit.Release();
        }
    }

    private async Task PasteFromClipboardAsync()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                await AddPathsAsync(Clipboard.GetFileDropList().Cast<string>());
                return;
            }
            if (Clipboard.ContainsImage())
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrintStation", "Portapapeles");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, $"Portapapeles_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                var bmp = Clipboard.GetImage();
                await using (var fs = File.Create(file))
                {
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    encoder.Save(fs);
                }
                await AddPathsAsync(new[] { file });
                return;
            }
            StatusText = "El portapapeles no contiene archivos ni imágenes.";
        }
        catch (Exception ex)
        {
            StatusText = "No se pudo importar desde el portapapeles: " + ex.Message;
        }
    }

    private void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PrintItem.IsSelected) or nameof(PrintItem.Status) or nameof(PrintItem.Pages) or nameof(PrintItem.Copies))
        {
            RefreshStats();
            CommandsRefresh();
        }
        if (sender == CurrentItem && e.PropertyName == nameof(PrintItem.Pages))
        {
            OnPropertyChanged(nameof(PreviewPageCount));
            OnPropertyChanged(nameof(PreviewPageText));
        }
    }

    // ----- Edición de la cola -----
    private void RemoveHighlighted()
    {
        var toRemove = HighlightedItems.ToList();
        foreach (var item in toRemove)
        {
            item.PropertyChanged -= OnItemPropertyChanged;
            Items.Remove(item);
        }
        HighlightedItems = new List<PrintItem>();
        RenumberItems();
        RefreshStats();
        StatusText = $"{toRemove.Count} elemento(s) quitados de la cola. Los archivos originales no se modificaron.";
        Log_Add(StatusText);
    }

    private void ClearAll()
    {
        if (MessageBox.Show("¿Quitar todos los archivos de la cola?\nLos archivos originales no se eliminarán.",
                "Limpiar lista", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var item in Items) item.PropertyChanged -= OnItemPropertyChanged;
        Items.Clear();
        CurrentItem = null;
        HighlightedItems = new List<PrintItem>();
        RenumberItems();
        RefreshStats();
        StatusText = "Cola vacía.";
        Log_Add("Cola limpiada.");
    }

    private void MoveHighlighted(int delta)
    {
        var selected = HighlightedItems.Select(i => Items.IndexOf(i)).Where(i => i >= 0).OrderBy(i => i).ToList();
        if (selected.Count == 0) return;
        if (delta < 0)
        {
            foreach (var idx in selected)
            {
                if (idx == 0 || selected.Contains(idx - 1)) continue;
                Items.Move(idx, idx - 1);
            }
        }
        else
        {
            foreach (var idx in selected.AsEnumerable().Reverse())
            {
                if (idx >= Items.Count - 1 || selected.Contains(idx + 1)) continue;
                Items.Move(idx, idx + 1);
            }
        }
        RenumberItems();
    }

    /// <summary>Mueve un elemento a una nueva posición (arrastrar para reorganizar).</summary>
    public void MoveItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= Items.Count) return;
        toIndex = Math.Clamp(toIndex, 0, Items.Count - 1);
        if (fromIndex == toIndex) return;
        Items.Move(fromIndex, toIndex);
        RenumberItems();
    }

    private void DuplicateHighlighted()
    {
        var sources = HighlightedItems.ToList();
        foreach (var src in sources)
        {
            int idx = Items.IndexOf(src);
            if (idx < 0) continue;
            var copy = new PrintItem(src.FullPath)
            {
                SizeBytes = src.SizeBytes,
                ModifiedUtc = src.ModifiedUtc,
                Pages = src.Pages,
                Thumbnail = src.Thumbnail,
                Copies = src.Copies,
                Status = src.Status == PrintItemStatus.Analyzing ? PrintItemStatus.Pending : src.Status,
            };
            copy.PropertyChanged += OnItemPropertyChanged;
            Items.Insert(idx + 1, copy);
        }
        RenumberItems();
        RefreshStats();
        StatusText = $"{sources.Count} elemento(s) duplicados en la cola.";
    }

    private void RenumberItems()
    {
        for (int i = 0; i < Items.Count; i++) Items[i].Order = i + 1;
    }

    // ----- Estadísticas -----
    public void RefreshStats()
    {
        FileCount = Items.Count;
        PagesTotal = Items.Sum(i => i.Pages);
        var options = BuildOptions();
        SheetsEstimate = PrintEngine.EstimateSheets(Items, options);
        ConfigSummary = BuildConfigSummary();
        OnPropertyChanged(nameof(CanPrintBatch));
    }

    private string BuildConfigSummary()
    {
        var parts = new List<string>();
        if (SelectedPaper is not null) parts.Add(SelectedPaper.Display.Split(" (")[0]);
        if (SelectedSource is not null) parts.Add(SelectedSource.Display);
        if (SelectedColor is not null) parts.Add(SelectedColor.Display);
        if (SelectedQuality is not null) parts.Add(SelectedQuality.Display);
        if (SelectedDuplex is not null && SelectedDuplex.Value != DuplexMode.Simplex) parts.Add("Dúplex");
        return parts.Count == 0 ? "Configuración predeterminada" : string.Join(", ", parts);
    }

    // ----- Impresoras -----
    public void LoadPrinters()
    {
        var previous = SelectedPrinter?.Name;
        _ = LoadPrintersAsync(previous);
    }

    /// <summary>
    /// Reinicia el servicio Spooler de Windows para que vuelva a comprobar las impresoras.
    /// Requiere administrador: Windows muestra el aviso UAC y la app solo lo lanza tras confirmación.
    /// </summary>
    private async Task RestartSpoolerAsync()
    {
        if (MessageBox.Show(
                "Se va a reiniciar el servicio de cola de impresión de Windows (Spooler).\n\n" +
                "Windows pedirá permiso de administrador. Los trabajos que estén en cola en cualquier impresora pueden perderse.\n\n¿Continuar?",
                "Reiniciar cola de impresión", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        StatusText = "Reiniciando la cola de impresión (Windows pedirá permiso de administrador)...";
        try
        {
            bool ok = await Task.Run(() =>
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c net stop spooler /y & net start spooler")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                using var proc = Process.Start(psi);
                if (proc is null) return false;
                proc.WaitForExit(60_000);
                return proc.ExitCode == 0;
            });
            StatusText = ok
                ? "Cola de impresión reiniciada. Actualizando impresoras..."
                : "La cola no se reinició (código de salida distinto de 0).";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            StatusText = "Reinicio cancelado: no se concedió permiso de administrador.";
        }
        catch (Exception ex)
        {
            StatusText = "No se pudo reiniciar la cola de impresión: " + ex.Message;
        }

        // Dar tiempo a que el Spooler termine de arrancar antes de consultar.
        await Task.Delay(3000);
        LoadPrinters();
    }

    private async Task LoadPrintersAsync(string? previous)
    {
        IReadOnlyList<PrinterInfo> list;
        try
        {
            list = await Task.Run(() => _printerService.GetPrinters());
        }
        catch (Exception ex)
        {
            StatusText = "No se pudo consultar el sistema de impresión: " + ex.Message;
            return;
        }

        _suppressConfigSync = true;
        try
        {
            Printers.Clear();
            foreach (var p in list) Printers.Add(p);
            var target = list.FirstOrDefault(p => p.Name == previous)
                         ?? list.FirstOrDefault(p => p.IsDefault)
                         ?? list.FirstOrDefault();
            SelectedPrinter = target;
        }
        finally
        {
            _suppressConfigSync = false;
        }
        StatusText = list.Count == 0 ? "No se encontraron impresoras instaladas." : $"{list.Count} impresora(s) detectadas.";
        CommandsRefresh();
    }

    /// <summary>Rellena las listas según las capacidades reales del controlador seleccionado.</summary>
    private void ReloadPrinterOptions(bool keepNativeDevMode)
    {
        _suppressConfigSync = true;
        try
        {
            PaperOptions.Clear();
            SourceOptions.Clear();
            QualityOptions.Clear();
            ColorOptions.Clear();
            DuplexOptions.Clear();

            var printer = SelectedPrinter;
            if (printer is null) return;

            foreach (var p in printer.PaperSizes.OrderBy(p => p.PaperName, StringComparer.CurrentCultureIgnoreCase))
            {
                double wmm = p.Width * 25.4 / 100.0, hmm = p.Height * 25.4 / 100.0;
                PaperOptions.Add(new ComboOption<PaperSize>($"{p.PaperName} ({wmm:0} × {hmm:0} mm)", p));
            }
            foreach (var s in printer.PaperSources)
                SourceOptions.Add(new ComboOption<PaperSource>(s.SourceName, s));
            foreach (var r in printer.Resolutions.OrderBy(r => r.X))
                QualityOptions.Add(new ComboOption<PrinterResolution>($"{r.X} ppp", r));

            ColorOptions.Add(new("Color", ColorMode.Color));
            ColorOptions.Add(new("Escala de grises", ColorMode.Grayscale));
            ColorOptions.Add(new("Blanco y negro", ColorMode.Monochrome));
            DuplexOptions.Add(new("Una cara", DuplexMode.Simplex));
            if (printer.SupportsDuplex)
            {
                DuplexOptions.Add(new("Doble cara por borde largo", DuplexMode.DuplexLongEdge));
                DuplexOptions.Add(new("Doble cara por borde corto", DuplexMode.DuplexShortEdge));
            }

            // Valores iniciales: DEVMODE guardado por la aplicación o predeterminado de Windows para esa impresora.
            var defaults = ReadDefaults(printer.Name, keepNativeDevMode);
            SelectedPaper = PaperOptions.FirstOrDefault(o => o.Value.RawKind == defaults.PaperRawKind) ?? PaperOptions.FirstOrDefault();
            SelectedSource = SourceOptions.FirstOrDefault(o => o.Value.RawKind == defaults.SourceRawKind) ?? SourceOptions.FirstOrDefault();
            SelectedQuality = QualityOptions.FirstOrDefault(o => o.Value.X == defaults.ResX && o.Value.Y == defaults.ResY) ?? QualityOptions.FirstOrDefault();
            SelectedColor = ColorOptions.First(o => o.Value == (defaults.Color && printer.SupportsColor ? ColorMode.Color : ColorMode.Grayscale));
            SelectedDuplex = DuplexOptions.FirstOrDefault(o => o.Value == defaults.Duplex) ?? DuplexOptions[0];
        }
        finally
        {
            _suppressConfigSync = false;
        }
        OnConfigChanged();
    }

    private sealed record Defaults(int PaperRawKind, int SourceRawKind, int ResX, int ResY, bool Color, DuplexMode Duplex);

    private Defaults ReadDefaults(string printerName, bool useNativeDevMode)
    {
        var settings = new PrinterSettings { PrinterName = printerName };
        byte[]? devMode = useNativeDevMode ? _native.GetDevMode(printerName) : null;
        if (devMode is not null) NativePrinterSettingsService.ApplyDevMode(settings, devMode);
        var page = settings.DefaultPageSettings;
        var duplex = settings.Duplex switch
        {
            Duplex.Vertical when settings.CanDuplex => DuplexMode.DuplexLongEdge,
            Duplex.Horizontal when settings.CanDuplex => DuplexMode.DuplexShortEdge,
            _ => DuplexMode.Simplex,
        };
        var res = page.PrinterResolution;
        return new Defaults(page.PaperSize.RawKind, page.PaperSource.RawKind, res.X, res.Y, page.Color, duplex);
    }

    /// <summary>Tras cambiar propiedades nativas, actualiza las listas con el resultado del controlador.</summary>
    public void ApplyNativePropertiesResult(string printerName)
    {
        if (SelectedPrinter is null || SelectedPrinter.Name != printerName) return;
        ReloadPrinterOptions(keepNativeDevMode: true);
        Log_Add($"Propiedades nativas guardadas para '{printerName}'. Se aplicarán a los trabajos.");
        StatusText = "Propiedades nativas aplicadas a los trabajos de esta impresora.";
    }

    public bool HasNativeDevMode => SelectedPrinter is not null && _native.GetDevMode(SelectedPrinter.Name) is not null;

    public NativePrinterSettingsService Native => _native;

    // ----- Impresión -----
    /// <summary>Archivos marcados en el orden en que se imprimirían.</summary>
    public List<PrintItem> CheckedItemsInPrintOrder() =>
        ApplyOrder(Items.Where(i => i.IsSelected).ToList(), BuildOptions().OrderMode).ToList();

    public PrintOptions BuildOptions()
    {
        return new PrintOptions
        {
            PrinterName = SelectedPrinter?.Name ?? "",
            PaperSize = SelectedPaper?.Value,
            PaperSource = SelectedSource?.Value,
            Resolution = SelectedQuality?.Value,
            Color = SelectedColor?.Value ?? ColorMode.Color,
            Duplex = SelectedDuplex?.Value ?? DuplexMode.Simplex,
            Orientation = SelectedOrientation?.Value ?? OrientationMode.Auto,
            Scaling = SelectedScaling?.Value ?? ScalingMode.FitToPrintableArea,
            Collate = Collate,
            CopiesPerBatch = CopiesPerBatch,
            Margins = new MarginsMm(MarginTop, MarginBottom, MarginLeft, MarginRight),
            OrderMode = SelectedOrderMode?.Value ?? PrintOrderMode.QueueOrder,
            ConfirmBeforePrint = ConfirmBeforePrint,
        };
    }

    private void OnConfigChanged()
    {
        if (_suppressConfigSync) return;
        RefreshStats();
        _ = LoadPreviewAsync();
    }

    /// <summary>Vuelve a dibujar la vista previa tras cambiar la configuración de un archivo.</summary>
    public void RefreshPreview() => _ = LoadPreviewAsync();

    public async Task PrintAsync(IReadOnlyList<PrintItem> requested, string scopeText)
    {
        if (IsPrinting) return;
        var printer = SelectedPrinter;
        if (printer is null)
        {
            MessageBox.Show("Seleccione una impresora antes de imprimir.", "PrintStation", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (printer.IsOffline)
        {
            MessageBox.Show($"La impresora '{printer.Name}' informa que no está disponible. Revise su conexión.", "PrintStation", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // La selección (casilla) se decide antes, en los comandos; aquí solo cuenta el estado del archivo.
        var already = requested.Where(i => i.Status is PrintItemStatus.SentToSpooler or PrintItemStatus.Printed or PrintItemStatus.SentUnconfirmed).ToList();
        var ready = requested.Where(i => i.Status is PrintItemStatus.Ready or PrintItemStatus.Cancelled or PrintItemStatus.Error).ToList();
        if (ready.Count == 0)
        {
            StatusText = already.Count > 0
                ? "Los archivos seleccionados ya fueron enviados. Use Reintentar o Imprimir solo este archivo para repetirlos."
                : "No hay archivos listos para imprimir.";
            return;
        }

        var options = BuildOptions();
        var ordered = ApplyOrder(ready, options.OrderMode).ToList();
        int sheets = PrintEngine.EstimateSheets(ordered, options);
        int pages = ordered.Sum(i => Math.Max(1, i.Pages) * Math.Max(1, i.Copies));

        if (options.ConfirmBeforePrint)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Impresora: {printer.Name}");
            sb.AppendLine($"Archivos: {ordered.Count} ({scopeText})");
            sb.AppendLine($"Páginas: {pages}");
            sb.AppendLine($"Hojas estimadas: {sheets}");
            sb.AppendLine($"Copias del lote: {options.CopiesPerBatch}");
            sb.AppendLine($"Configuración: {BuildConfigSummary()}");
            if (already.Count > 0) sb.AppendLine($"Omitidos por ya estar enviados: {already.Count}");
            if (printer.HasProblem) sb.AppendLine($"Advertencia: {printer.StatusSummary}");
            sb.AppendLine();
            sb.AppendLine("¿Enviar el lote a la impresora?");
            if (MessageBox.Show(sb.ToString(), "Confirmar impresión en lote", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                return;
        }

        _printCts = new CancellationTokenSource();
        IsPrinting = true;
        StartSpoolWatch();
        int totalSheets = ordered.Sum(i => PrintEngine.SheetsForItem(i, options));
        ProgressValue = 0;
        ProgressText = $"0 de {totalSheets} hojas";
        StatusText = "Enviando trabajos a la impresora…";
        Log_Add($"Lote iniciado: {ordered.Count} archivo(s) en '{printer.Name}'.");

        var progress = new Progress<PrintProgress>(p =>
        {
            if (p.SheetsTotal > 0)
            {
                ProgressValue = 100.0 * p.SheetsDone / p.SheetsTotal;
                ProgressText = $"{p.SheetsDone} de {p.SheetsTotal} hojas · {p.CurrentName}";
            }
            else
            {
                ProgressValue = p.Total == 0 ? 0 : 100.0 * p.Index / p.Total;
                ProgressText = $"{p.Index} / {p.Total} · {p.CurrentName}";
            }
            StatusText = p.Message is null ? $"Procesando {p.CurrentName}" : $"{p.CurrentName}: {p.Message}";
        });

        string summary = "";
        try
        {
            var result = await _engine.PrintAsync(ordered, options, progress, _printCts.Token);
            StatusText = $"Lote finalizado: {result.Sent} enviado(s) al spooler, {result.Failed} con error, {result.Cancelled} cancelado(s).";
            Log_Add(StatusText + " Las copias físicas dependen del spooler de Windows.");
            ProgressValue = 100;
            ProgressText = $"Terminado: {(result.Failed == 0 && result.Cancelled == 0 ? totalSheets : 0)} de {totalSheets} hojas";
            summary = $"El lote de impresión terminó.\n\n" +
                      $"Archivos enviados al spooler: {result.Sent}\n" +
                      $"Con error: {result.Failed}\n" +
                      $"Cancelados: {result.Cancelled}\n" +
                      $"Hojas enviadas: {(result.Failed == 0 && result.Cancelled == 0 ? totalSheets.ToString() : "revisar el registro")}\n\n" +
                      "Las copias físicas dependen del spooler de Windows.";
        }
        catch (Exception ex)
        {
            StatusText = "El lote se detuvo: " + ex.Message;
            Log_Add(StatusText);
            summary = "El lote se detuvo: " + ex.Message;
        }
        finally
        {
            IsPrinting = false;
            _printCts.Dispose();
            _printCts = null;
            ProgressValue = 0;
            ProgressText = "";
            RefreshStats();
            CommandsRefresh();
        }

        // Aviso al terminar: sonido y mensaje, para no depender de mirar la pantalla.
        SystemSounds.Asterisk.Play();
        MessageBox.Show(summary, "PrintStation", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public static IEnumerable<PrintItem> ApplyOrder(IEnumerable<PrintItem> items, PrintOrderMode mode)
    {
        var list = items.ToList();
        return mode switch
        {
            PrintOrderMode.NameAscending => list.OrderBy(i => i.Name, NaturalComparer.Instance),
            PrintOrderMode.NameDescending => list.OrderByDescending(i => i.Name, NaturalComparer.Instance),
            PrintOrderMode.FileType => list.OrderBy(i => i.Format, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Name, NaturalComparer.Instance),
            PrintOrderMode.ModifiedDate => list.OrderBy(i => i.ModifiedUtc),
            PrintOrderMode.Reverse => list.AsEnumerable().Reverse(),
            _ => list,
        };
    }

    public void CancelPrint() => _printCts?.Cancel();

    // ----- Vista previa -----
    // ---- Seguimiento de la cola de Windows ----
    private DispatcherTimer? _spoolTimer;
    private bool _spoolBusy;

    public IReadOnlyList<OrientationChoice> RowOrientationChoices => PrintItem.OrientationChoices;

    private void StartSpoolWatch()
    {
        if (_spoolTimer is not null) return;
        _spoolTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _spoolTimer.Tick += async (_, _) => await CheckSpoolAsync();
        _spoolTimer.Start();
    }

    /// <summary>
    /// Marca como impreso el archivo cuando su trabajo desaparece de la cola de Windows
    /// (solo si antes se vio en la cola). Si nunca apareció, queda "no visible en cola".
    /// </summary>
    private async Task CheckSpoolAsync()
    {
        if (_spoolBusy) return;
        var watched = Items.Where(i => i.Status == PrintItemStatus.SentToSpooler && i.SpoolName is not null && i.SpoolPrinter is not null).ToList();
        if (watched.Count == 0)
        {
            _spoolTimer?.Stop();
            _spoolTimer = null;
            return;
        }

        _spoolBusy = true;
        try
        {
            foreach (var group in watched.GroupBy(i => i.SpoolPrinter!))
            {
                HashSet<string> names;
                try
                {
                    names = await Task.Run(() => SpoolMonitor.JobNames(group.Key));
                }
                catch (Exception ex)
                {
                    Log_Add($"No se pudo consultar la cola de '{group.Key}': {ex.Message}");
                    continue;
                }

                foreach (var item in group)
                {
                    if (names.Contains(item.SpoolName!))
                    {
                        item.SeenInSpooler = true;
                    }
                    else if (item.SeenInSpooler)
                    {
                        item.Status = PrintItemStatus.Printed;
                        Log_Add($"Impreso (salió de la cola de Windows): {item.Name}");
                    }
                    else if (item.SentUtc is DateTime sent && DateTime.UtcNow - sent > TimeSpan.FromSeconds(20))
                    {
                        item.Status = PrintItemStatus.SentUnconfirmed;
                        Log_Add($"Enviado, pero no se vio en la cola de Windows: {item.Name}");
                    }
                }
            }
        }
        finally
        {
            _spoolBusy = false;
        }
    }

    /// <summary>Crea una función que genera la hoja de un archivo con la configuración actual del lote.</summary>
    public Func<PrintItem, int, int, BitmapSource> CreateSheetRenderer()
    {
        var scalingDefault = SelectedScaling?.Value ?? ScalingMode.FitToPrintableArea;
        var orientationDefault = SelectedOrientation?.Value ?? OrientationMode.Auto;
        var paperDefault = SelectedPaper?.Value;
        var papers = PaperOptions.Select(o => o.Value).ToList();
        var margins = new MarginsMm(MarginTop, MarginBottom, MarginLeft, MarginRight);

        return (item, page, width) =>
        {
            var scaling = item.Scaling ?? scalingDefault;
            var orientation = item.Orientation ?? orientationDefault;
            var paper = (item.PaperRawKind is int pk ? papers.FirstOrDefault(p => p.RawKind == pk) : null) ?? paperDefault;
            var source = ImageDocumentService.LoadPreview(item.FullPath, page, width);
            if (paper is null) return source;

            bool landscape = orientation switch
            {
                OrientationMode.Landscape => true,
                OrientationMode.Portrait => false,
                _ => source.PixelWidth > source.PixelHeight,
            };
            return SheetPreview.Render(
                source,
                paper.Width / 100.0 * 25.4,
                paper.Height / 100.0 * 25.4,
                landscape,
                margins,
                scaling,
                width);
        };
    }

    private async Task LoadPreviewAsync()
    {
        int version = Interlocked.Increment(ref _previewVersion);
        var item = CurrentItem;
        if (item is null || item.Status is PrintItemStatus.FileNotFound or PrintItemStatus.Analyzing or PrintItemStatus.Pending)
        {
            PreviewImage = null;
            OnPropertyChanged(nameof(PreviewPageCount));
            OnPropertyChanged(nameof(PreviewPageText));
            return;
        }

        int page = PreviewPageIndex;

        // Configuración efectiva de este archivo (la individual tiene prioridad sobre la del lote).
        var scaling = item.Scaling ?? SelectedScaling?.Value ?? ScalingMode.FitToPrintableArea;
        var orientation = item.Orientation ?? SelectedOrientation?.Value ?? OrientationMode.Auto;
        var paper = (item.PaperRawKind is int pk ? PaperOptions.FirstOrDefault(o => o.Value.RawKind == pk) : null)?.Value
                    ?? SelectedPaper?.Value;
        var margins = new MarginsMm(MarginTop, MarginBottom, MarginLeft, MarginRight);

        try
        {
            var image = await Task.Run(() =>
            {
                var source = ImageDocumentService.LoadPreview(item.FullPath, page, 1600);
                if (paper is null) return source;

                bool landscape = orientation switch
                {
                    OrientationMode.Landscape => true,
                    OrientationMode.Portrait => false,
                    _ => source.PixelWidth > source.PixelHeight,
                };
                return SheetPreview.Render(
                    source,
                    paper.Width / 100.0 * 25.4,
                    paper.Height / 100.0 * 25.4,
                    landscape,
                    margins,
                    scaling,
                    1600);
            });
            if (version != _previewVersion) return;
            PreviewImage = image;
        }
        catch (Exception ex)
        {
            if (version != _previewVersion) return;
            PreviewImage = null;
            StatusText = $"No se pudo generar la vista previa de {item.Name}: {ex.Message}";
        }
        OnPropertyChanged(nameof(PreviewPageCount));
        OnPropertyChanged(nameof(PreviewPageText));
    }

    private static void OpenOriginal(PrintItem? item)
    {
        if (item is null || !File.Exists(item.FullPath)) return;
        Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true, Verb = "open" });
    }

    private static void OpenLocation(PrintItem? item)
    {
        if (item is null || !File.Exists(item.FullPath)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.FullPath}\"") { UseShellExecute = true });
    }

    // ----- Helpers -----
    private void SetMargin(ref double field, double value, string name)
    {
        value = Math.Clamp(Math.Round(value, 1), 0, 100);
        if (!Set(ref field, value, name)) return;
        if (LockMargins) SetAllMargins(value);
        OnConfigChanged();
    }

    private void SetAllMargins(double value)
    {
        _marginTop = _marginBottom = _marginLeft = _marginRight = value;
        OnPropertyChanged(nameof(MarginTop));
        OnPropertyChanged(nameof(MarginBottom));
        OnPropertyChanged(nameof(MarginLeft));
        OnPropertyChanged(nameof(MarginRight));
    }

    public void ResetMargins()
    {
        LockMargins = true;
        SetAllMargins(10);
        OnConfigChanged();
    }

    private void Log_Add(string text)
    {
        LogEntries.Add($"{DateTime.Now:HH:mm:ss}  {text}");
    }

    public void AddLog(string text) => Log_Add(text);

    private static ComboOption<PrintOrderMode> OrderOption(PrintOrderMode mode, string text) => new(text, mode);

    public void Dispose()
    {
        _printCts?.Cancel();
        _printCts?.Dispose();
        _analysisLimit.Dispose();
    }
}
