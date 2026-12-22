using System.Globalization;
using Latino.Core.Runtime;
using Latino.Core.Types;

namespace Latino.Plugin.Dialogos.Tests;

internal static class TestHelpers
{
    public static (Interpreter Interp, StringWriter Salida) CrearInterprete(string entrada = "")
    {
        var salida = new StringWriter(CultureInfo.InvariantCulture);
        var interp = new Interpreter
        {
            Out = salida,
            In = new StringReader(entrada)
        };
        return (interp, salida);
    }

    public static List<LatinoObject> Args(params LatinoObject[] args) => [.. args];

    public static Dictionary<LatinoObject, LatinoObject> NuevoDiccionario() =>
        new(LatinoObjectComparer.Instance);

    public static void ReiniciarEnModoConsola()
    {
        DialogosPlugin.ReiniciarParaTests();
        var (interp, _) = CrearInterprete();
        var opciones = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("forzar_consola")] = new LatinoBoolean(true)
        };
        DialogosPlugin.Configurar(interp, Args(new LatinoDictionary(opciones)));
    }
}
