using System.ComponentModel;
using System.Runtime.InteropServices;
using Latino.Core.Runtime;

namespace Latino.Plugin.Dialogos;

/// <summary>
/// Traduce excepciones técnicas del SO / CLR a mensajes en español dentro de un
/// <see cref="RuntimeError"/>. Los <see cref="RuntimeError"/> propios se propagan
/// sin alterar para no perder el mensaje original.
/// </summary>
internal static class ErroresSistema
{
    /// <summary>Último mensaje traducido; lo expone <c>dialogos.diagnostico()</c>.</summary>
    public static string UltimoError { get; private set; } = string.Empty;

    public static void RegistrarError(string mensaje) => UltimoError = mensaje ?? string.Empty;

    public static void ReiniciarDiagnostico() => UltimoError = string.Empty;

    public static RuntimeError Envolver(string contexto, Exception ex)
    {
        if (ex is RuntimeError propio)
        {
            RegistrarError(propio.Message);
            return propio;
        }

        var detalle = ex switch
        {
            EntryPointNotFoundException =>
                $"no se encontró una función del sistema ({ex.Message})",
            DllNotFoundException =>
                $"no se encontró la biblioteca del sistema ({ex.Message})",
            Win32Exception win32 =>
                $"el sistema devolvió el error {win32.NativeErrorCode} ({win32.Message})",
            UnauthorizedAccessException =>
                "permiso denegado al acceder al recurso",
            InvalidOperationException =>
                $"operación inválida ({ex.Message})",
            BadImageFormatException =>
                $"formato de biblioteca incompatible ({ex.Message})",
            _ => ex.Message
        };

        var mensaje = $"{contexto}: {detalle}";
        RegistrarError(mensaje);
        return new RuntimeError(null!, mensaje);
    }

    public static RuntimeError SinHerramienta(string herramienta)
    {
        var mensaje = $"No se encontró la herramienta gráfica '{herramienta}'. " +
                      "Instálala o habilita 'fallback_consola' / 'forzar_consola'.";
        RegistrarError(mensaje);
        return new RuntimeError(null!, mensaje);
    }
}
