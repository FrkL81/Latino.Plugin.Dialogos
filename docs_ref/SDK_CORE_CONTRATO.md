# Contrato del SDK `Latino.Core` (v1.0.81 — .NET 10)

Este documento resume las clases reales de `Latino.Core.dll` necesarias para desarrollar un plugin oficial de Latino.NET.

## 1. Carga de Plugins (`PluginLoader`)

Cuando un script ejecuta `incluir("dialogos")`, el motor busca `dialogos.dll` en:
1. El directorio del script actual (`Directory.GetCurrentDirectory()`).
2. El directorio de `latino.exe`.
3. La subcarpeta `lib/` junto a `latino.exe`.

El `.csproj` **DEBE** declarar `<AssemblyName>dialogos</AssemblyName>` y apuntar a `<TargetFramework>net10.0</TargetFramework>`.

`PluginLoader` escanea métodos `public static` decorados con `[LatinoExtension]` que tengan exactamente una de estas dos firmas:
- `public static LatinoObject Metodo(Interpreter interp, List<LatinoObject> args)`
- `public static LatinoObject Metodo(List<LatinoObject> args)`

> **Importante sobre aridad:** `PluginLoader` registra los métodos con aridad variable (`-1`). Cada función debe validar manualmente `args.Count` y los tipos recibidos, lanzando `new RuntimeError(null!, "mensaje en español")` si faltan argumentos o son inválidos.

## 2. Atributo `[LatinoExtension]`

Namespace: `Latino.Core.Types`
```csharp
[LatinoExtension("dialogos.mensaje",
    Args = "texto, [titulo], [icono]",
    Help = "Descripción clara en español.",
    Returns = "logico")] // opcional, defecto "nulo"
```

## 3. Tipos del Sistema (`Latino.Core.Types`)

- `LatinoObject` (clase base abstracta)
  - `string TypeName` (`"cadena"`, `"decimal"`, `"logico"`, `"nulo"`, `"lista"`, `"diccionario"`, etc.)
  - `override string ToString()`
- `LatinoString(string value)` → `.Value`
- `LatinoNumber(double value)` → `.Value`
- `LatinoBoolean(bool value)` → `.Value` (`ToString()` devuelve `"cierto"` o `"falso"`)
- `LatinoNull.Instance` → singleton de `nulo`
- `LatinoList(List<LatinoObject> elements)` → `.Elements`
- `LatinoDictionary(Dictionary<LatinoObject, LatinoObject> pairs, bool isReadOnly = false)`
  - Usar siempre `new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)` al construir diccionarios.

## 4. Runtime y Errores (`Latino.Core.Runtime`)

- `RuntimeError(Token token, string message)` → En plugins, pasar `null!` como token (`throw new RuntimeError(null!, "Mensaje claro en español");`). El intérprete añade la línea de código automáticamente.
- `Interpreter`:
  - `interp.Out` (`TextWriter`): usar para imprimir en consola cuando haya modo consola/headless (no `Console.WriteLine` directo si se dispone de `Interpreter`, para facilitar tests).
  - `interp.In` (`TextReader`): usar para leer entrada en modo consola/headless.
