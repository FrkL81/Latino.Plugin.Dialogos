using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Latino.Core.Runtime;

namespace Latino.Plugin.Dialogos.Backends;

/// <summary>
/// Backend de macOS basado en <c>/usr/bin/osascript</c>. El script se envía por
/// stdin (nunca como argumento de shell) y todas las cadenas se escapan de forma
/// estricta antes de interpolarse en AppleScript. Las rutas se convierten siempre
/// con <c>POSIX path of</c> para devolver rutas Unix, nunca HFS.
/// </summary>
internal sealed class MacOsBackend : IDialogBackend
{
    private const string CancelMarker = "LATINO_DIALOGOS_USER_CANCEL";
    private const string Osascript = "/usr/bin/osascript";

    private readonly DialogConfig _config;

    public MacOsBackend(DialogConfig? config = null)
    {
        _config = config ?? new DialogConfig();
    }

    public string Nombre => "macOS (osascript)";

    public bool Mensaje(string texto, string titulo, string icono) =>
        Ejecutar(ScriptMensaje(texto, titulo, icono, _config.TiempoLimiteMs)) is not null;

    public bool Confirmar(string texto, string titulo, string tipo)
    {
        var res = Ejecutar(ScriptConfirmar(texto, titulo, tipo, _config.TiempoLimiteMs));
        if (res is null)
            return false;

        // El botón por defecto no siempre es el primero: comparamos su texto.
        var esperado = tipo == "aceptar_cancelar" ? "Aceptar" : "Sí";
        return string.Equals(res, esperado, StringComparison.Ordinal);
    }

    public string? Preguntar(string texto, string titulo, IReadOnlyList<string> botones, string icono) =>
        Ejecutar(ScriptPreguntar(texto, titulo, botones, icono, _config.TiempoLimiteMs));

    public string? Pedir(
        string texto, string titulo, string valorDefecto, bool oculto, bool multilinea = false)
    {
        var salida = Ejecutar(ScriptPedir(texto, titulo, valorDefecto, oculto, _config.TiempoLimiteMs));
        if (salida is null)
            return null;

        var lineas = salida.Split('\n');
        return lineas.Length > 1 ? string.Join("\n", lineas.Skip(1)) : string.Empty;
    }

    public IReadOnlyList<string>? Elegir(
        string texto, IReadOnlyList<string> opciones, string titulo, bool multiple)
    {
        var salida = Ejecutar(ScriptElegir(texto, opciones, titulo, multiple));
        return salida is null ? null : LineasComoLista(salida);
    }

