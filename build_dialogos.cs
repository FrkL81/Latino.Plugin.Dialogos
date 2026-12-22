using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

// Empaquetador multiplataforma (file-based app de .NET 10).
// Uso: dotnet run build_dialogos.cs [--skip-tests] [--version X.Y.Z]

var root = Directory.GetCurrentDirectory();
var csproj = Path.Combine(root, "Latino.Plugin.Dialogos", "Latino.Plugin.Dialogos.csproj");
if (!File.Exists(csproj))
{
    Console.Error.WriteLine($"No se encontró {csproj}. Ejecuta desde la raíz del repositorio.");
    return 1;
}

var skipTests = args.Contains("--skip-tests");
string? versionOverride = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--version" && i + 1 < args.Length) versionOverride = args[++i];
    else if (args[i].StartsWith("--version=", StringComparison.Ordinal))
        versionOverride = args[i]["--version=".Length..];
}

var version = versionOverride
    ?? XDocument.Load(csproj).Descendants("Version").FirstOrDefault()?.Value.Trim()
    ?? "0.0.0";
if (string.IsNullOrWhiteSpace(version))
{
    Console.Error.WriteLine("La versión leída del .csproj está vacía.");
    return 1;
}

Console.WriteLine($"Latino.Plugin.Dialogos v{version}");

static int EjecutarDotnet(string[] argumentos, string directorio)
{
    var inicio = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = directorio,
        UseShellExecute = false
    };
    foreach (var arg in argumentos) inicio.ArgumentList.Add(arg);
    using var proceso = Process.Start(inicio)
        ?? throw new InvalidOperationException("No se pudo iniciar dotnet.");
    proceso.WaitForExit();
    return proceso.ExitCode;
}

if (!skipTests)
{
    Console.WriteLine("== Pruebas ==");
    var codigo = EjecutarDotnet(["test", "Latino.Plugin.Dialogos.Tests/", "-c", "Release"], root);
    if (codigo != 0)
    {
        Console.Error.WriteLine($"dotnet test falló con código {codigo}.");
        return 1;
    }
}

Console.WriteLine("== Compilación ==");
var build = EjecutarDotnet(
    ["build", "Latino.Plugin.Dialogos/Latino.Plugin.Dialogos.csproj", "-c", "Release"], root);
if (build != 0)
{
    Console.Error.WriteLine($"dotnet build falló con código {build}.");
    return 1;
}

var dllFuente = Path.Combine(root, "Latino.Plugin.Dialogos", "bin", "Release", "net10.0", "dialogos.dll");
if (!File.Exists(dllFuente))
{
    Console.Error.WriteLine($"Falta el ensamblado compilado: {dllFuente}");
    return 1;
}

var dist = Path.Combine(root, "dist");
if (Directory.Exists(dist)) Directory.Delete(dist, recursive: true);
var paquete = Path.Combine(dist, "package");
Directory.CreateDirectory(paquete);
Directory.CreateDirectory(Path.Combine(paquete, "docs", "imagenes"));

Console.WriteLine("== Ensamblado de dist/package ==");
File.Copy(dllFuente, Path.Combine(paquete, "dialogos.dll"), overwrite: true);
File.Copy(dllFuente, Path.Combine(dist, "dialogos.dll"), overwrite: true);
File.Copy(Path.Combine(root, "README.md"), Path.Combine(paquete, "README.md"), overwrite: true);
File.Copy(Path.Combine(root, "LICENSE"), Path.Combine(paquete, "LICENSE"), overwrite: true);
File.Copy(
    Path.Combine(root, "docs", "MANUAL_DIALOGOS.md"),
    Path.Combine(paquete, "docs", "MANUAL_DIALOGOS.md"),
    overwrite: true);

var imagenes = Directory.GetFiles(Path.Combine(root, "docs", "imagenes"))
    .Where(ruta => Path.GetFileName(ruta) != ".gitkeep")
    .OrderBy(ruta => ruta, StringComparer.OrdinalIgnoreCase);
foreach (var imagen in imagenes)
    File.Copy(imagen, Path.Combine(paquete, "docs", "imagenes", Path.GetFileName(imagen)), overwrite: true);

Console.WriteLine("== ZIP ==");
var nombreZip = $"Latino.Plugin.Dialogos-v{version}.zip";
var rutaZip = Path.Combine(dist, nombreZip);
using (var flujo = File.Create(rutaZip))
using (var zip = new ZipArchive(flujo, ZipArchiveMode.Create))
{
    // Entradas de directorio (permisos 0755 | S_IFDIR).
    foreach (var directorio in Directory.GetDirectories(paquete, "*", SearchOption.AllDirectories)
                 .OrderBy(ruta => ruta, StringComparer.OrdinalIgnoreCase))
    {
        var relativo = Path.GetRelativePath(paquete, directorio).Replace('\\', '/') + "/";
        var entrada = zip.CreateEntry(relativo, CompressionLevel.Optimal);
        entrada.ExternalAttributes = (int)(0x41EDu << 16); // drwxr-xr-x
    }

    foreach (var archivo in Directory.GetFiles(paquete, "*", SearchOption.AllDirectories)
                 .OrderBy(ruta => ruta, StringComparer.OrdinalIgnoreCase))
    {
        var relativo = Path.GetRelativePath(paquete, archivo).Replace('\\', '/');
        var esDll = Path.GetExtension(archivo).Equals(".dll", StringComparison.OrdinalIgnoreCase);
        var entrada = zip.CreateEntry(relativo, CompressionLevel.Optimal);
        // 0755 | S_IFREG para DLL, 0644 | S_IFREG para documentos/imágenes.
        entrada.ExternalAttributes = (int)((esDll ? 0x81EDu : 0x81A4u) << 16);
        using var origen = File.OpenRead(archivo);
        using var destino = entrada.Open();
        origen.CopyTo(destino);
    }
}

Console.WriteLine("== Checksums ==");
static string Sha256Archivo(string ruta) =>
    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ruta))).ToLowerInvariant();

var checksums = new StringBuilder()
    .Append(Sha256Archivo(rutaZip)).Append("  ").Append(nombreZip).Append('\n')
    .Append(Sha256Archivo(Path.Combine(dist, "dialogos.dll"))).Append("  dialogos.dll\n")
    .ToString();
File.WriteAllText(Path.Combine(dist, "SHA256SUMS.txt"), checksums, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

Console.WriteLine($"Listo: {rutaZip}");
Console.WriteLine($"      {Path.Combine(dist, "SHA256SUMS.txt")}");
return 0;
