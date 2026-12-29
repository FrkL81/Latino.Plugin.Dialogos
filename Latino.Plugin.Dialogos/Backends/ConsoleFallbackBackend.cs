using System.Globalization;
using System.Threading.Tasks;
using Latino.Core.Runtime;

namespace Latino.Plugin.Dialogos.Backends;

/// <summary>
/// Backend para SSH, CI, contenedores y pruebas automatizadas. Toda la E/S
/// pasa por <see cref="Interpreter.Out"/> / <see cref="Interpreter.In"/> para
/// poder sustituirse por <c>StringWriter</c> / <c>StringReader</c> en tests.
/// En selección múltiple, las rutas se separan con '|' (carácter prohibido en
/// nombres de archivo de Windows y poco habitual en Unix).
/// </summary>
internal sealed class ConsoleFallbackBackend : IDialogBackend
{
    private readonly Interpreter _interp;
    private readonly int _tiempoLimiteMs;

    public ConsoleFallbackBackend(Interpreter interp, DialogConfig? config = null)
    {
        ArgumentNullException.ThrowIfNull(interp);
        _interp = interp;
        _tiempoLimiteMs = (config ?? new DialogConfig()).TiempoLimiteMs;
    }

    /// <summary>
    /// Se resuelve en cada uso para respetar redirecciones posteriores de
    /// <c>interp.Out</c> (p. ej. <c>probar.capturarSalida()</c>).
    /// </summary>
    private TextWriter Out => _interp.Out;

    /// <summary>
    /// Se resuelve en cada uso para respetar redirecciones posteriores de
    /// <c>interp.In</c> (p. ej. <c>probar.conEntrada()</c>).
    /// </summary>
    private TextReader In => _interp.In;

    public string Nombre => "consola";

    public bool Mensaje(string texto, string titulo, string icono)
    {
        var etiqueta = EtiquetaIcono(icono);
        Out.WriteLine(etiqueta.Length == 0
            ? $"{titulo}: {texto}"
            : $"[{etiqueta}] {titulo}: {texto}");
        return true;
    }

    public bool Confirmar(string texto, string titulo, string tipo)
    {
        Out.WriteLine($"{titulo}: {texto}");
        Out.WriteLine(tipo == "aceptar_cancelar"
            ? "Opciones: [A]ceptar / [C]ancelar"
            : "Opciones: [S]í / [N]o");
        return ParsearConfirmacion(LeerLinea(), tipo);
    }

    public string? Preguntar(string texto, string titulo, IReadOnlyList<string> botones, string icono)
    {
        Out.WriteLine($"{titulo}: {texto}");
        for (var i = 0; i < botones.Count; i++)
            Out.WriteLine($"  {i + 1}) {botones[i]}");

        return ParsearPregunta(LeerLinea(), botones);
    }

    public string? Pedir(
        string texto, string titulo, string valorDefecto, bool oculto, bool multilinea = false)
    {
        Out.WriteLine($"{titulo}: {texto}");
        if (oculto)
            Out.WriteLine("(entrada oculta)");
        else if (valorDefecto.Length > 0)
            Out.WriteLine($"(valor por defecto: {valorDefecto})");

        if (multilinea)
        {
            Out.WriteLine("(multilínea: termina con '.' en una línea o EOF)");
            var lineas = new List<string>();
            while (true)
            {
                var parte = LeerLinea();
                if (parte is null)
                    return lineas.Count == 0 ? null : string.Join("\n", lineas);
                if (parte == ".")
                    return lineas.Count == 0 ? valorDefecto : string.Join("\n", lineas);
                lineas.Add(parte);
            }
        }

        var linea = LeerLinea();
        if (linea is null)
            return null;

        return linea.Length == 0 && !oculto ? valorDefecto : linea;
    }

    public IReadOnlyList<string>? Elegir(
        string texto, IReadOnlyList<string> opciones, string titulo, bool multiple)
    {
        Out.WriteLine($"{titulo}: {texto}");
        for (var i = 0; i < opciones.Count; i++)
            Out.WriteLine($"  {i + 1}) {opciones[i]}");
        if (multiple)
            Out.WriteLine("(varios: escribe índices separados por comas, p. ej. 1,3)");

        return ParsearElegir(LeerLinea(), opciones, multiple);
    }

