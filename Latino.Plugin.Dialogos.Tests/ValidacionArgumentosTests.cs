using Xunit;
using Latino.Core.Runtime;
using Latino.Core.Types;

namespace Latino.Plugin.Dialogos.Tests;

public class ValidacionArgumentosTests
{
    public ValidacionArgumentosTests()
    {
        TestHelpers.ReiniciarEnModoConsola();
    }

    [Fact]
    public void Mensaje_SinTexto_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var ex = Assert.Throws<RuntimeError>(() => DialogosPlugin.Mensaje(interp, []));
        Assert.Contains("argumentos", ex.Message);
    }

    [Fact]
    public void Mensaje_TextoNumerico_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() =>
            DialogosPlugin.Mensaje(interp, TestHelpers.Args(new LatinoNumber(1))));
    }

    [Fact]
    public void Mensaje_DemasiadosArgumentos_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Mensaje(interp, TestHelpers.Args(
            new LatinoString("a"), new LatinoString("b"), new LatinoString("c"), new LatinoString("d"))));
    }

    [Theory]
    [InlineData("info")]
    [InlineData("aviso")]
    [InlineData("error")]
    [InlineData("pregunta")]
    [InlineData("ninguno")]
    public void Mensaje_IconosValidos_NoLanza(string icono)
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var resultado = DialogosPlugin.Mensaje(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoString(icono)));
        Assert.True(((LatinoBoolean)resultado).Value);
    }

    [Fact]
    public void Mensaje_IconoInvalido_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Mensaje(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoString("famosa"))));
    }

    [Theory]
    [InlineData("si_no")]
    [InlineData("aceptar_cancelar")]
    public void Confirmar_TiposValidos_NoLanza(string tipo)
    {
        var (interp, _) = TestHelpers.CrearInterprete("n\n");
        var resultado = DialogosPlugin.Confirmar(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoString(tipo)));
        Assert.False(((LatinoBoolean)resultado).Value);
    }

    [Fact]
    public void Confirmar_TipoInvalido_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Confirmar(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoString("quizas"))));
    }

    [Fact]
    public void Pregunta_BotonesNoLista_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pregunta(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoNumber(3))));
    }

    [Fact]
    public void Pregunta_BotonNoCadena_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var botones = new LatinoList([new LatinoString("Sí"), new LatinoNumber(2)]);
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pregunta(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), botones)));
    }

    [Fact]
    public void Pregunta_MasDeCuatroBotones_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var botones = new LatinoList(
            new[] { "A", "B", "C", "D", "E" }.Select(s => (LatinoObject)new LatinoString(s)).ToList());
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pregunta(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), botones)));
    }

    [Fact]
    public void Pregunta_ListaVacia_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pregunta(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"),
            new LatinoList(new List<LatinoObject>()))));
    }

    [Fact]
    public void Pedir_ValorDefectoNumerico_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Pedir(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("titulo"), new LatinoNumber(7))));
    }

    [Fact]
    public void Clave_DemasiadosArgumentos_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Clave(interp, TestHelpers.Args(
            new LatinoString("a"), new LatinoString("b"), new LatinoString("c"))));
    }

    [Fact]
    public void Configurar_MasDeUnArgumento_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Configurar(interp, TestHelpers.Args(
            new LatinoDictionary(new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)),
            new LatinoString("extra"))));
    }

    [Fact]
    public void Configurar_NoDiccionario_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() =>
            DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoString("x"))));
    }

    [Fact]
    public void Configurar_OpcionDesconocida_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var opciones = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("modo_oscuro_total")] = new LatinoBoolean(true)
        };
        Assert.Throws<RuntimeError>(() =>
            DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoDictionary(opciones))));
    }

    [Fact]
    public void Configurar_FallbackNoBooleano_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var opciones = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("fallback_consola")] = new LatinoString("cierto")
        };
        Assert.Throws<RuntimeError>(() =>
            DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoDictionary(opciones))));
    }
}
