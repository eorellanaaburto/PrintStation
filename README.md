# PrintStation

Aplicación de escritorio para Windows (WPF, .NET 10) para imprimir en lote imágenes con las impresoras instaladas en el sistema.

**Estado:** primera versión parcial. Ver [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md) para lo implementado, lo pendiente y lo no verificado.

<p align="center">
  <img src="src/BatchPrintStudio.App/Assets/PrintStation.png" alt="Icono de PrintStation" width="128">
</p>

## Capturas

![Ventana principal de PrintStation](docs/screenshots/ventana-principal.png)

Cola con archivos de Word, Excel y PowerPoint (requieren Microsoft Office instalado para convertirse a PDF):

![Cola de impresión con archivos Office](docs/screenshots/cola-con-office.png)

## Descargas

Las versiones publicadas están en la sección *Releases* del repositorio:
- `PrintStation.exe`: ejecutable único portable (no requiere instalación).
- `PrintStation-1.0.0-setup.exe`: instalador.

Pruebas de impresión real: solo en la impresora indicada en DEVELOPMENT_STATUS.md. No hay certificación de compatibilidad con otras impresoras.

## Requisitos para compilar
- Windows 10 22H2 o Windows 11, x64.
- SDK de .NET 10 (el repositorio fija `10.0.404` con `global.json`).

## Compilar y ejecutar
```powershell
cd C:\BatchPrintStudio
dotnet build BatchPrintStudio.slnx -c Release
dotnet run --project src\BatchPrintStudio.App -c Release
```

## Estructura
- `src/BatchPrintStudio.Core`: modelos, servicios de impresoras, motor de impresión, importación y análisis de imágenes, P/Invoke de winspool.
- `src/BatchPrintStudio.App`: ventana WPF, tema oscuro, ViewModel (MVVM sin dependencias externas).
- Documentos: `ARCHITECTURE.md`, `PRINT_ENGINE.md`, `SUPPORTED_FORMATS.md`, `PRINTER_COMPATIBILITY.md`, `TEST_RESULTS.md`, `CHANGELOG.md`.

## Principios aplicados
- No abre aplicaciones asociadas a las extensiones ni usa `ShellExecute` con el verbo `print`.
- Cada archivo es un trabajo al spooler de Windows; "Enviado al spooler" no significa "impreso".
- No modifica archivos originales ni la impresora predeterminada de Windows.
- Las propiedades nativas se guardan dentro de la aplicación, no en las preferencias globales.
- Sin telemetría, sin cuentas, sin conexión a Internet.
