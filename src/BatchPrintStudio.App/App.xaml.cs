using System.Windows;
using System.Windows.Threading;

namespace BatchPrintStudio.App;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnUnhandled;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Modo de comprobación sin interfaz: --selftest <archivo> escribe resultados en un registro de texto.
        if (e.Args.Length >= 3 && e.Args[0] == "--printtest")
        {
            SelfTest.RunPrint(e.Args[1], e.Args.Skip(2).ToList());
            Shutdown(0);
            return;
        }
        if (e.Args.Length >= 2 && e.Args[0] == "--selftest")
        {
            SelfTest.Run(e.Args[1], e.Args.Length > 2 ? e.Args[2] : null);
            Shutdown(0);
            return;
        }
        Services.ThemeService.Load();
        new Views.MainWindow().Show();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Registro de errores en el directorio de datos local; sin telemetría ni envío externo.
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrintStation", "logs");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "errors.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e.Exception}\r\n\r\n");
        }
        catch
        {
            // Si no se puede registrar, la aplicación sigue mostrando el mensaje.
        }

        MessageBox.Show(
            "Se produjo un error inesperado. La aplicación sigue en ejecución.\n\n" + e.Exception.Message,
            "PrintStation", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