    public IReadOnlyList<string>? AbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "")
    {
        var salida = Ejecutar(ScriptAbrirArchivo(titulo, filtros, multiple, rutaInicial));
        return salida is null ? null : LineasComoLista(salida);
    }

    public string? GuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "") =>
        Ejecutar(ScriptGuardarArchivo(titulo, nombreSugerido, filtros, rutaInicial));

    public bool Notificar(string texto, string titulo, string icono) =>
        Ejecutar(ScriptNotificar(texto, titulo, icono)) is not null;

    public bool Texto(string contenido, string titulo) =>
        string.Equals(
            Ejecutar(ScriptTexto(contenido, titulo, _config.TiempoLimiteMs)), "Cerrar",
            StringComparison.Ordinal);

    public ColorRgb? Color(string titulo, string colorInicial)
    {
        var inicial = Hito3Utilidades.DesdeHex(colorInicial);
        var salida = Ejecutar(ScriptColor(titulo, inicial));
        return salida is null ? null : ParsearColorAppleScript(salida);
    }

    public FechaValor? Fecha(string titulo, FechaValor inicial)
    {
        var salida = Ejecutar(ScriptFecha(titulo, inicial, _config.TiempoLimiteMs));
        if (salida is null) return null;
        var lineas = salida.Split('\n');
        return lineas.Length > 1 ? Hito3Utilidades.ParsearFecha(lineas[1]) : null;
    }

    public string? Carpeta(string titulo, string rutaInicial) =>
        Ejecutar(ScriptCarpeta(titulo, rutaInicial));

    /// <summary>
    /// Convierte una cadena C# en una expresión AppleScript segura. Los saltos de
    /// línea se emiten mediante <c>linefeed</c> y el tabulador por <c>ASCII character 9</c>.
    /// </summary>
    internal static string EscaparAppleScript(string valor)
    {
        var segments = (valor ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        return string.Join(" & linefeed & ", segments.Select(EscaparSegmento));
    }

    internal static string ScriptMensaje(
        string texto, string titulo, string icono, int tiempoLimiteMs = 0) =>
        $"set r to display dialog {EscaparAppleScript(texto)} " +
        $"with title {EscaparAppleScript(titulo)} " +
        $"buttons {{\"Aceptar\"}} default button 1 {ClausulaIcono(icono)}{ClausulaTiempo(tiempoLimiteMs)}\n" +
        $"if gave up of r is true then return \"{CancelMarker}\"\n" +
        "return button returned of r";

    internal static string ScriptConfirmar(
        string texto, string titulo, string tipo, int tiempoLimiteMs = 0)
    {
        var botones = tipo == "aceptar_cancelar"
            ? "{\"Aceptar\", \"Cancelar\"}"
            : "{\"Sí\", \"No\"}";

        return $"set r to display dialog {EscaparAppleScript(texto)} " +
               $"with title {EscaparAppleScript(titulo)} " +
               $"buttons {botones} default button 1 with icon note{ClausulaTiempo(tiempoLimiteMs)}\n" +
               $"if gave up of r is true then return \"{CancelMarker}\"\n" +
               "return button returned of r";
    }

    internal static string ScriptPreguntar(
        string texto, string titulo, IReadOnlyList<string> botones, string icono,
        int tiempoLimiteMs = 0)
    {
        // display dialog solo admite hasta tres botones (-50 con cuatro).
        if (botones.Count == 4)
        {
            var lista = string.Join(", ", botones.Select(EscaparAppleScript));
            return $"set r to choose from list {{{lista}}} " +
                   $"with title {EscaparAppleScript(titulo)} " +
                   $"with prompt {EscaparAppleScript(texto)}\n" +
                   $"if r is false then return \"{CancelMarker}\"\n" +
                   "return item 1 of r";
        }

        var botonesScript = string.Join(", ", botones.Select(EscaparAppleScript));
        return $"set r to display dialog {EscaparAppleScript(texto)} " +
               $"with title {EscaparAppleScript(titulo)} " +
               $"buttons {{{botonesScript}}} default button 1 " +
               $"{ClausulaIcono(icono)}{ClausulaTiempo(tiempoLimiteMs)}\n" +
               $"if gave up of r is true then return \"{CancelMarker}\"\n" +
               "return button returned of r";
    }

    internal static string ScriptPedir(
        string texto, string titulo, string valorDefecto, bool oculto, int tiempoLimiteMs = 0)
    {
        var ocultar = oculto ? " with hidden answer" : string.Empty;
        return $"set r to display dialog {EscaparAppleScript(texto)} " +
               $"with title {EscaparAppleScript(titulo)} " +
               $"default answer {EscaparAppleScript(valorDefecto)} " +
               $"buttons {{\"Cancelar\", \"Aceptar\"}} default button 2" +
               $"{ocultar}{ClausulaTiempo(tiempoLimiteMs)}\n" +
               $"if gave up of r is true then return \"{CancelMarker}\"\n" +
               $"if button returned of r is \"Cancelar\" then return \"{CancelMarker}\"\n" +
               "return (button returned of r) & linefeed & (text returned of r)";
    }

    internal static string ScriptElegir(
        string texto, IReadOnlyList<string> opciones, string titulo, bool multiple)
    {
        var lista = string.Join(", ", opciones.Select(EscaparAppleScript));
        var multiples = multiple ? " with multiple selections allowed" : string.Empty;
        return $"set r to choose from list {{{lista}}} " +
               $"with title {EscaparAppleScript(titulo)} " +
               $"with prompt {EscaparAppleScript(texto)}{multiples}\n" +
               $"if r is false then return \"{CancelMarker}\"\n" +
               "set out to \"\"\n" +
               "repeat with x in r\n" +
               "  set out to out & (x as text) & linefeed\n" +
               "end repeat\n" +
               "return out";
    }

    internal static string ScriptAbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "")
    {
        var tipos = TiposAppleScript(filtros);
        var tipoClausula = tipos.Length > 0 ? $" of type {{{tipos}}}" : string.Empty;
        var multiples = multiple ? " with multiple selections allowed" : string.Empty;
        var inicio = ClausulaUbicacion(rutaInicial);
        // choose file no admite "with title"; el título viaja en "with prompt".
        return $"set r to choose file{tipoClausula}{multiples}{inicio} " +
               $"with prompt {EscaparAppleScript(titulo)}\n" +
               $"if r is false then return \"{CancelMarker}\"\n" +
               "if class of r is not list then set r to {r}\n" +
               "set out to \"\"\n" +
               "repeat with f in r\n" +
               "  set out to out & (POSIX path of f) & linefeed\n" +
               "end repeat\n" +
               "return out";
    }

    internal static string ScriptGuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "")
    {
        var defecto = nombreSugerido.Length > 0
            ? $" default name {EscaparAppleScript(nombreSugerido)}"
            : string.Empty;
        var inicio = ClausulaUbicacion(rutaInicial);
        return $"set r to choose file name{inicio} with prompt {EscaparAppleScript(titulo)}{defecto}\n" +
               $"if r is false then return \"{CancelMarker}\"\n" +
               "return POSIX path of r";
    }

    internal static string ScriptCarpeta(string titulo, string rutaInicial)
    {
        var inicio = rutaInicial.Length > 0
            ? $" default location (POSIX file {EscaparAppleScript(rutaInicial)} as alias)"
            : string.Empty;
        return $"set r to choose folder with prompt {EscaparAppleScript(titulo)}{inicio}\n" +
               $"if r is false then return \"{CancelMarker}\"\n" +
               "return POSIX path of r";
    }

    internal static string ScriptNotificar(string texto, string titulo, string icono)
    {
        var nota = icono switch
        {
            "aviso" => " with subtitle \"Aviso\"",
            "error" => " with subtitle \"Error\"",
            "ninguno" => string.Empty,
            _ => string.Empty
        };
        return $"display notification {EscaparAppleScript(texto)} " +
               $"with title {EscaparAppleScript(titulo)}{nota}";
    }

    internal static string ScriptTexto(string contenido, string titulo, int tiempoLimiteMs = 0) =>
        $"set r to display dialog {EscaparAppleScript(contenido)} " +
        $"with title {EscaparAppleScript(titulo)} " +
        $"buttons {{\"Cerrar\"}} default button 1{ClausulaTiempo(tiempoLimiteMs)}\n" +
        $"if gave up of r is true then return \"{CancelMarker}\"\n" +
        "return button returned of r";

    internal static string ScriptColor(string titulo, ColorRgb inicial) =>
        $"set c to choose color default color {{{inicial.R * 257}, {inicial.G * 257}, {inicial.B * 257}}}\n" +
        "return (item 1 of c as text) & \",\" & (item 2 of c as text) & \",\" & (item 3 of c as text)";

    internal static string ScriptFecha(string titulo, FechaValor inicial, int tiempoLimiteMs = 0) =>
        $"set r to display dialog {EscaparAppleScript(titulo)} " +
        $"default answer {EscaparAppleScript(inicial.Texto)} " +
        $"buttons {{\"Cancelar\", \"Aceptar\"}} default button 2{ClausulaTiempo(tiempoLimiteMs)}\n" +
        $"if gave up of r is true then return \"{CancelMarker}\"\n" +
        $"if button returned of r is \"Cancelar\" then return \"{CancelMarker}\"\n" +
        "return (button returned of r) & linefeed & (text returned of r)";

    /// <summary>AppleScript devuelve componentes de 16 bits; se reducen a 0..255.</summary>
    internal static ColorRgb? ParsearColorAppleScript(string salida)
    {
        var partes = (salida ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length != 3) return null;
        var componentes = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(partes[i].Trim(), out var valor) || valor < 0 || valor > 65535)
                return null;
            componentes[i] = valor / 257;
        }
        return new ColorRgb(componentes[0], componentes[1], componentes[2]);
    }

    private static string ClausulaUbicacion(string rutaInicial) => rutaInicial.Length == 0
        ? string.Empty
        : $" default location (POSIX file {EscaparAppleScript(rutaInicial)} as alias)";

    private static string ClausulaTiempo(int tiempoLimiteMs) =>
        tiempoLimiteMs > 0
            ? $" giving up after {Math.Max(1, (int)Math.Ceiling(tiempoLimiteMs / 1000.0))}"
            : string.Empty;

    private static string TiposAppleScript(IReadOnlyList<string>? filtros)
    {
        if (filtros is null || filtros.Count == 0)
            return string.Empty;

        return string.Join(", ", filtros
            .Select(p => p.Trim().TrimStart('*', '.'))
            .Where(p => p.Length > 0)
            .Select(p => $"\"{p.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""));
    }

    private static string ClausulaIcono(string icono) => icono switch
    {
        "info" => "with icon note",
        "aviso" => "with icon caution",
        "error" => "with icon stop",
        "pregunta" => "with icon question",
        _ => "without icon"
    };

    private static IReadOnlyList<string> LineasComoLista(string salida) =>
        salida.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Length > 0)
            .ToArray();

    private static string? Ejecutar(string script)
    {
        if (!File.Exists(Osascript))
            throw ErroresSistema.SinHerramienta("osascript");

        var psi = new ProcessStartInfo(Osascript)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("-");

        try
        {
            using var proceso = Process.Start(psi)
                ?? throw new RuntimeError(null!, "No se pudo iniciar osascript.");

            proceso.StandardInput.Write(script);
            proceso.StandardInput.Close();

            // Leer ambos flujos en paralelo evita el deadlock por buffer de stderr.
            var tareaSalida = proceso.StandardOutput.ReadToEndAsync();
            var tareaError = proceso.StandardError.ReadToEndAsync();
            Task.WaitAll(tareaSalida, tareaError);
            proceso.WaitForExit();
            var salida = tareaSalida.Result;
            var error = tareaError.Result;

            if (proceso.ExitCode == -128 ||
                error.Contains("User canceled", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("-128", StringComparison.Ordinal) ||
                salida.Contains(CancelMarker, StringComparison.Ordinal))
                return null;

            if (proceso.ExitCode != 0)
                throw new RuntimeError(null!, $"osascript informó: {error.Trim()}");

            return salida.Replace("\r\n", "\n").TrimEnd('\n', '\r');
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver("Error al ejecutar los diálogos de macOS", ex);
        }
    }

    private static string EscaparSegmento(string segmento)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in segmento)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\t': sb.Append("\" & (ASCII character 9) & \""); break;
                case '\r': break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
