using System.Globalization;
using System.Text.RegularExpressions;
using Latino.Core.Runtime;
using Latino.Core.Types;

namespace Latino.Plugin.Dialogos;

/// <summary>Color RGB con representación hexadecimal canónica.</summary>
internal readonly record struct ColorRgb(int R, int G, int B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>COLORREF Win32 es 0x00BBGGRR, no 0x00RRGGBB.</summary>
    public uint ToColorRef => (uint)(R | (G << 8) | (B << 16));

    public static ColorRgb FromColorRef(uint cr) => new(
        (int)(cr & 0xFF), (int)((cr >> 8) & 0xFF), (int)((cr >> 16) & 0xFF));
}

/// <summary>Fecha civil válida, compatible con el diccionario de <c>lapsos</c>.</summary>
internal readonly record struct FechaValor(int Anio, int Mes, int Dia)
{
    public string Texto => $"{Anio:D4}-{Mes:D2}-{Dia:D2}";

    public static FechaValor Hoy => FromDateTime(DateTime.Today);

    public static FechaValor FromDateTime(DateTime fecha) => new(fecha.Year, fecha.Month, fecha.Day);

    public bool EsValida()
    {
        if (Anio < 1 || Anio > 9999 || Mes < 1 || Mes > 12) return false;
        try { _ = new DateTime(Anio, Mes, Dia); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    public DateTime ADateTime() => new(Anio, Mes, Dia);

    public static bool TryParse(string texto, out FechaValor fecha)
    {
        var parseada = Hito3Utilidades.ParsearFecha(texto);
        fecha = parseada ?? default;
        return parseada is not null;
    }
}

/// <summary>
/// Conversiones de color y fecha compartidas por los cuatro backends.
/// Todo error de formato se reporta como <see cref="RuntimeError"/> en español.
/// </summary>
internal static class Hito3Utilidades
{
    private static readonly Regex HexRegex = new(
        "^#?([0-9a-fA-F]{6})$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RgbRegex = new(
        "^rgba?\\s*\\(\\s*(\\d{1,3})\\s*[, ]\\s*(\\d{1,3})\\s*[, ]\\s*(\\d{1,3})" +
        "(?:\\s*[,/]\\s*[0-9.]+)?\\s*\\)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Acepta <c>#RRGGBB</c> o <c>RRGGBB</c> y devuelve hex canónico.</summary>
    public static string NormalizarHex(string valor, string nombreFuncion, string nombreArgumento)
    {
        var coincidencia = HexRegex.Match(valor ?? string.Empty);
        if (!coincidencia.Success)
            throw new RuntimeError(null!,
                $"{nombreFuncion}(): '{nombreArgumento}' debe ser un color #RRGGBB de 6 dígitos hexadecimales");

        return "#" + coincidencia.Groups[1].Value.ToUpperInvariant();
    }

    public static ColorRgb DesdeHex(string hexNormalizado) => new(
        Convert.ToInt32(hexNormalizado[1..3], 16),
        Convert.ToInt32(hexNormalizado[3..5], 16),
        Convert.ToInt32(hexNormalizado[5..7], 16));

    /// <summary>
    /// Parsea la salida de zenity/yad: <c>#RRGGBB</c>, <c>rgb(r,g,b)</c> o
    /// <c>rgba(r,g,b,a)</c>. Devuelve <c>null</c> si el formato no es reconocido.
    /// </summary>
    public static ColorRgb? ParsearSalidaGtk(string salida)
    {
        var valor = (salida ?? string.Empty).Trim();
        if (valor.Length == 0) return null;

        var hex = HexRegex.Match(valor);
        if (hex.Success)
            return DesdeHex("#" + hex.Groups[1].Value.ToUpperInvariant());

        var rgb = RgbRegex.Match(valor);
        if (!rgb.Success) return null;

        var componentes = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(rgb.Groups[i + 1].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out componentes[i]) ||
                componentes[i] < 0 || componentes[i] > 255)
                return null;
        }
        return new ColorRgb(componentes[0], componentes[1], componentes[2]);
    }

    public static string ColorInicial(LatinoObject? valor, string nombreFuncion)
    {
        if (valor is null || valor is LatinoNull) return "#0078D4";
        if (valor is not LatinoString cadena)
            throw new RuntimeError(null!,
                $"{nombreFuncion}(): 'color_inicial' debe ser una cadena #RRGGBB");
        return NormalizarHex(cadena.Value, nombreFuncion, "color_inicial");
    }

    /// <summary>
    /// Acepta <c>nulo</c>, <c>"AAAA-MM-DD"</c> o un diccionario con
    /// <c>anio</c>, <c>mes</c> y <c>dia</c> (formato de <c>lapsos</c>).
    /// </summary>
    public static FechaValor? FechaInicial(LatinoObject? valor, string nombreFuncion)
    {
        if (valor is null || valor is LatinoNull) return FechaValor.Hoy;

        if (valor is LatinoString cadena)
        {
            if (!DateTime.TryParseExact(cadena.Value, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                throw new RuntimeError(null!,
                    $"{nombreFuncion}(): 'fecha_inicial' debe tener el formato AAAA-MM-DD");
            return FechaValor.FromDateTime(fecha);
        }

        if (valor is LatinoDictionary diccionario)
        {
            var anio = EnteroClave(diccionario, "anio", nombreFuncion);
            var mes = EnteroClave(diccionario, "mes", nombreFuncion);
            var dia = EnteroClave(diccionario, "dia", nombreFuncion);
            var fecha = new FechaValor(anio, mes, dia);
            if (!fecha.EsValida())
                throw new RuntimeError(null!,
                    $"{nombreFuncion}(): 'fecha_inicial' contiene una fecha inválida");
            return fecha;
        }

        throw new RuntimeError(null!,
            $"{nombreFuncion}(): 'fecha_inicial' debe ser nulo, una cadena AAAA-MM-DD " +
            "o un diccionario con 'anio', 'mes' y 'dia'");
    }

    private static int EnteroClave(LatinoDictionary diccionario, string clave, string nombreFuncion)
    {
        if (!diccionario.Pairs.TryGetValue(new LatinoString(clave), out var valor) ||
            valor is not LatinoNumber numero ||
            double.IsNaN(numero.Value) || double.IsInfinity(numero.Value) ||
            numero.Value != Math.Floor(numero.Value))
            throw new RuntimeError(null!,
                $"{nombreFuncion}(): 'fecha_inicial.{clave}' debe ser un número entero");
        return (int)numero.Value;
    }

    /// <summary>Parseo estricto usado por macOS y la consola.</summary>
    public static FechaValor? ParsearFecha(string texto)
    {
        if (!DateTime.TryParseExact((texto ?? string.Empty).Trim(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
            return null;
        return FechaValor.FromDateTime(fecha);
    }
}
