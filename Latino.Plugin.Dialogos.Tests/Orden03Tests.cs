using System.Diagnostics;
using System.Threading;
using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

public class Orden03Tests
{
    private static Dictionary<LatinoObject, LatinoObject> Opciones(params (string Clave, LatinoObject Valor)[] pares)
    {
        var diccionario = TestHelpers.NuevoDiccionario();
        foreach (var (clave, valor) in pares)
            diccionario[new LatinoString(clave)] = valor;
        return diccionario;
    }

    // ---------- FASE C: tiempo_limite ----------

    [Fact]
    public void Configurar_TiempoLimiteNegativo_LanzaRuntimeError()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        var ex = Assert.Throws<RuntimeError>(() => DialogosPlugin.Configurar(interp,
            TestHelpers.Args(new LatinoDictionary(Opciones(
                ("tiempo_limite", new LatinoNumber(-1)))))));

        Assert.Contains("tiempo_limite", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Configurar_TiempoLimiteNoNumerico_LanzaRuntimeError()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        Assert.Throws<RuntimeError>(() => DialogosPlugin.Configurar(interp,
            TestHelpers.Args(new LatinoDictionary(Opciones(
                ("tiempo_limite", new LatinoString("400")))))));
    }

    [Fact]
    public void Configurar_TiempoLimiteDecimal_SeRedondeaYSeDevuelve()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        var resultado = (LatinoDictionary)DialogosPlugin.Configurar(interp,
            TestHelpers.Args(new LatinoDictionary(Opciones(
                ("tiempo_limite", new LatinoNumber(250.5))))));

