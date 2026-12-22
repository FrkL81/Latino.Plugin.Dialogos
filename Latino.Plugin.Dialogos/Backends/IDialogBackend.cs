namespace Latino.Plugin.Dialogos.Backends;

/// <summary>
/// Abstracción de todos los diálogos del plugin. Todas las implementaciones son
/// síncronas y devuelven <c>null</c> cuando el usuario cancela (X / Esc / Cancelar).
/// </summary>
internal interface IDialogBackend
{
    string Nombre { get; }

    bool Mensaje(string texto, string titulo, string icono);

    bool Confirmar(string texto, string titulo, string tipo);

    string? Preguntar(string texto, string titulo, IReadOnlyList<string> botones, string icono);

    string? Pedir(string texto, string titulo, string valorDefecto, bool oculto, bool multilinea = false);

    /// <summary>Devuelve las etiquetas elegidas (una cuando <paramref name="multiple"/> es falso).</summary>
    IReadOnlyList<string>? Elegir(string texto, IReadOnlyList<string> opciones, string titulo, bool multiple);

    /// <summary>Devuelve una o varias rutas; <c>null</c> si se canceló.</summary>
    IReadOnlyList<string>? AbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "");

    string? GuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "");

    string? Carpeta(string titulo, string rutaInicial);

    /// <summary>Notificación no bloqueante; <c>falso</c> si no pudo emitirse.</summary>
    bool Notificar(string texto, string titulo, string icono);

    /// <summary>Visor de texto con botones Cerrar y Copiar.</summary>
    bool Texto(string contenido, string titulo);

    /// <summary>Selector de color; <c>null</c> si se canceló.</summary>
    ColorRgb? Color(string titulo, string colorInicial);

    /// <summary>Selector de fecha; <c>null</c> si se canceló.</summary>
    FechaValor? Fecha(string titulo, FechaValor inicial);
}
