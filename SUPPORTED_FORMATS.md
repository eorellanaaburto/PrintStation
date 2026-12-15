# Formatos admitidos

Solo se listan como disponibles los formatos que la aplicación procesa realmente hoy.

| Formato | Extensiones | Estado | Notas |
|---|---|---|---|
| JPG | .jpg, .jpeg, .jfif | Soportado | Decodificado con WIC/GDI+ |
| PNG | .png | Soportado | Transparencias sobre fondo blanco |
| BMP | .bmp | Soportado | |
| TIFF | .tif, .tiff | Soportado | Cada página del TIFF es una hoja |
| GIF | .gif | Parcial | Solo el primer fotograma |
| ICO | .ico | Soportado | Se imprime la primera resolución |
| WEBP | .webp | Soportado | Decodificado con SkiaSharp (MIT, incluido en el paquete; no depende de la extensión WebP de la Microsoft Store). Primer fotograma. Probado con 2 archivos WebP reales. |
| PDF | .pdf | Soportado (parcial) | Renderizado con `Windows.Data.Pdf` (motor de Windows, sin NuGet). Vista previa y análisis probados con un PDF de 17 páginas. Impresión a 300 ppp por página (máx. 5000 px por lado). PDF cifrados con contraseña se marcan "Documento protegido" y no se imprimen. Impresión real de PDF no probada en este equipo. |

## No soportados todavía

| Formato | Motivo |
|---|---|
| DOC, DOCX | Soportado (con Microsoft Word instalado). Se convierte a PDF con Word por automatización COM; el original no se modifica. Probado con un DOCX mínimo. |
| XLS, XLSX | Soportado (con Microsoft Excel instalado). Convertido a PDF con Excel. Probado con un XLSX mínimo. |
| PPT, PPTX | Soportado (con Microsoft PowerPoint instalado). Convertido a PDF con PowerPoint. Probado con un PPTX mínimo. |
| ODT, RTF, TXT, XPS | Pendiente. |
| HEIC, HEIF, AVIF | Requieren extensiones de Windows o bibliotecas externas. No verificado. |
| SVG, EPS, PSD, RAW (DNG, CR2, CR3, NEF, ARW) | Pendiente de decodificadores verificados. |
