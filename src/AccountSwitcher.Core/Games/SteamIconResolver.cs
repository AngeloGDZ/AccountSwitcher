namespace AccountSwitcher.Core.Games;

/// <summary>
/// Busca el icono de un juego de Steam, en este orden:
///  1. El .ico que usa el acceso directo que Steam crea (archivos .url con steam://rungameid/&lt;appid&gt;).
///  2. El .exe principal del juego dentro de su carpeta de instalación (heurística).
///  3. El icono de steam.exe (mejor que el icono genérico).
/// </summary>
public static class SteamIconResolver
{
    // Ejecutables que no son el juego (instaladores, reportes de errores, antitrampas, etc.)
    private static readonly string[] ExcludedWords =
    [
        "unins", "crash", "redist", "setup", "install", "vcredist", "dxsetup", "directx", "dotnet",
        "report", "helper", "updater", "prereq", "easyanticheat", "battleye", "eac", "be_service",
        "cefprocess", "webhelper", "launcherpatcher", "touchup", "cleanup", "benchmark", "server",
    ];

    public static string? Resolve(string? steamDir, string appId, string? installDir) =>
        FromSteamShortcuts(appId)
        ?? FromInstallDir(installDir)
        ?? (steamDir is null ? null : ExistingOrNull(Path.Combine(steamDir, "steam.exe")));

    /// <summary>Lee los .url de Steam (escritorio y menú Inicio) y toma su IconFile.</summary>
    private static string? FromSteamShortcuts(string appId)
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Steam"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Steam"),
        };
        var wantedUrl = $"URL=steam://rungameid/{appId}";

        foreach (var folder in folders.Where(Directory.Exists))
        foreach (var file in Directory.EnumerateFiles(folder, "*.url"))
        {
            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch { continue; }

            if (!lines.Any(l => l.Trim().Equals(wantedUrl, StringComparison.OrdinalIgnoreCase))) continue;

            var icon = lines.FirstOrDefault(l => l.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase));
            if (icon is not null && ExistingOrNull(icon["IconFile=".Length..].Trim()) is { } path)
                return path;
        }
        return null;
    }

    /// <summary>
    /// Elige el .exe más probable: nombre parecido a la carpeta, poca profundidad y mayor tamaño.
    /// </summary>
    private static string? FromInstallDir(string? installDir)
    {
        if (installDir is null || !Directory.Exists(installDir)) return null;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 3,
            IgnoreInaccessible = true,
        };

        var dirKey = Normalize(Path.GetFileName(installDir.TrimEnd('\\', '/')));

        return Directory.EnumerateFiles(installDir, "*.exe", options)
            .Where(f => !IsExcluded(Path.GetFileNameWithoutExtension(f)))
            .Select(f =>
            {
                var name = Normalize(Path.GetFileNameWithoutExtension(f));
                var depth = Path.GetRelativePath(installDir, f).Count(c => c is '\\' or '/');
                var nameMatches = name.Length > 0 && dirKey.Length > 0 && (name.Contains(dirKey) || dirKey.Contains(name));
                long size;
                try { size = new FileInfo(f).Length; } catch { size = 0; }
                return (Path: f, NameMatches: nameMatches, Depth: depth, Size: size);
            })
            .OrderByDescending(x => x.NameMatches)
            .ThenBy(x => x.Depth)
            .ThenByDescending(x => x.Size)
            .Select(x => x.Path)
            .FirstOrDefault();
    }

    private static bool IsExcluded(string exeName)
    {
        var n = exeName.ToLowerInvariant();
        return ExcludedWords.Any(n.Contains);
    }

    private static string Normalize(string s) =>
        new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static string? ExistingOrNull(string path) => File.Exists(path) ? path : null;
}
