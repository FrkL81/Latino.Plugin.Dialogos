using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>Regresiones de la Orden 07: CRLF en EDIT, tema oscuro y registro de clase en notificar.</summary>
public class Orden07Tests
{
    // ------------------------------------------------------------ normalización

    [Fact]
    public void NormalizarParaEdit_UnificaSaltosSinDuplicarCR()
    {
        Assert.Equal("a\r\nb\r\nc", WindowsBackend.NormalizarParaEdit("a\nb\r\nc"));
        Assert.Equal("a\r\nb\r\nc", WindowsBackend.NormalizarParaEdit("a\r\nb\r\nc"));
        Assert.Equal("una\u00a0linea", WindowsBackend.NormalizarParaEdit("una\u00a0linea"));
        Assert.Equal(string.Empty, WindowsBackend.NormalizarParaEdit(string.Empty));
    }

    [Fact]
    public void NormalizarDesdeEdit_ConvierteCRLFEnLF()
    {
        Assert.Equal("a\nb\nc", WindowsBackend.NormalizarDesdeEdit("a\r\nb\r\nc"));
        Assert.Equal("a\nb\nc", WindowsBackend.NormalizarDesdeEdit("a\nb\nc"));
        Assert.Equal(string.Empty, WindowsBackend.NormalizarDesdeEdit(string.Empty));
    }

    [Fact]
    public void Normalizaciones_SonInversasEnTextoConSaltosMixtos()
    {
        const string original = "Línea 1\nLínea 2\r\nLínea 3\n";
        Assert.Equal(original.Replace("\r\n", "\n"), WindowsBackend.NormalizarDesdeEdit(
            WindowsBackend.NormalizarParaEdit(original)));
    }

    // ------------------------------------------------------------- humo GUI

    private static void ReiniciarClaseHito3ParaTests()
    {
        var tipo = typeof(WindowsBackend);
        var campo = tipo.GetField("ClaseHito3Registrada", BindingFlags.Static | BindingFlags.NonPublic);
        var nombre = tipo.GetField("NombreClaseHito3", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(campo);
        Assert.NotNull(nombre);

        var nombreClase = (string)nombre.GetValue(null)!;
        UnregisterClassW(nombreClase, GetModuleHandleW(null));
        campo.SetValue(null, false);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterClassW(string nombreClase, IntPtr hInstance);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? nombreModulo);

    [Fact]
    public void HumoGUI_NotificarPrimeroRegistraClaseYTextoMultilineaNoFalla()
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("LATINO_DIALOGOS_GUI_TESTS") != "1")
            return;

        DialogosPlugin.ReiniciarParaTests();
        var (interp, _) = TestHelpers.CrearInterprete();
        var opciones = TestHelpers.NuevoDiccionario();
        opciones[new LatinoString("forzar_consola")] = new LatinoBoolean(false);
        opciones[new LatinoString("tiempo_limite")] = new LatinoNumber(300);
        DialogosPlugin.Configurar(interp, TestHelpers.Args(new LatinoDictionary(opciones)));

        var cronometro = Stopwatch.StartNew();
        try
        {
            // Simula un proceso limpio: notificar debe registrar la clase Hito 3 por sí solo.
            ReiniciarClaseHito3ParaTests();
            var notificar = DialogosPlugin.Notificar(interp,
                TestHelpers.Args(new LatinoString("Aviso de prueba"),
                    new LatinoString("Orden 07"), new LatinoString("info")));
            Assert.True(Assert.IsType<LatinoBoolean>(notificar).Value,
                "dialogos.notificar devolvió falso al ser el primer diálogo Hito 3");

            var exTexto = Record.Exception(() => DialogosPlugin.Texto(interp,
                TestHelpers.Args(new LatinoString("Línea 1\nLínea 2\nLínea 3"),
                    new LatinoString("Test"))));
            Assert.Null(exTexto);
        }
        finally
        {
            DialogosPlugin.ReiniciarParaTests();
        }

        cronometro.Stop();
        Assert.True(cronometro.Elapsed.TotalSeconds < 5,
            $"El humo GUI de la Orden 07 tardó {cronometro.Elapsed.TotalSeconds:F2}s");
    }
}
