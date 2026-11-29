using AccountSwitcher.Core.Abstractions;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Storage;
using AccountSwitcher.Core.Util;

namespace AccountSwitcher.Core.Providers.Epic;

/// <summary>
/// Cambio de cuenta en Epic Games Launcher:
///  - La sesión ("Recordarme") vive en GameUserSettings.ini, sección [RememberMe].
///  - Se guarda una copia cifrada del .ini por cuenta y se restaura al cambiar.
///  - IMPORTANTE: Epic renueva el token. Antes de cambiar se vuelve a respaldar el .ini
///    de la cuenta saliente; si no, el respaldo caduca y pide iniciar sesión otra vez.
/// </summary>
public sealed class EpicProvider(AppConfig config, SecureVault vault) : ILauncherProvider
{
    private static readonly string[] ProcessNames = ["EpicGamesLauncher", "EpicWebHelper"];

    private static readonly string[] KnownExePaths =
    [
        @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
        @"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
        @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win32\EpicGamesLauncher.exe",
    ];

    public LauncherKind Kind => LauncherKind.Epic;

    private string? LauncherExe =>
        !string.IsNullOrWhiteSpace(config.EpicLauncherPath) ? config.EpicLauncherPath
            : KnownExePaths.FirstOrDefault(File.Exists);
    // TODO: detectar la ruta desde el registro (protocolo com.epicgames.launcher)

    /// <summary>Ruta del .ini con el token. Según la versión puede estar en "Windows" o "WindowsEditor".</summary>
    private static string IniPath
    {
        get
        {
            var baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EpicGamesLauncher", "Saved", "Config");
            var candidates = new[] { "Windows", "WindowsEditor" }
                .Select(d => Path.Combine(baseDir, d, "GameUserSettings.ini"));
            return candidates.FirstOrDefault(File.Exists) ?? Path.Combine(baseDir, "Windows", "GameUserSettings.ini");
        }
    }

    public bool IsInstalled => LauncherExe is not null;

    public bool IsRunning() => ProcessHelper.IsRunning("EpicGamesLauncher");

    /// <summary>Epic no expone una lista de cuentas: se agregan con "Guardar sesión actual".</summary>
    public IReadOnlyList<Account> DiscoverAccounts() => [];

    /// <summary>
    /// No hay una forma fiable de leer qué cuenta está activa sin la API de Epic.
    /// TODO: investigar HKCU\Software\Epic Games\Unreal Engine\Identifiers (AccountId).
    /// </summary>
    public Account? DetectCurrentSession() => null;

    public Task SaveCurrentAsync(Account account, CancellationToken ct = default)
    {
        if (!File.Exists(IniPath))
            throw new InvalidOperationException("No hay sesión de Epic guardada. Inicia sesión con 'Recordarme'.");

        // TODO: validar que [RememberMe] tenga Data= no vacío antes de guardar
        vault.Save(Kind, account.Id, File.ReadAllBytes(IniPath));
        Log.Info($"Epic: sesión respaldada para {account.DisplayName}");
        return Task.CompletedTask;
    }

    public async Task SwitchToAsync(Account account, Account? previousAccount, string? gameId, CancellationToken ct = default)
    {
        var data = vault.Load(Kind, account.Id)
                   ?? throw new InvalidOperationException($"No hay sesión guardada para '{account.DisplayName}'.");

        await CloseAsync(ct);

        // Refrescar el token de la cuenta que sale (Epic lo rota)
        if (previousAccount is not null && previousAccount.Id != account.Id && File.Exists(IniPath))
            await SaveCurrentAsync(previousAccount, ct);

        // TODO: en vez de reemplazar el .ini completo, reemplazar solo [RememberMe]
        //       para conservar otros ajustes del launcher.
        AtomicFile.WriteAllBytes(IniPath, data);
        Log.Info($"Epic -> {account.DisplayName}");

        if (gameId is not null) LaunchGame(gameId);
        else StartLauncher();
    }

    /// <summary>El protocolo abre el launcher si está cerrado y lanza el juego.</summary>
    public void LaunchGame(string gameId) =>
        ProcessHelper.OpenUri($"com.epicgames.launcher://apps/{Uri.EscapeDataString(gameId)}?action=launch&silent=true");
    // TODO: algunos juegos requieren "Namespace:CatalogItemId:AppName" en vez de solo AppName

    public void StartLauncher()
    {
        if (LauncherExe is not null) ProcessHelper.Start(LauncherExe);
    }

    public async Task CloseAsync(CancellationToken ct = default)
    {
        if (!ProcessHelper.IsRunning(ProcessNames)) return;
        // Epic no tiene un comando de cierre limpio: se cierra el proceso.
        ProcessHelper.Kill(ProcessNames);
        await ProcessHelper.WaitForExitAsync(TimeSpan.FromSeconds(config.ShutdownTimeoutSeconds), ct, ProcessNames);
    }
}
