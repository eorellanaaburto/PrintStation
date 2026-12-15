# Estado de desarrollo — PrintStation

Última actualización: 2026-12-15 (Fase 1–4 parcial).

Leyenda: **Implementada y probada** · **Implementada, pruebas pendientes** · **Parcial** · **Pendiente** · **Bloqueada**

## Base del proyecto (Fase 1)
| Elemento | Estado |
|---|---|
| Solución .NET 10 (WPF, x64), `global.json` fijado a SDK 10.0.404 | Implementada y probada (compila en Release) |
| Capa Core / App separadas | Parcial: falta proyecto Printing, Documents, Layout, Infrastructure separados |
| Tema oscuro con la paleta de la especificación | Parcial: colores y estructura aplicados; falta revisar ComboBox (texto apagado) |
| Layout principal (título, herramientas, sidebar, cola, vista previa, panel derecho, estado) | Implementada, pruebas visuales pendientes |
| Ventana sin bordes con WindowChrome (minimizar, maximizar, cerrar) | Implementada, pruebas pendientes (Snap Layouts sin verificar) |
| Iconos Segoe MDL2 Assets | Implementada |
| Ejecutar y comprobar que arranca sin excepciones | Implementada y probada (arranque verificado; corregido error de enlace de la barra de progreso) |

## Gestión de archivos (Fase 2)
| Elemento | Estado |
|---|---|
| Agregar archivos (diálogo, arrastrar y soltar, Ctrl+O) | Implementada, pruebas pendientes |
| Agregar carpeta (con subcarpetas y ocultos según opciones) | Implementada, pruebas pendientes |
| Importar desde portapapeles (lista de archivos o imagen) | Implementada, pruebas pendientes |
| Orden natural (Imagen2 < Imagen10) | Implementada, pruebas pendientes |
| Evitar duplicados al agregar | Implementada, pruebas pendientes |
| Miniaturas y análisis asincrónico con concurrencia limitada | Implementada, pruebas pendientes |
| Selección individual, múltiple, seleccionar todos | Implementada, pruebas pendientes |
| Quitar, limpiar, duplicar, mover arriba/abajo | Implementada, pruebas pendientes |
| Reordenar arrastrando filas | Implementada, pruebas pendientes |
| Menú contextual (previsualizar, abrir original, abrir ubicación, duplicar, imprimir solo este, quitar) | Implementada, pruebas pendientes |
| Orden de impresión continua (cola, nombre, tipo, fecha, inverso) | Implementada, pruebas pendientes |
| Explorador de carpetas rápidas con carga perezosa | Implementada, pruebas pendientes; sin favoritas ni recientes |
| Buscar, filtrar por formato, ordenar columnas en la tabla | Pendiente |
| Cuadrícula de miniaturas | Pendiente (el menú Vista solo muestra/oculta miniaturas y filas compactas) |
| Proyecto `.batchprint` | Pendiente |

## Formatos y documentos (Fase 3)
| Elemento | Estado |
|---|---|
| JPG, JPEG, JFIF, PNG, BMP, TIFF, TIF, GIF, ICO (decodificación con WIC/GDI+) | Implementada, pruebas pendientes |
| TIFF multipágina (páginas como hojas) | Implementada, pruebas pendientes |
| GIF animado (solo primer fotograma) | Parcial |
| Orientación EXIF, transparencias sobre fondo blanco | Parcial: transparencias sí; EXIF no aplicado |
| PDF: análisis, miniatura, vista previa y páginas para impresión (Windows.Data.Pdf) | Implementada; análisis y render probados con archivo real. Impresión de PDF pendiente de prueba con impresora |
| PDF protegido con contraseña → "Documento protegido" | Implementada, pruebas pendientes (sin PDF cifrado de prueba) |
| DOC / DOCX / XLS / XLSX / PPT / PPTX (Microsoft Office instalado) | Implementada: conversión a PDF por COM, caché temporal. Probada con archivos mínimos; falta probar con archivos reales grandes y con contraseña |
| ODT / RTF / LibreOffice | Pendiente |
| WEBP, HEIC, AVIF, SVG, RAW | Pendiente (sin decodificador verificado) |
| Motor de proveedores de documentos (`IDocumentProvider`) | Pendiente (la lógica actual está en `ImageDocumentService`) |

