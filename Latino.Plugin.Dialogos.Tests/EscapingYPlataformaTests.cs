using Xunit;
using Latino.Plugin.Dialogos.Backends;

namespace Latino.Plugin.Dialogos.Tests;

public class EscapingYPlataformaTests
{
    [Fact]
    public void AppleScript_EscapeComillasYBarrasInvertidas()
    {
        Assert.Equal("\"a\\\"b\\\\c\"", MacOsBackend.EscaparAppleScript("a\"b\\c"));
    }

    [Fact]
    public void AppleScript_SaltosDeLinea_UsanLinefeed()
    {
        Assert.Equal("\"a\" & linefeed & \"b\"", MacOsBackend.EscaparAppleScript("a\nb"));
    }

    [Fact]
    public void AppleScript_Tabulador_UsaASCIICharacter()
    {
        Assert.Equal("\"a\" & (ASCII character 9) & \"b\"", MacOsBackend.EscaparAppleScript("a\tb"));
    }

    [Fact]
    public void AppleScript_ScriptPedir_OcultoAnadeHiddenAnswer()
    {
        var visible = MacOsBackend.ScriptPedir("T", "X", "", false);
        var oculto = MacOsBackend.ScriptPedir("T", "X", "", true);

        Assert.Contains("default answer", visible);
        Assert.DoesNotContain("with hidden answer", visible);
        Assert.Contains("with hidden answer", oculto);
    }

    [Fact]
    public void AppleScript_ScriptMensaje_IconoErrorUsaStop()
    {
        Assert.Contains("with icon stop", MacOsBackend.ScriptMensaje("T", "X", "error"));
        Assert.Contains("with icon caution", MacOsBackend.ScriptMensaje("T", "X", "aviso"));
        Assert.Contains("without icon", MacOsBackend.ScriptMensaje("T", "X", "ninguno"));
    }

    [Fact]
    public void AppleScript_ScriptPreguntar_InterpolaBotonesEscapados()
    {
        var script = MacOsBackend.ScriptPreguntar(
            "T", "X", ["Guardar", "Descartar", "Cancelar"], "info");
        Assert.Contains("{\"Guardar\", \"Descartar\", \"Cancelar\"}", script);
    }

    [Fact]
    public void AppleScript_TextoConComillas_NoInyectaCodigo()
    {
        var script = MacOsBackend.ScriptMensaje("\" & do shell script \"mal", "X", "info");
        Assert.Contains("\\\" & do shell script \\\"mal", script);
    }

    [Fact]
    public void Linux_MensajeZenity_TextoVaEnUnSoloArgumento()
    {
        var texto = "a; echo hackeado && rm -f /tmp/x";
        var args = LinuxBackend.ConstruirMensaje(HerramientaLinux.Zenity, texto, "T", "info");

        Assert.Contains("--info", args);
        Assert.Contains($"--text={texto}", args);
        Assert.Contains("--no-markup", args);
        Assert.Equal(5, args.Count); // --no-markup, --info, --title, --text, --icon-name
    }

    [Fact]
    public void Linux_PedirKdialog_UsaInputboxConValorDefecto()
    {
        var args = LinuxBackend.ConstruirPedir(HerramientaLinux.Kdialog, "Texto", "Titulo", "Pred", false);
        Assert.Equal(new[] { "--title", "Titulo", "--inputbox", "Texto", "Pred" }, args);
    }

    [Fact]
    public void Linux_PedirZenityOculto_NoEnviaValorDefecto()
    {
        var args = LinuxBackend.ConstruirPedir(HerramientaLinux.Zenity, "Texto", "T", "Pred", true);
        Assert.Contains("--password", args);
        Assert.DoesNotContain(args, a => a.StartsWith("--entry-text", StringComparison.Ordinal));
    }

    [Fact]
    public void Linux_ConfirmarZenity_EtiquetasSegunTipo()
    {
        var siNo = LinuxBackend.ConstruirConfirmar(HerramientaLinux.Zenity, "T", "X", "si_no");
        var aceptar = LinuxBackend.ConstruirConfirmar(HerramientaLinux.Zenity, "T", "X", "aceptar_cancelar");

        Assert.Contains("--ok-label=Sí", siNo);
        Assert.Contains("--cancel-label=No", siNo);
        Assert.Contains("--ok-label=Aceptar", aceptar);
        Assert.Contains("--cancel-label=Cancelar", aceptar);
    }

    [Fact]
    public void Linux_PreguntarYad_BotonesComoUltimosArgumentos()
    {
        var args = LinuxBackend.ConstruirPreguntar(
            HerramientaLinux.Yad, "T", "X", ["Uno", "Dos", "Tres"]);
        Assert.Equal(new[] { "Uno", "Dos", "Tres" }, args.TakeLast(3));
    }

    [Fact]
    public void Linux_Deteccion_PriorizaZenityYRespetaDirectorio()
    {
        var dir = Path.Combine(Path.GetTempPath(), "latino-dialogos-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Null(LinuxBackend.DetectarHerramienta([dir]));
            File.WriteAllText(Path.Combine(dir, "kdialog"), string.Empty);
            File.WriteAllText(Path.Combine(dir, "zenity"), string.Empty);
            Assert.Equal(HerramientaLinux.Zenity, LinuxBackend.DetectarHerramienta([dir]));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Windows_TemaFijo_NoDependeDelRegistro()
    {
        Assert.False(WindowsBackend.UsarTemaOscuro(DialogConfig.TemaClaro));
        Assert.True(WindowsBackend.UsarTemaOscuro(DialogConfig.TemaOscuro));
    }

    [Fact]
    public void Windows_TemaSistema_NoLanzaExcepcion()
    {
        var ex = Record.Exception(() => WindowsBackend.UsarTemaOscuro(DialogConfig.TemaSistema));
        Assert.Null(ex);
    }

    [Fact]
    public void Windows_TamanoDynamic_CreceConMultilinea()
    {
        var una = WindowsBackend.CalcularTamano("Una línea", false, 1, 1.0);
        var tres = WindowsBackend.CalcularTamano("Una\nDos\nTres", false, 1, 1.0);
        Assert.True(tres.Alto > una.Alto);
    }

    [Fact]
    public void Windows_TamanoDynamic_AcotaAnchoMaximo()
    {
        var (ancho, alto) = WindowsBackend.CalcularTamano(new string('x', 5000), false, 1, 1.0);
        Assert.True(ancho > 0 && alto > 0);
        Assert.True(ancho <= 1000);
    }
}
