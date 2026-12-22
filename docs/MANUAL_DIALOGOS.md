# Manual de `Latino.Plugin.Dialogos` (`dialogos.dll`)

Guía de uso de las 15 funciones expuestas por el plugin `dialogos.dll` para Latino.NET (.NET 10). Todas las funciones se invocan con el prefijo `dialogos.` tras cargar el ensamblado:

```latino
incluir("dialogos")
```

Coloca `dialogos.dll` junto al script `.lat`, junto a `latino.exe` o en la carpeta `lib/` junto a `latino.exe` (son las tres ubicaciones que registra `PluginLoader`). El plugin no requiere paquetes NuGet ni librerías nativas de terceros.

## Arquitectura multiplataforma

El plugin selecciona en tiempo de ejecución uno de cuatro backends a través de la abstracción interna `IDialogBackend`:

| Plataforma | Backend | Detalle |
| :--- | :--- | :--- |
| Windows | `WindowsBackend` (Win32 P/Invoke puro, hilo STA) | Ventanas propias con tema claro/oscuro real (registro del sistema + DWM + `WM_CTLCOLOR*` + `WM_DRAWITEM`), escalado DPI, selectores nativos `comdlg32`/`shell32`, `ChooseColorW` y `SysDateTimePick32`. Sin WinForms ni WPF in-process. |
| macOS | `MacOsBackend` (`osascript`) | `display dialog`, `choose from list`, `choose file`, `choose color`, `display notification`; hereda el modo Claro/Oscuro del sistema. |
| Linux | `LinuxBackend` (`zenity` → `kdialog` → `yad`) | Argumentos vía `ArgumentList` (sin shell), `GTK_THEME` según el tema configurado, `notify-send` para notificaciones. |
| Sin entorno gráfico (SSH, CI) | `ConsoleFallbackBackend` | Simula los diálogos en `interp.In`/`interp.Out`; se activa automáticamente cuando `forzar_consola` es `cierto` o no hay sesión interactiva y `fallback_consola` está activo. |

### Configuración global

#### `dialogos.configurar([opciones])`

Ajusta o consulta el comportamiento del plugin. Sin argumentos, solo devuelve el estado actual.

| Clave | Tipo | Defecto | Significado |
| :--- | :--- | :--- | :--- |
| `tema` | cadena | `"sistema"` | `"sistema"`, `"claro"` u `"oscuro"`. |
| `fallback_consola` | lógico | `cierto` | Permite degradar a consola si no hay escritorio. |
| `forzar_consola` | lógico | `falso` | Fuerza el backend de consola (útil en pruebas). |
| `tiempo_limite` | número | `0` | Milisegundos antes de cancelar automáticamente (`0` = sin límite); acepta decimales y se redondea al entero más cercano. |

**Retorna:** diccionario `{ "tema": ..., "fallback_consola": ..., "forzar_consola": ..., "tiempo_limite": ..., "backend": ... }`.
**Errores:** `RuntimeError` si el argumento no es un diccionario, si una clave es desconocida o si un valor tiene un tipo/formato inválido (por ejemplo `tiempo_limite` negativo o no numérico).

> **Precisión por backend:** en macOS (`osascript`) y Linux (`zenity`/`yad`) el temporizador se expresa en **segundos enteros**, con un mínimo de 1 segundo cuando `tiempo_limite > 0`. `kdialog` no expone opción de temporizador y el `pregunta` de 4 botones en macOS tampoco lo soporta; en esos casos el diálogo permanece abierto hasta la intervención del usuario.

```latino
estado = dialogos.configurar({"tema": "sistema", "tiempo_limite": 0})
escribir(estado)
```

#### `dialogos.diagnostico()`

Sin argumentos. **Retorna:** diccionario con 11 claves de estado técnico: `backend`, `sistema_operativo`, `tema_configurado`, `tema_oscuro_detectado`, `forzar_consola`, `fallback_consola`, `tiempo_limite`, `sesion_interactiva`, `dpi_sistema`, `clase_win32_registrada` y `ultimo_error` (cadena vacía si no hubo errores).
**Errores:** `RuntimeError` si se pasa algún argumento.

