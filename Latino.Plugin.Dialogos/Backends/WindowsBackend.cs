using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Latino.Core.Runtime;
using Microsoft.Win32;

namespace Latino.Plugin.Dialogos.Backends;

/// <summary>
/// Backend de Windows sin WinForms: ventanas Win32 propias creadas en un hilo STA,
/// con tema claro/oscuro real (registro + DWM + WM_CTLCOLOR* + WM_DRAWITEM),
/// escalado DPI y selectores nativos de archivo y carpeta.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsBackend : IDialogBackend
{
    private readonly DialogConfig _config;

    public WindowsBackend(DialogConfig? config = null)
    {
        _config = config ?? new DialogConfig();
    }

    public string Nombre => "Windows (Win32)";

    public bool Mensaje(string texto, string titulo, string icono) =>
        EjecutarSTA(() => Mostrar(texto, titulo, icono, TipoDialogo.Mensaje,
            ["Aceptar"], string.Empty, null, false).Aceptado);

    public bool Confirmar(string texto, string titulo, string tipo) =>
        EjecutarSTA(() => Mostrar(texto, titulo, "pregunta", TipoDialogo.Confirmar,
            tipo == "aceptar_cancelar" ? ["Aceptar", "Cancelar"] : ["Sí", "No"],
            string.Empty, null, false).Aceptado);

    public string? Preguntar(string texto, string titulo, IReadOnlyList<string> botones, string icono) =>
        EjecutarSTA(() => Mostrar(texto, titulo, icono, TipoDialogo.Preguntar,
            botones, string.Empty, null, false).Texto);

    public string? Pedir(
        string texto, string titulo, string valorDefecto, bool oculto, bool multilinea = false) =>
        EjecutarSTA(() => Mostrar(texto, titulo, "ninguno", oculto ? TipoDialogo.Clave : TipoDialogo.Pedir,
            ["Aceptar", "Cancelar"], valorDefecto, null, false, multilinea).Texto);

    public IReadOnlyList<string>? Elegir(
        string texto, IReadOnlyList<string> opciones, string titulo, bool multiple) =>
        EjecutarSTA(() => Mostrar(texto, titulo, "ninguno", TipoDialogo.Elegir,
            ["Aceptar", "Cancelar"], string.Empty, opciones, multiple).Items);

    public IReadOnlyList<string>? AbrirArchivo(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "") =>
        EjecutarSTA(() => AbrirArchivoSTA(titulo, filtros, multiple, rutaInicial));

    public string? GuardarArchivo(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "") =>
        EjecutarSTA(() => GuardarArchivoSTA(titulo, nombreSugerido, filtros, rutaInicial));

    public string? Carpeta(string titulo, string rutaInicial) =>
        EjecutarSTA(() => CarpetaSTA(titulo, rutaInicial));

    internal static bool UsarTemaOscuro(string tema)
    {
        if (tema == DialogConfig.TemaOscuro) return true;
        if (tema == DialogConfig.TemaClaro) return false;

        try
        {
            using var clave = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return clave?.GetValue("AppsUseLightTheme") is int valor && valor == 0;
        }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver(
                "No se pudo leer el tema del sistema Windows", ex);
        }
    }

    /// <summary>
    /// Helper testable: calcula el área cliente con la MISMA función unificada
    /// que usa <see cref="Mostrar"/>, sin necesidad de fuente GDI.
    /// </summary>
    internal static (int Ancho, int Alto) CalcularTamano(
        string texto, bool conEntrada, int lineasBoton, double escala)
    {
        var botones = Enumerable.Range(0, Math.Max(1, lineasBoton))
            .Select(_ => "Aceptar").ToArray();
        var tipo = conEntrada ? TipoDialogo.Pedir : TipoDialogo.Mensaje;
        var layout = CalcularLayout(texto, "ninguno", tipo, botones, [], IntPtr.Zero, escala);
        return (layout.AnchoCliente, layout.AltoCliente);
    }

    /// <summary>
    /// Única fuente de verdad de la maquetación: todos los controles se colocan
    /// con estos valores, de modo que no puede haber desacople ni solapamientos.
    /// </summary>
    internal static LayoutDialogo CalcularLayout(
        string texto,
        string icono,
        TipoDialogo tipo,
        IReadOnlyList<string> botones,
        IReadOnlyList<string> opciones,
        IntPtr fuente,
        double escala,
        bool multilinea = false)
    {
        int S(double valor) => (int)Math.Round(valor * escala, MidpointRounding.AwayFromZero);

        var margen = S(20);
        var tamIcono = icono == "ninguno" ? 0 : S(32);
        var huecoIcono = tamIcono > 0 ? S(16) : 0;
        var pantallaAncha = OperatingSystem.IsWindows()
            ? Native.GetSystemMetrics(Native.SM_CXSCREEN) : 1920;

        var anchoMaxTexto = Math.Max(S(220), (int)(pantallaAncha * 0.6));
        var (wTexto, hTexto) = MedirTexto(texto, fuente, anchoMaxTexto, escala);

        var anchosBoton = new List<int>(Math.Max(1, botones.Count));
        foreach (var boton in botones)
        {
            var (wBoton, _) = MedirTexto(boton, fuente, 10000, escala);
            anchosBoton.Add(Math.Max(S(84), wBoton + S(32)));
        }
        if (anchosBoton.Count == 0) anchosBoton.Add(S(84));

        var altoBoton = S(30);
        var separacionBoton = S(8);
        var anchoFilaBotones = anchosBoton.Sum() +
                              (anchosBoton.Count - 1) * separacionBoton;

        var anchoContenido = tamIcono + huecoIcono + Math.Max(wTexto, S(160));

        // En Elegir, una opción más larga que el encabezado no debe quedar
        // apretada: se mide cada opción y se suma espacio para scroll/márgenes.
        if (tipo == TipoDialogo.Elegir && opciones.Count > 0)
        {
            var anchoOpciones = 0;
            foreach (var opcion in opciones)
            {
                var (wOpcion, _) = MedirTexto(opcion, fuente, anchoMaxTexto, escala);
                anchoOpciones = Math.Max(anchoOpciones, wOpcion);
            }
            anchoContenido = Math.Max(anchoContenido, anchoOpciones + S(36));
        }

        var tope = Math.Max(S(320), (int)(pantallaAncha * 0.85));
        var anchoCliente = Math.Min(tope,
            Math.Max(S(320), 2 * margen + Math.Max(anchoContenido, anchoFilaBotones)));

        // Si el tope de pantalla recortó la fila, comprimimos los botones para
        // que nunca desborden hacia la izquierda ni pisen el contenido.
        var disponibleBotones = anchoCliente - 2 * margen;
        if (anchoFilaBotones > disponibleBotones)
        {
            var espacioBotones = disponibleBotones -
                                 (anchosBoton.Count - 1) * separacionBoton;
            var factor = (double)espacioBotones / anchosBoton.Sum();
            for (var i = 0; i < anchosBoton.Count; i++)
                anchosBoton[i] = Math.Max(S(60),
                    (int)Math.Floor(anchosBoton[i] * factor));
            anchoFilaBotones = anchosBoton.Sum() +
                              (anchosBoton.Count - 1) * separacionBoton;
        }

        var altoContenido = Math.Max(tamIcono, hTexto);
        var yIcono = margen + (altoContenido - tamIcono) / 2;
        var yTexto = margen + (altoContenido - hTexto) / 2;
        var xIcono = margen;
        var xTexto = margen + tamIcono + huecoIcono;
        var anchoTexto = Math.Max(S(160), anchoCliente - xTexto - margen);

        var y = margen + altoContenido;
        var yEntrada = 0;
        var altoEntrada = 0;
        if (tipo is TipoDialogo.Pedir or TipoDialogo.Clave)
        {
            y += S(12);
            yEntrada = y;
            altoEntrada = multilinea && tipo == TipoDialogo.Pedir ? S(120) : S(26);
            y += altoEntrada;
        }

        var yLista = 0;
        var altoLista = 0;
        if (tipo == TipoDialogo.Elegir)
        {
            y += S(12);
            yLista = y;
            altoLista = Math.Clamp(opciones.Count * S(20) + S(8), S(60), S(180));
            y += altoLista;
        }

        var yBotones = y + S(20);
        var altoCliente = yBotones + altoBoton + margen;
        var xBotones = anchoCliente - margen - anchoFilaBotones;

        return new LayoutDialogo(
            AnchoCliente: anchoCliente, AltoCliente: altoCliente,
            Margen: margen, TamIcono: tamIcono, XIcono: xIcono, YIcono: yIcono,
            XTexto: xTexto, YTexto: yTexto, AnchoTexto: anchoTexto, AltoTexto: hTexto,
            AltoContenido: altoContenido,
            YEntrada: yEntrada, AltoEntrada: altoEntrada,
            YLista: yLista, AltoLista: altoLista,
            YBotones: yBotones, AltoBoton: altoBoton,
            AnchoFilaBotones: anchoFilaBotones, XBotones: xBotones,
            AnchosBoton: anchosBoton.ToArray());
    }

    /// <summary>
    /// Mide ancho y alto reales con la fuente aplicada. Con <c>fuente == 0</c>
    /// usa una estimación determinista, útil para tests sin GDI.
    /// </summary>
    private static (int Ancho, int Alto) MedirTexto(
        string texto, IntPtr fuente, int anchoMaximo, double escala)
    {
        var contenido = texto ?? string.Empty;
        var lineas = contenido.Replace("\r\n", "\n").Split('\n');
        var altoLinea = (int)Math.Round(18 * escala, MidpointRounding.AwayFromZero);

        if (fuente != IntPtr.Zero && OperatingSystem.IsWindows())
        {
            var dc = Native.GetDC(IntPtr.Zero);
            if (dc != IntPtr.Zero)
            {
                var anterior = IntPtr.Zero;
                try
                {
                    anterior = Native.SelectObject(dc, fuente);

                    // DT_CALCRECT | DT_WORDBREAK conserva rect.Right = anchoMaximo
                    // cuando hay '\n', inflando el diálogo. Primero se mide cada
                    // línea en modo SINGLELINE para obtener el ancho natural.
                    var anchoNatural = 0;
                    foreach (var linea in lineas)
                    {
                        var rectLinea = new RECT
                        {
                            Left = 0, Top = 0, Right = Math.Max(40, anchoMaximo), Bottom = 0
                        };
                        Native.DrawTextW(dc, linea, -1, ref rectLinea,
                            Native.DT_CALCRECT | Native.DT_SINGLELINE |
                            Native.DT_NOPREFIX | Native.DT_EXPANDTABS);
                        anchoNatural = Math.Max(anchoNatural, rectLinea.Right - rectLinea.Left);
                    }
                    anchoNatural = Math.Min(anchoMaximo, anchoNatural);

                    var rect = new RECT
                    {
                        Left = 0, Top = 0,
                        Right = Math.Max(40, anchoNatural), Bottom = 0
                    };
                    Native.DrawTextW(dc, contenido, -1, ref rect,
                        Native.DT_CALCRECT | Native.DT_WORDBREAK |
                        Native.DT_NOPREFIX | Native.DT_EXPANDTABS);

                    return (
                        Math.Min(rect.Right - rect.Left + 2, anchoMaximo + 2),
                        Math.Max(altoLinea, rect.Bottom - rect.Top + 2));
                }
                finally
                {
                    if (anterior != IntPtr.Zero) Native.SelectObject(dc, anterior);
                    Native.ReleaseDC(IntPtr.Zero, dc);
                }
            }
        }

        return (
            Math.Min((int)Math.Ceiling(lineas.Max(l => l.Length) * 7.2 * escala) + 2,
                anchoMaximo + 2),
            Math.Max(altoLinea, lineas.Length * altoLinea + 2));
    }

    /// <summary>
    /// Construye lpstrFilter para OPENFILENAMEW: pares "descripción\0patrón\0"
    /// terminados en doble NUL.
    /// </summary>
    internal static string ConstruirFiltroWin32(IReadOnlyList<string>? filtros)
    {
        if (filtros is null || filtros.Count == 0)
            return "Todos los archivos (*.*)\0*.*\0\0";

        var descripcion = string.Join(";", filtros);
        var patrones = string.Join(";", filtros);
        return $"Archivos ({descripcion})\0{patrones}\0Todos los archivos (*.*)\0*.*\0\0";
    }

    /// <summary>
    /// Interpreta el buffer de OPENFILENAMEW con OFN_ALLOWMULTISELECT:
    /// un único archivo viene como ruta completa; varios vienen como
    /// "directorio\0archivo1\0archivo2\0\0".
    /// </summary>
    internal static IReadOnlyList<string>? ParsearBufferMultiArchivo(string crudo)
    {
        if (string.IsNullOrEmpty(crudo))
            return null;

        var fin = crudo.IndexOf("\0\0", StringComparison.Ordinal);
        var util = fin >= 0 ? crudo[..fin] : crudo;
        var segmentos = util.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s.Length > 0)
            .ToArray();

        if (segmentos.Length == 0)
            return null;

        if (segmentos.Length == 1)
            return new[] { segmentos[0] };

        var directorio = segmentos[0];
        return segmentos.Skip(1)
            .Select(nombre => Path.IsPathRooted(nombre) ? nombre : Path.Combine(directorio, nombre))
            .ToArray();
    }

    private ResultadoDialogo Mostrar(
        string texto,
        string titulo,
        string icono,
        TipoDialogo tipo,
        IReadOnlyList<string> botones,
        string valorDefecto,
        IReadOnlyList<string>? opciones,
        bool multiple,
        bool multilinea = false)
    {
        var oscuro = UsarTemaOscuro(_config.Tema);
        var colores = oscuro
            ? new ColoresTema(
                0x00202020, 0x00F3F3F3, 0x002B2B2B, 0x005A5A5A, 0x003A3A3A,
                0x00333333, 0x005A5A5A, 0x00F3F3F3, 0x002A2A2A)
            : new ColoresTema(
                0x00F5F5F5, 0x001A1A1A, 0x00FFFFFF, 0x00C2C2C2, 0x00D8D8D8,
                0x00F3F3F3, 0x00C2C2C2, 0x001A1A1A, 0x00E0E0E0);
        var exEstilo = icono == "ninguno"
            ? ExEstiloVentana
            : Native.WS_EX_CONTROLPARENT;

        var dpiInicial = Native.GetDpiForSystem();
        if (dpiInicial == 0) dpiInicial = 96;
        var escalaInicial = dpiInicial / 96.0;
        var layoutInicial = CalcularLayout(
            texto, icono, tipo, botones, opciones ?? [], IntPtr.Zero, escalaInicial);
        var rectInicial = new RECT
        {
            Left = 0, Top = 0, Right = layoutInicial.AnchoCliente,
            Bottom = (int)(260 * escalaInicial)
        };
        Native.AdjustWindowRectEx(ref rectInicial, EstiloVentana, false, exEstilo);

        var estado = new EstadoDialogo
        {
            Colores = colores,
            EsOscuro = oscuro,
            Tipo = tipo,
            Botones = botones,
            Opciones = opciones ?? [],
            Multiple = multiple,
            Multilinea = multilinea && tipo == TipoDialogo.Pedir,
            Acento = ColorAcento(),
            Resultado = new ResultadoDialogo(false, null, null)
        };

        if (!ClaseRegistrada)
            RegistrarClase();

        var hwnd = Native.CreateWindowExW(
            exEstilo, NombreClase, titulo ?? "Latino.NET", EstiloVentana,
            0, 0, rectInicial.Right - rectInicial.Left, rectInicial.Bottom - rectInicial.Top,
            IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandleW(null), IntPtr.Zero);

        if (hwnd == IntPtr.Zero)
            throw new RuntimeError(null!,
                $"No se pudo crear la ventana de diálogo (error de Win32 {Marshal.GetLastWin32Error()}).");

        lock (Estados)
            Estados[hwnd] = estado;

        try
        {
            AplicarAtributosDwm(hwnd, oscuro);

            estado.Brush = Native.CreateSolidBrush(colores.Fondo);
            estado.BrushInput = Native.CreateSolidBrush(colores.FondoInput);
            estado.BrushBorde = Native.CreateSolidBrush(colores.Borde);
            estado.BrushSeleccion = Native.CreateSolidBrush(colores.Seleccion);

            // DPI de la ventana ya creada: no alteramos el modo global de latino.exe.
            uint dpi = 0;
            try { dpi = Native.GetDpiForWindow(hwnd); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            if (dpi == 0) dpi = Native.GetDpiForSystem();
            if (dpi == 0) dpi = 96;
            var escala = dpi / 96.0;

            estado.Fuente = CrearFuente(escala);
            var layout = CalcularLayout(
                texto, icono, tipo, botones, estado.Opciones, estado.Fuente, escala, multilinea);
            estado.Layout = layout;

            var rect = new RECT
            {
                Left = 0, Top = 0, Right = layout.AnchoCliente, Bottom = layout.AltoCliente
            };
            Native.AdjustWindowRectEx(ref rect, EstiloVentana, false, exEstilo);
            Centrar(hwnd, rect.Right - rect.Left, rect.Bottom - rect.Top);

            // Iconos modernos: grande para el cuerpo, pequeño para la barra de título.
            (estado.Icono, estado.PropiedadIcono) = ObtenerIcono(icono, pequeno: false);
            (estado.IconoPequeno, estado.PropiedadIconoPequeno) = ObtenerIcono(icono, pequeno: true);
            if (icono != "ninguno" && estado.Icono != IntPtr.Zero)
            {
                Native.SendMessageW(hwnd, Native.WM_SETICON, (IntPtr)Native.ICON_SMALL,
                    estado.IconoPequeno != IntPtr.Zero ? estado.IconoPequeno : estado.Icono);
                Native.SendMessageW(hwnd, Native.WM_SETICON, (IntPtr)Native.ICON_BIG,
                    estado.Icono);
            }

            // Sin control STATIC de icono: se pinta en WM_PAINT con DrawIconEx.
            CrearControl(hwnd, "STATIC", texto ?? string.Empty, IdTexto,
                Native.WS_CHILD | Native.WS_VISIBLE | Native.SS_LEFT | Native.SS_NOPREFIX,
                layout.XTexto, layout.YTexto, layout.AnchoTexto, layout.AltoTexto, Native.WS_EX_LEFT);

            if (tipo == TipoDialogo.Elegir)
            {
                var estiloLista = Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP |
                                  Native.WS_BORDER | Native.WS_VSCROLL | Native.LBS_NOTIFY;
                if (multiple)
                    estiloLista |= Native.LBS_EXTENDEDSEL | Native.LBS_MULTIPLESEL;

                estado.Lista = CrearControl(hwnd, "LISTBOX", "", IdLista, estiloLista,
                    layout.Margen, layout.YLista,
                    Math.Max(S(160, escala), layout.AnchoCliente - 2 * layout.Margen),
                    layout.AltoLista, Native.WS_EX_CLIENTEDGE);
                foreach (var opcion in estado.Opciones)
                {
                    var buffer = new StringBuilder(opcion);
                    Native.SendMessageW(estado.Lista, Native.LB_ADDSTRING, IntPtr.Zero, buffer);
                }
                if (!multiple && estado.Opciones.Count > 0)
                    Native.SendMessageW(estado.Lista, Native.LB_SETCURSEL, IntPtr.Zero, IntPtr.Zero);
            }
            else if (tipo is TipoDialogo.Pedir or TipoDialogo.Clave)
            {
                var estilo = Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP |
                             Native.WS_BORDER | Native.ES_AUTOHSCROLL;
                if (tipo == TipoDialogo.Clave) estilo |= Native.ES_PASSWORD;
                if (multilinea && tipo == TipoDialogo.Pedir)
                    estilo |= Native.ES_MULTILINE | Native.ES_WANTRETURN |
                              Native.ES_AUTOVSCROLL | Native.WS_VSCROLL;

                var valorEdit = valorDefecto ?? string.Empty;
                if (multilinea && tipo == TipoDialogo.Pedir)
                    valorEdit = NormalizarParaEdit(valorEdit);

                estado.Edit = CrearControl(hwnd, "EDIT", valorEdit, IdEdit, estilo,
                    layout.Margen, layout.YEntrada,
                    Math.Max(S(160, escala), layout.AnchoCliente - 2 * layout.Margen),
                    layout.AltoEntrada, Native.WS_EX_CLIENTEDGE);
            }

            var xBoton = layout.XBotones;
            for (var i = 0; i < botones.Count; i++)
            {
                var boton = CrearControl(hwnd, "BUTTON", botones[i], 2000 + i,
                    Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP | Native.BS_OWNERDRAW,
                    xBoton, layout.YBotones, layout.AnchosBoton[i], layout.AltoBoton, Native.WS_EX_LEFT);
                xBoton += layout.AnchosBoton[i] + S(8, escala);
                if (i == 0) estado.BotonPorDefecto = boton;
            }

            AplicarFuente(hwnd, estado.Fuente);
            if (tipo == TipoDialogo.Elegir && oscuro && estado.Lista != IntPtr.Zero)
                Native.SetWindowTheme(estado.Lista, "DarkMode_Explorer", null);
            if (estado.Multilinea && oscuro && estado.Edit != IntPtr.Zero)
                Native.SetWindowTheme(estado.Edit, "DarkMode_Explorer", null);

            Native.ShowWindow(hwnd, Native.SW_SHOW);
            // Primer plano antes de dar el foco: SetFocus requiere ventana activa.
            Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x0003);
            Native.SetForegroundWindow(hwnd);
            Native.UpdateWindow(hwnd);

            var foco = estado.Edit != IntPtr.Zero ? estado.Edit
                : estado.Lista != IntPtr.Zero ? estado.Lista
                : estado.BotonPorDefecto;
            Native.SetFocus(foco);
            if (estado.Edit != IntPtr.Zero)
                Native.SendMessageW(estado.Edit, Native.EM_SETSEL, IntPtr.Zero, (IntPtr)(-1));

            if (_config.TiempoLimiteMs > 0)
                Native.SetTimer(hwnd, IdTemporizador, (uint)_config.TiempoLimiteMs, IntPtr.Zero);

            var msg = new MSG();
            int codigo;
            while ((codigo = Native.GetMessageW(ref msg, IntPtr.Zero, 0, 0)) != 0)
            {
                if (codigo == -1) break;
                // Esc se intercepta antes de IsDialogMessageW para que siempre cancele.
                if (msg.message == Native.WM_KEYDOWN && msg.wParam.ToInt64() == Native.VK_ESCAPE)
                {
                    Native.PostMessageW(hwnd, Native.WM_COMMAND, (IntPtr)Native.IDCANCEL, IntPtr.Zero);
                    continue;
                }
                if (!Native.IsDialogMessageW(hwnd, ref msg))
                {
                    Native.TranslateMessage(ref msg);
                    Native.DispatchMessageW(ref msg);
                }
            }

            if (estado.Error is not null)
                throw ErroresSistema.Envolver(
                    "Error en el procedimiento de ventana de Windows", estado.Error);
        }
        finally
        {
            Native.KillTimer(hwnd, IdTemporizador);
            lock (Estados)
                Estados.Remove(hwnd);

            foreach (var brush in new[]
                     { estado.Brush, estado.BrushInput, estado.BrushBorde, estado.BrushSeleccion })
                if (brush != IntPtr.Zero) Native.DeleteObject(brush);
            if (estado.Fuente != IntPtr.Zero) Native.DeleteObject(estado.Fuente);
            if (estado.PropiedadIcono && estado.Icono != IntPtr.Zero)
                Native.DestroyIcon(estado.Icono);
            if (estado.PropiedadIconoPequeno && estado.IconoPequeno != IntPtr.Zero &&
                estado.IconoPequeno != estado.Icono)
                Native.DestroyIcon(estado.IconoPequeno);
            Native.DestroyWindow(hwnd);
        }

        return estado.Resultado;
    }

    private static int S(double valor, double escala) =>
        (int)Math.Round(valor * escala, MidpointRounding.AwayFromZero);

    private static void AplicarAtributosDwm(IntPtr hwnd, bool oscuro)
    {
        try
        {
            var dark = oscuro ? 1 : 0;
            if (Native.DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                Native.DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));

            // Windows 11: esquinas redondeadas. En Windows 10 se ignora el retorno.
            var esquinas = 2; // DWMWCP_ROUND
            Native.DwmSetWindowAttribute(hwnd, 33, ref esquinas, sizeof(int));

            if (oscuro)
            {
                var captura = 0x00202020;
                var texto = 0x00F3F3F3;
                var borde = 0x00454545;
                Native.DwmSetWindowAttribute(hwnd, 35, ref captura, sizeof(int));
                Native.DwmSetWindowAttribute(hwnd, 36, ref texto, sizeof(int));
                Native.DwmSetWindowAttribute(hwnd, 34, ref borde, sizeof(int));
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static uint ColorAcento()
    {
        try
        {
            using var clave = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\DWM");
            if (clave?.GetValue("AccentColor") is int valor)
                return (uint)(valor & 0x00FFFFFF);
        }
        catch (Exception) { }
        return 0x00D47800;
    }

    /// <summary>
    /// Obtiene un icono del stock de Windows 10/11. El flag indicador distingue
    /// los handles propios (SHGetStockIconInfo) de los compartidos (LoadIconW).
    /// </summary>
    private static (IntPtr Icono, bool Propio) ObtenerIcono(string icono, bool pequeno)
    {
        if (string.IsNullOrEmpty(icono) || icono == "ninguno")
            return (IntPtr.Zero, false);

        var id = icono switch
        {
            "info" => 79,     // SIID_INFO
            "aviso" => 78,    // SIID_WARNING
            "error" => 80,    // SIID_ERROR
            "pregunta" => 23, // SIID_HELP
            _ => 79
        };
        var flags = Native.SHGSI_ICON | (pequeno ? Native.SHGSI_SMALLICON : 0u);

        try
        {
            var info = new SHSTOCKICONINFO
            {
                cbSize = (uint)Marshal.SizeOf<SHSTOCKICONINFO>(),
                szPath = string.Empty
            };
            if (Native.SHGetStockIconInfo(id, flags, ref info) == 0 && info.hIcon != IntPtr.Zero)
                return (info.hIcon, true);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }

        return (Native.LoadIconW(IntPtr.Zero, (IntPtr)IconoWin32(icono)), false);
    }

    private static IntPtr CrearControl(
        IntPtr padre, string clase, string texto, int id, uint estilo,
        int x, int y, int ancho, int alto, uint exEstilo)
    {
        var hwnd = Native.CreateWindowExW(exEstilo, clase, texto, estilo,
            x, y, ancho, alto, padre, (IntPtr)id, Native.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new RuntimeError(null!,
                $"No se pudo crear el control {clase} (error de Win32 {Marshal.GetLastWin32Error()}).");
        return hwnd;
    }

    internal static IntPtr CrearFuente(double escala)
    {
        var ncm = new NONCLIENTMETRICSW { cbSize = (uint)Marshal.SizeOf<NONCLIENTMETRICSW>() };
        if (Native.SystemParametersInfoW(Native.SPI_GETNONCLIENTMETRICS, ncm.cbSize, ref ncm, 0))
        {
            ncm.lfMessageFont.lfHeight = (int)Math.Round(ncm.lfMessageFont.lfHeight * escala);
            var fuente = Native.CreateFontIndirectW(ref ncm.lfMessageFont);
            if (fuente != IntPtr.Zero) return fuente;
        }
        return Native.GetStockObject(Native.DEFAULT_GUI_FONT);
    }

    /// <summary>Libera una fuente creada por <see cref="CrearFuente"/>.</summary>
    internal static void LiberarFuente(IntPtr fuente)
    {
        if (fuente != IntPtr.Zero) Native.DeleteObject(fuente);
    }

    private static void AplicarFuente(IntPtr hwnd, IntPtr fuente)
    {
        if (fuente == IntPtr.Zero) return;
        Native.EnumChildWindows(hwnd, (child, _) =>
        {
            Native.SendMessageW(child, Native.WM_SETFONT, fuente, (IntPtr)1);
            return true;
        }, IntPtr.Zero);
    }

    private static void Centrar(IntPtr hwnd, int ancho, int alto)
    {
        var pantallaAncha = Native.GetSystemMetrics(Native.SM_CXSCREEN);
        var pantallaAlta = Native.GetSystemMetrics(Native.SM_CYSCREEN);
        Native.MoveWindow(hwnd, (pantallaAncha - ancho) / 2, (pantallaAlta - alto) / 2,
            ancho, alto, true);
    }

    private IReadOnlyList<string>? AbrirArchivoSTA(
        string titulo, IReadOnlyList<string>? filtros, bool multiple, string rutaInicial = "")
    {
        var buffer = Marshal.AllocHGlobal(TamanoBufferArchivos * 2);
        try
        {
            Marshal.Copy(new byte[TamanoBufferArchivos * 2], 0, buffer, TamanoBufferArchivos * 2);

            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)Marshal.SizeOf<OPENFILENAMEW>(),
                lpstrFilter = ConstruirFiltroWin32(filtros),
                lpstrFile = buffer,
                nMaxFile = (uint)TamanoBufferArchivos,
                lpstrTitle = titulo,
                lpstrInitialDir = rutaInicial.Length == 0 ? null : rutaInicial,
                Flags = Native.OFN_EXPLORER | Native.OFN_PATHMUSTEXIST | Native.OFN_FILEMUSTEXIST |
                        (multiple ? Native.OFN_ALLOWMULTISELECT : 0u)
            };

            if (!Native.GetOpenFileNameW(ref ofn))
            {
                if (Native.CommDlgExtendedError() == 0)
                    return null; // el usuario pulsó Cancelar
                throw new RuntimeError(null!, "No se pudo abrir el selector de archivos de Windows.");
            }

            var crudo = Marshal.PtrToStringUni(buffer, TamanoBufferArchivos) ?? string.Empty;
            return ParsearBufferMultiArchivo(crudo);
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver("Error al abrir el selector de archivos de Windows", ex);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private string? GuardarArchivoSTA(
        string titulo, string nombreSugerido, IReadOnlyList<string>? filtros, string rutaInicial = "")
    {
        var buffer = Marshal.AllocHGlobal(TamanoBufferArchivos * 2);
        try
        {
            Marshal.Copy(new byte[TamanoBufferArchivos * 2], 0, buffer, TamanoBufferArchivos * 2);
            if (!string.IsNullOrEmpty(nombreSugerido))
                Marshal.Copy(nombreSugerido.ToCharArray(), 0, buffer, nombreSugerido.Length);

            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)Marshal.SizeOf<OPENFILENAMEW>(),
                lpstrFilter = ConstruirFiltroWin32(filtros),
                lpstrFile = buffer,
                nMaxFile = (uint)TamanoBufferArchivos,
                lpstrTitle = titulo,
                lpstrInitialDir = rutaInicial.Length == 0 ? null : rutaInicial,
                lpstrDefExt = string.Empty,
                Flags = Native.OFN_EXPLORER | Native.OFN_PATHMUSTEXIST | Native.OFN_OVERWRITEPROMPT
            };

            if (!Native.GetSaveFileNameW(ref ofn))
            {
                if (Native.CommDlgExtendedError() == 0)
                    return null;
                throw new RuntimeError(null!, "No se pudo abrir el selector de guardado de Windows.");
            }

            var crudo = Marshal.PtrToStringUni(buffer, TamanoBufferArchivos) ?? string.Empty;
            return ParsearBufferMultiArchivo(crudo)?.FirstOrDefault();
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver("Error al abrir el selector de guardado de Windows", ex);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private string? CarpetaSTA(string titulo, string rutaInicial)
    {
        try
        {
            // true significa que el diálogo COM se mostró: aunque el usuario
            // cancelara, NO se abre el respaldo SHBrowseForFolderW.
            if (MostrarDialogoCom(titulo, rutaInicial, out var ruta))
                return ruta;
            return CarpetaConShell(titulo, rutaInicial);
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver("Error al abrir el selector de carpetas de Windows", ex);
        }
    }

    /// <summary>
    /// Devuelve si el diálogo COM llegó a mostrarse. <c>ruta</c> es nula tanto
    /// si el usuario canceló como si COM no pudo crear el diálogo; el valor
    /// devuelto distingue ambos casos.
    /// </summary>
    private static bool MostrarDialogoCom(string titulo, string rutaInicial, out string? ruta)
    {
        ruta = null;
        var hr = Native.CoInitializeEx(IntPtr.Zero, Native.COINIT_APARTMENTTHREADED);
        if (hr < 0 && hr != Native.RPC_E_CHANGED_MODE)
            throw new COMException("CoInitializeEx falló", hr);
        var inicializado = hr >= 0;

        var dialogo = IntPtr.Zero;
        var item = IntPtr.Zero;
        var nombre = IntPtr.Zero;
        var carpetaInicial = IntPtr.Zero;
        IFileDialog? ifd = null;
        IShellItem? shellItem = null;
        try
        {
            var clsid = CLSID_FileOpenDialog;
            var iid = IID_IFileOpenDialog;
            hr = Native.CoCreateInstance(ref clsid, IntPtr.Zero,
                Native.CLSCTX_INPROC_SERVER, ref iid, out dialogo);
            if (hr < 0)
                return false; // COM no pudo crear el diálogo: sí aplica el respaldo

            ifd = (IFileDialog)Marshal.GetObjectForIUnknown(dialogo);
            if (ifd.GetOptions(out var ops) < 0) ops = 0;
            ifd.SetOptions(ops | Native.FOS_PICKFOLDERS | Native.FOS_FORCEFILESYSTEM);
            ifd.SetTitle(titulo);

            if (rutaInicial.Length > 0 && Directory.Exists(rutaInicial))
            {
                var iidItem = IID_IShellItem;
                if (Native.SHCreateItemFromParsingName(
                        rutaInicial, IntPtr.Zero, ref iidItem, out carpetaInicial) >= 0 &&
                    carpetaInicial != IntPtr.Zero)
                    ifd.SetFolder(carpetaInicial);
            }

            hr = ifd.Show(IntPtr.Zero);
            if (hr == unchecked((int)0x800704C7)) // ERROR_CANCELLED: el usuario cerró el diálogo
                return true;
            if (hr < 0)
                throw new COMException("IFileDialog.Show falló", hr);

            hr = ifd.GetResult(out item);
            if (hr < 0 || item == IntPtr.Zero)
                throw new COMException("IFileDialog.GetResult falló", hr);

            shellItem = (IShellItem)Marshal.GetObjectForIUnknown(item);
            hr = shellItem.GetDisplayName(Native.SIGDN_FILESYSPATH, out nombre);
            if (hr < 0)
                throw new COMException("IShellItem.GetDisplayName falló", hr);

            ruta = Marshal.PtrToStringUni(nombre);
            return true;
        }
        finally
        {
            if (nombre != IntPtr.Zero) Marshal.FreeCoTaskMem(nombre);
            if (carpetaInicial != IntPtr.Zero) Marshal.Release(carpetaInicial);
            if (shellItem is not null) Marshal.ReleaseComObject(shellItem);
            if (item != IntPtr.Zero) Marshal.Release(item);
            if (ifd is not null) Marshal.ReleaseComObject(ifd);
            if (dialogo != IntPtr.Zero) Marshal.Release(dialogo);
            if (inicializado) Native.CoUninitialize();
        }
    }

    private static string? CarpetaConShell(string titulo, string rutaInicial)
    {
        var nombre = Marshal.AllocHGlobal(260 * 2);
        BrowseCallbackProc? callback = null;
        try
        {
            Marshal.Copy(new byte[260 * 2], 0, nombre, 260 * 2);
            if (rutaInicial.Length > 0)
            {
                callback = (hwnd, mensaje, _, _) =>
                {
                    if (mensaje == Native.BFFM_INITIALIZED)
                        // wParam = TRUE indica que lParam es una ruta de texto, no un PIDL.
                        Native.SendMessageW(hwnd, Native.BFFM_SETSELECTIONW, (IntPtr)1, rutaInicial);
                    return 0;
                };
            }

            var info = new BROWSEINFOW
            {
                lpszTitle = titulo,
                pszDisplayName = nombre,
                ulFlags = Native.BIF_RETURNONLYFSDIRS | Native.BIF_NEWDIALOGSTYLE,
                lpfn = callback is null ? IntPtr.Zero : Marshal.GetFunctionPointerForDelegate(callback)
            };

            var pidl = Native.SHBrowseForFolderW(ref info);
            if (pidl == IntPtr.Zero)
                return null;

            try
            {
                var ruta = new StringBuilder(1024);
                return Native.SHGetPathFromIDListW(pidl, ruta) ? ruta.ToString() : null;
            }
            finally
            {
                Native.ILFree(pidl);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(nombre);
            GC.KeepAlive(callback);
        }
    }

    private static T EjecutarSTA<T>(Func<T> accion)
    {
        T resultado = default!;
        Exception? error = null;

        var hilo = new Thread(() =>
        {
            try
            {
                ActivarDpiAwareness();
                resultado = accion();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true,
            Name = "Latino.Dialogos.STA"
        };
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();

        if (error is RuntimeError propio)
            throw propio;
        if (error is not null)
            throw ErroresSistema.Envolver("Error interno de gráficos en Windows", error);

        return resultado;
    }

    private static void ActivarDpiAwareness()
    {
        try
        {
            // -4 = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2, solo en este hilo:
            // no cambiamos el modo DPI global del proceso latino.exe.
            Native.SetThreadDpiAwarenessContext((IntPtr)(-4));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static void RegistrarClase()
    {
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            style = Native.CS_HREDRAW | Native.CS_VREDRAW,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(WndProcDelegate),
            hInstance = Native.GetModuleHandleW(null),
            hCursor = Native.LoadCursorW(IntPtr.Zero, (IntPtr)32512),
            hIcon = IntPtr.Zero,
            hIconSm = IntPtr.Zero,
            lpszClassName = NombreClase
        };

        if (Native.RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)
            throw ErroresSistema.Envolver("No se pudo registrar la clase de ventana de diálogo",
                new Win32Exception(Marshal.GetLastWin32Error()));

        ClaseRegistrada = true;
    }

    private static IntPtr WndProc(IntPtr hwnd, uint mensaje, IntPtr wParam, IntPtr lParam)
    {
        EstadoDialogo? estado;
        lock (Estados)
            Estados.TryGetValue(hwnd, out estado);

        if (estado is null)
            return Native.DefWindowProcW(hwnd, mensaje, wParam, lParam);

        // Nunca dejar escapar una excepción administrada a través de P/Invoke.
        try
        {
            switch (mensaje)
            {
                case Native.WM_COMMAND:
                {
                    var id = (int)(wParam.ToInt64() & 0xFFFF);
                    var notificacion = (int)((wParam.ToInt64() >> 16) & 0xFFFF);

                    if (id == Native.IDOK) id = 2000; // Enter despacha IDOK
                    if (id == Native.IDCANCEL)      // Esc / X despachan IDCANCEL
                    {
                        Native.DestroyWindow(hwnd);
                        return IntPtr.Zero;
                    }

                    if (id == IdLista && notificacion == Native.LBN_DBLCLK && !estado.Multiple)
                        id = 2000; // doble clic acepta en selección simple

                    if (id >= 2000 && id < 2000 + estado.Botones.Count)
                    {
                        var indice = id - 2000;
                        var aceptado = estado.Tipo == TipoDialogo.Preguntar || indice == 0;
                        estado.Resultado = estado.Tipo switch
                        {
                            // En preguntar, cualquier botón es una respuesta válida.
                            TipoDialogo.Preguntar => new ResultadoDialogo(
                                true, estado.Botones[indice], null),
                            TipoDialogo.Mensaje => new ResultadoDialogo(
                                indice == 0, indice == 0 ? estado.Botones[0] : null, null),
                            TipoDialogo.Confirmar => new ResultadoDialogo(
                                indice == 0, indice == 0 ? estado.Botones[0] : null, null),
                            TipoDialogo.Elegir => new ResultadoDialogo(
                                indice == 0, null, indice == 0 ? LeerSeleccion(estado.Lista, estado.Multiple) : null),
                            _ => new ResultadoDialogo(
                                indice == 0,
                                indice == 0
                                    ? (estado.Multilinea
                                        ? NormalizarDesdeEdit(ObtenerTexto(estado.Edit))
                                        : ObtenerTexto(estado.Edit))
                                    : null, null)
                        };
                        Native.DestroyWindow(hwnd);
                    }
                    return IntPtr.Zero;
                }

                case Native.WM_CLOSE:
                    Native.DestroyWindow(hwnd);
                    return IntPtr.Zero;

                case Native.WM_TIMER:
                    if (wParam.ToInt64() == IdTemporizador)
                    {
                        // Expiración = cancelación; el resultado por defecto ya es false/null.
                        Native.DestroyWindow(hwnd);
                    }
                    return IntPtr.Zero;

                // IsDialogMessageW consulta el botón por defecto con este mensaje.
                case Native.DM_GETDEFID:
                    return (IntPtr)((Native.DC_HASDEFID << 16) | 2000);

                // WM_CTLCOLOR*: wParam es el HDC, lParam el HWND del control.
                case Native.WM_CTLCOLORDLG:
                case Native.WM_CTLCOLORSTATIC:
                    Native.SetBkMode(wParam, Native.TRANSPARENT);
                    Native.SetTextColor(wParam, estado.Colores.Texto);
                    Native.SetBkColor(wParam, estado.Colores.Fondo);
                    return estado.Brush;

                case Native.WM_CTLCOLOREDIT:
                case Native.WM_CTLCOLORLISTBOX:
                    Native.SetTextColor(wParam, estado.Colores.Texto);
                    Native.SetBkColor(wParam, estado.Colores.FondoInput);
                    return estado.BrushInput;

                case Native.WM_DRAWITEM:
                    DibujarBoton(estado, lParam);
                    return (IntPtr)1;

                case Native.WM_ERASEBKGND:
                {
                    var rect = new RECT();
                    Native.GetClientRect(hwnd, out rect);
                    Native.FillRect(wParam, ref rect, estado.Brush);
                    return (IntPtr)1;
                }

                case Native.WM_PAINT:
                {
                    var ps = new PAINTSTRUCT();
                    var dc = Native.BeginPaint(hwnd, ref ps);
                    var rect = new RECT();
                    Native.GetClientRect(hwnd, out rect);
                    Native.FillRect(dc, ref rect, estado.Brush);
                    if (estado.Icono != IntPtr.Zero && estado.Layout.TamIcono > 0)
                        Native.DrawIconEx(dc, estado.Layout.XIcono, estado.Layout.YIcono,
                            estado.Icono, estado.Layout.TamIcono, estado.Layout.TamIcono,
                            0, IntPtr.Zero, Native.DI_NORMAL);
                    Native.EndPaint(hwnd, ref ps);
                    return IntPtr.Zero;
                }

                case Native.WM_DESTROY:
                    Native.KillTimer(hwnd, IdTemporizador);
                    Native.PostQuitMessage(0);
                    return IntPtr.Zero;

                default:
                    return Native.DefWindowProcW(hwnd, mensaje, wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            estado.Error = ex;
            Native.DestroyWindow(hwnd);
            return IntPtr.Zero;
        }
    }

    private static void DibujarBoton(EstadoDialogo estado, IntPtr lParam)
    {
        var item = Marshal.PtrToStructure<DRAWITEMSTRUCT>(lParam);
        if (item.CtlType != Native.ODT_BUTTON)
            return;

        var presionado = (item.itemState & Native.ODS_SELECTED) != 0;
        var conFoco = (item.itemState & Native.ODS_FOCUS) != 0;
        var deshabilitado = (item.itemState & Native.ODS_DISABLED) != 0;
        var porDefecto = item.CtlID == 2000;

        var fondo = IntPtr.Zero;
        var borde = IntPtr.Zero;
        try
        {
            fondo = Native.CreateSolidBrush(
                presionado ? estado.Colores.BotonPulsado : estado.Colores.BotonFondo);
            borde = Native.CreateSolidBrush(porDefecto ? estado.Acento : estado.Colores.BotonBorde);

            var exterior = item.rcItem;
            Native.FillRect(item.hDC, ref exterior, fondo);

            // El botón por defecto lleva un borde de acento de 2 px.
            var grosor = porDefecto ? 2 : 1;
            var marco = exterior;
            for (var i = 0; i < grosor; i++)
            {
                Native.FrameRect(item.hDC, ref marco, borde);
                marco.Left++;
                marco.Top++;
                marco.Right--;
                marco.Bottom--;
            }

            var interior = exterior;
            interior.Left += grosor + 2;
            interior.Right -= grosor + 2;
            interior.Top += grosor;
            interior.Bottom -= grosor;
            if (conFoco && !presionado && !porDefecto)
                Native.DrawFocusRect(item.hDC, ref interior);

            var anterior = IntPtr.Zero;
            try
            {
                anterior = Native.SelectObject(item.hDC, estado.Fuente);
                var texto = new StringBuilder(256);
                Native.GetWindowTextW(item.hwndItem, texto, texto.Capacity);
                Native.SetTextColor(item.hDC,
                    deshabilitado ? estado.Colores.Borde : estado.Colores.BotonTexto);
                Native.SetBkMode(item.hDC, Native.TRANSPARENT);
                Native.DrawTextW(item.hDC, texto.ToString(), -1, ref interior,
                    Native.DT_CENTER | Native.DT_VCENTER | Native.DT_SINGLELINE |
                    Native.DT_NOPREFIX);
            }
            finally
            {
                if (anterior != IntPtr.Zero) Native.SelectObject(item.hDC, anterior);
            }
        }
        finally
        {
            if (fondo != IntPtr.Zero) Native.DeleteObject(fondo);
            if (borde != IntPtr.Zero) Native.DeleteObject(borde);
        }
    }

    private static IReadOnlyList<string> LeerSeleccion(IntPtr lista, bool multiple)
    {
        if (lista == IntPtr.Zero)
            return [];

        if (multiple)
        {
            var total = Native.SendMessageW(lista, Native.LB_GETSELCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (total <= 0)
                return [];

            var memoria = Marshal.AllocHGlobal(total * sizeof(int));
            try
            {
                Native.SendMessageW(lista, Native.LB_GETSELITEMS, (IntPtr)total, memoria);
                var resultado = new List<string>(total);
                for (var i = 0; i < total; i++)
                {
                    var indice = Marshal.ReadInt32(memoria, i * sizeof(int));
                    resultado.Add(TextoLista(lista, indice));
                }
                return resultado;
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }
        }

        var actual = Native.SendMessageW(lista, Native.LB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt32();
        return actual < 0 ? [] : new[] { TextoLista(lista, actual) };
    }

    private static string TextoLista(IntPtr lista, int indice)
    {
        var longitud = Native.SendMessageW(lista, Native.LB_GETTEXTLEN, (IntPtr)indice, IntPtr.Zero).ToInt32();
        var buffer = new StringBuilder(Math.Max(256, longitud + 1));
        Native.SendMessageW(lista, Native.LB_GETTEXT, (IntPtr)indice, buffer);
        return buffer.ToString();
    }

    private static string ObtenerTexto(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return string.Empty;
        var buffer = new StringBuilder(8192);
        Native.GetWindowTextW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    /// <summary>Win32 EDIT requiere CRLF: unifica saltos mixtos sin generar \r\r\n.</summary>
    internal static string NormalizarParaEdit(string texto) =>
        (texto ?? string.Empty).Replace("\r\n", "\n").Replace("\n", "\r\n");

    /// <summary>Devuelve saltos LF para que Latino reciba resultados idénticos entre plataformas.</summary>
    internal static string NormalizarDesdeEdit(string texto) =>
        (texto ?? string.Empty).Replace("\r\n", "\n");

    private static int IconoWin32(string icono) => icono switch
    {
        "aviso" => 32515,
        "error" => 32513,
        "pregunta" => 32514,
        "ninguno" => 0,
        _ => 32516
    };

    private const string NombreClase = "LatinoDialogosWin32W";
    private const uint EstiloVentana =
        Native.WS_OVERLAPPED | Native.WS_CAPTION | Native.WS_SYSMENU | Native.WS_CLIPCHILDREN;
    private const uint ExEstiloVentana = Native.WS_EX_CONTROLPARENT | Native.WS_EX_DLGMODALFRAME;
    private const int IdIcono = 1000;
    private const int IdTexto = 1001;
    private const int IdEdit = 1002;
    private const int IdLista = 1003;
    private const int IdTemporizador = 9001;
    private const int TamanoBufferArchivos = 32768;

    private static readonly WndProcHandler WndProcDelegate = WndProc;
    private static readonly Dictionary<IntPtr, EstadoDialogo> Estados = [];
    private static bool ClaseRegistrada;

    /// <summary>Expone el estado real para <c>dialogos.diagnostico()</c>.</summary>
    internal static bool ClaseRegistradaActual => ClaseRegistrada;

    internal static int DpiSistema => (int)(Native.GetDpiForSystem() == 0 ? 96 : Native.GetDpiForSystem());

    private static readonly Guid CLSID_FileOpenDialog = new("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
    private static readonly Guid IID_IFileOpenDialog = new("d57c7288-d4ad-4768-be02-9d969532d960");
    private static readonly Guid IID_IShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    internal enum TipoDialogo { Mensaje, Confirmar, Preguntar, Pedir, Clave, Elegir }

    private readonly record struct ColoresTema(
        uint Fondo, uint Texto, uint FondoInput, uint Borde, uint Seleccion,
        uint BotonFondo, uint BotonBorde, uint BotonTexto, uint BotonPulsado);

    /// <summary>Resultado de la única función de maquetación del backend.</summary>
    internal readonly record struct LayoutDialogo(
        int AnchoCliente, int AltoCliente,
        int Margen, int TamIcono, int XIcono, int YIcono,
        int XTexto, int YTexto, int AnchoTexto, int AltoTexto, int AltoContenido,
        int YEntrada, int AltoEntrada,
        int YLista, int AltoLista,
        int YBotones, int AltoBoton, int AnchoFilaBotones, int XBotones,
        IReadOnlyList<int> AnchosBoton);

    private sealed record ResultadoDialogo(
        bool Aceptado, string? Texto, IReadOnlyList<string>? Items);

    private sealed class EstadoDialogo
    {
        public ColoresTema Colores;
        public bool EsOscuro;
        public TipoDialogo Tipo;
        public IReadOnlyList<string> Botones = [];
        public IReadOnlyList<string> Opciones = [];
        public bool Multiple;
        public bool Multilinea;
        public IntPtr Edit;
        public IntPtr Lista;
        public IntPtr BotonPorDefecto;
        public IntPtr Brush;
        public IntPtr BrushInput;
        public IntPtr BrushBorde;
        public IntPtr BrushSeleccion;
        public IntPtr Fuente;
        public IntPtr Icono;
        public IntPtr IconoPequeno;
        public bool PropiedadIcono;
        public bool PropiedadIconoPequeno;
        public uint Acento;
        public LayoutDialogo Layout;
        public Exception? Error;
        public ResultadoDialogo Resultado = new(false, null, null);
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr WndProcHandler(IntPtr hwnd, uint mensaje, IntPtr wParam, IntPtr lParam);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int BrowseCallbackProc(IntPtr hwnd, uint mensaje, IntPtr lParam, IntPtr lpData);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppvOut);
        void GetParent(out IntPtr ppsi);
        [PreserveSig] int GetDisplayName(uint sigdnName, out IntPtr ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IntPtr psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr hwndParent);
        [PreserveSig] int SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
        [PreserveSig] int SetFileTypeIndex(uint iFileType);
        [PreserveSig] int GetFileTypeIndex(out uint piFileType);
        [PreserveSig] int Advise(IntPtr pfde, out uint pdwCookie);
        [PreserveSig] int Unadvise(uint dwCookie);
        [PreserveSig] int SetOptions(uint fos);
        [PreserveSig] int GetOptions(out uint pfos);
        [PreserveSig] int SetDefaultFolder(IntPtr psi);
        [PreserveSig] int SetFolder(IntPtr psi);
        [PreserveSig] int GetFolder(out IntPtr ppsi);
        [PreserveSig] int GetCurrentSelection(out IntPtr ppsi);
        [PreserveSig] int SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        [PreserveSig] int GetFileName(out IntPtr pszName);
        [PreserveSig] int SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
        [PreserveSig] int SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
        [PreserveSig] int SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
        [PreserveSig] int GetResult(out IntPtr ppsi);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
        public uint lPrivate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public bool fErase;
        public RECT rcPaint;
        public bool fRestore;
        public bool fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DRAWITEMSTRUCT
    {
        public uint CtlType;
        public uint CtlID;
        public uint itemID;
        public uint itemAction;
        public uint itemState;
        public IntPtr hwndItem;
        public IntPtr hDC;
        public RECT rcItem;
        public IntPtr itemData;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct LOGFONTW
    {
        public int lfHeight;
        public int lfWidth;
        public int lfEscapement;
        public int lfOrientation;
        public int lfWeight;
        public byte lfItalic;
        public byte lfUnderline;
        public byte lfStrikeOut;
        public byte lfCharSet;
        public byte lfOutPrecision;
        public byte lfClipPrecision;
        public byte lfQuality;
        public byte lfPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string lfFaceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NONCLIENTMETRICSW
    {
        public uint cbSize;
        public int iBorderWidth;
        public int iScrollWidth;
        public int iScrollHeight;
        public int iCaptionWidth;
        public int iCaptionHeight;
        public LOGFONTW lfCaptionFont;
        public int iSmCaptionWidth;
        public int iSmCaptionHeight;
        public LOGFONTW lfSmCaptionFont;
        public int iMenuWidth;
        public int iMenuHeight;
        public LOGFONTW lfMenuFont;
        public LOGFONTW lfStatusFont;
        public LOGFONTW lfMessageFont;
        public int iPaddedBorderWidth;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public IntPtr lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENFILENAMEW
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string? lpstrFilter;
        public string? lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public IntPtr lpstrFile;
        public uint nMaxFile;
        public IntPtr lpstrFileTitle;
        public uint nMaxFileTitle;
        public string? lpstrInitialDir;
        public string? lpstrTitle;
        public uint Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
        public IntPtr pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BROWSEINFOW
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        public string? lpszTitle;
        public uint ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHSTOCKICONINFO
    {
        public uint cbSize;
        public IntPtr hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
    }

    private static partial class Native
    {
        private const string User32 = "user32.dll";
        private const string Gdi32 = "gdi32.dll";
        private const string Kernel32 = "kernel32.dll";

        public const uint CS_HREDRAW = 0x0002;
        public const uint CS_VREDRAW = 0x0001;
        public const uint WS_OVERLAPPED = 0x00000000;
        public const uint WS_CAPTION = 0x00C00000;
        public const uint WS_SYSMENU = 0x00080000;
        public const uint WS_CLIPCHILDREN = 0x02000000;
        public const uint WS_CHILD = 0x40000000;
        public const uint WS_VISIBLE = 0x10000000;
        public const uint WS_TABSTOP = 0x00010000;
        public const uint WS_BORDER = 0x00800000;
        public const uint WS_VSCROLL = 0x00200000;
        public const uint WS_EX_LEFT = 0x00000000;
        public const uint WS_EX_CLIENTEDGE = 0x00000200;
        public const uint WS_EX_DLGMODALFRAME = 0x00000001;
        public const uint WS_EX_CONTROLPARENT = 0x00010000;
        public const uint SS_LEFT = 0x00000000;
        public const uint SS_NOPREFIX = 0x00000080;
        public const uint SS_ICON = 0x00000003;
        public const uint SS_CENTERIMAGE = 0x00000200;
        public const uint BS_OWNERDRAW = 0x0000000B;
        public const uint ES_PASSWORD = 0x00000020;
        public const uint ES_MULTILINE = 0x00000004;
        public const uint ES_WANTRETURN = 0x00001000;
        public const uint ES_AUTOVSCROLL = 0x00000040;
        public const uint ES_READONLY = 0x00000800;
        public const uint WS_HSCROLL = 0x00100000;
        public const uint ES_AUTOHSCROLL = 0x00000080;
        public const uint LBS_NOTIFY = 0x00000001;
        public const uint LBS_MULTIPLESEL = 0x00000008;
        public const uint LBS_EXTENDEDSEL = 0x00000800;
        public const uint SW_SHOW = 5;
        public const uint WM_DESTROY = 0x0002;
        public const uint WM_PAINT = 0x000F;
        public const uint WM_CLOSE = 0x0010;
        public const uint WM_KEYDOWN = 0x0100;
        public const uint WM_COMMAND = 0x0111;
        public const uint WM_TIMER = 0x0113;
        public const uint DM_GETDEFID = 0x0401;
        public const int DC_HASDEFID = 0x534B;
        public const int VK_ESCAPE = 0x1B;
        public const uint WM_SETFONT = 0x0030;
        public const uint WM_DRAWITEM = 0x002B;
        public const uint WM_CTLCOLOREDIT = 0x0133;
        public const uint WM_CTLCOLORLISTBOX = 0x0134;
        public const uint WM_CTLCOLORDLG = 0x0136;
        public const uint WM_CTLCOLORSTATIC = 0x0138;
        public const uint WM_ERASEBKGND = 0x000B;
        public const uint STM_SETICON = 0x0170;
        public const uint EM_SETSEL = 0x00B1;
        public const uint LB_ADDSTRING = 0x0180;
        public const uint LB_SETCURSEL = 0x0186;
        public const uint LB_GETCURSEL = 0x0188;
        public const uint LB_GETTEXT = 0x0189;
        public const uint LB_GETTEXTLEN = 0x018A;
        public const uint LB_GETSELCOUNT = 0x0190;
        public const uint LB_GETSELITEMS = 0x0191;
        public const int LBN_DBLCLK = 2;
        public const int IDOK = 1;
        public const int IDCANCEL = 2;
        public const uint ODT_BUTTON = 4;
        public const uint ODS_SELECTED = 0x0001;
        public const uint ODS_DISABLED = 0x0004;
        public const uint ODS_FOCUS = 0x0010;
        public const uint DT_CENTER = 0x00000001;
        public const uint DT_VCENTER = 0x00000004;
        public const uint DT_SINGLELINE = 0x00000020;
        public const uint DT_WORDBREAK = 0x00000010;
        public const uint DT_CALCRECT = 0x00000400;
        public const uint DT_NOPREFIX = 0x00000800;
        public const uint DT_EXPANDTABS = 0x00000040;
        public const uint WM_SETICON = 0x0080;
        public const int ICON_SMALL = 0;
        public const int ICON_BIG = 1;
        public const uint DI_NORMAL = 0x0003;
        public const uint SHGSI_ICON = 0x00000100;
        public const uint SHGSI_SMALLICON = 0x00000001;
        public const uint SPI_GETNONCLIENTMETRICS = 0x0029;
        public const int TRANSPARENT = 1;
        public const int DEFAULT_GUI_FONT = 17;
        public const int SM_CXSCREEN = 0;
        public const int SM_CYSCREEN = 1;
        public const uint OFN_EXPLORER = 0x00080000;
        public const uint OFN_ALLOWMULTISELECT = 0x00000200;
        public const uint OFN_PATHMUSTEXIST = 0x00000800;
        public const uint OFN_FILEMUSTEXIST = 0x00001000;
        public const uint OFN_OVERWRITEPROMPT = 0x00000002;
        public const uint BIF_RETURNONLYFSDIRS = 0x00000001;
        public const uint BIF_NEWDIALOGSTYLE = 0x00000040;
        public const uint BFFM_INITIALIZED = 1;
        public const uint BFFM_SETSELECTIONW = 0x0467;
        public const uint FOS_PICKFOLDERS = 0x00000020;
        public const uint FOS_FORCEFILESYSTEM = 0x00000040;
        public const uint SIGDN_FILESYSPATH = 0x80058000;
        public const uint COINIT_APARTMENTTHREADED = 0x00000002;
        public const uint CLSCTX_INPROC_SERVER = 0x00000001;
        public const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);

        // ---------- user32.dll ----------
        [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClassExW(ref WNDCLASSEXW wc);

        [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowExW(
            uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern int GetMessageW(ref MSG msg, IntPtr hwnd, uint min, uint max);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsDialogMessageW(IntPtr hwnd, ref MSG msg);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool TranslateMessage(ref MSG msg);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr DispatchMessageW(ref MSG msg);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport(User32)]
        public static extern void PostQuitMessage(int exitCode);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hwnd, uint cmd);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UpdateWindow(IntPtr hwnd);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool repaint);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(
            IntPtr hwnd, IntPtr despues, int x, int y, int cx, int cy, uint flags);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport(User32)]
        public static extern IntPtr SetTimer(IntPtr hwnd, int idEvento, uint intervalo, IntPtr proc);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool KillTimer(IntPtr hwnd, int idEvento);

        [DllImport(User32)]
        public static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport(User32)]
        public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DrawIconEx(
            IntPtr dc, int x, int y, IntPtr icono, int ancho, int alto,
            uint paso, IntPtr fondo, uint flags);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr icono);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AdjustWindowRectEx(ref RECT rect, uint style, bool menu, uint exStyle);

        [DllImport(User32)]
        public static extern int GetSystemMetrics(int index);

        [DllImport(User32)]
        public static extern IntPtr GetDlgItem(IntPtr hwnd, int id);

        [DllImport(User32)]
        public static extern IntPtr SetFocus(IntPtr hwnd);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr param);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SystemParametersInfoW(
            uint action, uint param, ref NONCLIENTMETRICSW value, uint flags);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);

        [DllImport(User32)]
        public static extern int FillRect(IntPtr dc, ref RECT rect, IntPtr brush);

        [DllImport(User32)]
        public static extern int FrameRect(IntPtr dc, ref RECT rect, IntPtr brush);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DrawFocusRect(IntPtr dc, ref RECT rect);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern int DrawTextW(IntPtr dc, string text, int count, ref RECT rect, uint format);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr BeginPaint(IntPtr hwnd, ref PAINTSTRUCT ps);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT ps);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, string lParam);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowTextW(IntPtr hwnd, string text);

        [DllImport(User32, CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int count);

        [DllImport(User32)]
        public static extern uint GetDpiForSystem();

        [DllImport(User32)]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport(User32)]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessDPIAware();

        [DllImport(User32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        // ---------- gdi32.dll ----------
        [DllImport(Gdi32, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateFontIndirectW(ref LOGFONTW font);

        [DllImport(Gdi32)]
        public static extern IntPtr GetStockObject(int index);

        [DllImport(Gdi32)]
        public static extern IntPtr CreateSolidBrush(uint color);

        [DllImport(Gdi32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr handle);

        [DllImport(Gdi32)]
        public static extern uint SetTextColor(IntPtr dc, uint color);

        [DllImport(Gdi32)]
        public static extern uint SetBkColor(IntPtr dc, uint color);

        [DllImport(Gdi32)]
        public static extern int SetBkMode(IntPtr dc, int mode);

        [DllImport(Gdi32)]
        public static extern IntPtr SelectObject(IntPtr dc, IntPtr objeto);

        // ---------- uxtheme.dll ----------
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        public static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string? subIdList);

        // ---------- kernel32.dll ----------
        [DllImport(Kernel32, CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandleW(string? moduleName);

        // ---------- dwmapi.dll ----------
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // ---------- comdlg32.dll ----------
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetOpenFileNameW(ref OPENFILENAMEW ofn);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSaveFileNameW(ref OPENFILENAMEW ofn);

        [DllImport("comdlg32.dll")]
        public static extern uint CommDlgExtendedError();

        // ---------- ole32.dll ----------
        [DllImport("ole32.dll")]
        public static extern int CoInitializeEx(IntPtr reserved, uint coInit);

        [DllImport("ole32.dll")]
        public static extern void CoUninitialize();

        [DllImport("ole32.dll")]
        public static extern int CoCreateInstance(
            ref Guid rclsid, IntPtr outer, uint context, ref Guid riid, out IntPtr result);

        // ---------- shell32.dll ----------
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHBrowseForFolderW(ref BROWSEINFOW info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder path);

        [DllImport("shell32.dll")]
        public static extern void ILFree(IntPtr pidl);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHGetStockIconInfo(
            int siid, uint flags, ref SHSTOCKICONINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string ruta, IntPtr contexto,
            ref Guid iid, out IntPtr elemento);
    }
}