        Assert.Equal(251, ((LatinoNumber)resultado.Pairs[new LatinoString("tiempo_limite")]).Value);
        Assert.Equal(251, DialogosPlugin.ConfiguracionActual.TiempoLimiteMs);
    }

    [Fact]
    public void Configurar_ConsultaSinArgumentos_IncluyeTiempoLimiteCero()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        var resultado = (LatinoDictionary)DialogosPlugin.Configurar(interp, []);

        Assert.Equal(0, ((LatinoNumber)resultado.Pairs[new LatinoString("tiempo_limite")]).Value);
    }

    private sealed class LectorBloqueante : TextReader
    {
        public override string? ReadLine()
        {
            Thread.Sleep(3000);
            return null;
        }
    }

    [Fact]
    public void Consola_TiempoLimiteAgotado_CancelaSinColgar()
    {
        DialogosPlugin.ReiniciarParaTests();
        var interp = new Interpreter
        {
            Out = new StringWriter(),
            In = new LectorBloqueante()
        };
        DialogosPlugin.Configurar(interp,
            TestHelpers.Args(new LatinoDictionary(Opciones(
                ("forzar_consola", new LatinoBoolean(true)),
                ("tiempo_limite", new LatinoNumber(50))))));

        var cronometro = Stopwatch.StartNew();
        var resultado = DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("Nombre")));
        cronometro.Stop();

        Assert.IsType<LatinoNull>(resultado);
        Assert.True(cronometro.Elapsed.TotalSeconds < 2,
            $"La lectura tardó {cronometro.Elapsed.TotalSeconds:F2}s a pesar del límite de 50ms");
        DialogosPlugin.ReiniciarParaTests();
    }

    // ---------- FASE C: diagnostico() ----------

    [Fact]
    public void Diagnostico_EnModoConsola_DevuelveLasOnceClaves()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        var resultado = (LatinoDictionary)DialogosPlugin.Diagnostico(interp, []);

        var claves = new[]
        {
            "backend", "sistema_operativo", "tema_configurado", "tema_oscuro_detectado",
            "forzar_consola", "fallback_consola", "tiempo_limite", "sesion_interactiva",
            "dpi_sistema", "clase_win32_registrada", "ultimo_error"
        };
        Assert.Equal(11, resultado.Pairs.Count);
        foreach (var clave in claves)
            Assert.True(resultado.Pairs.ContainsKey(new LatinoString(clave)), $"Falta '{clave}'");

        Assert.Equal("consola", ((LatinoString)resultado.Pairs[new LatinoString("backend")]).Value);
        Assert.True(((LatinoBoolean)resultado.Pairs[new LatinoString("forzar_consola")]).Value);
        Assert.True(((LatinoBoolean)resultado.Pairs[new LatinoString("fallback_consola")]).Value);
        Assert.Equal(string.Empty, ((LatinoString)resultado.Pairs[new LatinoString("ultimo_error")]).Value);
        Assert.IsType<LatinoNumber>(resultado.Pairs[new LatinoString("dpi_sistema")]);
    }

    [Fact]
    public void Diagnostico_ConArgumentos_LanzaRuntimeError()
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, _) = TestHelpers.CrearInterprete();

        Assert.Throws<RuntimeError>(() => DialogosPlugin.Diagnostico(interp,
            TestHelpers.Args(new LatinoString("extra"))));
    }

    // ---------- FASE B: macOS ----------

    [Fact]
    public void Mac_Confirmar_DevuelveTextoDelBotonYGaveUp()
    {
        var siNo = MacOsBackend.ScriptConfirmar("T", "X", "si_no");
        Assert.Contains("with title \"X\"", siNo, StringComparison.Ordinal);
        Assert.Contains("return button returned of r", siNo, StringComparison.Ordinal);
        Assert.Contains("gave up of r", siNo, StringComparison.Ordinal);

        var conTiempo = MacOsBackend.ScriptConfirmar("T", "X", "aceptar_cancelar", 500);
        Assert.Contains("giving up after 1", conTiempo, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac_PreguntarCuatroBotones_UsaChooseFromList()
    {
        var script = MacOsBackend.ScriptPreguntar(
            "T", "Titulo", ["Uno", "Dos", "Tres", "Cuatro"], "info");

        Assert.Contains("choose from list", script, StringComparison.Ordinal);
        Assert.Contains("with title \"Titulo\"", script, StringComparison.Ordinal);
        Assert.Contains("with prompt \"T\"", script, StringComparison.Ordinal);
        Assert.Contains("return item 1 of r", script, StringComparison.Ordinal);
        Assert.DoesNotContain("display dialog", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac_ElegirYAbrirArchivo_RespetanElTitulo()
    {
        var elegir = MacOsBackend.ScriptElegir("Texto", ["A", "B"], "MiTitulo", false);
        Assert.Contains("with title \"MiTitulo\"", elegir, StringComparison.Ordinal);
        Assert.Contains("with prompt \"Texto\"", elegir, StringComparison.Ordinal);

        var abrir = MacOsBackend.ScriptAbrirArchivo("Abrir aqui", null, false);
        Assert.Contains("with prompt \"Abrir aqui\"", abrir, StringComparison.Ordinal);
    }

    // ---------- FASE B: Linux ----------

    [Fact]
    public void Linux_ElegirMultipleZenity_UsaSeparadorLinea()
    {
        var args = LinuxBackend.ConstruirElegir(
            HerramientaLinux.Zenity, "T", "X", ["A", "B"], true);

        Assert.Contains("--checklist", args);
        Assert.Contains("--separator=\\n", args);
        Assert.Contains("--no-markup", args);
    }

    [Fact]
    public void Linux_ElegirMultipleKdialog_UsaSeparateOutput()
    {
        var args = LinuxBackend.ConstruirElegir(
            HerramientaLinux.Kdialog, "T", "X", ["A", "B"], true);

        Assert.Contains("--checklist", args);
        Assert.Contains("--separate-output", args);
    }

    [Fact]
    public void Linux_AbrirVariosKdialog_UsaGetOpenFileNameMultiple()
    {
        var args = LinuxBackend.ConstruirAbrirArchivo(
            HerramientaLinux.Kdialog, "T", ["*.lat"], true);

        Assert.Contains("--getopenfilename", args);
        Assert.Contains("--multiple", args);
        Assert.Contains("--separate-output", args);
        Assert.DoesNotContain("--openfiles", args);
    }

    [Fact]
    public void Linux_GuardarKdialog_NombreSugeridoAntesDelFiltro()
    {
        var args = LinuxBackend.ConstruirGuardarArchivo(
            HerramientaLinux.Kdialog, "T", "salida.txt", ["*.txt"]);

        Assert.Equal(new[] { "--title", "T", "--getsavefilename", "salida.txt", "*.txt" }, args);
    }

    [Fact]
    public void Linux_PreguntarYad_ImprimePrimeraColumna()
    {
        var args = LinuxBackend.ConstruirPreguntar(
            HerramientaLinux.Yad, "T", "X", ["Uno", "Dos"]);

        Assert.Contains("--print-column=1", args);
        Assert.Contains("--separator=", args);
        Assert.Equal(new[] { "Uno", "Dos" }, args.TakeLast(2));
    }

    [Fact]
    public void Linux_Timeout_SoloEnZenityYad()
    {
        Assert.Equal("--timeout=1", LinuxBackend.ConstruirTimeout(HerramientaLinux.Zenity, 400));
        Assert.Equal("--timeout=2", LinuxBackend.ConstruirTimeout(HerramientaLinux.Yad, 1500));
        Assert.Null(LinuxBackend.ConstruirTimeout(HerramientaLinux.Kdialog, 400));
        Assert.Null(LinuxBackend.ConstruirTimeout(HerramientaLinux.Zenity, 0));
    }

    // ---------- FASE D: humo GUI autocerrado ----------

    [Fact]
    public void HumoGUI_ConTiempoLimite_TerminaSinExcepcion()
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("LATINO_DIALOGOS_GUI_TESTS") != "1")
            return;

        DialogosPlugin.ReiniciarParaTests();
        var (interp, _) = TestHelpers.CrearInterprete();
        DialogosPlugin.Configurar(interp,
            TestHelpers.Args(new LatinoDictionary(Opciones(
                ("forzar_consola", new LatinoBoolean(false)),
                ("tiempo_limite", new LatinoNumber(400))))));

        var cronometro = Stopwatch.StartNew();
        try
        {
            var ex1 = Record.Exception(() => DialogosPlugin.Mensaje(interp,
                TestHelpers.Args(new LatinoString("Humo GUI"),
                    new LatinoString("Test"), new LatinoString("info"))));
            Assert.Null(ex1);

            var ex2 = Record.Exception(() => DialogosPlugin.Pedir(interp,
                TestHelpers.Args(new LatinoString("Humo"),
                    new LatinoString("Test"), new LatinoString("x"))));
            Assert.Null(ex2);

            // Hito 3: visor de texto y date picker, ambos autocerrados.
            var ex3 = Record.Exception(() => DialogosPlugin.Texto(interp,
                TestHelpers.Args(new LatinoString("Humo texto"), new LatinoString("Test"))));
            Assert.Null(ex3);

            var ex4 = Record.Exception(() => DialogosPlugin.Fecha(interp,
                TestHelpers.Args(new LatinoString("Humo fecha"), new LatinoString("2026-12-21"))));
            Assert.Null(ex4);
        }
        finally
        {
            DialogosPlugin.ReiniciarParaTests();
        }

        cronometro.Stop();
        Assert.True(cronometro.Elapsed.TotalSeconds < 5,
            $"El humo GUI tardó {cronometro.Elapsed.TotalSeconds:F2}s");
    }
}