```latino
escribir(dialogos.diagnostico())
```

### Contrato unificado de cancelación

Cerrar la ventana (`X`), pulsar `Esc`, elegir `Cancelar`, alcanzar `EOF` en consola o agotar `tiempo_limite` **nunca** lanza `RuntimeError`: se traduce al valor de cancelación de cada función. Solo los errores de argumentos o del sistema lanzan `RuntimeError` (siempre con mensaje en español).

| Función | `X` / `Esc` / `Cancelar` | `EOF` (consola) | `tiempo_limite` expirado |
| :--- | :--- | :--- | :--- |
| `mensaje` | `falso` | `cierto` (sin lectura) | `falso` |
| `confirmar` | `falso` | `falso` | `falso` |
| `pregunta` | `nulo` | `nulo` | `nulo` |
| `pedir` / `clave` | `nulo` | `nulo` | `nulo` |
| `pedir(..., multilinea: cierto)` | `nulo` | `nulo` (o líneas acumuladas) | `nulo` |
| `elegir` | `nulo` | `nulo` | `nulo` |
| `abrirArchivo` / `guardarArchivo` / `carpeta` | `nulo` | `nulo` | `nulo` |
| `notificar` | `falso` si falla el SO | `cierto` (sin lectura) | no aplica |
| `texto` | `falso` | `cierto` (sin lectura) | `falso` |
| `color` / `fecha` | `nulo` | `nulo` | `nulo` |

En `pregunta`, pulsar cualquier botón —incluido el cuarto— devuelve siempre el texto de ese botón; solo cerrar la ventana produce `nulo`.

---

## Referencia de funciones y capturas

Cada apartado incluye el placeholder de la captura que debe colocarse en `docs/imagenes/`. Las imágenes `01` a `15` se corresponden 1:1 con `_Tareas/GUIA_CAPTURAS.md` y `_Tareas/capturar_manual.lat`.

### 01. `dialogos.mensaje`

**Firma:** `dialogos.mensaje(texto, [titulo], [icono])` → `logico`

Muestra un mensaje informativo con un botón `Aceptar`. Admite saltos `\n` en `texto`.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con el mensaje. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |
| `icono` | No | `"info"` | `"info"`, `"aviso"`, `"error"`, `"pregunta"` o `"ninguno"`. |

**Retorno:** `cierto` si pulsó Aceptar; `falso` si cerró con `X`/`Esc` o expiró `tiempo_limite`.
**Errores:** `RuntimeError` si `texto` no es cadena, si `titulo` no es cadena o si `icono` no es una opción válida.

```latino
dialogos.mensaje("El informe mensual se generó correctamente.", "Operación completada", "info")
```

![Captura de dialogos.mensaje](imagenes/01_mensaje.png)

### 02. `dialogos.confirmar`

**Firma:** `dialogos.confirmar(texto, [titulo], [tipo])` → `logico`

Diálogo binario de confirmación.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con la pregunta. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |
| `tipo` | No | `"si_no"` | `"si_no"` (`Sí` / `No`) o `"aceptar_cancelar"` (`Aceptar` / `Cancelar`). |

**Retorno:** `cierto` si eligió Sí/Aceptar; `falso` en caso contrario o al cancelar.
**Errores:** `RuntimeError` por tipos inválidos o `tipo` fuera de las opciones permitidas.

```latino
si dialogos.confirmar("¿Deseas sobrescribir el archivo existente?", "Confirmar sobrescritura", "si_no")
    escribir("Continuando...")
fin
```

![Captura de dialogos.confirmar](imagenes/02_confirmar.png)

### 03. `dialogos.pregunta`

**Firma:** `dialogos.pregunta(texto, [titulo], [botones], [icono])` → `cadena`

