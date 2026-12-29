using System.Diagnostics;
using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>
/// Regresiones de la Orden 11: <see cref="ConsoleFallbackBackend"/> debe
/// resolver <c>interp.Out</c> / <c>interp.In</c> en cada uso (no capturarlos
/// en el constructor) para que <c>probar.capturarSalida()</c> y
/// <c>probar.conEntrada()</c> intercepten los diálogos sin reiniciar el backend.
/// </summary>
public class Orden11Tests
{
    private static LatinoDictionary Opciones(params (string Clave, LatinoObject Valor)[] pares)
    {
        var diccionario = TestHelpers.NuevoDiccionario();
        foreach (var (clave, valor) in pares)
            diccionario[new LatinoString(clave)] = valor;
        return new LatinoDictionary(diccionario);
    }

    private static LatinoList Lista(params string[] valores) =>
        new(valores.Select(v => (LatinoObject)new LatinoString(v)).ToList());

    /// <summary>
    /// Configura el modo consola UNA sola vez sobre un intérprete con sus
    /// streams iniciales, de modo que el backend quede construido antes de
    /// cualquier sustitución posterior de <c>Out</c>/<c>In</c>.
    /// </summary>
    private static (Interpreter Interp, StringWriter SalidaInicial, StringReader EntradaInicial) ConfigurarUnaVez()
    {
        DialogosPlugin.ReiniciarParaTests();
        var salidaInicial = new StringWriter();
        var entradaInicial = new StringReader("inicial\n");
        var interp = new Interpreter { Out = salidaInicial, In = entradaInicial };

        DialogosPlugin.Configurar(interp,
            TestHelpers.Args(Opciones(("forzar_consola", new LatinoBoolean(true)))));

        return (interp, salidaInicial, entradaInicial);
    }

    // ------------------------------------------------------------- mensaje

    [Fact]
    public void Mensaje_TrasCambiarOut_EscribeEnNuevoYNoEnInicial()
    {
        var (interp, salidaInicial, _) = ConfigurarUnaVez();

        var salidaNueva = new StringWriter();
        interp.Out = salidaNueva; // sin volver a llamar a configurar()

        var resultado = DialogosPlugin.Mensaje(interp,
            TestHelpers.Args(new LatinoString("Hola"), new LatinoString("T"), new LatinoString("info")));

        Assert.True(Assert.IsType<LatinoBoolean>(resultado).Value);
        Assert.Contains("[INFO] T: Hola", salidaNueva.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, salidaInicial.ToString());

        DialogosPlugin.ReiniciarParaTests();
    }

    // ------------------------------------------- lectura + escritura dinámicas

