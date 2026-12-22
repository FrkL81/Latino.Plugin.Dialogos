using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;

namespace Latino.Plugin.Dialogos;

/// <summary>
/// Puntos de entrada públicos del plugin <c>dialogos.dll</c> (Hito 1).
/// El motor registra los método con aridad variable, de modo que cada uno
/// valida manualmente cantidad y tipo de argumentos.
/// </summary>
public static class DialogosPlugin
{
    private static readonly object Sync = new();
    private static readonly string[] Iconos = ["info", "aviso", "error", "pregunta", "ninguno"];
    private static readonly string[] IconosNotificacion = ["info", "aviso", "error", "ninguno"];
    private static readonly string[] TiposConfirmacion = ["si_no", "aceptar_cancelar"];

    private static DialogConfig _config = new();
    private static IDialogBackend? _backend;
    private static Interpreter? _backendInterp;

    [LatinoExtension("dialogos.configurar",
        Args = "[opciones]",
        Help = "Configura o consulta tema, fallback, modo consola y tiempo_limite (ms; 0 = sin límite).",
        Returns = "diccionario")]
    public static LatinoObject Configurar(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 1, "dialogos.configurar");

        var nueva = _config with { };
        if (args.Count == 1)
        {
            if (args[0] is not LatinoDictionary opciones)
                throw new RuntimeError(null!, "dialogos.configurar() espera un diccionario de opciones");

            foreach (var (claveValor, valor) in opciones.Pairs)
            {
                var clave = claveValor.ToString();
                switch (clave)
                {
                    case "tema":
                        if (valor is not LatinoString tema)
                            throw new RuntimeError(null!, "dialogos.configurar(): 'tema' debe ser una cadena");
                        if (!DialogConfig.TemasValidos.Contains(tema.Value))
                            throw new RuntimeError(null!,
                                "dialogos.configurar(): 'tema' debe ser 'sistema', 'claro' u 'oscuro'");
                        nueva = nueva with { Tema = tema.Value };
                        break;

                    case "fallback_consola":
                        nueva = nueva with
                        {
                            FallbackConsola = Argumentos.Logico(
                                [valor], 0, "dialogos.configurar", "fallback_consola", true)
                        };
                        break;

                    case "forzar_consola":
                        nueva = nueva with
                        {
                            ForzarConsola = Argumentos.Logico(
                                [valor], 0, "dialogos.configurar", "forzar_consola", false)
                        };
                        break;

                    case "tiempo_limite":
                        if (valor is not LatinoNumber numero ||
                            double.IsNaN(numero.Value) || double.IsInfinity(numero.Value) ||
                            numero.Value < 0 || numero.Value > int.MaxValue)
                            throw new RuntimeError(null!,
                                "dialogos.configurar(): 'tiempo_limite' debe ser un número no negativo " +
                                "de milisegundos (0 = sin límite)");
                        nueva = nueva with
                        {
                            TiempoLimiteMs = (int)Math.Round(
                                numero.Value, MidpointRounding.AwayFromZero)
                        };
                        break;

                    default:
                        throw new RuntimeError(null!, $"dialogos.configurar(): opción desconocida '{clave}'");
                }
            }
        }

        lock (Sync)
        {
            _config = nueva;
            _backend = null; // el cambio de tema/consola exige reconstruir el backend
            _backendInterp = null;
        }

