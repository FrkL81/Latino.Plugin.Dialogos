using Latino.Core.Runtime;
using Latino.Plugin.Dialogos.Backends;

namespace Latino.Plugin.Dialogos;

/// <summary>
/// Selecciona el backend de acuerdo con el sistema operativo, la configuración
/// y la disponibilidad real de entorno gráfico.
/// </summary>
internal static class BackendFactory
{
    public static IDialogBackend Crear(DialogConfig config, Interpreter? interp = null)
    {
        if (config.ForzarConsola || config.ModoHeadless)
            return new ConsoleFallbackBackend(interp ?? new Interpreter(), config);

        if (!Environment.UserInteractive)
            return ConsolaOError(config, interp, "no hay sesión interactiva disponible");

        if (OperatingSystem.IsWindows())
            return new WindowsBackend(config);

        if (OperatingSystem.IsMacOS())
            return new MacOsBackend(config);

        if (OperatingSystem.IsLinux())
        {
            var display = Environment.GetEnvironmentVariable("DISPLAY");
            var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            if (string.IsNullOrWhiteSpace(display) && string.IsNullOrWhiteSpace(wayland))
                return ConsolaOError(config, interp, "no hay DISPLAY ni WAYLAND_DISPLAY");

            var herramienta = LinuxBackend.DetectarHerramienta();
            if (herramienta is null)
                return ConsolaOError(config, interp, "no hay zenity, kdialog ni yad en PATH");

            return new LinuxBackend(herramienta.Value, config);
        }

        return ConsolaOError(config, interp, "sistema operativo sin backend gráfico conocido");
    }

    private static IDialogBackend ConsolaOError(
        DialogConfig config, Interpreter? interp, string motivo)
    {
        if (config.FallbackConsola)
            return new ConsoleFallbackBackend(interp ?? new Interpreter(), config);

        throw new RuntimeError(
            null!,
            $"No se puede mostrar el diálogo: {motivo}. Habilita 'fallback_consola' o usa 'forzar_consola'.");
    }
}