    [Fact]
    public void DialogosDeConsola_LeenDeInNuevoYEscribenEnOutNuevo()
    {
        var (interp, salidaInicial, _) = ConfigurarUnaVez();

        var salidaNueva = new StringWriter();
        interp.Out = salidaNueva;
        interp.In = new StringReader(string.Join("\n",
            "s",            // confirmar
            "2",            // pregunta -> segundo botón
            "Juan",         // pedir
            "secreto123",   // clave
            "3",            // elegir -> tercera opción
            "1,3",          // elegir múltiple
            "#FF8000",      // color
            "2026-12-21",   // fecha
            "") + "\n");

        Assert.True(Assert.IsType<LatinoBoolean>(DialogosPlugin.Confirmar(interp,
            TestHelpers.Args(new LatinoString("¿Seguir?"), new LatinoString("T"),
                new LatinoString("si_no")))).Value);

        Assert.Equal("Descartar", Assert.IsType<LatinoString>(DialogosPlugin.Pregunta(interp,
            TestHelpers.Args(new LatinoString("Elige"), new LatinoString("T"),
                Lista("Guardar", "Descartar", "Cancelar")))).Value);

        Assert.Equal("Juan", Assert.IsType<LatinoString>(DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("Nombre"), new LatinoString("T")))).Value);

        Assert.Equal("secreto123", Assert.IsType<LatinoString>(DialogosPlugin.Clave(interp,
            TestHelpers.Args(new LatinoString("Clave"), new LatinoString("T")))).Value);

        Assert.Equal("Tres", Assert.IsType<LatinoString>(DialogosPlugin.Elegir(interp,
            TestHelpers.Args(new LatinoString("Elige"), Lista("Uno", "Dos", "Tres"),
                new LatinoString("T")))).Value);

        var multiple = Assert.IsType<LatinoList>(DialogosPlugin.Elegir(interp,
            TestHelpers.Args(new LatinoString("Elige varias"), Lista("Uno", "Dos", "Tres"),
                new LatinoString("T"), new LatinoBoolean(true))));
        Assert.Equal(2, multiple.Elements.Count);
        Assert.Equal("Uno", ((LatinoString)multiple.Elements[0]).Value);
        Assert.Equal("Tres", ((LatinoString)multiple.Elements[1]).Value);

        var color = Assert.IsType<LatinoDictionary>(DialogosPlugin.Color(interp, []));
        Assert.Equal("#FF8000", ((LatinoString)color.Pairs[new LatinoString("hex")]).Value);

        var fecha = Assert.IsType<LatinoDictionary>(DialogosPlugin.Fecha(interp, []));
        Assert.Equal("2026-12-21", ((LatinoString)fecha.Pairs[new LatinoString("texto")]).Value);

        var capturado = salidaNueva.ToString();
        Assert.Contains("Opciones: [S]í / [N]o", capturado, StringComparison.Ordinal);
        Assert.Contains("(entrada oculta)", capturado, StringComparison.Ordinal);
        Assert.Contains("1) Guardar", capturado, StringComparison.Ordinal);
        Assert.Contains("> ", capturado, StringComparison.Ordinal);

        // clave no expone la contraseña en la salida capturada
        Assert.DoesNotContain("secreto123", capturado, StringComparison.Ordinal);

        // el stream inicial no recibió nada: el backend ya no lo tiene congelado
        Assert.Equal(string.Empty, salidaInicial.ToString());

        DialogosPlugin.ReiniciarParaTests();
    }

    // ------------------------------------------------------------- restauración

    [Fact]
    public void RestaurarOutEInIniciales_VuelveAUsarLosStreamsIniciales()
    {
        var (interp, salidaInicial, entradaInicial) = ConfigurarUnaVez();

        // Primero con streams nuevos
        var salidaNueva = new StringWriter();
        interp.Out = salidaNueva;
        interp.In = new StringReader("nuevo\n");
        Assert.Equal("nuevo", Assert.IsType<LatinoString>(DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("Nombre")))).Value);
        Assert.Contains("Nombre", salidaNueva.ToString(), StringComparison.Ordinal);

        // Restaurar los iniciales
        interp.Out = salidaInicial;
        interp.In = entradaInicial;

        var resultado = DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("Nombre")));

        Assert.Equal("inicial", Assert.IsType<LatinoString>(resultado).Value);
        Assert.Contains("Nombre", salidaInicial.ToString(), StringComparison.Ordinal);

        DialogosPlugin.ReiniciarParaTests();
    }

    // --------------------------------------------------- tiempo límite tras el fix

    private sealed class LectorBloqueante : TextReader
    {
        public override string? ReadLine()
        {
            Thread.Sleep(3000);
            return null;
        }
    }

    [Fact]
    public void LectorBloqueanteConTiempoLimite_CancelaSinColgarTrasElCambio()
    {
        DialogosPlugin.ReiniciarParaTests();
        var interp = new Interpreter
        {
            Out = new StringWriter(),
            In = new LectorBloqueante()
        };
        DialogosPlugin.Configurar(interp,
            TestHelpers.Args(Opciones(
                ("forzar_consola", new LatinoBoolean(true)),
                ("tiempo_limite", new LatinoNumber(50)))));

        var cronometro = Stopwatch.StartNew();
        var resultado = DialogosPlugin.Pedir(interp,
            TestHelpers.Args(new LatinoString("Nombre")));
        cronometro.Stop();

        Assert.IsType<LatinoNull>(resultado);
        Assert.True(cronometro.Elapsed.TotalSeconds < 2,
            $"La lectura tardó {cronometro.Elapsed.TotalSeconds:F2}s a pesar del límite de 50ms");

        DialogosPlugin.ReiniciarParaTests();
    }
}
