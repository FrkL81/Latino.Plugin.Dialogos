using Xunit;
using Latino.Core.Types;

namespace Latino.Plugin.Dialogos.Tests;

public class ConfigurarTests
{
    public ConfigurarTests()
    {
        TestHelpers.ReiniciarEnModoConsola();
    }

    [Fact]
    public void Configurar_SinArgumentos_ConsultaEstadoActual()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var resultado = (LatinoDictionary)DialogosPlugin.Configurar(interp, []);

        Assert.Equal("sistema", ((LatinoString)resultado.Pairs[new LatinoString("tema")]).Value);
        Assert.True(((LatinoBoolean)resultado.Pairs[new LatinoString("fallback_consola")]).Value);
        Assert.True(((LatinoBoolean)resultado.Pairs[new LatinoString("forzar_consola")]).Value);
        Assert.False(string.IsNullOrWhiteSpace(
            ((LatinoString)resultado.Pairs[new LatinoString("backend")]).Value));
    }

    [Fact]
    public void Configurar_ConForzarConsola_DevuelveBackendConsola()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        var resultado = (LatinoDictionary)DialogosPlugin.Configurar(interp, []);

        Assert.Equal("consola", ((LatinoString)resultado.Pairs[new LatinoString("backend")]).Value);
    }

    [Fact]
    public void Configurar_AplicaTemaYOpciones()
    {
        var opciones = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("tema")] = new LatinoString("oscuro"),
            [new LatinoString("forzar_consola")] = new LatinoBoolean(true),
            [new LatinoString("fallback_consola")] = new LatinoBoolean(false)
        };
        var (interp, _) = TestHelpers.CrearInterprete();
        var resultado = (LatinoDictionary)DialogosPlugin.Configurar(
            interp, TestHelpers.Args(new LatinoDictionary(opciones)));

        Assert.Equal("oscuro", ((LatinoString)resultado.Pairs[new LatinoString("tema")]).Value);
        Assert.True(((LatinoBoolean)resultado.Pairs[new LatinoString("forzar_consola")]).Value);
        Assert.False(((LatinoBoolean)resultado.Pairs[new LatinoString("fallback_consola")]).Value);
        Assert.Equal("oscuro", DialogosPlugin.ConfiguracionActual.Tema);
    }

    [Fact]
    public void Configurar_OpcionInvalida_NoAplicaCambiosParciales()
    {
        var opciones = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("tema")] = new LatinoString("oscuro"),
            [new LatinoString("opcion_inexistente")] = new LatinoBoolean(true)
        };
        var (interp, _) = TestHelpers.CrearInterprete();

        Assert.Throws<Latino.Core.Runtime.RuntimeError>(() =>
            DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoDictionary(opciones))));
        Assert.Equal("sistema", DialogosPlugin.ConfiguracionActual.Tema);
    }

    [Fact]
    public void Configurar_ConsultaSinModificarElBackend()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        DialogosPlugin.Configurar(interp, []);
        Assert.True(DialogosPlugin.ConfiguracionActual.ForzarConsola);
    }
}
