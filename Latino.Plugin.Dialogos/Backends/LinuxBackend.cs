using System.Diagnostics;
using System.Threading.Tasks;
using Latino.Core.Runtime;

namespace Latino.Plugin.Dialogos.Backends;

internal enum HerramientaLinux
{
    Zenity,
    Kdialog,
    Yad
}

/// <summary>
/// Backend de Linux sobre zenity / kdialog / yad. Todos los argumentos se pasan
/// mediante <see cref="ProcessStartInfo.ArgumentList"/>: nunca se concatenan cadenas
/// al shell, de modo que un texto con ';', '$()' o comillas no puede inyectar comandos.
/// </summary>
internal sealed class LinuxBackend : IDialogBackend
{
    private static readonly string[] Nombres = ["zenity", "kdialog", "yad"];

    private readonly HerramientaLinux _herramienta;
    private readonly DialogConfig _config;

    public LinuxBackend(HerramientaLinux herramienta, DialogConfig? config = null)
    {
        _herramienta = herramienta;
        _config = config ?? new DialogConfig();
    }

    public string Nombre => $"Linux ({_herramienta.ToString().ToLowerInvariant()})";

    internal static HerramientaLinux? DetectarHerramienta(IEnumerable<string>? directorios = null)
    {
        var dirs = (directorios ?? DirectoriosBusqueda()).ToList();
        foreach (var nombre in Nombres)
        {
            if (dirs.Any(dir => File.Exists(Path.Combine(dir, nombre))))
                return nombre switch
                {
                    "zenity" => HerramientaLinux.Zenity,
                    "kdialog" => HerramientaLinux.Kdialog,
                    _ => HerramientaLinux.Yad
                };
        }
        return null;
    }

    private static IEnumerable<string> DirectoriosBusqueda()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            yield return dir;

