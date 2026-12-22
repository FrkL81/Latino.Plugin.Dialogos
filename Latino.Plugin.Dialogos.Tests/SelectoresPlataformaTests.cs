using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

public class SelectoresPlataformaTests
{
    [Fact]
    public void Win32_FiltroPorDefecto_TerminaEnDobleNulo()
    {
        Assert.Equal("Todos los archivos (*.*)\0*.*\0\0",
            WindowsBackend.ConstruirFiltroWin32(null));
    }

    [Fact]
    public void Win32_FiltroVariosPatrones_ConstruyeParesYUltimoDobleNulo()
    {
        var filtro = WindowsBackend.ConstruirFiltroWin32(["*.lat", "*.txt"]);

        Assert.Contains("Archivos (*.lat;*.txt)\0*.lat;*.txt\0", filtro, StringComparison.Ordinal);
        Assert.EndsWith("\0\0", filtro, StringComparison.Ordinal);
    }

    [Fact]
    public void Win32_BufferUnArchivo_RetornaRutaCompleta()
    {
        var rutas = WindowsBackend.ParsearBufferMultiArchivo("C:\\datos\\a.txt\0\0");
        Assert.NotNull(rutas);
        Assert.Single(rutas);
        Assert.Equal("C:\\datos\\a.txt", rutas[0]);
    }

    [Fact]
    public void Win32_BufferVariosArchivos_CombinaDirectorioYNombre()
    {
        var rutas = WindowsBackend.ParsearBufferMultiArchivo(
            "C:\\datos\0a.txt\0b.txt\0\0");

        Assert.NotNull(rutas);
        Assert.Equal(2, rutas.Count);
        Assert.Equal(Path.Combine("C:\\datos", "a.txt"), rutas[0]);
        Assert.Equal(Path.Combine("C:\\datos", "b.txt"), rutas[1]);
    }

    [Fact]
    public void Win32_BufferVacio_RetornaNulo()
    {
        Assert.Null(WindowsBackend.ParsearBufferMultiArchivo(string.Empty));
    }

    [Fact]
    public void Mac_ElegirMultiple_UsaChooseFromListYMultipleSelections()
    {
        var script = MacOsBackend.ScriptElegir("Texto", ["A", "B"], "T", true);
        Assert.Contains("choose from list", script, StringComparison.Ordinal);
        Assert.Contains("with multiple selections allowed", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac_ElegirSimple_NoPideMultipleSelections()
    {
        var script = MacOsBackend.ScriptElegir("Texto", ["A", "B"], "T", false);
        Assert.DoesNotContain("with multiple selections allowed", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac_AbrirArchivo_UsaPosixPathYMultiple()
    {
        var script = MacOsBackend.ScriptAbrirArchivo("T", ["*.lat"], true);
        Assert.Contains("POSIX path of", script, StringComparison.Ordinal);
        Assert.Contains("with multiple selections allowed", script, StringComparison.Ordinal);
        Assert.Contains("\"lat\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Mac_GuardarArchivoYCarpeta_UsanPosixPath()
    {
        Assert.Contains("POSIX path of",
            MacOsBackend.ScriptGuardarArchivo("T", "x.txt", null), StringComparison.Ordinal);
        Assert.Contains("choose file name",
            MacOsBackend.ScriptGuardarArchivo("T", "x.txt", null), StringComparison.Ordinal);

        var carpeta = MacOsBackend.ScriptCarpeta("T", "/tmp");
        Assert.Contains("choose folder", carpeta, StringComparison.Ordinal);
        Assert.Contains("POSIX path of", carpeta, StringComparison.Ordinal);
        Assert.Contains("default location", carpeta, StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_ElegirMultiple_ZenityUsaChecklist()
    {
        var args = LinuxBackend.ConstruirElegir(
            HerramientaLinux.Zenity, "T", "X", ["A", "B"], true);
        Assert.Contains("--checklist", args);
        Assert.Contains("A", args);
    }

    [Fact]
    public void Linux_ElegirSimple_KdialogUsaMenu()
    {
        var args = LinuxBackend.ConstruirElegir(
            HerramientaLinux.Kdialog, "T", "X", ["A", "B"], false);
        Assert.Contains("--menu", args);
        Assert.Equal(new[] { "A", "B" }, args.TakeLast(2));
    }

    [Fact]
    public void Linux_AbrirArchivo_ZenityMultiple()
    {
        var args = LinuxBackend.ConstruirAbrirArchivo(
            HerramientaLinux.Zenity, "T", ["*.lat"], true);
        Assert.Contains("--file-selection", args);
        Assert.Contains("--multiple", args);
        Assert.Contains("--file-filter=*.lat", args);
    }

    [Fact]
    public void Linux_GuardarArchivo_ZenityOpcionesDeGuardado()
    {
        var args = LinuxBackend.ConstruirGuardarArchivo(
            HerramientaLinux.Zenity, "T", "salida.txt", null);
        Assert.Contains("--save", args);
        Assert.Contains("--confirm-overwrite", args);
        Assert.Contains("--filename=salida.txt", args);
    }

    [Fact]
    public void Linux_Carpeta_KdialogGetExistingDirectory()
    {
        var args = LinuxBackend.ConstruirCarpeta(
            HerramientaLinux.Kdialog, "T", "/tmp");
        Assert.Equal(new[] { "--title", "T", "--getexistingdirectory", "/tmp" }, args);
    }

    [Fact]
    public void Linux_ParseoRutas_SeparadasPorPipe()
    {
        var rutas = LinuxBackend.ParsearRutas("/tmp/a.txt|/tmp/b.txt");
        Assert.NotNull(rutas);
        Assert.Equal(2, rutas.Count);
        Assert.Null(LinuxBackend.ParsearRutas(string.Empty));
    }
}
