namespace Latino.Plugin.Dialogos;

/// <summary>
/// Estado de configuración activo del plugin. Es inmutable desde fuera:
/// <see cref="DialogosPlugin"/> trabaja siempre sobre copias y las publica de una vez.
/// </summary>
internal sealed record DialogConfig
{
    public const string TemaSistema = "sistema";
    public const string TemaClaro = "claro";
    public const string TemaOscuro = "oscuro";

    public static readonly string[] TemasValidos = [TemaSistema, TemaClaro, TemaOscuro];

    public string Tema { get; init; } = TemaSistema;
    public bool FallbackConsola { get; init; } = true;
    public bool ForzarConsola { get; init; }

    /// <summary>Milisegundos antes de cancelar automáticamente; 0 significa sin límite.</summary>
    public int TiempoLimiteMs { get; init; }

    /// <summary>La variable de entorno equivale a <c>forzar_consola: cierto</c>.</summary>
    public bool ModoHeadless =>
        Environment.GetEnvironmentVariable("LATINO_DIALOGOS_HEADLESS") == "1";
}
