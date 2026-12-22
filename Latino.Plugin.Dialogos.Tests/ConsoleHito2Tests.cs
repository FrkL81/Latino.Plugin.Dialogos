using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

public class ConsoleHito2Tests
{
    [Theory]
    [InlineData("1", "Uno")]
    [InlineData("2", "Dos")]
    [InlineData("Dos", "Dos")]
    public void Elegir_Simple_DevuelveUnaOpcion(string entrada, string esperado)
    {
        var resultado = ConsoleFallbackBackend.ParsearElegir(
            entrada, ["Uno", "Dos"], false);
        Assert.NotNull(resultado);
        Assert.Equal(esperado, Assert.Single(resultado));
    }

    [Fact]
    public void Elegir_Multiple_PorIndices()
    {
        var resultado = ConsoleFallbackBackend.ParsearElegir(
            "1,3", ["Uno", "Dos", "Tres"], true);
        Assert.NotNull(resultado);
        Assert.Equal(new[] { "Uno", "Tres" }, resultado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("9")]
    [InlineData("1,x")]
    public void Elegir_EntradaInvalida_Cancelacion(string entrada)
    {
        Assert.Null(ConsoleFallbackBackend.ParsearElegir(entrada, ["Uno", "Dos", "Tres"], true));
    }

    [Fact]
    public void Elegir_EscribeListaNumeradaYPrompt()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("1\n");
        var backend = new ConsoleFallbackBackend(interp);

        var resultado = backend.Elegir("Elige", ["A", "B"], "T", false);

        Assert.NotNull(resultado);
        Assert.Contains("1) A", salida.ToString(), StringComparison.Ordinal);
        Assert.Contains("> ", salida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AbrirArchivo_LeeRutaYEscribePrompt()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("/tmp/a.txt\n");
        var backend = new ConsoleFallbackBackend(interp);

        var rutas = backend.AbrirArchivo("Abrir", ["*.txt"], false);

        Assert.NotNull(rutas);
        Assert.Equal("/tmp/a.txt", Assert.Single(rutas));
        Assert.Contains("filtros: *.txt", salida.ToString(), StringComparison.Ordinal);
        Assert.Contains("> ", salida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AbrirArchivo_Multiple_SeparadoPorPipe()
    {
        var (interp, _) = TestHelpers.CrearInterprete("/tmp/a.txt|/tmp/b.txt\n");
        var rutas = new ConsoleFallbackBackend(interp).AbrirArchivo("Abrir", null, true);

        Assert.NotNull(rutas);
        Assert.Equal(2, rutas.Count);
    }

    [Fact]
    public void GuardarArchivo_Vacio_UsaNombreSugerido()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        Assert.Equal("borrador.lat",
            new ConsoleFallbackBackend(interp).GuardarArchivo("Guardar", "borrador.lat", null));
    }

    [Fact]
    public void GuardarArchivo_EOF_RetornaNulo()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Null(new ConsoleFallbackBackend(interp).GuardarArchivo("Guardar", "", null));
    }

    [Fact]
    public void Carpeta_Vacio_UsaRutaInicialYEscribePrompt()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("\n");
        var resultado = new ConsoleFallbackBackend(interp).Carpeta("Carpeta", "/tmp");

        Assert.Equal("/tmp", resultado);
        Assert.Contains("ruta inicial: /tmp", salida.ToString(), StringComparison.Ordinal);
        Assert.Contains("> ", salida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ConfirmarYPedir_TambienEscribenPrompt()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("s\nJuan\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.True(backend.Confirmar("?", "T", "si_no"));
        Assert.Equal("Juan", backend.Pedir("Nombre", "T", "", false));
        Assert.Equal(2, salida.ToString().Split("> ").Length - 1);
    }
}
