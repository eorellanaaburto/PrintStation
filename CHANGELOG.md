# Changelog

## 1.0.2
- Impresora marcada "sin conexión" por Windows: la app comprueba si responde en su puerto TCP y, si responde, lo indica en lugar de solo "Sin conexión".
- Botón "Reiniciar cola de impresión (requiere administrador)": reinicia el servicio Spooler de Windows tras confirmación. Windows pide permiso de administrador (UAC).
- Versión 1.0.2 en la barra de título e instalador.

## 1.0.1
- Orientación por archivo directamente en la cola (columna "Orientación"), con opción "Del lote".
- Estado real: "Impreso (salió de la cola)" cuando el trabajo desaparece de la cola de Windows; "Enviado (no visible en cola)" si nunca apareció. Ya no queda "En cola" indefinidamente.
- Botón "Vista previa del lote": muestra todas las hojas de los archivos marcados, en orden, con el tamaño real del papel.
- Columna del nombre con ancho mínimo (antes quedaba cortado).
- Avisos de formatos de Office en el panel lateral con color neutro.
- Versión 1.0.1 en la barra de título e instalador.

## 1.0.0 (2026-12-15)
- Office: DOC, DOCX, XLS, XLSX, PPT y PPTX se convierten a PDF con Word, Excel o PowerPoint instalados (automatización COM). El original no se modifica.
- Progreso por hojas en la barra de estado ("2 de 10 hojas"), contando hojas enviadas al spooler, por copias y dúplex.
- Aviso al terminar el lote: sonido y mensaje con archivos, errores, cancelados y hojas enviadas.
- Renombrado a PrintStation: ejecutable `PrintStation.exe` y carpeta de datos `%LocalAppData%\PrintStation` (antes BatchPrintStudio). Los nombres de proyecto y espacio de nombres no cambiaron.
- Tema claro/oscuro desde Opciones; colores de tema dinámicos.
- Icono de la app (Assets/PrintStation.png y .ico) en ventana y ejecutable.
- Versión 1.0.0 visible en la barra de título y en Opciones.
- WebP: decodificación con SkiaSharp (MIT). Análisis, vista previa e impresión del primer fotograma.
- Filtro del diálogo de archivos incluye PDF y WebP.

## 1.0.0-preview.2 (2026-12-15)
- PDF: análisis, miniaturas, vista previa y páginas para impresión a 300 ppp con `Windows.Data.Pdf`.
- Fuentes de página unificadas (`IPageSource`): imágenes y PDF siguen el mismo motor de impresión.
- PDF protegido con contraseña se marca "Documento protegido".
- Desplegables con fondo oscuro y texto legible.
- Modo `--selftest` para verificar análisis y render sin interfaz.

## 1.0.0-preview (2026-12-15)
- Solución .NET 10 con proyectos Core y App; compilación Release correcta.
- Ventana principal con el layout de la referencia (título, herramientas, sidebar, cola, vista previa, panel derecho, estado).
- Importación de archivos, carpetas y portapapeles; arrastrar y soltar; orden natural; evitar duplicados.
- Cola con selección, miniaturas, copias por archivo, reordenar, duplicar, quitar, menú contextual.
- Detección de impresoras y capacidades desde el sistema de impresión de Windows.
- Propiedades nativas del controlador (DocumentProperties) con DEVMODE aplicado a los trabajos.
- Motor de impresión: un trabajo por archivo, cancelación entre archivos, confirmación de lote.
- Corrección: error de enlace TwoWay en la barra de progreso.
- Pendiente: PDF, Office, SQLite, monitor de trabajos, instalador, pruebas automatizadas.