Muestra entre 1 y 4 botones personalizados.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con la pregunta. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |
| `botones` | No | `["Sí", "No", "Cancelar"]` | Lista de 1 a 4 cadenas. |
| `icono` | No | `"info"` | `"info"`, `"aviso"`, `"error"`, `"pregunta"` o `"ninguno"`. |

**Retorno:** cadena con el texto del botón pulsado, o `nulo` si se cerró la ventana o expiró el tiempo límite.
**Errores:** `RuntimeError` si `botones` no es una lista de cadenas, si está vacía o supera 4 elementos, o si los demás argumentos son inválidos.

```latino
accion = dialogos.pregunta("¿Qué deseas hacer con los cambios?", "Cambios pendientes", ["Guardar", "Descartar", "Cancelar"], "pregunta")
escribir("Acción: " .. (accion ?? "nulo"))
```

![Captura de dialogos.pregunta](imagenes/03_pregunta.png)

### 04. `dialogos.pedir` (simple)

**Firma:** `dialogos.pedir(texto, [titulo], [valor_defecto], [multilinea])` → `cadena`

Equivalente mejorado de `InputBox`; admite saltos `\n` en `texto`.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con la instrucción. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |
| `valor_defecto` | No | `""` | Texto inicial del cuadro. |
| `multilinea` | No | `falso` | Lógico; habilita varias líneas (ver apartado 05). |

**Retorno:** cadena con lo escrito (puede ser `""` si se aceptó sin escribir), o `nulo` si canceló.
**Errores:** `RuntimeError` si alguno de los argumentos tiene un tipo incorrecto.

```latino
nombre = dialogos.pedir("Introduce tu nombre completo:", "Datos de contacto", "Juan Pérez")
escribir("Nombre: " .. (nombre ?? "nulo"))
```

![Captura de dialogos.pedir simple](imagenes/04_pedir.png)

### 05. `dialogos.pedir` (multilínea)

Con `multilinea = cierto`, el cuadro acepta varias líneas. En Windows, `Enter` inserta un salto de línea y el texto se confirma pulsando el botón **Aceptar**; en consola se finaliza escribiendo `.` en una línea (o con EOF). Los saltos devueltos se normalizan siempre a `\n` en todas las plataformas.

```latino
comentario = dialogos.pedir("Escribe tus observaciones:\n(Enter inserta un salto de línea)", "Observaciones", "Revisar el apartado de métricas", cierto)
escribir("Observaciones: " .. (comentario ?? "nulo"))
```

![Captura de dialogos.pedir multilínea](imagenes/05_pedir_multilinea.png)

### 06. `dialogos.clave`

**Firma:** `dialogos.clave(texto, [titulo])` → `cadena`

Solicita una contraseña ocultando los caracteres escritos.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con la instrucción. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |

**Retorno:** cadena con la contraseña, o `nulo` si canceló.
**Errores:** `RuntimeError` si `texto` o `titulo` no son cadenas.

```latino
clave = dialogos.clave("Introduce tu contraseña para continuar:", "Acceso seguro")
escribir("Contraseña recibida: " .. (clave != nulo))
```

![Captura de dialogos.clave](imagenes/06_clave.png)

### 07. `dialogos.elegir` (simple)

**Firma:** `dialogos.elegir(texto, opciones, [titulo], [multiple])` → `cadena` o `lista`

Muestra una lista de opciones para elegir una (o varias con `multiple = cierto`).

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cadena con la instrucción. |
| `opciones` | Sí | — | Lista no vacía de cadenas. |
| `titulo` | No | `"Seleccionar"` | Título de la ventana. |
| `multiple` | No | `falso` | Lógico; permite selección múltiple (ver apartado 08). |

**Retorno:** cadena con la opción elegida, o `nulo` si canceló.
**Errores:** `RuntimeError` si `opciones` no es una lista no vacía de cadenas o si los tipos son inválidos.

