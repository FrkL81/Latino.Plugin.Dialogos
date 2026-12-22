# Dialogos

![Latino.Plugin.Dialogos](docs/imagenes/banner.webp)

Diálogos gráficos nativos para scripts de **[Latino.NET](https://frkl81.github.io/Latino.NET/)**, inspirados en `MsgBox` / `InputBox` y ampliados con selectores de archivo, carpetas, color, fecha, notificaciones y un visor de texto. Se invocan de forma síncrona desde la consola, sin frameworks GUI in-process y con degradación automática a consola en entornos sin escritorio.

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4) ![Multiplataforma](https://img.shields.io/badge/plataformas-Windows%20%7C%20macOS%20%7C%20Linux%20%7C%20Consola-0078D4) ![Cero dependencias](https://img.shields.io/badge/dependencias-0-brightgreen) ![Licencia MIT](https://img.shields.io/badge/licencia-MIT-blue)

- **.NET 10** (`net10.0`), ensamblado `dialogos.dll`.
- **Multiplataforma real:** Win32 P/Invoke puro con tema claro/oscuro en Windows, `osascript` en macOS, `zenity`/`kdialog`/`yad` en Linux y fallback automático a consola en SSH/CI.
- **Cero dependencias externas:** sin paquetes NuGet ni librerías nativas de terceros (100 % C# administrado + APIs del SO).
- **Licencia MIT.**

## Funciones (`dialogos.*`)

| Categoría | Función | Descripción |
| :--- | :--- | :--- |
| Mensajes y Preguntas | `mensaje(texto, [titulo], [icono])` | Aviso informativo con botón Aceptar. |
| Mensajes y Preguntas | `confirmar(texto, [titulo], [tipo])` | Confirmación Sí/No o Aceptar/Cancelar. |
| Mensajes y Preguntas | `pregunta(texto, [titulo], [botones], [icono])` | De 1 a 4 botones personalizados; devuelve el texto pulsado. |
| Entradas | `pedir(texto, [titulo], [valor_defecto], [multilinea])` | Entrada de texto, opcionalmente multilínea. |
| Entradas | `clave(texto, [titulo])` | Entrada de contraseña con caracteres ocultos. |
| Selectores | `elegir(texto, opciones, [titulo], [multiple])` | Selección simple o múltiple de una lista. |
| Selectores | `abrirArchivo([titulo], [filtros], [multiple], [ruta_inicial])` | Selecciona uno o varios archivos existentes. |
| Selectores | `guardarArchivo([titulo], [nombre_sugerido], [filtros], [ruta_inicial])` | Selecciona ruta de guardado. |
| Selectores | `carpeta([titulo], [ruta_inicial])` | Selecciona una carpeta. |
| Notificaciones y Visor | `notificar(texto, [titulo], [icono])` | Notificación no bloqueante del sistema. |
| Notificaciones y Visor | `texto(contenido, [titulo])` | Visor de solo lectura con botón Copiar. |
| Notificaciones y Visor | `color([titulo], [color_inicial])` | Selector de color `#RRGGBB`. |
| Notificaciones y Visor | `fecha([titulo], [fecha_inicial])` | Selector de fecha compatible con `lapsos`. |
| Configuración y Diagnóstico | `configurar([opciones])` | Ajusta o consulta tema, fallback, consola forzada y `tiempo_limite`. |
| Configuración y Diagnóstico | `diagnostico()` | Devuelve el estado técnico del backend activo. |

## Instalación rápida

Copia `dialogos.dll` en alguna de estas ubicaciones y cárgalo con `incluir("dialogos")`:

1. Junto al script `.lat` que lo usa (o en el directorio de trabajo desde el que se ejecuta `latino`).
2. Junto a `latino.exe`.
3. En la subcarpeta `lib/` junto a `latino.exe`.

```latino
incluir("dialogos")
```

`PluginLoader` busca `dialogos.dll` exactamente en esos tres sitios. Consulta `docs_ref/SDK_CORE_CONTRATO.md` para los detalles del contrato de plugins.

### Compilación desde fuente

Necesitas .NET 10 y `Latino.Core.dll` (del directorio `lib/` de Latino.NET), disponible en `runtime/lib/Latino.Core.dll` en este repositorio. Si tu copia de `Latino.Core.dll` está en otra ruta, pásala con la propiedad `LatinoCorePath`:

```powershell
dotnet build Latino.Plugin.Dialogos/Latino.Plugin.Dialogos.csproj -c Release
dotnet build Latino.Plugin.Dialogos/Latino.Plugin.Dialogos.csproj -c Release -p:LatinoCorePath="ruta\a\Latino.Core.dll"
```

El ensamblado resultante se genera en `Latino.Plugin.Dialogos/bin/Release/net10.0/dialogos.dll`. Para producir un ZIP con el DLL, la documentación y los checksums, ejecuta `dotnet run build_dialogos.cs`.

### Nota para Linux

En Linux el plugin detecta en tiempo de ejecución `zenity`, `kdialog`, `yad` y `notify-send`, y degrada automáticamente a consola cuando no hay escritorio disponible (SSH, CI). Si una herramienta falta o el comportamiento difiere según tu distro, entorno X11/Wayland o gestor de escritorio, abre un *Issue* indicando distro, versión y variables `DISPLAY`/`WAYLAND_DISPLAY`.

### Ejemplo

Este ejemplo genera una ficha Markdown real en disco con `archivo.escribir(...)` y muestra el resultado en el visor del plugin:

```latino
incluir("dialogos")

intentar
    proyecto = dialogos.pedir("Nombre del proyecto:", "Ficha de proyecto", "Mi proyecto")
    si proyecto == nulo
        escribir("Operación cancelada.")
    sino
        color = dialogos.color("Color de identidad", "#0078D4")
        fecha = dialogos.fecha("Fecha de inicio", {"anio": 2026, "mes": 12, "dia": 21})
        ruta = dialogos.guardarArchivo("Guardar ficha", "ficha_proyecto.md", ["*.md", "*.txt"])

        color_hex = "sin color"
        si color != nulo
            color_hex = color["hex"]
        fin
        fecha_texto = "sin fecha"
        si fecha != nulo
            fecha_texto = fecha["texto"]
        fin

        si ruta != nulo
            contenido = "# Ficha de " .. proyecto .. "\n\n"
            contenido = contenido .. "- Color: " .. color_hex .. "\n"
            contenido = contenido .. "- Inicio: " .. fecha_texto .. "\n"
            archivo.escribir(ruta, contenido)

            dialogos.texto(contenido, "Documento guardado")
            dialogos.notificar("Ficha guardada en " .. ruta, "Ficha de proyecto", "info")
            escribir("Guardado en: " .. ruta)
        fin
    fin
atrapar (e)
    escribir("No se pudo completar la ficha: " .. e)
fin
```

## Documentación

- [Manual completo del plugin](docs/MANUAL_DIALOGOS.md) — firma, parámetros, retornos, errores y ejemplos de las 15 funciones.
- [Contrato del SDK `Latino.Core`](docs_ref/SDK_CORE_CONTRATO.md) — carga de plugins y tipos del runtime.
- [Documentación oficial de Latino.NET](https://frkl81.github.io/Latino.NET/) — lenguaje, fundamentos y guía de plugins.
- [Licencia MIT](LICENSE).
