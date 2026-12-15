using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BatchPrintStudio.App.Services;
using BatchPrintStudio.App.ViewModels;
using BatchPrintStudio.Core.Models;
using BatchPrintStudio.Core.Services;
using Microsoft.Win32;

namespace BatchPrintStudio.App.Views;

/// <summary>
/// Código de la ventana: solo gestiona diálogos, arrastrar y soltar, y el árbol de carpetas.
/// La lógica de impresión y de la cola está en MainViewModel y los servicios de Core.
/// </summary>
public partial class MainWindow : Window
{
    private const string ReorderFormat = "BatchPrintStudio.ReorderIndex";
    private readonly MainViewModel _vm;
    private Point _dragStart;
    private int _dragIndex = -1;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        _vm.RequestAddFiles += AddFiles;
        _vm.RequestAddFolder += AddFolder;
        DataContext = _vm;
        Closed += (_, _) => _vm.Dispose();
        Loaded += (_, _) => PopulateFolderTree();
    }

    // ----- Barra de título -----
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeGlyph.Text = WindowState == WindowState.Maximized ? "" : "";
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsPrinting)
        {
            if (MessageBox.Show("Hay un lote en curso. Los trabajos ya enviados a Windows seguirán en la cola del spooler.\n¿Cerrar la aplicación?",
                    "PrintStation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        Close();
    }

    // ----- Barra de herramientas -----
    public void AddFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Agregar archivos",
            Multiselect = true,
            Filter = "Archivos compatibles|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.tif;*.tiff;*.gif;*.ico;*.webp;*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.ppt;*.pptx|Todos los archivos|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            _ = _vm.AddPathsAsync(dialog.FileNames);
        }
    }

    public void AddFolder()
    {
        // Selector de carpeta nativo mediante el diálogo de archivos en modo carpeta.
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar carpeta",
            ValidateNames = false,
            CheckFileExists = false,
            CheckPathExists = true,
            FileName = "Seleccionar carpeta",
        };
        if (dialog.ShowDialog(this) == true)
        {
            string? folder = Path.GetDirectoryName(dialog.FileName);
            if (!string.IsNullOrEmpty(folder)) _ = _vm.AddPathsAsync(new[] { folder });
        }
    }

    private void OrderMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        foreach (var option in _vm.OrderOptions)
        {
            var item = new MenuItem
            {
                Header = option.Display,
                IsCheckable = true,
                IsChecked = _vm.SelectedOrderMode?.Value == option.Value,
            };
            var captured = option;
            item.Click += (_, _) => _vm.SelectedOrderMode = captured;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private bool _showThumbnails = true;
    private bool _compactRows;

    private void ViewMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        var thumbs = new MenuItem { Header = "Mostrar miniaturas", IsCheckable = true, IsChecked = _showThumbnails };
        thumbs.Click += (_, _) =>
        {
            _showThumbnails = !_showThumbnails;
            QueueGrid.Columns[2].Visibility = _showThumbnails ? Visibility.Visible : Visibility.Collapsed;
        };
        var compact = new MenuItem { Header = "Filas compactas", IsCheckable = true, IsChecked = _compactRows };
        compact.Click += (_, _) =>
        {
            _compactRows = !_compactRows;
            QueueGrid.RowHeight = _compactRows ? 28 : 44;
        };
        menu.Items.Add(thumbs);
        menu.Items.Add(compact);
        menu.IsOpen = true;
    }

    private void RowOrientation_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Solo cambios del usuario: la carga inicial de la fila no tiene elementos anteriores.
        if (e.RemovedItems.Count == 0) return;
        _vm.RefreshStats();
        _vm.RefreshPreview();
    }

    private async void BatchPreview_Click(object sender, RoutedEventArgs e)
    {
        var items = _vm.CheckedItemsInPrintOrder();
        if (items.Count == 0)
        {
            MessageBox.Show("No hay archivos marcados en la cola.", "PrintStation", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        const int maxSheets = 150;
        var options = _vm.BuildOptions();
        int totalSheets = items.Sum(i => PrintEngine.SheetsForItem(i, options));
        var pages = items
            .SelectMany(i => Enumerable.Range(0, Math.Max(1, i.Pages)).Select(p => (Item: i, Page: p)))
            .Take(maxSheets)
            .ToList();
        var render = _vm.CreateSheetRenderer();

        var header = new TextBlock
        {
            Text = "Generando vista previa del lote…",
            Foreground = (Brush)FindResource("TextSecondary"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(header);
        var window = new Window
        {
            Title = $"Vista previa del lote · {totalSheets} hojas",
            Width = 820,
            Height = 880,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("BgWindow"),
            Content = new ScrollViewer
            {
                Content = panel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = (Brush)FindResource("BgPreview"),
            },
        };
        window.Show();

        var rendered = new List<(PrintItem Item, int Page, System.Windows.Media.Imaging.BitmapSource? Image, string? Error)>();
        await Task.Run(() =>
        {
            foreach (var (item, page) in pages)
            {
                try
                {
                    var img = render(item, page, 640);
                    if (img.CanFreeze) img.Freeze();
                    rendered.Add((item, page, img, null));
                }
                catch (Exception ex)
                {
                    rendered.Add((item, page, null, ex.Message));
                }
            }
        });

        int n = 0;
        foreach (var r in rendered)
        {
            n++;
            string copies = r.Item.Copies > 1 ? $" · {r.Item.Copies} copias" : "";
            panel.Children.Add(new TextBlock
            {
                Text = $"Hoja {n} de {totalSheets} · {r.Item.Name} · página {r.Page + 1} de {Math.Max(1, r.Item.Pages)}{copies}",
                Foreground = (Brush)FindResource("TextSecondary"),
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 4),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (r.Image is null)
            {
                panel.Children.Add(new TextBlock { Text = "No se pudo generar esta hoja: " + r.Error, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("TextSecondary") });
            }
            else
            {
                panel.Children.Add(new System.Windows.Controls.Image { Source = r.Image, Width = 640, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });
            }
        }

        header.Text = totalSheets > maxSheets
            ? $"Total del lote: {totalSheets} hojas. Se muestran las primeras {maxSheets}."
            : $"Total del lote: {totalSheets} hojas en {items.Count} archivo(s), en el orden de impresión actual.";
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.CurrentItem is null)
        {
            MessageBox.Show(this, "Seleccione un archivo de la cola para previsualizarlo.", "Previsualizar", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        OpenFullPreview(_vm.CurrentItem);
    }

    private void Log_Click(object sender, RoutedEventArgs e)
    {
        var list = new ListBox
        {
            Background = (Brush)FindResource("BgInput"),
            Foreground = (Brush)FindResource("TextPrimary"),
            BorderThickness = new Thickness(0),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            ItemsSource = _vm.LogEntries,
        };
        var win = new Window
        {
            Title = "Registro de la sesión",
            Owner = this,
            Width = 760,
            Height = 480,
            Background = (Brush)FindResource("BgWindow"),
            Content = list,
        };
        win.Show();
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(MakeCheck("Confirmar antes de imprimir", _vm.ConfirmBeforePrint, v => _vm.ConfirmBeforePrint = v));
        panel.Children.Add(MakeCheck("Incluir subcarpetas al agregar una carpeta", _vm.IncludeSubfolders, v => _vm.IncludeSubfolders = v));
        panel.Children.Add(MakeCheck("Excluir archivos y carpetas ocultos", _vm.ExcludeHidden, v => _vm.ExcludeHidden = v));
        panel.Children.Add(new TextBlock
        {
            Text = "Los cambios se aplican desde el siguiente archivo que agregue o imprima.",
            Foreground = (Brush)FindResource("TextSecondary"),
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(MakeCheck("Tema claro (fondo blanco)", ThemeService.IsLight, v => ThemeService.SetLight(v)));
        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        panel.Children.Add(new Border
        {
            Margin = new Thickness(0, 16, 0, 0),
            Padding = new Thickness(0, 10, 0, 0),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new TextBlock
            {
                Text = $"PrintStation versión {version}\nImpresión en lote de imágenes y documentos.\nDiseñada por Dev. Meinmundy.",
                Foreground = (Brush)FindResource("TextSecondary"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            },
        });
        var win = new Window
        {
            Title = "Opciones",
            Owner = this,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("BgWindow"),
            Foreground = (Brush)FindResource("TextPrimary"),
            Content = panel,
        };
        win.ShowDialog();
    }

    private static CheckBox MakeCheck(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 6, 0, 0) };
        cb.Checked += (_, _) => set(true);
        cb.Unchecked += (_, _) => set(false);
        return cb;
    }

    private void PrintMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Top };
        menu.Items.Add(new MenuItem { Header = "Imprimir seleccionados", Command = _vm.PrintBatchCommand });
        menu.Items.Add(new MenuItem { Header = "Imprimir archivo actual", Command = _vm.PrintCurrentCommand });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Cancelar lote en curso", Command = _vm.CancelPrintCommand });
        menu.IsOpen = true;
    }

    private void NativeProps_Click(object sender, RoutedEventArgs e)
    {
        var printer = _vm.SelectedPrinter;
        if (printer is null) return;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            bool accepted = _vm.Native.ShowNativeProperties(hwnd, printer.Name);
            if (accepted) _vm.ApplyNativePropertiesResult(printer.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudieron abrir las propiedades del controlador:\n" + ex.Message,
                "Propiedades", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ----- Cola -----
    private void QueueGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _vm.HighlightedItems = QueueGrid.SelectedItems.Cast<PrintItem>().ToList();
        if (QueueGrid.SelectedItem is PrintItem item) _vm.CurrentItem = item;
        CommandManager.InvalidateRequerySuggested();
    }

    private void QueueGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.CurrentItem is not null) OpenFullPreview(_vm.CurrentItem);
    }

    private void CtxPreview_Click(object sender, RoutedEventArgs e) => Preview_Click(sender, e);

    private void CtxPrintOnly_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.CurrentItem is null) return;
        _ = _vm.PrintAsync(new[] { _vm.CurrentItem }, "solo este archivo");
    }

    private void QueueGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        var row = FindAncestor<DataGridRow>((DependencyObject)e.OriginalSource);
        _dragIndex = row?.GetIndex() ?? -1;
    }

    private void QueueGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragIndex < 0) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var data = new DataObject();
        data.SetData(ReorderFormat, _dragIndex);
        _dragIndex = -1;
        DragDrop.DoDragDrop(QueueGrid, data, DragDropEffects.Move);
    }

    private void Queue_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(ReorderFormat) || e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy | DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Queue_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(ReorderFormat))
        {
            int from = (int)e.Data.GetData(ReorderFormat)!;
            var row = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject);
            int to = row?.GetIndex() ?? _vm.Items.Count - 1;
            _vm.MoveItem(from, to);
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            _ = _vm.AddPathsAsync(paths);
        }
        e.Handled = true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            _ = _vm.AddPathsAsync(paths);
        }
        e.Handled = true;
    }

    private void QueueGrid_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && _vm.CurrentItem is not null)
        {
            _vm.CurrentItem.IsSelected = !_vm.CurrentItem.IsSelected;
            e.Handled = true;
        }
    }

    private void CtxConfigure_Click(object sender, RoutedEventArgs e)
    {
        var targets = _vm.HighlightedItems.Count > 0
            ? _vm.HighlightedItems.ToList()
            : (_vm.CurrentItem is null ? new List<PrintItem>() : new List<PrintItem> { _vm.CurrentItem });
        if (targets.Count == 0) return;
        ConfigureItems(targets);
    }

    /// <summary>Diálogo para elegir escala, orientación y papel de cada archivo, sin cambiar el lote.</summary>
    private void ConfigureItems(IReadOnlyList<PrintItem> targets)
    {
        var first = targets[0];

        var scalingBox = new ComboBox { DisplayMemberPath = "Display", Margin = new Thickness(0, 4, 0, 10) };
        scalingBox.ItemsSource = new List<ComboOption<ScalingMode?>>
        {
            new ComboOption<ScalingMode?>("Predeterminada del lote", null),
            new ComboOption<ScalingMode?>("Ajustar al área imprimible", ScalingMode.FitToPrintableArea),
            new ComboOption<ScalingMode?>("Tamaño original", ScalingMode.Original),
            new ComboOption<ScalingMode?>("Rellenar (recortar excedente)", ScalingMode.Fill),
            new ComboOption<ScalingMode?>("Ocupar toda la hoja (sin márgenes)", ScalingMode.FullPage),
        };
        scalingBox.SelectedItem = ((List<ComboOption<ScalingMode?>>)scalingBox.ItemsSource).First(o => o.Value == first.Scaling);

        var orientationBox = new ComboBox { DisplayMemberPath = "Display", Margin = new Thickness(0, 4, 0, 10) };
        orientationBox.ItemsSource = new List<ComboOption<OrientationMode?>>
        {
            new ComboOption<OrientationMode?>("Predeterminada del lote", null),
            new ComboOption<OrientationMode?>("Automática por archivo", OrientationMode.Auto),
            new ComboOption<OrientationMode?>("Vertical", OrientationMode.Portrait),
            new ComboOption<OrientationMode?>("Horizontal", OrientationMode.Landscape),
        };
        orientationBox.SelectedItem = ((List<ComboOption<OrientationMode?>>)orientationBox.ItemsSource).First(o => o.Value == first.Orientation);

        var paperList = new List<ComboOption<int?>> { new ComboOption<int?>("Predeterminado del lote", null) };
        paperList.AddRange(_vm.PaperOptions.Select(o => new ComboOption<int?>(o.Display, o.Value.RawKind)));
        var paperBox = new ComboBox { DisplayMemberPath = "Display", Margin = new Thickness(0, 4, 0, 10), ItemsSource = paperList };
        paperBox.SelectedItem = paperList.First(o => o.Value == first.PaperRawKind);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Configuración individual para {targets.Count} archivo(s)",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10),
        });
        panel.Children.Add(new TextBlock { Text = "Escala", Foreground = (Brush)FindResource("TextSecondary") });
        panel.Children.Add(scalingBox);
        panel.Children.Add(new TextBlock { Text = "Orientación", Foreground = (Brush)FindResource("TextSecondary") });
        panel.Children.Add(orientationBox);
        panel.Children.Add(new TextBlock { Text = "Papel", Foreground = (Brush)FindResource("TextSecondary") });
        panel.Children.Add(paperBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var smallButton = (Style)FindResource("SmallButton");
        var win = new Window
        {
            Title = "Configuración individual",
            Owner = this,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("BgWindow"),
            Foreground = (Brush)FindResource("TextPrimary"),
        };

        var ok = new Button { Content = "Aceptar", Width = 110, Height = 30, Margin = new Thickness(0, 0, 8, 0), Style = smallButton, IsDefault = true };
        ok.Click += (_, _) =>
        {
            var scaling = ((ComboOption<ScalingMode?>)scalingBox.SelectedItem).Value;
            var orientation = ((ComboOption<OrientationMode?>)orientationBox.SelectedItem).Value;
            var paper = ((ComboOption<int?>)paperBox.SelectedItem).Value;
            foreach (var item in targets)
            {
                item.Scaling = scaling;
                item.Orientation = orientation;
                item.PaperRawKind = paper;
            }
            _vm.RefreshStats();
            _vm.RefreshPreview();
            win.DialogResult = true;
        };

        var reset = new Button { Content = "Restablecer", Width = 110, Height = 30, Margin = new Thickness(0, 0, 8, 0), Style = smallButton };
        reset.Click += (_, _) =>
        {
            foreach (var item in targets) item.ResetCustomSettings();
            _vm.RefreshStats();
            _vm.RefreshPreview();
            win.DialogResult = true;
        };

        var cancel = new Button { Content = "Cancelar", Width = 110, Height = 30, Style = smallButton, IsCancel = true };

        buttons.Children.Add(reset);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        win.Content = panel;
        win.ShowDialog();
    }

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current is not null)
        {
            if (current is T typed) return typed;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    // ----- Carpetas rápidas -----
    private void PopulateFolderTree()
    {
        FolderTree.Items.Clear();
        AddFolderNode("Escritorio", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "");
        AddFolderNode("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "");
        AddFolderNode("Imágenes", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "");
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads)) AddFolderNode("Descargas", downloads, "");

        var computer = new TreeViewItem { Header = MakeHeader("Este equipo", ""), IsExpanded = true };
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady) continue;
            string label = drive.DriveType switch
            {
                DriveType.Removable => "Dispositivo USB",
                DriveType.Network => "Unidad de red",
                _ => "Disco",
            };
            string name = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.Name : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";
            var node = CreateFolderNode($"{name} · {label}", drive.RootDirectory.FullName, "");
            computer.Items.Add(node);
        }
        FolderTree.Items.Add(computer);
    }

    private void AddFolderNode(string title, string path, string glyph)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
        FolderTree.Items.Add(CreateFolderNode(title, path, glyph));
    }

    private TreeViewItem CreateFolderNode(string title, string path, string glyph)
    {
        var node = new TreeViewItem { Header = MakeHeader(title, glyph), Tag = path };
        // Carga perezosa: un marcador permite mostrar la flecha sin leer el disco.
        node.Items.Add(new TreeViewItem { Header = "Cargando…", Tag = "__placeholder__" });
        return node;
    }

    private void FolderTree_Expanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not TreeViewItem node || node.Tag is not string path) return;
        if (node.Items.Count != 1 || (node.Items[0] as TreeViewItem)?.Tag as string != "__placeholder__") return;

        node.Items.Clear();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(path)
                         .Select(d => new DirectoryInfo(d))
                         .Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                         .OrderBy(d => d.Name, NaturalComparer.Instance)
                         .Take(2000))
            {
                node.Items.Add(CreateFolderNode(dir.Name, dir.FullName, ""));
            }
        }
        catch (UnauthorizedAccessException)
        {
            node.Items.Add(new TreeViewItem { Header = "Sin acceso", IsEnabled = false });
        }
        catch (IOException)
        {
            node.Items.Add(new TreeViewItem { Header = "No disponible", IsEnabled = false });
        }
    }

    private void FolderTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
    }

    private void FolderTree_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (FolderTree.SelectedItem is TreeViewItem { Tag: string path } && Directory.Exists(path))
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            DragDrop.DoDragDrop(FolderTree, data, DragDropEffects.Copy);
        }
    }

    private static UIElement MakeHeader(string text, string glyph)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.SteelBlue,
        });
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
        return panel;
    }

    // ----- Vista previa en ventana completa -----
    private void OpenFullPreview(PrintItem item)
    {
        var image = new System.Windows.Controls.Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var scroll = new ScrollViewer { Content = image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = (Brush)FindResource("BgPreview") };
        var win = new Window
        {
            Title = $"Vista previa - {item.Name}",
            Owner = this,
            Width = 1000,
            Height = 720,
            Background = (Brush)FindResource("BgPreview"),
            Content = scroll,
        };
        try
        {
            image.Source = ImageDocumentService.LoadPreview(item.FullPath, _vm.PreviewPageIndex, 2400);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo abrir la vista previa: " + ex.Message, "Vista previa", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        win.Show();
    }
}
