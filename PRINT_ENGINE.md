# Motor de impresión (estado actual)

Implementado en `src/BatchPrintStudio.Core/Services/PrintEngine.cs`.

1. Se toman los elementos seleccionados con estado Listo, Cancelado o Error. Los ya enviados se omiten para evitar duplicados.
2. Se ordenan según el modo elegido (cola, nombre, tipo, fecha, inverso).
3. Por cada archivo se crea un `PrintDocument` con `PrinterSettings`:
   - Si el usuario configuró propiedades nativas, se aplica el DEVMODE guardado.
   - Copias = copias del archivo × copias del lote (máximo 999), intercalado opcional.
   - Dúplex solo si el controlador lo admite.
   - Papel, bandeja y resolución se eligen de las listas que informa el controlador.
   - Márgenes en mm, nunca menores que el área imprimible del controlador.
4. Orientación automática según la proporción de la imagen (en `QueryPageSettings`).
5. Dibujo con GDI+ en modo "ajustar", "tamaño original" o "rellenar", centrado. Escala de grises con matriz de color.
6. El motor corre en un hilo STA dedicado; la interfaz no se bloquea.
7. Cancelación: impide enviar los archivos restantes. Un archivo ya enviado al spooler no se puede retirar desde aquí.

Limitaciones actuales: sin monitor de trabajos de Windows, sin seguimiento por ID de trabajo, sin reintento automático, sin trabajo unificado.