    public IReadOnlyList<string>? AbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "")
    {
        Out.WriteLine($"{titulo}" + (filtros is { Count: > 0 }
            ? $" (filtros: {string.Join(", ", filtros)})"
            : string.Empty));
        if (rutaInicial.Length > 0)
            Out.WriteLine($"(ruta inicial: {rutaInicial})");
        if (multiple)
            Out.WriteLine("(varios: separa las rutas con '|')");
        return ParsearRutas(LeerLinea());
    }

    public string? GuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "")
    {
        Out.WriteLine($"{titulo}" + (filtros is { Count: > 0 }
            ? $" (filtros: {string.Join(", ", filtros)})"
            : string.Empty));
        if (rutaInicial.Length > 0)
            Out.WriteLine($"(ruta inicial: {rutaInicial})");
        if (nombreSugerido.Length > 0)
            Out.WriteLine($"(nombre sugerido: {nombreSugerido})");

        var linea = LeerLinea();
        if (linea is null)
            return null;
        return linea.Length == 0 && nombreSugerido.Length > 0 ? nombreSugerido : linea;
    }

    public string? Carpeta(string titulo, string rutaInicial)
    {
        Out.WriteLine(titulo);
        if (rutaInicial.Length > 0)
            Out.WriteLine($"(ruta inicial: {rutaInicial})");

        var linea = LeerLinea();
        if (linea is null)
            return null;
        return linea.Length == 0 && rutaInicial.Length > 0 ? rutaInicial : linea;
    }

    public bool Notificar(string texto, string titulo, string icono)
    {
        var etiqueta = EtiquetaIcono(icono);
        Out.WriteLine(etiqueta.Length == 0
            ? $"[NOTIF] {titulo}: {texto}"
            : $"[NOTIF][{etiqueta}] {titulo}: {texto}");
        return true;
    }

    public bool Texto(string contenido, string titulo)
    {
        Out.WriteLine($"=== {titulo} ===");
        Out.WriteLine(contenido);
        return true; // no bloquea stdin
    }

    public ColorRgb? Color(string titulo, string colorInicial)
    {
        Out.WriteLine($"{titulo} (actual: {colorInicial})");
        var linea = LeerLinea();
        if (linea is null) return null;
        if (linea.Trim().Length == 0) return Hito3Utilidades.DesdeHex(colorInicial);

        var hex = Hito3Utilidades.NormalizarHex(linea.Trim(), "dialogos.color", "color");
        return Hito3Utilidades.DesdeHex(hex);
    }

    public FechaValor? Fecha(string titulo, FechaValor inicial)
    {
        Out.WriteLine($"{titulo} (actual: {inicial.Texto})");
        var linea = LeerLinea();
        if (linea is null) return null;
        if (linea.Trim().Length == 0) return inicial;

        var fecha = Hito3Utilidades.ParsearFecha(linea);
        if (fecha is null)
            throw new RuntimeError(null!, "dialogos.fecha(): la fecha debe tener el formato AAAA-MM-DD");
        return fecha;
    }

    private string? LeerLinea()
    {
        Out.Write("> ");
        // Capturar el lector antes de lanzar la tarea evita carreras si el
        // llamador restaura _interp.In en un finally al vencer el tiempo límite.
        var lector = In;
        if (_tiempoLimiteMs <= 0)
            return lector.ReadLine();

        // Una lectura acotada evita colgar el proceso cuando se configuró un
        // tiempo límite y no llega entrada (equivalente a cerrar la ventana).
        var lectura = Task.Run(() => lector.ReadLine());
        return lectura.Wait(_tiempoLimiteMs) ? lectura.Result : null;
    }

    /// <summary>Analiza la respuesta de confirmación. EOF equivale a cerrar la ventana.</summary>
    internal static bool ParsearConfirmacion(string? linea, string tipo)
    {
        if (linea is null)
            return false;

        var respuesta = linea.Trim().ToLowerInvariant();
        if (respuesta.Length == 0 || respuesta == "1")
            return true; // respuesta por defecto: Sí / Aceptar

        if (respuesta.StartsWith("s", StringComparison.Ordinal) ||
            respuesta.StartsWith("a", StringComparison.Ordinal) ||
            respuesta.StartsWith("y", StringComparison.Ordinal) ||
            respuesta == "si" || respuesta == "sí")
            return true;

        return false; // n, no, c, cancelar, 0 o cualquier otra cosa
    }

    /// <summary>Analiza la respuesta de <c>pregunta</c>: índice o texto exacto del botón.</summary>
    internal static string? ParsearPregunta(string? linea, IReadOnlyList<string> botones)
    {
        if (linea is null)
            return null;

        var respuesta = linea.Trim();
        if (respuesta.Length == 0)
            return null;

        if (int.TryParse(respuesta, NumberStyles.Integer, CultureInfo.InvariantCulture, out var indice) &&
            indice >= 1 && indice <= botones.Count)
            return botones[indice - 1];

        foreach (var boton in botones)
        {
            if (string.Equals(boton, respuesta, StringComparison.OrdinalIgnoreCase))
                return boton;
        }

        return null;
    }

    /// <summary>Selección simple por índice/texto; múltiple por índices separados por comas.</summary>
    internal static IReadOnlyList<string>? ParsearElegir(
        string? linea, IReadOnlyList<string> opciones, bool multiple)
    {
        if (linea is null)
            return null;

        var respuesta = linea.Trim();
        if (respuesta.Length == 0)
            return null;

        if (!multiple)
        {
            var elegido = ParsearPregunta(respuesta, opciones);
            return elegido is null ? null : new[] { elegido };
        }

        var indices = new List<int>();
        foreach (var parte in respuesta.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(parte.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ||
                i < 1 || i > opciones.Count)
                return null;
            if (!indices.Contains(i))
                indices.Add(i);
        }

        return indices.Count == 0 ? null : indices.Order().Select(i => opciones[i - 1]).ToArray();
    }

    /// <summary>Rutas separadas por '|'. Cadena vacía o EOF equivale a cancelar.</summary>
    internal static IReadOnlyList<string>? ParsearRutas(string? linea)
    {
        if (linea is null)
            return null;

        var rutas = linea.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => r.Trim())
            .Where(r => r.Length > 0)
            .ToArray();

        return rutas.Length == 0 ? null : rutas;
    }

    private static string EtiquetaIcono(string icono) => icono switch
    {
        "info" => "INFO",
        "aviso" => "AVISO",
        "error" => "ERROR",
        "pregunta" => "PREGUNTA",
        _ => string.Empty
    };
}