        yield return "/usr/bin";
        yield return "/bin";
        yield return "/usr/local/bin";
    }

    /// <summary>zenity/yad interpretan el texto con Pango: desactivamos el markup.</summary>
    private static IReadOnlyList<string> Comunes(
        HerramientaLinux herramienta, IReadOnlyList<string> args) =>
        herramienta is HerramientaLinux.Zenity or HerramientaLinux.Yad
            ? new[] { "--no-markup" }.Concat(args).ToArray()
            : args;

    internal static IReadOnlyList<string> ConstruirMensaje(
        HerramientaLinux herramienta, string texto, string titulo, string icono)
    {
        var iconoNombre = NombreIcono(icono);
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--info", $"--title={titulo}", $"--text={texto}",
                iconoNombre.Length == 0 ? null : $"--icon-name={iconoNombre}"),
            HerramientaLinux.Yad => Args("--info", $"--title={titulo}", $"--text={texto}",
                iconoNombre.Length == 0 ? null : $"--image={iconoNombre}"),
            _ => Args("--title", titulo, "--msgbox", texto)
        });
    }

    internal static IReadOnlyList<string> ConstruirConfirmar(
        HerramientaLinux herramienta, string texto, string titulo, string tipo)
    {
        var aceptarCancelar = tipo == "aceptar_cancelar";
        var aceptar = aceptarCancelar ? "Aceptar" : "Sí";
        var cancelar = aceptarCancelar ? "Cancelar" : "No";

        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--question", $"--title={titulo}", $"--text={texto}",
                $"--ok-label={aceptar}", $"--cancel-label={cancelar}", "--icon-name=dialog-question"),
            HerramientaLinux.Yad => Args("--question", $"--title={titulo}", $"--text={texto}",
                $"--button={aceptar}:0", $"--button={cancelar}:1"),
            _ => Args("--title", titulo, "--yesno", texto)
        });
    }

    internal static IReadOnlyList<string> ConstruirPreguntar(
        HerramientaLinux herramienta, string texto, string titulo, IReadOnlyList<string> botones)
    {
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--list", "--column=Opción", "--hide-header",
                $"--title={titulo}", $"--text={texto}", "--ok-label=Aceptar",
                "--cancel-label=Cancelar").Concat(botones).ToArray(),
            HerramientaLinux.Yad => Args("--list", "--column=Opción", "--no-headers",
                $"--title={titulo}", $"--text={texto}", "--print-column=1", "--separator=",
                "--button=Cancelar:1").Concat(botones).ToArray(),
            _ => Args("--title", titulo, "--menu", texto).Concat(botones).ToArray()
        });
    }

    internal static IReadOnlyList<string> ConstruirPedir(
        HerramientaLinux herramienta, string texto, string titulo, string valorDefecto, bool oculto)
    {
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => oculto
                ? Args("--password", $"--title={titulo}", $"--text={texto}")
                : Args("--entry", $"--title={titulo}", $"--text={texto}", $"--entry-text={valorDefecto}"),
            HerramientaLinux.Yad => oculto
                ? Args("--entry", "--hide-text", $"--title={titulo}", $"--text={texto}")
                : Args("--entry", $"--title={titulo}", $"--text={texto}", $"--entry-text={valorDefecto}"),
            _ => oculto
                ? Args("--title", titulo, "--password", texto)
                : Args("--title", titulo, "--inputbox", texto, valorDefecto)
        });
    }

    internal static IReadOnlyList<string> ConstruirElegir(
        HerramientaLinux herramienta, string texto, string titulo,
        IReadOnlyList<string> opciones, bool multiple)
    {
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => ConstruirElegirZenity(texto, titulo, opciones, multiple),
            HerramientaLinux.Kdialog => ConstruirElegirKdialog(texto, titulo, opciones, multiple),
            _ => Args("--list", "--column=Opción", "--no-headers",
                "--print-column=1", "--separator=",
                $"--title={titulo}", $"--text={texto}",
                multiple ? "--multiple" : null).Concat(opciones).ToArray()
        });
    }

    internal static IReadOnlyList<string> ConstruirAbrirArchivo(
        HerramientaLinux herramienta, string titulo, IReadOnlyList<string>? filtros,
        bool multiple, string rutaInicial = "")
    {
        var filtro = FiltroUnico(filtros);
        var inicio = rutaInicial.Length == 0 ? null : $"--filename={rutaInicial.TrimEnd('/')}/";
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--file-selection", $"--title={titulo}",
                multiple ? "--multiple" : null, inicio,
                filtro is null ? null : $"--file-filter={filtro}"),
            HerramientaLinux.Kdialog => multiple
                ? Args("--title", titulo, "--getopenfilename", rutaInicial,
                    filtro ?? string.Empty, "--multiple", "--separate-output")
                : Args("--title", titulo, "--getopenfilename", rutaInicial, filtro ?? string.Empty),
            _ => Args("--file-selection", $"--title={titulo}",
                multiple ? "--multiple" : null, inicio,
                filtro is null ? null : $"--file-filter={filtro}")
        });
    }

    internal static IReadOnlyList<string> ConstruirGuardarArchivo(
        HerramientaLinux herramienta, string titulo, string nombreSugerido,
        IReadOnlyList<string>? filtros, string rutaInicial = "")
    {
        var filtro = FiltroUnico(filtros);
        var sugerencia = Combine(rutaInicial, nombreSugerido);
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--file-selection", "--save", "--confirm-overwrite",
                $"--title={titulo}",
                sugerencia.Length == 0 ? null : $"--filename={sugerencia}",
                filtro is null ? null : $"--file-filter={filtro}"),
            HerramientaLinux.Kdialog => Args("--title", titulo, "--getsavefilename",
                sugerencia, filtro ?? string.Empty),
            _ => Args("--file-selection", "--save", "--confirm-overwrite",
                $"--title={titulo}",
                sugerencia.Length == 0 ? null : $"--filename={sugerencia}")
        });
    }

    private static string Combine(string directorio, string nombre) =>
        directorio.Length == 0 ? nombre
        : nombre.Length == 0 ? directorio.TrimEnd('/') + "/"
        : directorio.TrimEnd('/') + "/" + nombre.TrimStart('/');

    internal static IReadOnlyList<string> ConstruirCarpeta(
        HerramientaLinux herramienta, string titulo, string rutaInicial)
    {
        return Comunes(herramienta, herramienta switch
        {
            HerramientaLinux.Zenity => Args("--file-selection", "--directory", $"--title={titulo}",
                rutaInicial.Length == 0 ? null : $"--filename={rutaInicial}"),
            HerramientaLinux.Kdialog => Args("--title", titulo, "--getexistingdirectory", rutaInicial),
            _ => Args("--file-selection", "--directory", $"--title={titulo}",
                rutaInicial.Length == 0 ? null : $"--filename={rutaInicial}")
        });
    }

    /// <summary>Argumento de tiempo límite para zenity/yad (en segundos).</summary>
    internal static string? ConstruirTimeout(HerramientaLinux herramienta, int tiempoLimiteMs) =>
        tiempoLimiteMs > 0 && herramienta is HerramientaLinux.Zenity or HerramientaLinux.Yad
            ? $"--timeout={Math.Max(1, (int)Math.Ceiling(tiempoLimiteMs / 1000.0))}"
            : null;

    /// <summary>zenity y yad devuelven varias rutas separadas por '|'.</summary>
    internal static IReadOnlyList<string>? ParsearRutas(string salida)
    {
        var rutas = salida.Replace("\r\n", "\n")
            .Split('|', '\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => r.Trim())
            .Where(r => r.Length > 0)
            .ToArray();
        return rutas.Length == 0 ? null : rutas;
    }

    public bool Mensaje(string texto, string titulo, string icono) =>
        Ejecutar(ConstruirMensaje(_herramienta, texto, titulo, icono)).Codigo == 0;

    public bool Confirmar(string texto, string titulo, string tipo) =>
        Ejecutar(ConstruirConfirmar(_herramienta, texto, titulo, tipo)).Codigo == 0;

    public string? Preguntar(string texto, string titulo, IReadOnlyList<string> botones, string icono)
    {
        var resultado = Ejecutar(ConstruirPreguntar(_herramienta, texto, titulo, botones));
        if (resultado.Codigo != 0) return null;
        var valor = resultado.Salida.TrimEnd('\r', '\n');
        return valor.Length == 0 ? null : valor;
    }

    public string? Pedir(
        string texto, string titulo, string valorDefecto, bool oculto, bool multilinea = false)
    {
        if (!multilinea)
        {
            var resultado = Ejecutar(ConstruirPedir(_herramienta, texto, titulo, valorDefecto, oculto));
            return resultado.Codigo != 0 ? null : resultado.Salida.TrimEnd('\r', '\n');
        }

        var resultadoMulti = Ejecutar(ConstruirPedirMultilinea(_herramienta, texto, titulo, valorDefecto),
            valorDefecto);
        return resultadoMulti.Codigo != 0 ? null : resultadoMulti.Salida.TrimEnd('\r', '\n');
    }

    public IReadOnlyList<string>? Elegir(
        string texto, IReadOnlyList<string> opciones, string titulo, bool multiple)
    {
        var resultado = Ejecutar(ConstruirElegir(_herramienta, texto, titulo, opciones, multiple));
        if (resultado.Codigo != 0) return null;
        var salida = resultado.Salida.TrimEnd('\r', '\n');
        if (salida.Length == 0) return null;

        var valores = salida.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .ToArray();

        // En --checklist/--radiolist zenity devuelve las etiquetas; los prefijos
        // TRUE/FALSE se descartan por si la herramienta los ecoa.
        return valores.Select(v =>
        {
            var partes = v.Split('\t');
            return partes.Length > 1 ? partes[^1] : v;
        }).ToArray();
    }

    public IReadOnlyList<string>? AbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "")
    {
        var resultado = Ejecutar(ConstruirAbrirArchivo(_herramienta, titulo, filtros, multiple, rutaInicial));
        return resultado.Codigo != 0 ? null : ParsearRutas(resultado.Salida);
    }

    public string? GuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "")
    {
        var resultado = Ejecutar(ConstruirGuardarArchivo(
            _herramienta, titulo, nombreSugerido, filtros, rutaInicial));
        return resultado.Codigo != 0 ? null : resultado.Salida.TrimEnd('\r', '\n');
    }

    public string? Carpeta(string titulo, string rutaInicial)
    {
        var resultado = Ejecutar(ConstruirCarpeta(_herramienta, titulo, rutaInicial));
        return resultado.Codigo != 0 ? null : resultado.Salida.TrimEnd('\r', '\n');
    }

    internal static bool NotifySendDisponible(IEnumerable<string>? directorios = null)
    {
        var dirs = (directorios ?? DirectoriosBusqueda()).ToList();
        return dirs.Any(dir => File.Exists(Path.Combine(dir, "notify-send")));
    }

    internal static IReadOnlyList<string> ConstruirPedirMultilinea(
        HerramientaLinux herramienta, string texto, string titulo, string valorDefecto)
    {
        return herramienta switch
        {
            HerramientaLinux.Kdialog => Args("--title", titulo, "--textinputbox", texto, valorDefecto),
            _ => Args("--text-info", "--editable", $"--title={titulo}",
                "--width=600", "--height=400")
        };
    }

    internal static IReadOnlyList<string> ConstruirNotificar(
        HerramientaLinux herramienta, string texto, string titulo, string icono,
        bool notifySend, out string nombreHerramienta)
    {
        if (notifySend)
        {
            nombreHerramienta = "notify-send";
            var iconoNombre = NombreIcono(icono);
            return Args(iconoNombre.Length == 0 ? null : $"--icon={iconoNombre}", titulo, texto);
        }

        nombreHerramienta = Nombres[(int)herramienta];
        return herramienta switch
        {
            HerramientaLinux.Kdialog => Args("--passivepopup", texto, "5"),
            _ => Args("--notification", $"--text={titulo}: {texto}")
        };
    }

    internal static IReadOnlyList<string> ConstruirTexto(
        HerramientaLinux herramienta, string titulo, string? rutaTemporal = null)
    {
        if (herramienta == HerramientaLinux.Kdialog)
            return Args("--textbox", rutaTemporal ?? string.Empty, "600", "400");

        return Args("--text-info", $"--title={titulo}", "--width=600", "--height=400");
    }

    internal static IReadOnlyList<string> ConstruirColor(
        HerramientaLinux herramienta, string colorInicial) => herramienta switch
        {
            HerramientaLinux.Kdialog => Args("--getcolor", "--default", colorInicial),
            HerramientaLinux.Yad => Args("--color", $"--init-color={colorInicial}"),
            _ => Args("--color-selection", $"--color={colorInicial}")
        };

    internal static IReadOnlyList<string> ConstruirFecha(
        HerramientaLinux herramienta, string titulo, FechaValor inicial) => herramienta switch
        {
            HerramientaLinux.Kdialog => Args("--title", titulo, "--calendar", inicial.Texto),
            HerramientaLinux.Yad => Args("--calendar", $"--title={titulo}",
                $"--day={inicial.Dia}", $"--month={inicial.Mes}", $"--year={inicial.Anio}",
                "--date-format=%Y-%m-%d"),
            _ => Args("--calendar", $"--title={titulo}",
                $"--day={inicial.Dia}", $"--month={inicial.Mes}", $"--year={inicial.Anio}",
                "--date-format=%Y-%m-%d")
        };

    public bool Notificar(string texto, string titulo, string icono)
    {
        var args = ConstruirNotificar(
            _herramienta, texto, titulo, icono, NotifySendDisponible(), out var nombre);
        var resultado = Ejecutar(args, herramienta: nombre, anadirTimeout: false);
        return resultado.Codigo == 0;
    }

    public bool Texto(string contenido, string titulo)
    {
        var temporal = string.Empty;
        try
        {
            if (_herramienta == HerramientaLinux.Kdialog)
            {
                temporal = Path.Combine(Path.GetTempPath(),
                    $"latino_texto_{Guid.NewGuid():N}.txt");
                File.WriteAllText(temporal, contenido, System.Text.Encoding.UTF8);
            }
            var resultado = Ejecutar(ConstruirTexto(_herramienta, titulo, temporal), contenido);
            return resultado.Codigo == 0;
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver("Error al mostrar el visor de texto de Linux", ex);
        }
        finally
        {
            if (temporal.Length > 0 && File.Exists(temporal))
            {
                try { File.Delete(temporal); }
                catch (IOException) { }
            }
        }
    }

    public ColorRgb? Color(string titulo, string colorInicial)
    {
        var resultado = Ejecutar(ConstruirColor(_herramienta, colorInicial));
        return resultado.Codigo == 0
            ? Hito3Utilidades.ParsearSalidaGtk(resultado.Salida)
            : null;
    }

    public FechaValor? Fecha(string titulo, FechaValor inicial)
    {
        var resultado = Ejecutar(ConstruirFecha(_herramienta, titulo, inicial));
        return resultado.Codigo == 0
            ? Hito3Utilidades.ParsearFecha(resultado.Salida)
            : null;
    }

    private static IReadOnlyList<string> ConstruirElegirZenity(
        string texto, string titulo, IReadOnlyList<string> opciones, bool multiple)
    {
        var args = new List<string>
        {
            multiple ? "--checklist" : "--radiolist",
            "--column=Selección", "--column=Opción",
            $"--title={titulo}", $"--text={texto}",
            "--separator=\\n"
        };
        for (var i = 0; i < opciones.Count; i++)
        {
            args.Add(i == 0 ? "TRUE" : "FALSE");
            args.Add(opciones[i]);
        }
        return args;
    }

    private static IReadOnlyList<string> ConstruirElegirKdialog(
        string texto, string titulo, IReadOnlyList<string> opciones, bool multiple)
    {
        if (!multiple)
            return Args("--title", titulo, "--menu", texto).Concat(opciones).ToArray();

        var args = new List<string>
        {
            "--title", titulo, "--checklist", texto,
            opciones.Count.ToString(), "--separate-output"
        };
        for (var i = 0; i < opciones.Count; i++)
        {
            args.Add(opciones[i]);
            args.Add(opciones[i]);
            args.Add(i == 0 ? "on" : "off");
        }
        return args;
    }

    private static string? FiltroUnico(IReadOnlyList<string>? filtros)
    {
        if (filtros is null || filtros.Count == 0) return null;
        return string.Join(" ", filtros.Select(f => f.StartsWith('*') ? f : $"*{f}"));
    }

    private (int Codigo, string Salida) Ejecutar(
        IReadOnlyList<string> argumentos, string? entrada = null, string? herramienta = null,
        bool anadirTimeout = true)
    {
        var nombre = herramienta ?? Nombres[(int)_herramienta];
        var psi = new ProcessStartInfo(nombre)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = entrada is not null
        };

        var timeout = anadirTimeout ? ConstruirTimeout(_herramienta, _config.TiempoLimiteMs) : null;
        if (timeout is not null)
            psi.ArgumentList.Add(timeout);
        foreach (var argumento in argumentos)
            psi.ArgumentList.Add(argumento);

        if (_config.Tema is DialogConfig.TemaOscuro or DialogConfig.TemaClaro)
        {
            if (_herramienta is HerramientaLinux.Zenity or HerramientaLinux.Yad)
                psi.Environment["GTK_THEME"] = _config.Tema == DialogConfig.TemaOscuro
                    ? "Adwaita:dark"
                    : "Adwaita:light";
        }

        try
        {
            using var proceso = Process.Start(psi)
                ?? throw ErroresSistema.SinHerramienta(nombre);

            if (entrada is not null)
            {
                proceso.StandardInput.Write(entrada);
                proceso.StandardInput.Close();
            }

            // Ambos flujos se drenan en paralelo: leer stderr después de agotar
            // stdout puede bloquear si el proceso llena el buffer de stderr.
            var tareaSalida = proceso.StandardOutput.ReadToEndAsync();
            var tareaError = proceso.StandardError.ReadToEndAsync();
            Task.WaitAll(tareaSalida, tareaError);
            proceso.WaitForExit();
            var salida = tareaSalida.Result;
            var error = tareaError.Result;

            if (proceso.ExitCode > 1 && error.Length > 0)
                throw new RuntimeError(null!, $"{nombre} informó: {error.Trim()}");

            return (proceso.ExitCode, salida);
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver(
                $"No se pudo ejecutar la herramienta gráfica '{nombre}'", ex);
        }
    }

    private static string NombreIcono(string icono) => icono switch
    {
        "info" => "dialog-information",
        "aviso" => "dialog-warning",
        "error" => "dialog-error",
        "pregunta" => "dialog-question",
        _ => string.Empty
    };

    private static string[] Args(params string?[] valores) =>
        valores.Where(v => v is not null).Select(v => v!).ToArray();
}
