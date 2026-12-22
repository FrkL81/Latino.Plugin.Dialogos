using Xunit;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;

namespace Latino.Plugin.Dialogos.Tests;

public class ConsoleFallbackBackendTests
{
    [Fact]
    public void Mensaje_EscribeIconoTituloYTextoYRetornaCierto()
    {
        var (interp, salida) = TestHelpers.CrearInterprete();
        var backend = new ConsoleFallbackBackend(interp);

        Assert.True(backend.Mensaje("Cuerpo", "Titulo", "aviso"));
        Assert.Contains("[AVISO] Titulo: Cuerpo", salida.ToString());
    }

    [Fact]
    public void Mensaje_Multilinea_ConservaSaltosDeLinea()
    {
        var (interp, salida) = TestHelpers.CrearInterprete();
        var backend = new ConsoleFallbackBackend(interp);

        backend.Mensaje("Linea 1\nLinea 2", "T", "info");
        Assert.Contains("Linea 1\nLinea 2", salida.ToString());
    }

    [Theory]
    [InlineData("s", true)]
    [InlineData("si", true)]
    [InlineData("1", true)]
    [InlineData("", true)]
    [InlineData("n", false)]
    [InlineData("no", false)]
    [InlineData("0", false)]
    [InlineData("c", false)]
    public void Confirmar_ParsesSiNo(string entrada, bool esperado)
    {
        Assert.Equal(esperado, ConsoleFallbackBackend.ParsearConfirmacion(entrada, "si_no"));
    }

    [Theory]
    [InlineData("a", true)]
    [InlineData("aceptar", true)]
    [InlineData("c", false)]
    [InlineData("cancelar", false)]
    public void Confirmar_ParsesAceptarCancelar(string entrada, bool esperado)
    {
        Assert.Equal(esperado, ConsoleFallbackBackend.ParsearConfirmacion(entrada, "aceptar_cancelar"));
    }

    [Fact]
    public void Confirmar_EOF_RetornaFalso()
    {
        Assert.False(ConsoleFallbackBackend.ParsearConfirmacion(null, "si_no"));
    }

    [Fact]
    public void Confirmar_LeeStdinYRetornaVerdadero()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("s\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.True(backend.Confirmar("¿Continuar?", "T", "si_no"));
        Assert.Contains("Opciones: [S]í / [N]o", salida.ToString());
    }

    [Theory]
    [InlineData("1", "Guardar")]
    [InlineData("2", "Descartar")]
    [InlineData("Cancelar", "Cancelar")]
    [InlineData("guardar", "Guardar")]
    public void Pregunta_IndiceOTexto_RetornaBoton(string entrada, string esperado)
    {
        var botones = new[] { "Guardar", "Descartar", "Cancelar" };
        Assert.Equal(esperado, ConsoleFallbackBackend.ParsearPregunta(entrada, botones));
    }

    [Theory]
    [InlineData("")]
    [InlineData("9")]
    [InlineData("opcion inexistente")]
    public void Pregunta_EntradaInvalida_RetornaNulo(string entrada)
    {
        Assert.Null(ConsoleFallbackBackend.ParsearPregunta(entrada, ["A", "B"]));
    }

    [Fact]
    public void Pregunta_EOF_RetornaNuloYEnumeraBotones()
    {
        var (interp, salida) = TestHelpers.CrearInterprete();
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Null(backend.Preguntar("Elige", "T", ["Uno", "Dos"], "info"));
        Assert.Contains("1) Uno", salida.ToString());
        Assert.Contains("2) Dos", salida.ToString());
    }

    [Fact]
    public void Pedir_LineaLeida_RetornaTexto()
    {
        var (interp, _) = TestHelpers.CrearInterprete("Juan\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Equal("Juan", backend.Pedir("Nombre", "T", "Anon", false));
    }

    [Fact]
    public void Pedir_LineaVacia_UsaValorDefecto()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Equal("Anon", backend.Pedir("Nombre", "T", "Anon", false));
    }

    [Fact]
    public void Pedir_EOF_RetornaNulo()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Null(backend.Pedir("Nombre", "T", "Anon", false));
    }

    [Fact]
    public void Pedir_ValorDefectoVacio_CadenaVaciaEsValida()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Equal(string.Empty, backend.Pedir("Nombre", "T", string.Empty, false));
    }

    [Fact]
    public void Clave_LeeTextoPeroNoLoEscribeEnLaSalida()
    {
        var (interp, salida) = TestHelpers.CrearInterprete("secreto123\n");
        var backend = new ConsoleFallbackBackend(interp);

        Assert.Equal("secreto123", backend.Pedir("Clave", "T", string.Empty, true));
        Assert.Contains("(entrada oculta)", salida.ToString());
        Assert.DoesNotContain("secreto123", salida.ToString());
    }

    [Fact]
    public void Backend_NombreEsConsola()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Equal("consola", new ConsoleFallbackBackend(interp).Nombre);
    }
}