```latino
formato = dialogos.elegir("Selecciona el formato de exportación:", ["CSV", "JSON", "Markdown"], "Formato de salida")
escribir("Formato: " .. (formato ?? "nulo"))
```

![Captura de dialogos.elegir simple](imagenes/07_elegir.png)

### 08. `dialogos.elegir` (múltiple)

Con `multiple = cierto`, la lista admite varias selecciones.

**Retorno:** lista de cadenas seleccionadas, o `nulo` si canceló (o no seleccionó ninguna).

```latino
modulos = dialogos.elegir("Selecciona los módulos a incluir:", ["Ventas", "Inventario", "Facturación", "Reportes"], "Módulos", cierto)
escribir("Módulos: " .. (modulos ?? "nulo"))
```

![Captura de dialogos.elegir múltiple](imagenes/08_elegir_multiple.png)

### 09. `dialogos.abrirArchivo`

**Firma:** `dialogos.abrirArchivo([titulo], [filtros], [multiple], [ruta_inicial])` → `cadena` o `lista`

Selector nativo de archivos existentes.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `titulo` | No | `"Abrir archivo"` | Título de la ventana. |
| `filtros` | No | `nulo` | Cadena (`"*.csv"`), lista de patrones (`["*.lat", "*.txt"]`) o `nulo`. |
| `multiple` | No | `falso` | Lógico; permite seleccionar varios archivos. |
| `ruta_inicial` | No | `""` | Directorio inicial del selector. |

**Retorno:** cadena con la ruta, lista de rutas si `multiple == cierto`, o `nulo` si canceló.
**Errores:** `RuntimeError` si `filtros` no es cadena/lista de cadenas/`nulo`, o si `titulo`/`ruta_inicial`/`multiple` son inválidos.

```latino
archivo = dialogos.abrirArchivo("Abrir documento", ["*.lat", "*.txt"], falso, "")
escribir("Archivo: " .. (archivo ?? "nulo"))
```

![Captura de dialogos.abrirArchivo](imagenes/09_abrir_archivo.png)

### 10. `dialogos.guardarArchivo`

**Firma:** `dialogos.guardarArchivo([titulo], [nombre_sugerido], [filtros], [ruta_inicial])` → `cadena`

Selector nativo de ruta de guardado. Acepta los mismos tipos de `filtros` y `ruta_inicial` que `abrirArchivo`.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `titulo` | No | `"Guardar archivo"` | Título de la ventana. |
| `nombre_sugerido` | No | `""` | Nombre inicial del archivo. |
| `filtros` | No | `nulo` | Cadena, lista de cadenas o `nulo`. |
| `ruta_inicial` | No | `""` | Directorio inicial del selector. |

**Retorno:** cadena con la ruta elegida, o `nulo` si canceló.
**Errores:** `RuntimeError` por tipos inválidos.

```latino
destino = dialogos.guardarArchivo("Guardar informe", "informe_mensual.txt", ["*.txt"], "")
escribir("Destino: " .. (destino ?? "nulo"))
```

![Captura de dialogos.guardarArchivo](imagenes/10_guardar_archivo.png)

### 11. `dialogos.carpeta`

**Firma:** `dialogos.carpeta([titulo], [ruta_inicial])` → `cadena`

Selector nativo de directorios.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `titulo` | No | `"Seleccionar carpeta"` | Título de la ventana. |
| `ruta_inicial` | No | `""` | Directorio inicial del selector. |

**Retorno:** cadena con la ruta de la carpeta, o `nulo` si canceló.
**Errores:** `RuntimeError` si `titulo` o `ruta_inicial` no son cadenas.

```latino
carpeta = dialogos.carpeta("Selecciona la carpeta de destino", "")
escribir("Carpeta: " .. (carpeta ?? "nulo"))
```

![Captura de dialogos.carpeta](imagenes/11_carpeta.png)

### 12. `dialogos.notificar`

**Firma:** `dialogos.notificar(texto, [titulo], [icono])` → `logico`

