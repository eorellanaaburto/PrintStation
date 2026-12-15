# Prueba de impresión real con BatchPrint Studio.
# ATENCIÓN: envía trabajos reales a la impresora indicada (consume papel y tinta).
# Uso: .\scripts\print-test.ps1 -PrinterName "NOMBRE EXACTO DE LA IMPRESORA"

param(
    [Parameter(Mandatory = $true)][string]$PrinterName,
    [string]$Image = "C:\Users\Usuario\Pictures\Logo Municipaidad de Angol\Escudo + Ilustre Municipalidad\Escudo + Municipalidad de Angol.jpg",
    [string]$Pdf = "C:\Users\Usuario\Documents\Feliz Día de la Educación Parvularia y del Educador de Párvulos.pdf"
)

$exe = Join-Path $PSScriptRoot "..\src\BatchPrintStudio.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\BatchPrintStudio.exe"
$exe = (Resolve-Path $exe).Path

$printer = Get-Printer -Name $PrinterName -ErrorAction SilentlyContinue
if (-not $printer) {
    Write-Host "No existe la impresora '$PrinterName'. Nombres disponibles:" -ForegroundColor Yellow
    Get-Printer | Select-Object -ExpandProperty Name
    exit 1
}

foreach ($f in @($Image, $Pdf)) {
    if (-not (Test-Path -LiteralPath $f)) { Write-Host "Falta el archivo: $f" -ForegroundColor Red; exit 1 }
}

Write-Host "Impresora: $($printer.Name) | Controlador: $($printer.DriverName) | Puerto: $($printer.PortName)"
Write-Host "Trabajos: 1 imagen JPG + 1 PDF (1 página). Total: 2 hojas aprox."
$answer = Read-Host "Escriba SI para enviar los trabajos a esta impresora"
if ($answer -ne "SI") { Write-Host "Cancelado. No se envió nada."; exit 0 }

$p = Start-Process -FilePath $exe -ArgumentList @("--printtest", "`"$PrinterName`"", "`"$Image`"", "`"$Pdf`"") -Wait -PassThru
Write-Host "Código de salida: $($p.ExitCode)"
Get-Content (Join-Path $env:TEMP "BatchPrintStudio.printtest.txt")
