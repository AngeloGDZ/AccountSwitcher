using System.Text.Json;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Providers.Steam;
using AccountSwitcher.Core.Util;
using AccountSwitcher.Core.Vdf;

namespace AccountSwitcher.Core.Games;

/// <summary>Detecta juegos instalados leyendo los manifiestos de cada launcher.</summary>
public static class GameScanner
{
    // AppIDs de Steam que no son juegos
    private static readonly HashSet<string> SteamIgnored = ["228980" /* Steamworks Common Redistributables */];

    public static List<InstalledGame> ScanAll(AppConfig config)
    {
        var games = new List<InstalledGame>();
        games.AddRange(Safe(() => ScanSteam(config)));
        games.AddRange(Safe(ScanEpic));
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>steamapps\libraryfolders.vdf → cada biblioteca → appmanifest_*.acf</summary>
    public static IEnumerable<InstalledGame> ScanSteam(AppConfig config)
    {
        var steamDir = SteamProvider.FindSteamDir(config);
        if (steamDir is null) yield break;

        var libFile = Path.Combine(steamDir, "steamapps", "libraryfolders.vdf");
        var libraries = new List<string> { steamDir };
        if (File.Exists(libFile))
        {
            var folders = VdfSerializer.Load(libFile).GetObject("libraryfolders");
            foreach (var (_, lib) in folders?.Children() ?? [])
                if (lib.GetString("path") is { } p) libraries.Add(p);
        }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var steamapps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(steamapps)) continue;

            foreach (var acf in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                var app = VdfSerializer.Load(acf).GetObject("AppState");
                var appId = app?.GetString("appid");
                var name = app?.GetString("name");
                if (appId is null || name is null || SteamIgnored.Contains(appId)) continue;

                var installDir = app!.GetString("installdir") is { } d ? Path.Combine(steamapps, "common", d) : null;
                yield return new InstalledGame(LauncherKind.Steam, appId, name, installDir, ExePath: null);
                // TODO: icono → <steam>\steam\games\<hash>.ico o appcache\librarycache
            }
        }
    }

    /// <summary>C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item (JSON)</summary>
    public static IEnumerable<InstalledGame> ScanEpic()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;

        foreach (var file in Directory.EnumerateFiles(dir, "*.item"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var r = doc.RootElement;
            var appName = Str(r, "AppName");
            var name = Str(r, "DisplayName");
            if (appName is null || name is null) continue;

            var installDir = Str(r, "InstallLocation");
            var exe = Str(r, "LaunchExecutable");
            var exePath = installDir is not null && exe is not null ? Path.Combine(installDir, exe) : null;

            yield return new InstalledGame(LauncherKind.Epic, appName, name, installDir, exePath);
        }
    }

    private static string? Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IEnumerable<InstalledGame> Safe(Func<IEnumerable<InstalledGame>> scan)
    {
        try { return scan().ToList(); }
        catch (Exception ex) { Log.Error(ex); return []; }
    }
}