Emite una notificación **no bloqueante** del sistema (`Shell_NotifyIconW` en Windows, `display notification` en macOS, `notify-send` en Linux).

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `texto` | Sí | — | Cuerpo de la notificación. |
| `titulo` | No | `"Latino.NET"` | Título de la notificación. |
| `icono` | No | `"info"` | `"info"`, `"aviso"`, `"error"` o `"ninguno"`. |

**Retorno:** `cierto` si pudo emitirse; `falso` si el sistema no lo logró.
**Errores:** `RuntimeError` si los argumentos son inválidos (en particular `icono = "pregunta"` no es válido aquí).

```latino
enviada = dialogos.notificar("La copia de seguridad finalizó sin errores.", "Copia de seguridad", "info")
escribir("Notificación emitida: " .. enviada)
```

![Captura de dialogos.notificar](imagenes/12_notificar.png)

### 13. `dialogos.texto`

**Firma:** `dialogos.texto(contenido, [titulo])` → `logico`

Visor de solo lectura para texto multilínea, con botones `Cerrar` y `Copiar` (portapapeles en Windows). Los saltos `\n` se muestran correctamente como líneas separadas.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `contenido` | Sí | — | Cadena a mostrar; admite `\n`. |
| `titulo` | No | `"Latino.NET"` | Título de la ventana. |

**Retorno:** `cierto` si se cerró con `Cerrar`; `falso` con `X`/`Esc`/`tiempo_limite`.
**Errores:** `RuntimeError` si `contenido` o `titulo` no son cadenas.

```latino
contenido = "Informe de ejecución\n--------------------\nRegistros procesados: 1248\nErrores: 0\nEstado: COMPLETADO"
dialogos.texto(contenido, "Resumen del proceso")
```

![Captura de dialogos.texto](imagenes/13_texto.png)

### 14. `dialogos.color`

**Firma:** `dialogos.color([titulo], [color_inicial])` → `diccionario`

Selector nativo de color.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `titulo` | No | `"Seleccionar color"` | Título de la ventana. |
| `color_inicial` | No | `"#0078D4"` | Color `#RRGGBB` o `RRGGBB`. |

**Retorno:** diccionario `{ "hex": "#FF8000", "r": 255, "g": 128, "b": 0 }`, o `nulo` si canceló.
**Errores:** `RuntimeError` si `color_inicial` no es un hexadecimal válido de 6 dígitos o si `titulo` no es cadena.

```latino
elegido = dialogos.color("Color de la marca", "#0078D4")
escribir("Color: " .. (elegido ?? "nulo"))
```

![Captura de dialogos.color](imagenes/14_color.png)

### 15. `dialogos.fecha`

**Firma:** `dialogos.fecha([titulo], [fecha_inicial])` → `diccionario`

Selector nativo de fecha, compatible con el formato de diccionario usado por `lapsos`.

| Parámetro | Obligatorio | Defecto | Detalle |
| :--- | :--- | :--- | :--- |
| `titulo` | No | `"Seleccionar fecha"` | Título de la ventana. |
| `fecha_inicial` | No | `nulo` (hoy) | `nulo`, cadena `"AAAA-MM-DD"` o diccionario `{ "anio": 2026, "mes": 12, "dia": 21 }`. |

**Retorno:** diccionario `{ "anio": 2026, "mes": 12, "dia": 21, "texto": "2026-12-21" }`, o `nulo` si canceló.
**Errores:** `RuntimeError` si `fecha_inicial` no es válida (fecha imposible, formato incorrecto o tipos inválidos).

```latino
fecha = dialogos.fecha("Fecha de vencimiento", {"anio": 2026, "mes": 12, "dia": 21})
escribir("Fecha: " .. (fecha ?? "nulo"))
```

![Captura de dialogos.fecha](imagenes/15_fecha.png)

---

## Licencia

Distribuido bajo la [Licencia MIT](../LICENSE).
