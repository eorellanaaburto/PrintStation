# Resultados de pruebas

Fecha: 2026-12-15 · Equipo: Windows 11 Pro 10.0.26300 · SDK .NET 10.0.404 (fijado por global.json)

## Compilación
- `dotnet build BatchPrintStudio.slnx -c Release`: **correcta, 0 errores, 0 advertencias** (ver `scripts/build.log`).
- Salida: `src\BatchPrintStudio.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\PrintStation.exe`.

## Ejecución
- Arranque del ejecutable: **correcto**. La ventana aparece con título "BatchPrint Studio" (nombre de entonces).
- Primera ejecución: se detectó un error de enlace en `ProgressBar.Value` (TwoWay sobre propiedad de solo lectura). **Corregido** con `Mode=OneWay`. Segunda ejecución: sin entradas en el registro de errores.
- Impresoras detectadas en este equipo: 8 (la lista la entrega Windows; no se usa lista predefinida).

## Pruebas funcionales de la especificación
| # | Prueba | Resultado |
|---|---|---|
| 1 | Agregar 50 JPG | No ejecutada |
| 2 | Agregar 100 archivos mixtos | No ejecutada |
| 3 | Importar carpeta con subcarpetas | No ejecutada |
| 4–5 | Reorganizar, seleccionar | No ejecutada |
| 6–9 | PDF, DOCX, Microsoft Print to PDF | **No aplicable**: PDF y DOCX no están implementados |
| 10–12 | Cambiar impresora, tamaños y bandejas, propiedades nativas | Parcial: la lista de impresoras y de controladores se carga; no se verificó el cuadro de propiedades |
| 13–17 | Escalado, configuraciones por archivo, copias, varias imágenes por hoja, gran formato | No ejecutadas |
| 18–26 | Proyectos, cancelación, reintentos, desconexión, duplicados | No ejecutadas (cancelación implementada, no probada) |

## Prueba de análisis y render (modo --selftest)
Ejecutado con `BatchPrintStudio.exe --selftest <pdf> <imagen>`; resultado en `%TEMP%\BatchPrintStudio.selftest.txt`.
- PDF `manual_compras.pdf` (SIGMA, 17 páginas): análisis OK, miniatura OK, vista previa 800 px OK, página 1 renderizada a 2483×3508 px (A4 a 300 ppp), última página OK.
- Imagen JPG `Escudo + Municipalidad de Angol.jpg`: análisis OK, 10196×3893 px, 1 página.
- Esta prueba no imprime: enviar a "Microsoft Print to PDF" abre un diálogo de guardado.

## Prueba de impresión real en IMPRESORA COLOR INFO (2026-12-15 08:37)
- Trabajos: 1 imagen JPG (escudo municipal, 1 página) y 1 PDF (1 página).
- Motor: ambos trabajos marcados "En cola de Windows" (enviados al spooler). 0 errores.
- Cola de Windows tras 5 s: vacía (`JobCount = 0`). El spooler ya no los tiene.
- **Confirmado físicamente por el usuario**: salieron las 2 hojas (imagen y página del PDF). Calidad, colores y márgenes no se han evaluado todavía.
- Ejecutado con `--printtest` directamente (el script `print-test.ps1` pide escribir SI, y no se puede responder desde esta sesión).
- Impresoras candidatas: NPID83354 (HP LaserJet MFP E52645, IP 129.1.0.80) y POS-58/POS58 (térmicas, no aptas para A4).

## Pruebas visuales
- Desplegables del panel derecho: corregido el fondo claro (ToggleButton heredaba el fondo del sistema). Verificado con captura ampliada.
- Captura de pantalla del arranque: se observa el layout principal. Problema visible pendiente: los cuadros desplegables del panel derecho muestran texto apagado sobre fondo claro.
- Resoluciones 1366×768, 1920×1080, 2560×1440, 4K y escalados 125/150/200 %: **no probadas**.

## Pruebas con hardware
- Láser, color, fotográfica, red, plotter, térmica: **pendientes**. No se declara compatibilidad.

## Pruebas automatizadas
- No existe proyecto de pruebas todavía (pendiente xUnit).
