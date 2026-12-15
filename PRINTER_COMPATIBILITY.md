# Compatibilidad de impresoras

La aplicación no usa listas de fabricantes. Consulta el sistema de impresión de Windows (`PrinterSettings.InstalledPrinters`, `PrintServer` de System.Printing).

## Verificado
- Enumeración de impresoras instaladas en este equipo (8 detectadas). Nombres de controladores y puertos leídos del sistema.
- Estado informado por el controlador (sin papel, atasco, tóner, sin conexión, pausada). Lo que el controlador no informa aparece como "sin errores informados", no como "lista".

## No verificado
- Impresión física con láser, color, fotográfica, red, plotter, térmica o de etiquetas.
- Cuadro de propiedades nativas con controladores concretos.
- Impresoras virtuales (Microsoft Print to PDF) con confirmación de guardado.

Ninguna compatibilidad certificada se declara en este documento.