        var backend = ObtenerBackend(interp);
        var diccionario = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("tema")] = new LatinoString(nueva.Tema),
            [new LatinoString("fallback_consola")] = new LatinoBoolean(nueva.FallbackConsola),
            [new LatinoString("forzar_consola")] = new LatinoBoolean(nueva.ForzarConsola),
            [new LatinoString("tiempo_limite")] = new LatinoNumber(nueva.TiempoLimiteMs),
            [new LatinoString("backend")] = new LatinoString(backend.Nombre)
        };
        return new LatinoDictionary(diccionario);
    }

    [LatinoExtension("dialogos.diagnostico",
        Args = "",
        Help = "Retorna información técnica de diagnóstico del backend activo.",
        Returns = "diccionario")]
    public static LatinoObject Diagnostico(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 0, "dialogos.diagnostico");

        var backend = ObtenerBackend(interp);
        var config = _config;
        var sistema = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "macos"
            : OperatingSystem.IsLinux() ? "linux" : "otro";

        var temaOscuroDetectado = false;
        if (OperatingSystem.IsWindows())
        {
            try { temaOscuroDetectado = WindowsBackend.UsarTemaOscuro(config.Tema); }
            catch (RuntimeError) { }
        }
        else
        {
            temaOscuroDetectado = config.Tema == DialogConfig.TemaOscuro;
        }

        var dpi = 96;
        var claseWin32 = false;
        if (OperatingSystem.IsWindows())
        {
            try { dpi = WindowsBackend.DpiSistema; }
            catch (RuntimeError) { }
            claseWin32 = WindowsBackend.ClaseRegistradaActual;
        }

        var datos = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("backend")] = new LatinoString(backend.Nombre),
            [new LatinoString("sistema_operativo")] = new LatinoString(sistema),
            [new LatinoString("tema_configurado")] = new LatinoString(config.Tema),
            [new LatinoString("tema_oscuro_detectado")] = new LatinoBoolean(temaOscuroDetectado),
            [new LatinoString("forzar_consola")] = new LatinoBoolean(config.ForzarConsola),
            [new LatinoString("fallback_consola")] = new LatinoBoolean(config.FallbackConsola),
            [new LatinoString("tiempo_limite")] = new LatinoNumber(config.TiempoLimiteMs),
            [new LatinoString("sesion_interactiva")] = new LatinoBoolean(Environment.UserInteractive),
            [new LatinoString("dpi_sistema")] = new LatinoNumber(dpi),
            [new LatinoString("clase_win32_registrada")] = new LatinoBoolean(claseWin32),
            [new LatinoString("ultimo_error")] = new LatinoString(ErroresSistema.UltimoError)
        };
        return new LatinoDictionary(datos);
    }

    [LatinoExtension("dialogos.mensaje",
        Args = "texto, [titulo], [icono]",
        Help = "Muestra un mensaje informativo con un botón Aceptar.",
        Returns = "logico")]
    public static LatinoObject Mensaje(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 3, "dialogos.mensaje");
        var texto = Argumentos.Cadena(args, 0, "dialogos.mensaje", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.mensaje", "titulo", "Latino.NET");
        var icono = Argumentos.Opcion(args, 2, "dialogos.mensaje", "icono", "info", Iconos);

        return new LatinoBoolean(ConDiagnostico(() =>
            ObtenerBackend(interp).Mensaje(texto, titulo, icono)));
    }

    [LatinoExtension("dialogos.confirmar",
        Args = "texto, [titulo], [tipo]",
        Help = "Pregunta Sí/No o Aceptar/Cancelar.",
        Returns = "logico")]
    public static LatinoObject Confirmar(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 3, "dialogos.confirmar");
        var texto = Argumentos.Cadena(args, 0, "dialogos.confirmar", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.confirmar", "titulo", "Latino.NET");
        var tipo = Argumentos.Opcion(args, 2, "dialogos.confirmar", "tipo", "si_no", TiposConfirmacion);

        return new LatinoBoolean(ConDiagnostico(() =>
            ObtenerBackend(interp).Confirmar(texto, titulo, tipo)));
    }

    [LatinoExtension("dialogos.pregunta",
        Args = "texto, [titulo], [botones], [icono]",
        Help = "Muestra entre 1 y 4 botones personalizados y devuelve el texto del botón pulsado.",
        Returns = "cadena")]
    public static LatinoObject Pregunta(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 4, "dialogos.pregunta");
        var texto = Argumentos.Cadena(args, 0, "dialogos.pregunta", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.pregunta", "titulo", "Latino.NET");
        var botones = Argumentos.ListaDeCadenas(
            args, 2, "dialogos.pregunta", "botones", ["Sí", "No", "Cancelar"], 1, 4);
        var icono = Argumentos.Opcion(args, 3, "dialogos.pregunta", "icono", "info", Iconos);

        return AObjeto(ConDiagnostico(() =>
            ObtenerBackend(interp).Preguntar(texto, titulo, botones, icono)));
    }

    [LatinoExtension("dialogos.pedir",
        Args = "texto, [titulo], [valor_defecto], [multilinea]",
        Help = "Solicita texto al usuario; el cuarto argumento habilita entrada multilínea.",
        Returns = "cadena")]
    public static LatinoObject Pedir(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 4, "dialogos.pedir");
        var texto = Argumentos.Cadena(args, 0, "dialogos.pedir", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.pedir", "titulo", "Latino.NET");
        var valorDefecto = Argumentos.Cadena(args, 2, "dialogos.pedir", "valor_defecto", string.Empty);
        var multilinea = Argumentos.Logico(args, 3, "dialogos.pedir", "multilinea", false);

        return AObjeto(ConDiagnostico(() =>
            ObtenerBackend(interp).Pedir(texto, titulo, valorDefecto, false, multilinea)));
    }

    [LatinoExtension("dialogos.clave",
        Args = "texto, [titulo]",
        Help = "Solicita una contraseña ocultando los caracteres escritos.",
        Returns = "cadena")]
    public static LatinoObject Clave(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 2, "dialogos.clave");
        var texto = Argumentos.Cadena(args, 0, "dialogos.clave", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.clave", "titulo", "Latino.NET");

        return AObjeto(ConDiagnostico(() =>
            ObtenerBackend(interp).Pedir(texto, titulo, string.Empty, true)));
    }

    [LatinoExtension("dialogos.elegir",
        Args = "texto, opciones, [titulo], [multiple]",
        Help = "Selecciona una o varias opciones de una lista.",
        Returns = "cadena")]
    public static LatinoObject Elegir(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 2, 4, "dialogos.elegir");
        var texto = Argumentos.Cadena(args, 0, "dialogos.elegir", "texto");
        var opciones = Argumentos.ListaDeCadenas(args, 1, "dialogos.elegir", "opciones", minimo: 1);
        var titulo = Argumentos.Cadena(args, 2, "dialogos.elegir", "titulo", "Seleccionar");
        var multiple = Argumentos.Logico(args, 3, "dialogos.elegir", "multiple", false);

        var elegidos = ConDiagnostico(() =>
            ObtenerBackend(interp).Elegir(texto, opciones, titulo, multiple));
        return AResultadoMultiple(elegidos, multiple);
    }

    [LatinoExtension("dialogos.abrirArchivo",
        Args = "[titulo], [filtros], [multiple], [ruta_inicial]",
        Help = "Abre el selector de archivos y devuelve una ruta o lista de rutas.",
        Returns = "cadena")]
    public static LatinoObject AbrirArchivo(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 4, "dialogos.abrirArchivo");
        var titulo = Argumentos.Cadena(args, 0, "dialogos.abrirArchivo", "titulo", "Abrir archivo");
        var filtros = LeerFiltros(args, 1, "dialogos.abrirArchivo");
        var multiple = Argumentos.Logico(args, 2, "dialogos.abrirArchivo", "multiple", false);
        var rutaInicial = Argumentos.Cadena(
            args, 3, "dialogos.abrirArchivo", "ruta_inicial", string.Empty);

        var rutas = ConDiagnostico(() =>
            ObtenerBackend(interp).AbrirArchivo(titulo, filtros, multiple, rutaInicial));
        return AResultadoMultiple(rutas, multiple);
    }

    [LatinoExtension("dialogos.guardarArchivo",
        Args = "[titulo], [nombre_sugerido], [filtros], [ruta_inicial]",
        Help = "Abre el selector de guardado y devuelve la ruta elegida.",
        Returns = "cadena")]
    public static LatinoObject GuardarArchivo(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 4, "dialogos.guardarArchivo");
        var titulo = Argumentos.Cadena(args, 0, "dialogos.guardarArchivo", "titulo", "Guardar archivo");
        var nombreSugerido = Argumentos.Cadena(
            args, 1, "dialogos.guardarArchivo", "nombre_sugerido", string.Empty);
        var filtros = LeerFiltros(args, 2, "dialogos.guardarArchivo");
        var rutaInicial = Argumentos.Cadena(
            args, 3, "dialogos.guardarArchivo", "ruta_inicial", string.Empty);

        return AObjeto(ConDiagnostico(() =>
            ObtenerBackend(interp).GuardarArchivo(titulo, nombreSugerido, filtros, rutaInicial)));
    }

    [LatinoExtension("dialogos.carpeta",
        Args = "[titulo], [ruta_inicial]",
        Help = "Abre el selector de carpetas y devuelve la ruta elegida.",
        Returns = "cadena")]
    public static LatinoObject Carpeta(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 2, "dialogos.carpeta");
        var titulo = Argumentos.Cadena(args, 0, "dialogos.carpeta", "titulo", "Seleccionar carpeta");
        var rutaInicial = Argumentos.Cadena(args, 1, "dialogos.carpeta", "ruta_inicial", string.Empty);

        return AObjeto(ConDiagnostico(() =>
            ObtenerBackend(interp).Carpeta(titulo, rutaInicial)));
    }

    [LatinoExtension("dialogos.notificar",
        Args = "texto, [titulo], [icono]",
        Help = "Emite una notificación no bloqueante; devuelve cierto si pudo emitirse.",
        Returns = "logico")]
    public static LatinoObject Notificar(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 3, "dialogos.notificar");
        var texto = Argumentos.Cadena(args, 0, "dialogos.notificar", "texto");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.notificar", "titulo", "Latino.NET");
        var icono = Argumentos.Opcion(
            args, 2, "dialogos.notificar", "icono", "info", IconosNotificacion);

        return new LatinoBoolean(ConDiagnostico(() =>
            ObtenerBackend(interp).Notificar(texto, titulo, icono)));
    }

    [LatinoExtension("dialogos.texto",
        Args = "contenido, [titulo]",
        Help = "Muestra un visor de texto con botones Cerrar y Copiar.",
        Returns = "logico")]
    public static LatinoObject Texto(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 1, 2, "dialogos.texto");
        var contenido = Argumentos.Cadena(args, 0, "dialogos.texto", "contenido");
        var titulo = Argumentos.Cadena(args, 1, "dialogos.texto", "titulo", "Latino.NET");

        return new LatinoBoolean(ConDiagnostico(() =>
            ObtenerBackend(interp).Texto(contenido, titulo)));
    }

    [LatinoExtension("dialogos.color",
        Args = "[titulo], [color_inicial]",
        Help = "Selector de color; devuelve hex, r, g, b o nulo si canceló.",
        Returns = "diccionario")]
    public static LatinoObject Color(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 2, "dialogos.color");
        var titulo = Argumentos.Cadena(args, 0, "dialogos.color", "titulo", "Seleccionar color");
        var inicial = Hito3Utilidades.ColorInicial(
            args.Count > 1 ? args[1] : null, "dialogos.color");

        var color = ConDiagnostico(() => ObtenerBackend(interp).Color(titulo, inicial));
        if (color is null) return LatinoNull.Instance;

        var valor = color.Value;
        return ADiccionario(new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("hex")] = new LatinoString(valor.Hex),
            [new LatinoString("r")] = new LatinoNumber(valor.R),
            [new LatinoString("g")] = new LatinoNumber(valor.G),
            [new LatinoString("b")] = new LatinoNumber(valor.B)
        });
    }

    [LatinoExtension("dialogos.fecha",
        Args = "[titulo], [fecha_inicial]",
        Help = "Selector de fecha compatible con lapsos; devuelve anio, mes, dia y texto.",
        Returns = "diccionario")]
    public static LatinoObject Fecha(Interpreter interp, List<LatinoObject> args)
    {
        Argumentos.RangoArgumentos(args, 0, 2, "dialogos.fecha");
        var titulo = Argumentos.Cadena(args, 0, "dialogos.fecha", "titulo", "Seleccionar fecha");
        var inicial = Hito3Utilidades.FechaInicial(
            args.Count > 1 ? args[1] : null, "dialogos.fecha");

        var fecha = ConDiagnostico(() => ObtenerBackend(interp).Fecha(titulo, inicial!.Value));
        if (fecha is null) return LatinoNull.Instance;

        var valor = fecha.Value;
        return ADiccionario(new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("anio")] = new LatinoNumber(valor.Anio),
            [new LatinoString("mes")] = new LatinoNumber(valor.Mes),
            [new LatinoString("dia")] = new LatinoNumber(valor.Dia),
            [new LatinoString("texto")] = new LatinoString(valor.Texto)
        });
    }

    private static LatinoObject ADiccionario(Dictionary<LatinoObject, LatinoObject> datos) =>
        new LatinoDictionary(datos);

    /// <summary>
    /// <c>filtros</c> admite una cadena, una lista de cadenas o <c>nulo</c>.
    /// </summary>
    private static IReadOnlyList<string>? LeerFiltros(
        List<LatinoObject> args, int indice, string nombreFuncion)
    {
        if (indice >= args.Count || args[indice] is LatinoNull)
            return null;

        if (args[indice] is LatinoString patron)
            return patron.Value.Length == 0 ? null : new[] { patron.Value };

        if (args[indice] is LatinoList lista)
        {
            var filtros = new List<string>(lista.Elements.Count);
            foreach (var elemento in lista.Elements)
            {
                if (elemento is not LatinoString cadena || cadena.Value.Length == 0)
                    throw new RuntimeError(null!,
                        $"{nombreFuncion}(): todos los filtros deben ser cadenas no vacías");
                filtros.Add(cadena.Value);
            }
            return filtros.Count == 0 ? null : filtros;
        }

        throw new RuntimeError(null!,
            $"{nombreFuncion}(): 'filtros' debe ser una cadena, una lista de cadenas o nulo");
    }

    private static LatinoObject AResultadoMultiple(IReadOnlyList<string>? valores, bool multiple)
    {
        if (valores is null || valores.Count == 0)
            return LatinoNull.Instance;

        if (!multiple)
            return new LatinoString(valores[0]);

        return new LatinoList(valores.Select(v => (LatinoObject)new LatinoString(v)).ToList());
    }

    /// <summary>La cancelación del usuario se traduce a <c>nulo</c>, no a error.</summary>
    private static LatinoObject AObjeto(string? valor) =>
        valor is null ? LatinoNull.Instance : new LatinoString(valor);

    /// <summary>Registra cualquier fallo para exponerlo en <c>diagnostico()</c>.</summary>
    private static T ConDiagnostico<T>(Func<T> accion)
    {
        try
        {
            return accion();
        }
        catch (Exception ex)
        {
            ErroresSistema.RegistrarError(ex.Message);
            throw;
        }
    }

    private static IDialogBackend ObtenerBackend(Interpreter interp)
    {
        lock (Sync)
        {
            if (_backend is null || !ReferenceEquals(_backendInterp, interp))
            {
                _backend = BackendFactory.Crear(_config, interp);
                _backendInterp = interp;
            }
            return _backend;
        }
    }

    /// <summary>Utilidad de test: deja el plugin en su estado inicial.</summary>
    internal static void ReiniciarParaTests()
    {
        lock (Sync)
        {
            ErroresSistema.ReiniciarDiagnostico();
            _config = new DialogConfig();
            _backend = null;
            _backendInterp = null;
        }
    }

    /// <summary>Utilidad de test: observa la configuración activa sin mostrar diálogos.</summary>
    internal static DialogConfig ConfiguracionActual => _config;
}