## Impresión (Fase 4)
| Elemento | Estado |
|---|---|
| Enumeración de impresoras reales (System.Drawing.Printing + System.Printing) | Implementada; probada solo con las impresoras de este equipo |
| Estado informado por Windows (sin papel, atasco, tóner, sin conexión, pausada) | Implementada, pruebas pendientes |
| Trabajos pendientes por impresora | Implementada, pruebas pendientes |
| Tamaños de papel, bandejas, resoluciones, color, dúplex desde el controlador | Implementada, pruebas pendientes |
| Propiedades nativas (DocumentProperties + DM_IN_PROMPT) y aplicación del DEVMODE al trabajo | Implementada, pruebas pendientes (no probado con un controlador que abra su cuadro) |
| No cambiar la impresora predeterminada de Windows | Cumplido (no se llama a SetDefaultPrinter) |
| Un trabajo por archivo, orden respetado, copias por archivo y del lote | Implementada. Impresión real de 1 imagen y 1 PDF en IMPRESORA COLOR INFO: salieron 2 hojas (confirmado por el usuario). Orden, copias y calidad sin probar |
| Escala (ajustar, original, rellenar), orientación automática, márgenes respetando el área imprimible | Implementada, pruebas pendientes |
| Escala de grises mediante matriz de color | Implementada, pruebas pendientes; monocromo tratado como escala de grises |
| Confirmación de lote con resumen | Implementada, pruebas pendientes |
| Cancelación de lote (entre archivos) | Implementada, pruebas pendientes |
| Estado "Enviado al spooler" (no "impreso") y omisión de ya enviados | Implementada, pruebas pendientes |
| Monitor de trabajos de Windows (seguimiento por ID de trabajo) | Pendiente |
| Pausar/reanudar lote, reintento automático | Parcial: reintento manual por "Imprimir archivo actual" |
| Tipo de hoja y gramaje | Pendiente (mostrado como "según Propiedades del controlador") |
| Modo de impresión en trabajo unificado, por configuración individual | Pendiente |
| Impresión a archivo PDF / Microsoft Print to PDF gestionado | Pendiente (sin pruebas) |
| Plotters, térmicas, etiquetas, editor de composición, perfiles | Pendiente |

## Persistencia, reportes, integración (Fases 5–7)
| Elemento | Estado |
|---|---|
| SQLite, historial, proyectos, perfiles | Pendiente |
| Registro en memoria de la sesión (ventana Registro) | Parcial (se pierde al cerrar) |
| Registro de errores en `%LocalAppData%\PrintStation\logs\errors.log` | Implementada |
| Opciones (confirmación, subcarpetas, ocultos) | Parcial: no se guardan entre sesiones |
| Reportes y estadísticas | Pendiente |
| Integración con el Explorador, instancia única, atajos adicionales | Pendiente (atajos implementados: Ctrl+O, Ctrl+Shift+O, Ctrl+A, Supr, Ctrl+P, F5) |
| Instalador Inno Setup / WiX, publish.ps1, build.ps1, test.ps1 | Pendiente |
| Pruebas automatizadas (xUnit) | Pendiente |

## Bloqueos conocidos
- Pruebas con impresoras físicas, plotter, térmica y fotográfica: pendientes (sin hardware verificado).
- Microsoft Office 365 (Word, Excel, PowerPoint): instalado y verificado en este equipo. LibreOffice: no instalado.

## Versión 1.0.1 (no verificado con impresión real)
- Estado "Impreso (salió de la cola)" según la cola de Windows: pendiente de probar con una impresión real. Solo indica que el trabajo desapareció de la cola, no confirma salida física.
- Vista previa del lote y columna de orientación por archivo: probadas en pantalla con archivos de Office de prueba.
