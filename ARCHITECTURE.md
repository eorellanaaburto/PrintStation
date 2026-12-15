# Arquitectura

```
BatchPrintStudio.slnx
src/
  BatchPrintStudio.Core/            (net10.0-windows10.0.19041.0, WPF habilitado para System.Printing)
    Models/       PrintItem, PrintItemStatus, SupportedFormats, PrintOptions
    Services/     PrinterService, PrinterInfo, NativePrinterSettingsService,
                  FileImportService, ImageDocumentService, PrintEngine, NaturalComparer
    Native/       NativeMethods (winspool.drv, kernel32)
  BatchPrintStudio.App/             (WPF, MVVM sin dependencias externas)
    Views/        MainWindow.xaml(.cs) — solo diálogos, arrastrar/soltar y árbol de carpetas
    ViewModels/   MainViewModel, ViewModelBase, RelayCommand, ComboOption
    Converters/   FormatBadgeConverter, StatusBrushConverter, BoolToVisibilityConverter
    Themes/       Theme.xaml (paleta oficial y estilos)
docs/, scripts/, tests/
```

Reglas:
- La lógica de impresión no vive en el code-behind; está en `PrintEngine`.
- Los servicios no dependen de la interfaz, salvo `ImageDocumentService`, que produce miniaturas WPF congeladas.
- La interfaz no se bloquea: el análisis va en tareas con concurrencia limitada y la impresión en hilo STA.

Pendiente: separar los proyectos Printing, Documents, Layout e Infrastructure previstos en la especificación; crear interfaces `IPrinterService`, `IPrintEngine`, etc. como abstracciones formales.
