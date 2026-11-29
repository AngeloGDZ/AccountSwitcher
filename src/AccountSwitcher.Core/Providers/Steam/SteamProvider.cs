using AccountSwitcher.Core.Abstractions;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Util;
using AccountSwitcher.Core.Vdf;
using Microsoft.Win32;

namespace AccountSwitcher.Core.Providers.Steam;

/// <summary>
/// Cambio de cuenta en Steam:
///  1. Cerrar Steam (steam.exe -shutdown, y matar el proceso si no responde).
///  2. loginusers.vdf: MostRecent=1 en la cuenta elegida y 0 en las demás.
///  3. Registro HKCU\Software\Valve\Steam: AutoLoginUser = cuenta, RememberPassword = 1.
///  4. Abrir Steam (-silent, y -applaunch &lt;appid&gt; si hay un juego).
/// Requisito: cada cuenta debe haber iniciado sesión una vez con "Recordarme".
/// </summary>
public sealed class SteamProvider(AppConfig config) : ILauncherProvider
{
    private const string RegKey = @"Software\Valve\Steam";
    private static readonly string[] ProcessNames = ["steam", "steamwebhelper"];

    public LauncherKind Kind => LauncherKind.Steam;

    public string? SteamDir => FindSteamDir(config);
    private string? SteamExe => SteamDir is null ? null : Path.Combine(SteamDir, "steam.exe");
    private string? LoginUsersPath => SteamDir is null ? null : Path.Combine(SteamDir, "config", "loginusers.vdf");

    public bool IsInstalled => SteamExe is not null && File.Exists(SteamExe);

    public bool IsRunning() => ProcessHelper.IsRunning("steam");

    public static string? FindSteamDir(AppConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.SteamPath)) return config.SteamPath;
        using var key = Registry.CurrentUser.OpenSubKey(RegKey);
        var path = key?.GetValue("SteamPath") as string; // viene con '/' en vez de '\'
        return path?.Replace('/', '\\');
        // TODO: fallback a HKLM\SOFTWARE\WOW6432Node\Valve\Steam\InstallPath
    }

    public IReadOnlyList<Account> DiscoverAccounts()
    {
        var users = LoadLoginUsers()?.GetObject("users");
        if (users is null) return [];

        var list = new List<Account>();
        foreach (var (steamId, u) in users.Children())
        {
            var login = u.GetString("AccountName");
            if (string.IsNullOrEmpty(login)) continue;
            list.Add(new Account
            {
                Id = $"steam-{steamId}",
                Launcher = LauncherKind.Steam,
                Login = login,
                DisplayName = u.GetString("PersonaName") ?? login,
                ExternalId = steamId,
            });
        }
        return list;
        // TODO: avatar desde config\avatarcache\<steamid64>.png
    }

    public Account? DetectCurrentSession()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegKey);
        var login = key?.GetValue("AutoLoginUser") as string;
        if (string.IsNullOrEmpty(login)) return null;
        return DiscoverAccounts().FirstOrDefault(a => a.Login.Equals(login, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Steam guarda sus propios tokens por cuenta (config\local.vdf): no hay nada que respaldar.</summary>
    public Task SaveCurrentAsync(Account account, CancellationToken ct = default) => Task.CompletedTask;

    public async Task SwitchToAsync(Account account, Account? previousAccount, string? gameId, CancellationToken ct = default)
    {
        if (!IsInstalled) throw new InvalidOperationException("No se encontró Steam. Configura la ruta en Ajustes.");

        await CloseAsync(ct);
        UpdateLoginUsers(account.Login);

        using (var key = Registry.CurrentUser.CreateSubKey(RegKey))
        {
            key.SetValue("AutoLoginUser", account.Login, RegistryValueKind.String);
            key.SetValue("RememberPassword", 1, RegistryValueKind.DWord);
        }

        var args = new List<string>();
        if (config.SteamSilent) args.Add("-silent");
        if (gameId is not null) { args.Add("-applaunch"); args.Add(gameId); }

        Log.Info($"Steam -> {account.Login} {string.Join(' ', args)}");
        ProcessHelper.Start(SteamExe!, string.Join(' ', args));
    }

    public void LaunchGame(string gameId) => ProcessHelper.OpenUri($"steam://rungameid/{gameId}");

    public void StartLauncher()
    {
        if (IsInstalled) ProcessHelper.Start(SteamExe!, config.SteamSilent ? "-silent" : "");
    }

    public async Task CloseAsync(CancellationToken ct = default)
    {
        if (!IsRunning()) return;

        ProcessHelper.Start(SteamExe!, "-shutdown"); // cierre limpio: Steam guarda su estado
        var timeout = TimeSpan.FromSeconds(config.ShutdownTimeoutSeconds);
        if (!await ProcessHelper.WaitForExitAsync(timeout, ct, ProcessNames))
        {
            Log.Warn("Steam no cerró a tiempo; se fuerza el cierre.");
            ProcessHelper.Kill(ProcessNames);
        }
    }

    private VdfObject? LoadLoginUsers()
    {
        var path = LoginUsersPath;
        return path is not null && File.Exists(path) ? VdfSerializer.Load(path) : null;
    }

    private void UpdateLoginUsers(string login)
    {
        var path = LoginUsersPath!;
        var root = LoadLoginUsers() ?? throw new InvalidOperationException("No existe loginusers.vdf.");
        var users = root.GetObject("users") ?? throw new InvalidOperationException("loginusers.vdf sin sección 'users'.");

        var found = false;
        foreach (var (_, u) in users.Children())
        {
            var isTarget = string.Equals(u.GetString("AccountName"), login, StringComparison.OrdinalIgnoreCase);
            u["MostRecent"] = isTarget ? "1" : "0";
            if (!isTarget) continue;

            found = true;
            u["AllowAutoLogin"] = "1";
            u["RememberPassword"] = "1";
            u["WantsOfflineMode"] = "0";     // TODO: opción para entrar en modo offline
            u["SkipOfflineModeWarning"] = "0";
        }

        if (!found)
            throw new InvalidOperationException(
                $"La cuenta '{login}' no tiene sesión recordada en Steam. Inicia sesión una vez con 'Recordarme'.");

        File.Copy(path, path + ".bak", overwrite: true);
        AtomicFile.WriteAllText(path, VdfSerializer.Serialize(root));
    }
}
