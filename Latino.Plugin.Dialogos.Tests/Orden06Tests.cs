using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>Regresiones del Hito 3: validación, conversiones, layouts y scripts.</summary>
public class Orden06Tests
{
    private static (Interpreter Interp, StringWriter Salida) Consola(string entrada = "")
    {
        TestHelpers.ReiniciarEnModoConsola();
        var (interp, salida) = TestHelpers.CrearInterprete(entrada);
        var opciones = TestHelpers.NuevoDiccionario();
        opciones[new LatinoString("forzar_consola")] = new LatinoBoolean(true);
        DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoDictionary(opciones)));
        return (interp, salida);
    }

    // ------------------------------------------------------------- validación

    [Fact]
    public void Notificar_ValidaArgumentos()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Notificar(interp, []));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Notificar(interp,
            TestHelpers.Args(new LatinoString("hola"), new LatinoString("t"),
                new LatinoString("pregunta"))));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Notificar(interp,
            TestHelpers.Args(new LatinoString("a"), new LatinoString("b"),
                new LatinoString("info"), new LatinoString("c"))));
    }

    [Fact]
    public void Texto_ValidaArgumentos()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Texto(interp, []));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Texto(interp,
            TestHelpers.Args(new LatinoString("a"), new LatinoString("b"), new LatinoString("c"))));
    }

    [Fact]
    public void Color_ValidaArgumentos()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Color(interp,
            TestHelpers.Args(new LatinoNumber(1))));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Color(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoString("zzzzzz"))));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Color(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoString("1234"))));
    }

    [Fact]
    public void Fecha_ValidaArgumentos()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Fecha(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoString("21-12-2026"))));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Fecha(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoNumber(2026))));

        var imposible = TestHelpers.NuevoDiccionario();
        imposible[new LatinoString("anio")] = new LatinoNumber(2026);
        imposible[new LatinoString("mes")] = new LatinoNumber(13);
        imposible[new LatinoString("dia")] = new LatinoNumber(1);
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Fecha(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoDictionary(imposible))));
    }

    [Fact]
    public void Pedir_ValidaCuartoArgumentoLogico()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoString("u"),
                new LatinoString("d"), new LatinoString("cierto"))));
    }

    [Fact]
    public void RutaInicial_ValidaTipo()
    {
        var (interp, _) = Consola();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.AbrirArchivo(interp,
            TestHelpers.Args(new LatinoString("t"), LatinoNull.Instance,
                new LatinoBoolean(false), new LatinoNumber(3))));
        Assert.Throws<RuntimeError>(() => DialogosPlugin.GuardarArchivo(interp,
            TestHelpers.Args(new LatinoString("t"), new LatinoString("a"),
                LatinoNull.Instance, new LatinoBoolean(true))));
    }

    // ----------------------------------------------------------- conversiones

    [Fact]
    public void ColorRef_ConversionEsCorrecta()
    {
        var color = new ColorRgb(255, 128, 0);
        Assert.Equal(0x000080FFu, color.ToColorRef); // 0x00BBGGRR
        Assert.Equal(color, ColorRgb.FromColorRef(0x000080FF));
        Assert.Equal("#FF8000", color.Hex);
    }

    [Theory]
    [InlineData("#FF8000")]
    [InlineData("rgb(255,128,0)")]
    [InlineData("rgba(255, 128, 0, 0.5)")]
    public void ParsearSalidaGtk_AceptaTresFormatos(string salida)
        => Assert.Equal(new ColorRgb(255, 128, 0), Hito3Utilidades.ParsearSalidaGtk(salida));

    [Fact]
    public void NormalizarHex_AceptaConYSinAlmohadilla()
    {
        Assert.Equal("#FF8000", Hito3Utilidades.NormalizarHex("ff8000", "dialogos.color", "c"));
        Assert.Equal("#0078D4", Hito3Utilidades.NormalizarHex("#0078d4", "dialogos.color", "c"));
    }

    [Fact]
    public void FechaInicial_AceptaNuloCadenaYDiccionario()
    {
        Assert.Equal(FechaValor.Hoy, Hito3Utilidades.FechaInicial(null, "dialogos.fecha"));
        Assert.Equal(new FechaValor(2026, 12, 21), Hito3Utilidades.FechaInicial(
            new LatinoString("2026-12-21"), "dialogos.fecha"));

        var diccionario = TestHelpers.NuevoDiccionario();
        diccionario[new LatinoString("anio")] = new LatinoNumber(2026);
        diccionario[new LatinoString("mes")] = new LatinoNumber(12);
        diccionario[new LatinoString("dia")] = new LatinoNumber(21);
        var fecha = Hito3Utilidades.FechaInicial(new LatinoDictionary(diccionario), "dialogos.fecha");
        Assert.Equal(new FechaValor(2026, 12, 21), fecha);
        Assert.Equal("2026-12-21", fecha!.Value.Texto);
    }

    // ------------------------------------------------------------------ layout

    [Fact]
    public void LayoutVisorYTamanoFecha_SonRazonables()
    {
        var visor = WindowsBackend.CalcularTamanoVisor(1.0);
        Assert.True(visor.Ancho >= 200 && visor.Ancho <= 600);
        Assert.True(visor.Alto >= 150 && visor.Alto <= 360);

        var fecha = WindowsBackend.CalcularTamanoFecha(1.0);
        Assert.Equal(340, fecha.Ancho);
        Assert.Equal(170, fecha.Alto);
    }

    [Fact]
    public void LayoutPedirMultilinea_ReservaAlturaSinDesbordar()
    {
        var simple = WindowsBackend.CalcularLayout(
            "Texto", "ninguno", WindowsBackend.TipoDialogo.Pedir,
            ["Aceptar"], [], IntPtr.Zero, 1.0, false);
        var multilinea = WindowsBackend.CalcularLayout(
            "Texto", "ninguno", WindowsBackend.TipoDialogo.Pedir,
            ["Aceptar"], [], IntPtr.Zero, 1.0, true);

        Assert.Equal(26, simple.AltoEntrada);
        Assert.Equal(120, multilinea.AltoEntrada);
        Assert.True(multilinea.YBotones > multilinea.YEntrada + multilinea.AltoEntrada);
        Assert.True(multilinea.XBotones >= multilinea.Margen);
    }

    // ------------------------------------------------------------------- macOS

    [Fact]
    public void ScriptsMacOS_NotificarTextoColorFecha()
    {
        Assert.Contains("display notification", MacOsBackend.ScriptNotificar(
            "Aviso", "T", "aviso"));
        Assert.Contains("with title", MacOsBackend.ScriptNotificar("Aviso", "T", "info"));

        var texto = MacOsBackend.ScriptTexto("linea1\nlinea2", "T", 400);
        Assert.Contains("buttons {\"Cerrar\"}", texto);
        Assert.Contains("giving up after 1", texto);

        var color = MacOsBackend.ScriptColor("T", new ColorRgb(255, 128, 0));
        Assert.Contains("choose color default color", color);
        Assert.Contains("65535", color);
        Assert.Contains("32896", color); // 128 * 257

        var fecha = MacOsBackend.ScriptFecha("T", new FechaValor(2026, 12, 21), 400);
        Assert.Contains("default answer \"2026-12-21\"", fecha);

        Assert.Equal(new ColorRgb(255, 128, 0),
            MacOsBackend.ParsearColorAppleScript("65535, 32896, 0"));
    }

    [Fact]
    public void ScriptsMacOS_RutaInicialEnSelectores()
    {
        Assert.Contains("default location (POSIX file \"/tmp\" as alias)",
            MacOsBackend.ScriptAbrirArchivo("T", null, false, "/tmp"));
        Assert.Contains("default location (POSIX file \"/tmp\" as alias)",
            MacOsBackend.ScriptGuardarArchivo("T", "a.txt", null, "/tmp"));
    }

    // ------------------------------------------------------------------- Linux

    [Fact]
    public void ArgumentosLinux_NotificarTextoColorFecha()
    {
        Assert.Contains("--icon=dialog-information", LinuxBackend.ConstruirNotificar(
            HerramientaLinux.Zenity, "t", "T", "info", true, out var herramienta));
        Assert.Equal("notify-send", herramienta);

        Assert.Contains("--notification", LinuxBackend.ConstruirNotificar(
            HerramientaLinux.Zenity, "t", "T", "info", false, out herramienta));
        Assert.Equal("zenity", herramienta);

        Assert.Contains("--passivepopup", LinuxBackend.ConstruirNotificar(
            HerramientaLinux.Kdialog, "t", "T", "info", false, out _));

        var texto = LinuxBackend.ConstruirTexto(HerramientaLinux.Zenity, "T");
        Assert.Contains("--text-info", texto);
        Assert.Contains("--width=600", texto);
        Assert.Contains("--height=400", texto);

        var color = LinuxBackend.ConstruirColor(HerramientaLinux.Yad, "#0078D4");
        Assert.Contains("--color", color);
        Assert.Contains("--init-color=#0078D4", color);

        var fecha = LinuxBackend.ConstruirFecha(
            HerramientaLinux.Zenity, "T", new FechaValor(2026, 12, 21));
        Assert.Contains("--calendar", fecha);
        Assert.Contains("--date-format=%Y-%m-%d", fecha);
        Assert.Contains("--year=2026", fecha);
    }

    [Fact]
    public void ArgumentosLinux_RutaInicialYMultilinea()
    {
        Assert.Contains("--filename=/tmp/", LinuxBackend.ConstruirAbrirArchivo(
            HerramientaLinux.Zenity, "T", null, false, "/tmp"));
        Assert.Contains("--filename=/tmp/a.txt", LinuxBackend.ConstruirGuardarArchivo(
            HerramientaLinux.Zenity, "T", "a.txt", null, "/tmp"));
        Assert.Contains("/tmp", LinuxBackend.ConstruirAbrirArchivo(
            HerramientaLinux.Kdialog, "T", null, false, "/tmp"));

        var multi = LinuxBackend.ConstruirPedirMultilinea(
            HerramientaLinux.Zenity, "T", "U", "d");
        Assert.Contains("--text-info", multi);
        Assert.Contains("--editable", multi);
        Assert.Contains("--textinputbox", LinuxBackend.ConstruirPedirMultilinea(
            HerramientaLinux.Kdialog, "T", "U", "d"));
    }

    // ----------------------------------------------------------------- consola

    [Fact]
    public void Consola_NotificarYTexto_NoBloquean()
    {
        var (interp, salida) = Consola();
        Assert.True(Assert.IsType<LatinoBoolean>(DialogosPlugin.Notificar(interp,
            TestHelpers.Args(new LatinoString("Listo"), new LatinoString("T"),
                new LatinoString("aviso")))).Value);
        Assert.Contains("[NOTIF][AVISO] T: Listo", salida.ToString());

        Assert.True(Assert.IsType<LatinoBoolean>(DialogosPlugin.Texto(interp,
            TestHelpers.Args(new LatinoString("linea1\nlinea2"), new LatinoString("T")))).Value);
        Assert.Contains("=== T ===", salida.ToString());
    }

    [Fact]
    public void Consola_ColorFechaYPedirMultilinea()
    {
        var (interp, salida) = Consola("#FF8000\n2026-12-21\nuno\ndos\n.\n");
        var color = Assert.IsType<LatinoDictionary>(DialogosPlugin.Color(interp, []));
        Assert.Equal("#FF8000", ((LatinoString)color.Pairs[new LatinoString("hex")]).Value);

        var fecha = Assert.IsType<LatinoDictionary>(DialogosPlugin.Fecha(interp, []));
        Assert.Equal("2026-12-21", ((LatinoString)fecha.Pairs[new LatinoString("texto")]).Value);

        var texto = Assert.IsType<LatinoString>(DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("T"), new LatinoString("U"),
                new LatinoString(""), new LatinoBoolean(true))));
        Assert.Equal("uno\ndos", texto.Value);
        Assert.Contains("(multilínea: termina con '.' en una línea o EOF)", salida.ToString());
    }

    [Fact]
    public void Consola_ColorInvalido_LanzaRuntimeError()
    {
        var (interp, _) = Consola("zzz\n");
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Color(interp, []));
    }
}
