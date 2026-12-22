using System.Reflection;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>
/// Regresiones de la Orden 05: constantes Win32 críticas y medición real
/// con fuente GDI, sin abrir ninguna ventana.
/// </summary>
public class Orden05Tests
{
    private static uint Constante(string nombre)
    {
        var tipo = typeof(WindowsBackend).GetNestedType("Native", BindingFlags.NonPublic);
        Assert.NotNull(tipo);
        var campo = tipo!.GetField(nombre, BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(campo);
        return (uint)campo!.GetRawConstantValue()!;
    }

    [Theory]
    [InlineData("ODT_BUTTON", 4u)]
    [InlineData("DT_CALCRECT", 0x0400u)]
    [InlineData("DT_NOPREFIX", 0x0800u)]
    [InlineData("BS_OWNERDRAW", 0x0Bu)]
    public void ConstantesWin32_Criticas_TienenElValorCorrecto(string nombre, uint esperado)
        => Assert.Equal(esperado, Constante(nombre));

    /// <summary>Crea una fuente real y la libera siempre, incluso si falla el test.</summary>
    private static void ConFuente(Action<IntPtr> accion)
    {
        if (!OperatingSystem.IsWindows()) return;
        var fuente = WindowsBackend.CrearFuente(1.0);
        try
        {
            accion(fuente);
        }
        finally
        {
            WindowsBackend.LiberarFuente(fuente);
        }
    }

    [Fact]
    public void Layout_MensajeConTresBotones_NoSeEnsancha()
        => ConFuente(fuente =>
        {
            var layout = WindowsBackend.CalcularLayout(
                "Selecciona una acción:", "info", WindowsBackend.TipoDialogo.Mensaje,
                ["Guardar", "Descartar", "Cancelar"], [], fuente, 1.0);

            Assert.True(layout.AnchoCliente < 450,
                $"AnchoCliente={layout.AnchoCliente} (debe ser < 450)");
            Assert.True(layout.AnchoCliente <= 1000);
            Assert.Equal(3, layout.AnchosBoton.Count);
            Assert.All(layout.AnchosBoton, ancho =>
            {
                Assert.True(ancho >= 84 && ancho <= 120,
                    $"Ancho de botón fuera de 84..120: {ancho}");
            });
        });

    [Fact]
    public void Layout_PedirMultilineaCorta_NoSeEnsancha()
        => ConFuente(fuente =>
        {
            var layout = WindowsBackend.CalcularLayout(
                "Nombre:\nApellidos:", "info", WindowsBackend.TipoDialogo.Pedir,
                ["Aceptar", "Cancelar"], [], fuente, 1.0);

            Assert.True(layout.AnchoCliente < 450,
                $"AnchoCliente={layout.AnchoCliente} (debe ser < 450)");
            Assert.True(layout.YEntrada > 0);
        });

    [Fact]
    public void Layout_ElegirConOpcionLarga_AmpliaElAncho()
        => ConFuente(fuente =>
        {
            var corta = WindowsBackend.CalcularLayout(
                "Elige", "ninguno", WindowsBackend.TipoDialogo.Elegir,
                ["Aceptar"], ["Uno"], fuente, 1.0);
            var larga = WindowsBackend.CalcularLayout(
                "Elige", "ninguno", WindowsBackend.TipoDialogo.Elegir,
                ["Aceptar"], [new string('x', 60)], fuente, 1.0);

            Assert.True(larga.AnchoCliente > corta.AnchoCliente,
                $"larga={larga.AnchoCliente}, corta={corta.AnchoCliente}");
            Assert.True(larga.AnchoCliente < 1000);
            Assert.True(larga.AltoLista >= 60);
        });
}
