using System.Reflection;
using System.Runtime.InteropServices;
using Latino.Plugin.Dialogos.Backends;
using Xunit;

namespace Latino.Plugin.Dialogos.Tests;

/// <summary>
/// Verifica por reflexión que CADA DllImport de WindowsBackend.Native apunta a
/// una DLL que se puede cargar y a un punto de entrada que existe realmente.
/// Este test habría detectado el bug de gdi32.dll / kernel32.dll del Hito 1.
/// </summary>
public class PinvokeTests
{
    [Fact]
    public void TodosLosDllImports_ExistenEnLaDllDeclarada()
    {
        if (!OperatingSystem.IsWindows())
            return; // la comprobación de exportaciones solo es aplicable en Windows

        var tipo = typeof(WindowsBackend).GetNestedType("Native", BindingFlags.NonPublic);
        Assert.NotNull(tipo);

        var revisados = 0;
        var fallos = new List<string>();

        foreach (var metodo in tipo.GetMethods(
                     BindingFlags.Public | BindingFlags.NonPublic |
                     BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            var atributo = metodo.GetCustomAttribute<DllImportAttribute>();
            if (atributo is null)
                continue;

            revisados++;
            var dll = atributo.Value;
            var entrada = string.IsNullOrEmpty(atributo.EntryPoint) ? metodo.Name : atributo.EntryPoint;

            if (!NativeLibrary.TryLoad(dll, out var handle))
            {
                fallos.Add($"{metodo.Name}: no se pudo cargar '{dll}'");
                continue;
            }

            try
            {
                if (!NativeLibrary.TryGetExport(handle, entrada, out _))
                    fallos.Add($"{metodo.Name}: '{entrada}' no existe en '{dll}'");
            }
            finally
            {
                NativeLibrary.Free(handle);
            }
        }

        Assert.True(revisados > 30, $"Solo se revisaron {revisados} DllImport; ¿cambió la estructura?");
        Assert.Empty(fallos);
    }

    /// <summary>
    /// Detecta campos omitidos en structs Win32: un WNDCLASSEXW corto hace que
    /// RegisterClassExW devuelva ERROR_INVALID_PARAMETER (87), por ejemplo.
    /// </summary>
    [Theory]
    [InlineData("WNDCLASSEXW", 80, 48)]
    [InlineData("DRAWITEMSTRUCT", 64, 48)]
    [InlineData("MSG", 48, 28)]
    [InlineData("PAINTSTRUCT", 72, 64)]
    [InlineData("BROWSEINFOW", 64, 32)]
    [InlineData("OPENFILENAMEW", 152, 88)]
    [InlineData("LOGFONTW", 92, 92)]
    [InlineData("NONCLIENTMETRICSW", 504, 504)]
    [InlineData("SHSTOCKICONINFO", 544, 536)]
    [InlineData("NOTIFYICONDATAW", 976, 956)]
    [InlineData("CHOOSECOLORW", 72, 36)]
    [InlineData("INITCOMMONCONTROLSEX", 8, 8)]
    [InlineData("SYSTEMTIME", 16, 16)]
    public void LayoutDeStructsWin32_EsElExacto(
        string nombreTipo, int esperadoX64, int esperadoX86)
    {
        var tipo = typeof(WindowsBackend).GetNestedType(nombreTipo, BindingFlags.NonPublic);
        Assert.NotNull(tipo);

        var esperado = IntPtr.Size == 8 ? esperadoX64 : esperadoX86;
        Assert.Equal(esperado, Marshal.SizeOf(tipo));
    }

    [Theory]
    [InlineData("CreateFontIndirectW", "gdi32.dll")]
    [InlineData("GetStockObject", "gdi32.dll")]
    [InlineData("CreateSolidBrush", "gdi32.dll")]
    [InlineData("DeleteObject", "gdi32.dll")]
    [InlineData("SetTextColor", "gdi32.dll")]
    [InlineData("SetBkColor", "gdi32.dll")]
    [InlineData("SetBkMode", "gdi32.dll")]
    [InlineData("GetModuleHandleW", "kernel32.dll")]
    [InlineData("CreateWindowExW", "user32.dll")]
    [InlineData("AdjustWindowRectEx", "user32.dll")]
    [InlineData("GetOpenFileNameW", "comdlg32.dll")]
    [InlineData("SHBrowseForFolderW", "shell32.dll")]
    [InlineData("GetDC", "user32.dll")]
    [InlineData("ReleaseDC", "user32.dll")]
    [InlineData("DrawIconEx", "user32.dll")]
    [InlineData("DestroyIcon", "user32.dll")]
    [InlineData("FrameRect", "user32.dll")]
    [InlineData("SelectObject", "gdi32.dll")]
    [InlineData("SHGetStockIconInfo", "shell32.dll")]
    [InlineData("Shell_NotifyIconW", "shell32.dll")]
    [InlineData("ChooseColorW", "comdlg32.dll")]
    [InlineData("InitCommonControlsEx", "comctl32.dll")]
    [InlineData("OpenClipboard", "user32.dll")]
    [InlineData("EmptyClipboard", "user32.dll")]
    [InlineData("SetClipboardData", "user32.dll")]
    [InlineData("CloseClipboard", "user32.dll")]
    [InlineData("GlobalAlloc", "kernel32.dll")]
    [InlineData("GlobalLock", "kernel32.dll")]
    [InlineData("GlobalUnlock", "kernel32.dll")]
    [InlineData("GlobalFree", "kernel32.dll")]
    public void FuncionesCriticas_EstanEnLaDllCorrecta(string nombre, string dllEsperada)
    {
        var tipo = typeof(WindowsBackend).GetNestedType("Native", BindingFlags.NonPublic);
        Assert.NotNull(tipo);

        var metodos = tipo.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m.Name == nombre)
            .ToList();

        Assert.NotEmpty(metodos);
        Assert.All(metodos, m =>
            Assert.Equal(dllEsperada, m.GetCustomAttribute<DllImportAttribute>()?.Value));
    }
}
