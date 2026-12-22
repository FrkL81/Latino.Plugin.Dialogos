using System.Reflection;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>
/// Verifica la maquetación unificada y la constante de botón owner-draw.
/// No abre ventanas: toda la lógica es aritmética y se ejecuta sin GDI.
/// </summary>
public class Orden04Tests
{
    private static WindowsBackend.LayoutDialogo Layout(
        string texto, string icono, WindowsBackend.TipoDialogo tipo,
        string[] botones, string[] opciones) =>
        WindowsBackend.CalcularLayout(
            texto, icono, tipo, botones, opciones, IntPtr.Zero, 1.0);

    [Fact]
    public void BS_OWNERDRAW_EsLaConstanteCorrecta()
    {
        var tipo = typeof(WindowsBackend).GetNestedType("Native", BindingFlags.NonPublic);
        Assert.NotNull(tipo);
        var campo = tipo.GetField("BS_OWNERDRAW", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(campo);
        Assert.Equal(0x0000000Bu, (uint)campo.GetRawConstantValue()!);
    }

    [Fact]
    public void Layout_CuatroBotonesCortos_NoDesbordes()
    {
        var layout = Layout("Texto", "info", WindowsBackend.TipoDialogo.Mensaje,
            ["A", "B", "C", "D"], []);

        Assert.True(layout.XBotones >= layout.Margen);
        Assert.True(layout.AnchoCliente >= 2 * layout.Margen + layout.AnchoFilaBotones);
        Assert.Equal(4, layout.AnchosBoton.Count);
        Assert.All(layout.AnchosBoton, ancho => Assert.True(ancho >= 84));
    }

    [Fact]
    public void Layout_CuatroBotonesLargos_NoPisanElContenido()
    {
        var largos = new[] { new string('x', 40), new string('y', 40),
                             new string('z', 40), new string('w', 40) };
        var layout = Layout("Texto", "info", WindowsBackend.TipoDialogo.Mensaje, largos, []);

        Assert.True(layout.XBotones >= layout.Margen,
            $"XBotones={layout.XBotones}, margen={layout.Margen}");
        Assert.True(layout.AnchoCliente >= 2 * layout.Margen + layout.AnchoFilaBotones);
        // Los botones comparten fila entre sí, no con el texto: basta con que
        // no desborden a la izquierda y que queden por debajo del contenido.
        Assert.True(layout.YBotones > layout.YTexto + layout.AltoTexto);
    }

    [Fact]
    public void Layout_TextoUnaLineaConIcono_CentraYNoSolapa()
    {
        var layout = Layout("Una línea", "info", WindowsBackend.TipoDialogo.Mensaje,
            ["Aceptar"], []);

        Assert.True(layout.TamIcono > 0);
        Assert.True(layout.AltoContenido >= layout.TamIcono);
        Assert.True(layout.YBotones > layout.YIcono + layout.TamIcono);
        Assert.True(layout.YTexto >= layout.YIcono);
    }

    [Fact]
    public void Layout_SinIcono_NoReservaHueco()
    {
        var layout = Layout("Texto", "ninguno", WindowsBackend.TipoDialogo.Mensaje,
            ["Aceptar"], []);

        Assert.Equal(0, layout.TamIcono);
        Assert.Equal(layout.Margen, layout.XTexto);
    }

    [Fact]
    public void Layout_EntradaYLista_ReservanSuFila()
    {
        var pedir = Layout("Texto", "info", WindowsBackend.TipoDialogo.Pedir,
            ["Aceptar", "Cancelar"], []);
        Assert.True(pedir.YEntrada > 0);
        Assert.Equal(0, pedir.YLista);

        var elegir = Layout("Texto", "info", WindowsBackend.TipoDialogo.Elegir,
            ["Aceptar", "Cancelar"], ["Uno", "Dos", "Tres"]);
        Assert.Equal(0, elegir.YEntrada);
        Assert.True(elegir.YLista > 0);
        Assert.True(elegir.AltoLista >= 60);
        Assert.True(elegir.YBotones > elegir.YLista + elegir.AltoLista);
    }

    [Fact]
    public void CalcularTamano_CuatroBotones_CreceRespectoAUno()
    {
        var uno = WindowsBackend.CalcularTamano("Texto", false, 1, 1.0);
        var cuatro = WindowsBackend.CalcularTamano("Texto", false, 4, 1.0);

        Assert.True(cuatro.Ancho >= uno.Ancho);
        Assert.True(cuatro.Alto > 0);
    }
}
