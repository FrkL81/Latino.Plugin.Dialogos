using Latino.Core.Runtime;
using Latino.Core.Types;

namespace Latino.Plugin.Dialogos;

/// <summary>
/// Validación centralizada de argumentos. Toda falla se reporta como
/// <see cref="RuntimeError"/> con mensaje en español, nunca como excepción de .NET.
/// </summary>
internal static class Argumentos
{
    public static string Cadena(
        List<LatinoObject> args, int indice, string nombreFuncion, string nombreArgumento, string? valorDefecto = null)
    {
        if (indice >= args.Count)
        {
            if (valorDefecto is not null)
                return valorDefecto;

            throw new RuntimeError(
                null!, $"{nombreFuncion}() requiere el argumento '{nombreArgumento}'");
        }

        if (args[indice] is not LatinoString cadena)
            throw new RuntimeError(
                null!, $"{nombreFuncion}(): '{nombreArgumento}' debe ser una cadena de texto");

        return cadena.Value;
    }

    public static bool Logico(
        List<LatinoObject> args, int indice, string nombreFuncion, string nombreArgumento, bool valorDefecto)
    {
        if (indice >= args.Count)
            return valorDefecto;

        if (args[indice] is not LatinoBoolean booleano)
            throw new RuntimeError(
                null!, $"{nombreFuncion}(): '{nombreArgumento}' debe ser cierto o falso");

        return booleano.Value;
    }

    public static IReadOnlyList<string> ListaDeCadenas(
        List<LatinoObject> args,
        int indice,
        string nombreFuncion,
        string nombreArgumento,
        IReadOnlyList<string>? valorDefecto = null,
        int minimo = 1,
        int maximo = int.MaxValue)
    {
        if (indice >= args.Count)
        {
            if (valorDefecto is not null)
                return valorDefecto;

            throw new RuntimeError(
                null!, $"{nombreFuncion}() requiere el argumento '{nombreArgumento}'");
        }

        if (args[indice] is not LatinoList lista)
            throw new RuntimeError(
                null!, $"{nombreFuncion}(): '{nombreArgumento}' debe ser una lista de cadenas");

        var elementos = new List<string>(lista.Elements.Count);
        foreach (var elemento in lista.Elements)
        {
            if (elemento is not LatinoString cadena)
                throw new RuntimeError(
                    null!, $"{nombreFuncion}(): todos los elementos de '{nombreArgumento}' deben ser cadenas");

            elementos.Add(cadena.Value);
        }

        if (elementos.Count < minimo || elementos.Count > maximo)
            throw new RuntimeError(
                null!,
                $"{nombreFuncion}(): '{nombreArgumento}' debe tener entre {minimo} y {maximo} elementos");

        return elementos;
    }

    public static string Opcion(
        List<LatinoObject> args,
        int indice,
        string nombreFuncion,
        string nombreArgumento,
        string valorDefecto,
        IReadOnlyCollection<string> permitidas)
    {
        var valor = Cadena(args, indice, nombreFuncion, nombreArgumento, valorDefecto);

        if (!permitidas.Contains(valor))
            throw new RuntimeError(
                null!,
                $"{nombreFuncion}(): '{nombreArgumento}' debe ser uno de: {string.Join(", ", permitidas)}");

        return valor;
    }

    public static void RangoArgumentos(
        List<LatinoObject> args, int minimo, int maximo, string nombreFuncion)
    {
        if (args.Count < minimo || args.Count > maximo)
            throw new RuntimeError(
                null!,
                $"{nombreFuncion}() acepta entre {minimo} y {maximo} argumentos (se recibieron {args.Count})");
    }
}
