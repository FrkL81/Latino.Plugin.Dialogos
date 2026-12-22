using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

public class Hito2Tests
{
    public Hito2Tests()
    {
        TestHelpers.ReiniciarEnModoConsola();
    }

    private static LatinoList Lista(params string[] valores) =>
        new(valores.Select(v => (LatinoObject)new LatinoString(v)).ToList());

    [Fact]
    public void Elegir_SinTexto_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() =>
            DialogosPlugin.Elegir(interp, TestHelpers.Args(Lista("A"))));
    }

    [Fact]
    public void Elegir_OpcionesNoLista_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoString("A"))));
    }

    [Fact]
    public void Elegir_OpcionesVacias_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("texto"), new LatinoList(new List<LatinoObject>()))));
    }

    [Fact]
    public void Elegir_OpcionNoCadena_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("texto"),
            new LatinoList(new List<LatinoObject> { new LatinoNumber(1) }))));
    }

    [Fact]
    public void Elegir_MultipleNoBooleano_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("texto"), Lista("A", "B"),
            new LatinoString("T"), new LatinoString("cierto"))));
    }

    [Fact]
    public void Elegir_Simple_RetornaCadenaElegida()
    {
        var (interp, _) = TestHelpers.CrearInterprete("2\n");
        var resultado = DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("Elige"), Lista("Guardar", "Descartar", "Cancelar")));

        Assert.Equal("Descartar", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void Elegir_Multiple_RetornaLista()
    {
        var (interp, _) = TestHelpers.CrearInterprete("1,3\n");
        var resultado = DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("Elige"), Lista("Uno", "Dos", "Tres"),
            new LatinoString("T"), new LatinoBoolean(true)));

        var lista = Assert.IsType<LatinoList>(resultado);
        Assert.Equal(2, lista.Elements.Count);
        Assert.Equal("Uno", ((LatinoString)lista.Elements[0]).Value);
        Assert.Equal("Tres", ((LatinoString)lista.Elements[1]).Value);
    }

    [Fact]
    public void Elegir_Cancelacion_RetornaNulo()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        var resultado = DialogosPlugin.Elegir(interp, TestHelpers.Args(
            new LatinoString("Elige"), Lista("A", "B")));
        Assert.Same(LatinoNull.Instance, resultado);
    }

    [Fact]
    public void AbrirArchivo_FiltroCadena_RetornaRuta()
    {
        var (interp, _) = TestHelpers.CrearInterprete("C:\\datos\\a.txt\n");
        var resultado = DialogosPlugin.AbrirArchivo(interp, TestHelpers.Args(
            new LatinoString("Abrir"), new LatinoString("*.txt")));

        Assert.Equal(@"C:\datos\a.txt", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void AbrirArchivo_Multiple_RetornaListaDeRutas()
    {
        var (interp, _) = TestHelpers.CrearInterprete("/tmp/a.txt|/tmp/b.txt\n");
        var resultado = DialogosPlugin.AbrirArchivo(interp, TestHelpers.Args(
            new LatinoString("Abrir"), LatinoNull.Instance, new LatinoBoolean(true)));

        var lista = Assert.IsType<LatinoList>(resultado);
        Assert.Equal(2, lista.Elements.Count);
        Assert.Equal("/tmp/b.txt", ((LatinoString)lista.Elements[1]).Value);
    }

    [Fact]
    public void AbrirArchivo_FiltroInvalido_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.AbrirArchivo(interp, TestHelpers.Args(
            new LatinoString("Abrir"), new LatinoNumber(3))));
    }

    [Fact]
    public void AbrirArchivo_Cancelacion_RetornaNulo()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        Assert.Same(LatinoNull.Instance,
            DialogosPlugin.AbrirArchivo(interp, []));
    }

    [Fact]
    public void GuardarArchivo_RetornaRuta()
    {
        var (interp, _) = TestHelpers.CrearInterprete("/tmp/salida.csv\n");
        var resultado = DialogosPlugin.GuardarArchivo(interp, TestHelpers.Args(
            new LatinoString("Guardar"), new LatinoString("datos.csv"),
            Lista("*.csv", "*.txt")));

        Assert.Equal("/tmp/salida.csv", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void GuardarArchivo_Vacio_UsaNombreSugerido()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        var resultado = DialogosPlugin.GuardarArchivo(interp, TestHelpers.Args(
            new LatinoString("Guardar"), new LatinoString("borrador.lat")));

        Assert.Equal("borrador.lat", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void GuardarArchivo_DemasiadosArgumentos_LanzaRuntimeError()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Throws<RuntimeError>(() => DialogosPlugin.GuardarArchivo(interp, TestHelpers.Args(
            new LatinoString("a"), new LatinoString("b"),
            new LatinoString("c"), new LatinoString("d"), new LatinoString("e"))));
    }

    [Fact]
    public void Carpeta_RetornaRuta()
    {
        var (interp, _) = TestHelpers.CrearInterprete("/tmp/proyecto\n");
        var resultado = DialogosPlugin.Carpeta(interp, TestHelpers.Args(
            new LatinoString("Carpeta"), new LatinoString("/tmp")));

        Assert.Equal("/tmp/proyecto", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void Carpeta_Vacio_UsaRutaInicial()
    {
        var (interp, _) = TestHelpers.CrearInterprete("\n");
        var resultado = DialogosPlugin.Carpeta(interp, TestHelpers.Args(
            new LatinoString("Carpeta"), new LatinoString("/home/frank")));

        Assert.Equal("/home/frank", Assert.IsType<LatinoString>(resultado).Value);
    }

    [Fact]
    public void Carpeta_Cancelacion_RetornaNulo()
    {
        var (interp, _) = TestHelpers.CrearInterprete();
        Assert.Same(LatinoNull.Instance, DialogosPlugin.Carpeta(interp, []));
    }
}
