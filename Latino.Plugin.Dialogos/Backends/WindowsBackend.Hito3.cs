using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Latino.Core.Runtime;

namespace Latino.Plugin.Dialogos.Backends;

/// <summary>
/// Hito 3 de Windows: notificaciones Shell_NotifyIconW, visor de texto con
/// portapapeles, selector ChooseColorW y date picker nativo. Comparte con el
/// backend principal el tema, el DPI, el dibujo de botones y el hilo STA.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsBackend
{
    private const string NombreClaseHito3 = "LatinoDialogosHito3W";
    private const int IdPickerFecha = 1004;
    private const int IdCopiar = 2001;

    private static readonly WndProcHandler WndProcHito3Delegate = WndProcHito3;
    private static readonly Dictionary<IntPtr, EstadoHito3> EstadosHito3 = [];
    private static bool ClaseHito3Registrada;

    public bool Notificar(string texto, string titulo, string icono) =>
        EjecutarSTA(() => NotificarSTA(texto, titulo, icono));

    public bool Texto(string contenido, string titulo) =>
        EjecutarSTA(() => MostrarHito3(
            titulo, TipoDialogoHito3.Texto, contenido, string.Empty,
            new[] { "Cerrar", "Copiar" }, _config.TiempoLimiteMs).Aceptado);

    public ColorRgb? Color(string titulo, string colorInicial) =>
        EjecutarSTA(() => ColorSTA(titulo, colorInicial));

    public FechaValor? Fecha(string titulo, FechaValor inicial) =>
        EjecutarSTA(() => FechaSTA(titulo, inicial));

    // ------------------------------------------------------------------ notificar

    private static bool NotificarSTA(string texto, string titulo, string icono)
    {
        var hwnd = IntPtr.Zero;
        var (iconoHandle, propio) = ObtenerIcono(icono, pequeno: false);
        try
        {
            // notificar puede ser el primer diálogo Hito 3 del proceso: registrar
            // la clase aquí evita que CreateWindowExW falle silenciosamente.
            RegistrarClaseHito3();
            hwnd = Native.CreateWindowExW(
                0, NombreClaseHito3, string.Empty, 0, 0, 0, 0, 0,
                (IntPtr)(-3), IntPtr.Zero, Native.GetModuleHandleW(null), IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
                return false;

            var datos = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = hwnd,
                uID = 1,
                uFlags = Native.NIF_ICON | Native.NIF_TIP | Native.NIF_INFO,
                hIcon = iconoHandle,
                szTip = titulo ?? string.Empty,
                szInfo = texto ?? string.Empty,
                szInfoTitle = titulo ?? string.Empty,
                dwInfoFlags = icono switch
                {
                    "aviso" => Native.NIIF_WARNING,
                    "error" => Native.NIIF_ERROR,
                    "ninguno" => Native.NIIF_NONE,
                    _ => Native.NIIF_INFO
                }
            };

            if (!Native.Shell_NotifyIconW(Native.NIM_ADD, ref datos))
                return false;

            // Windows registra el globo de forma asíncrona: darle un momento
            // antes de retirar el icono.
            Thread.Sleep(300);
            Native.Shell_NotifyIconW(Native.NIM_DELETE, ref datos);
            return true;
        }
        catch (Exception)
        {
            return false; // el contrato exige falso, no excepción, si falla el SO
        }
        finally
        {
            if (hwnd != IntPtr.Zero) Native.DestroyWindow(hwnd);
            if (propio && iconoHandle != IntPtr.Zero) Native.DestroyIcon(iconoHandle);
        }
    }

    // ---------------------------------------------------------------------- color

    private static ColorRgb? ColorSTA(string titulo, string colorInicial)
    {
        var colores = IntPtr.Zero;
        try
        {
            colores = Marshal.AllocHGlobal(64);
            Marshal.Copy(new byte[64], 0, colores, 64);

            var cc = new CHOOSECOLORW
            {
                lStructSize = (uint)Marshal.SizeOf<CHOOSECOLORW>(),
                hwndOwner = IntPtr.Zero,
                rgbResult = Hito3Utilidades.DesdeHex(colorInicial).ToColorRef,
                lpCustColors = colores,
                Flags = Native.CC_RGBINIT | Native.CC_FULLOPEN | Native.CC_ANYCOLOR,
                lpTemplateName = null
            };

            return Native.ChooseColorW(ref cc)
                ? ColorRgb.FromColorRef(cc.rgbResult)
                : null;
        }
        catch (RuntimeError) { throw; }
        catch (Exception ex)
        {
            throw ErroresSistema.Envolver(
                "No se pudo abrir el selector de color de Windows", ex);
        }
        finally
        {
            if (colores != IntPtr.Zero) Marshal.FreeHGlobal(colores);
        }
    }

    // ---------------------------------------------------------------------- fecha

    private FechaValor? FechaSTA(string titulo, FechaValor inicial)
    {
        var icc = new INITCOMMONCONTROLSEX
        {
            dwSize = (uint)Marshal.SizeOf<INITCOMMONCONTROLSEX>(),
            dwICC = Native.ICC_DATE_CLASSES
        };
        Native.InitCommonControlsEx(ref icc);

        var resultado = MostrarHito3(
            titulo, TipoDialogoHito3.Fecha, string.Empty, inicial.Texto,
            new[] { "Aceptar", "Cancelar" }, _config.TiempoLimiteMs);
        return resultado.Aceptado ? resultado.Fecha : null;
    }

    // ------------------------------------------------------- diálogos texto/fecha

    private enum TipoDialogoHito3 { Texto, Fecha }

    private sealed class EstadoHito3
    {
        public TipoDialogoHito3 Tipo;
        public ColoresTema Colores;
        public uint Acento;
        public IntPtr Fuente;
        public IntPtr Brush;
        public IntPtr BrushInput;
        public IntPtr Edit;
        public IntPtr Picker;
        public string Contenido = string.Empty;
        public FechaValor? Fecha;
        public bool Aceptado;
        public Exception? Error;
        public EstadoDialogo Botones = new();
    }

    private sealed record ResultadoHito3(bool Aceptado, FechaValor? Fecha);

    private static void RegistrarClaseHito3()
    {
        if (ClaseHito3Registrada) return;
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            style = Native.CS_HREDRAW | Native.CS_VREDRAW,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(WndProcHito3Delegate),
            hInstance = Native.GetModuleHandleW(null),
            hCursor = Native.LoadCursorW(IntPtr.Zero, (IntPtr)32512),
            hIcon = IntPtr.Zero,
            hIconSm = IntPtr.Zero,
            lpszClassName = NombreClaseHito3
        };
        if (Native.RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)
            throw ErroresSistema.Envolver("No se pudo registrar la clase de ventana del Hito 3",
                new Win32Exception(Marshal.GetLastWin32Error()));
        ClaseHito3Registrada = true;
    }

    /// <summary>Helper testable: 600x360 a 96 DPI, acotado al 75 % de pantalla.</summary>
    internal static (int Ancho, int Alto) CalcularTamanoVisor(double escala)
    {
        var anchoPantalla = Native.GetSystemMetrics(Native.SM_CXSCREEN);
        var altoPantalla = Native.GetSystemMetrics(Native.SM_CYSCREEN);
        return (
            Math.Max(200, (int)Math.Min(600 * escala, anchoPantalla * 0.75)),
            Math.Max(150, (int)Math.Min(360 * escala, altoPantalla * 0.75)));
    }

    /// <summary>Helper testable: diálogo compacto para el date picker.</summary>
    internal static (int Ancho, int Alto) CalcularTamanoFecha(double escala) => (
        (int)Math.Round(340 * escala, MidpointRounding.AwayFromZero),
        (int)Math.Round(170 * escala, MidpointRounding.AwayFromZero));

    private ResultadoHito3 MostrarHito3(
        string titulo,
        TipoDialogoHito3 tipo,
        string contenido,
        string fechaInicial,
        IReadOnlyList<string> botones,
        int tiempoLimiteMs)
    {
        var oscuro = UsarTemaOscuro(_config.Tema);
        var colores = oscuro
            ? new ColoresTema(
                0x00202020, 0x00F3F3F3, 0x002B2B2B, 0x005A5A5A, 0x003A3A3A,
                0x00333333, 0x005A5A5A, 0x00F3F3F3, 0x002A2A2A)
            : new ColoresTema(
                0x00F5F5F5, 0x001A1A1A, 0x00FFFFFF, 0x00C2C2C2, 0x00D8D8D8,
                0x00F3F3F3, 0x00C2C2C2, 0x001A1A1A, 0x00E0E0E0);

        var dpi = Native.GetDpiForSystem();
        if (dpi == 0) dpi = 96;
        var escala = dpi / 96.0;
        var margen = (int)Math.Round(16 * escala, MidpointRounding.AwayFromZero);
        var anchoBoton = (int)Math.Round(84 * escala, MidpointRounding.AwayFromZero);
        var altoBoton = (int)Math.Round(30 * escala, MidpointRounding.AwayFromZero);
        var separacion = (int)Math.Round(8 * escala, MidpointRounding.AwayFromZero);

        var (anchoCliente, altoCliente) = tipo == TipoDialogoHito3.Texto
            ? CalcularTamanoVisor(escala)
            : CalcularTamanoFecha(escala);

        var rect = new RECT { Left = 0, Top = 0, Right = anchoCliente, Bottom = altoCliente };
        Native.AdjustWindowRectEx(ref rect, EstiloVentana, false, ExEstiloVentana);

        var estado = new EstadoHito3
        {
            Tipo = tipo,
            Colores = colores,
            Acento = ColorAcento(),
            Contenido = contenido ?? string.Empty
        };
        estado.Botones.Colores = colores;
        estado.Botones.Acento = estado.Acento;

        RegistrarClaseHito3();
        var hwnd = Native.CreateWindowExW(
            ExEstiloVentana, NombreClaseHito3, titulo ?? "Latino.NET", EstiloVentana,
            0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top,
            IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new RuntimeError(null!,
                $"No se pudo crear la ventana del diálogo (error de Win32 {Marshal.GetLastWin32Error()}).");

        lock (EstadosHito3) EstadosHito3[hwnd] = estado;

        try
        {
            AplicarAtributosDwm(hwnd, oscuro);
            estado.Brush = Native.CreateSolidBrush(colores.Fondo);
            estado.BrushInput = Native.CreateSolidBrush(colores.FondoInput);
            estado.Fuente = CrearFuente(escala);
            estado.Botones.Fuente = estado.Fuente;

            var yBotones = altoCliente - margen - altoBoton;
            var anchoFila = botones.Count * anchoBoton + (botones.Count - 1) * separacion;
            var xBoton = anchoCliente - margen - anchoFila;
            for (var i = 0; i < botones.Count; i++)
            {
                CrearControl(hwnd, "BUTTON", botones[i], 2000 + i,
                    Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP | Native.BS_OWNERDRAW,
                    xBoton, yBotones, anchoBoton, altoBoton, Native.WS_EX_LEFT);
                xBoton += anchoBoton + separacion;
            }

            if (tipo == TipoDialogoHito3.Texto)
            {
                estado.Edit = CrearControl(hwnd, "EDIT", NormalizarParaEdit(contenido ?? string.Empty), IdEdit,
                    Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP | Native.WS_BORDER |
                    Native.WS_VSCROLL | Native.WS_HSCROLL | Native.ES_MULTILINE |
                    Native.ES_READONLY | Native.ES_AUTOVSCROLL | Native.ES_AUTOHSCROLL,
                    margen, margen, anchoCliente - 2 * margen,
                    yBotones - 2 * margen, Native.WS_EX_CLIENTEDGE);
                if (oscuro && estado.Edit != IntPtr.Zero)
                    Native.SetWindowTheme(estado.Edit, "DarkMode_Explorer", null);
                // No dejar todo el texto seleccionado al abrir.
                Native.SendMessageW(estado.Edit, Native.EM_SETSEL, IntPtr.Zero, IntPtr.Zero);
            }
            else
            {
                var fecha = FechaValor.Hoy;
                if (FechaValor.TryParse(fechaInicial, out var parseada)) fecha = parseada;
                estado.Picker = CrearControl(hwnd, "SysDateTimePick32", string.Empty, IdPickerFecha,
                    Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_TABSTOP,
                    margen, margen, anchoCliente - 2 * margen, (int)Math.Round(26 * escala),
                    Native.WS_EX_CLIENTEDGE);
                var st = new SYSTEMTIME
                {
                    Year = (ushort)fecha.Anio,
                    Month = (ushort)fecha.Mes,
                    Day = (ushort)fecha.Dia
                };
                Native.SendMessageW(estado.Picker, Native.DTM_SETSYSTEMTIME,
                    (IntPtr)Native.GDT_VALID, ref st);
            }

            AplicarFuente(hwnd, estado.Fuente);
            Native.ShowWindow(hwnd, Native.SW_SHOW);
            Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x0003);
            Native.SetForegroundWindow(hwnd);
            Native.SetFocus(tipo == TipoDialogoHito3.Texto ? estado.Edit : estado.Picker);
            Centrar(hwnd, rect.Right - rect.Left, rect.Bottom - rect.Top);

            if (tiempoLimiteMs > 0)
                Native.SetTimer(hwnd, IdTemporizador, (uint)tiempoLimiteMs, IntPtr.Zero);

            var msg = new MSG();
            int codigo;
            while ((codigo = Native.GetMessageW(ref msg, IntPtr.Zero, 0, 0)) != 0)
            {
                if (codigo == -1) break;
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
                    "Error en el procedimiento de ventana del Hito 3", estado.Error);

            return new ResultadoHito3(estado.Aceptado, estado.Fecha);
        }
        finally
        {
            Native.KillTimer(hwnd, IdTemporizador);
            lock (EstadosHito3) EstadosHito3.Remove(hwnd);
            if (estado.Brush != IntPtr.Zero) Native.DeleteObject(estado.Brush);
            if (estado.BrushInput != IntPtr.Zero) Native.DeleteObject(estado.BrushInput);
            if (estado.Fuente != IntPtr.Zero) Native.DeleteObject(estado.Fuente);
            Native.DestroyWindow(hwnd);
        }
    }

    private static IntPtr WndProcHito3(IntPtr hwnd, uint mensaje, IntPtr wParam, IntPtr lParam)
    {
        EstadoHito3? estado;
        lock (EstadosHito3) EstadosHito3.TryGetValue(hwnd, out estado);
        if (estado is null) return Native.DefWindowProcW(hwnd, mensaje, wParam, lParam);

        try
        {
            switch (mensaje)
            {
                case Native.WM_COMMAND:
                {
                    var id = (int)(wParam.ToInt64() & 0xFFFF);
                    if (id == Native.IDOK) id = 2000;
                    if (id == Native.IDCANCEL)
                    {
                        Native.DestroyWindow(hwnd);
                        return IntPtr.Zero;
                    }
                    if (id == 2000)
                    {
                        if (estado.Tipo == TipoDialogoHito3.Fecha)
                        {
                            var st = new SYSTEMTIME();
                            if (Native.SendMessageW(estado.Picker, Native.DTM_GETSYSTEMTIME,
                                    IntPtr.Zero, ref st) == Native.GDT_VALID)
                                estado.Fecha = new FechaValor(st.Year, st.Month, st.Day);
                            else
                                estado.Fecha = null;
                        }
                        estado.Aceptado = true;
                        Native.DestroyWindow(hwnd);
                    }
                    else if (id == IdCopiar)
                    {
                        CopiarPortapapeles(estado.Contenido);
                    }
                    return IntPtr.Zero;
                }

                case Native.WM_CLOSE:
                    Native.DestroyWindow(hwnd);
                    return IntPtr.Zero;

                case Native.WM_TIMER:
                    if (wParam.ToInt64() == IdTemporizador) Native.DestroyWindow(hwnd);
                    return IntPtr.Zero;

                case Native.DM_GETDEFID:
                    return (IntPtr)((Native.DC_HASDEFID << 16) | 2000);

                case Native.WM_CTLCOLORDLG:
                case Native.WM_CTLCOLORSTATIC:
                    Native.SetBkMode(wParam, Native.TRANSPARENT);
                    Native.SetTextColor(wParam, estado.Colores.Texto);
                    Native.SetBkColor(wParam, estado.Colores.Fondo);
                    return estado.Brush;

                case Native.WM_CTLCOLOREDIT:
                    Native.SetTextColor(wParam, estado.Colores.Texto);
                    Native.SetBkColor(wParam, estado.Colores.FondoInput);
                    return estado.BrushInput;

                case Native.WM_DRAWITEM:
                    DibujarBoton(estado.Botones, lParam);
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

    internal static bool CopiarPortapapeles(string contenido)
    {
        if (!Native.OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            Native.EmptyClipboard();
            var bytes = Encoding.Unicode.GetBytes((contenido ?? string.Empty) + "\0");
            var memoria = Native.GlobalAlloc(0x0002, (IntPtr)bytes.Length); // GMEM_MOVEABLE
            if (memoria == IntPtr.Zero) return false;

            var destino = Native.GlobalLock(memoria);
            if (destino == IntPtr.Zero)
            {
                Native.GlobalFree(memoria);
                return false;
            }
            try { Marshal.Copy(bytes, 0, destino, bytes.Length); }
            finally { Native.GlobalUnlock(memoria); }

            if (Native.SetClipboardData(Native.CF_UNICODETEXT, memoria) == IntPtr.Zero)
            {
                Native.GlobalFree(memoria);
                return false;
            }
            return true;
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    // ---------------------------------------------------- structs y P/Invoke extra

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CHOOSECOLORW
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hdc;
        public uint rgbResult;
        public IntPtr lpCustColors;
        public uint Flags;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INITCOMMONCONTROLSEX
    {
        public uint dwSize;
        public uint dwICC;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    private static partial class Native
    {
        public const uint NIM_ADD = 0x00000000;
        public const uint NIM_DELETE = 0x00000002;
        public const uint NIF_ICON = 0x00000002;
        public const uint NIF_TIP = 0x00000004;
        public const uint NIF_INFO = 0x00000010;
        public const uint NIIF_NONE = 0x00000000;
        public const uint NIIF_INFO = 0x00000001;
        public const uint NIIF_WARNING = 0x00000002;
        public const uint NIIF_ERROR = 0x00000003;
        public const uint CC_RGBINIT = 0x00000001;
        public const uint CC_FULLOPEN = 0x00000002;
        public const uint CC_ANYCOLOR = 0x00000100;
        public const uint ICC_DATE_CLASSES = 0x00000100;
        public const uint GDT_VALID = 0;
        public const uint DTM_GETSYSTEMTIME = 0x1001;
        public const uint DTM_SETSYSTEMTIME = 0x1002;
        public const uint CF_UNICODETEXT = 13;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool Shell_NotifyIconW(uint mensaje, ref NOTIFYICONDATAW datos);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ChooseColorW(ref CHOOSECOLORW cc);

        [DllImport("comctl32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool InitCommonControlsEx(ref INITCOMMONCONTROLSEX icc);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenClipboard(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        public static extern IntPtr SetClipboardData(uint formato, IntPtr datos);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseClipboard();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalAlloc(uint flags, IntPtr bytes);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalLock(IntPtr memoria);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalUnlock(IntPtr memoria);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalFree(IntPtr memoria);

        [DllImport(User32, CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
        public static extern IntPtr SendMessageW(
            IntPtr hwnd, uint mensaje, IntPtr wParam, ref SYSTEMTIME tiempo);
    }
}
