using AccountSwitcher.Core.Abstractions;
using AccountSwitcher.Core.Games;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Providers.Epic;
using AccountSwitcher.Core.Providers.Steam;
using AccountSwitcher.Core.Storage;

namespace AccountSwitcher.Core.Services;

/// <summary>
/// Punto de entrada único para el CLI y el Manager:
/// resuelve cuentas, decide si hay que cambiar y lanza juegos.
/// </summary>
public sealed class SwitcherService
{
    private readonly ConfigStore _store;
    private readonly SecureVault _vault;
    private readonly Dictionary<LauncherKind, ILauncherProvider> _providers;

    public AppConfig Config { get; }

    private SwitcherService(ConfigStore store, SecureVault vault)
    {
        _store = store;
        _vault = vault;
        Config = store.Load();
        _providers = new()
        {
            [LauncherKind.Steam] = new SteamProvider(Config),
            [LauncherKind.Epic] = new EpicProvider(Config, vault),
        };
    }

    public static SwitcherService Create() => new(new ConfigStore(), new SecureVault());

    public ILauncherProvider Provider(LauncherKind kind) => _providers[kind];

    public void Save() => _store.Save(Config);

    // ---------- Cuentas ----------

    public Account? FindAccount(LauncherKind kind, string reference) =>
        Config.Accounts.FirstOrDefault(a => a.Launcher == kind && (
            a.Id.Equals(reference, StringComparison.OrdinalIgnoreCase) ||
            a.Login.Equals(reference, StringComparison.OrdinalIgnoreCase) ||
            a.DisplayName.Equals(reference, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Agrega a la config las cuentas que Steam ya recuerda.</summary>
    public int ImportSteamAccounts()
    {
        var added = 0;
        foreach (var acc in Provider(LauncherKind.Steam).DiscoverAccounts())
        {
            if (Config.Accounts.Any(a => a.Id == acc.Id)) continue;
            Config.Accounts.Add(acc);
            added++;
        }
        Save();
        return added;
    }

    /// <summary>Guarda la sesión actual del launcher como una cuenta (Epic: requiere nombre).</summary>
    public async Task<Account> SaveCurrentAsync(LauncherKind kind, string? displayName, CancellationToken ct = default)
    {
        var p = Provider(kind);
        var detected = p.DetectCurrentSession();

        Account account;
        if (detected is not null)
        {
            account = Config.Accounts.FirstOrDefault(a => a.Id == detected.Id) ?? detected;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(displayName))
                throw new InvalidOperationException("No se pudo identificar la cuenta: indica un nombre (--name).");
            account = FindAccount(kind, displayName) ?? new Account
            {
                Id = $"{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}",
                Launcher = kind,
                DisplayName = displayName,
            };
        }

        if (!string.IsNullOrWhiteSpace(displayName)) account.DisplayName = displayName;
        await p.SaveCurrentAsync(account, ct);

        if (!Config.Accounts.Contains(account)) Config.Accounts.Add(account);
        Config.SetActive(kind, account.Id);
        Save();
        return account;
    }

    public void RemoveAccount(string accountId)
    {
        var acc = Config.Accounts.FirstOrDefault(a => a.Id == accountId);
        if (acc is null) return;
        Config.Accounts.Remove(acc);
        Config.Games.RemoveAll(g => g.AccountId == accountId);
        _vault.Delete(acc.Launcher, acc.Id);
        Save();
    }

    // ---------- Cambio y lanzamiento ----------

    public Task SwitchAsync(LauncherKind kind, string accountRef, CancellationToken ct = default)
    {
        var account = FindAccount(kind, accountRef)
                      ?? throw new InvalidOperationException($"No existe la cuenta '{accountRef}' en {kind}.");
        return SwitchAndLaunchAsync(kind, account, gameId: null, ct);
    }

    /// <summary>Lo que ejecuta un acceso directo: "launch steam-730".</summary>
    public Task LaunchProfileAsync(string profileId, CancellationToken ct = default)
    {
        var profile = Config.Games.FirstOrDefault(g => g.Id.Equals(profileId, StringComparison.OrdinalIgnoreCase))
                      ?? throw new InvalidOperationException($"No existe el perfil de juego '{profileId}'.");
        var account = Config.Accounts.FirstOrDefault(a => a.Id == profile.AccountId)
                      ?? throw new InvalidOperationException($"La cuenta asignada a '{profile.Name}' ya no existe.");
        return SwitchAndLaunchAsync(profile.Launcher, account, profile.GameId, ct);
    }

    public Task LaunchGameAsync(LauncherKind kind, string gameId, string? accountRef, CancellationToken ct = default)
    {
        Account? account = null;
        if (accountRef is not null)
            account = FindAccount(kind, accountRef)
                      ?? throw new InvalidOperationException($"No existe la cuenta '{accountRef}' en {kind}.");
        return SwitchAndLaunchAsync(kind, account, gameId, ct);
    }

    private async Task SwitchAndLaunchAsync(LauncherKind kind, Account? account, string? gameId, CancellationToken ct)
    {
        var p = Provider(kind);
        var current = CurrentAccount(kind);

        // Ya está en la cuenta correcta: no se reinicia el launcher (lo más rápido posible)
        if (account is null || (current?.Id == account.Id && p.IsRunning()))
        {
            if (gameId is not null) p.LaunchGame(gameId);
            else if (!p.IsRunning()) p.StartLauncher();
            return;
        }

        await p.SwitchToAsync(account, current, gameId, ct);
        account.LastUsed = DateTime.Now;
        Config.SetActive(kind, account.Id);
        Save();
    }

    public Account? CurrentAccount(LauncherKind kind)
    {
        var detected = Provider(kind).DetectCurrentSession();
        var id = detected?.Id ?? Config.GetActive(kind);
        return Config.Accounts.FirstOrDefault(a => a.Id == id);
    }

    // ---------- Perfiles de juego ----------

    public GameProfile UpsertGameProfile(InstalledGame game, Account account)
    {
        if (game.Launcher != account.Launcher)
            throw new InvalidOperationException("La cuenta debe ser del mismo launcher que el juego.");

        var id = $"{game.Launcher.ToString().ToLowerInvariant()}-{game.GameId}".ToLowerInvariant();
        var profile = Config.Games.FirstOrDefault(g => g.Id == id);
        if (profile is null)
        {
            profile = new GameProfile { Id = id };
            Config.Games.Add(profile);
        }

        profile.Launcher = game.Launcher;
        profile.GameId = game.GameId;
        profile.Name = game.Name;
        profile.AccountId = account.Id;
        profile.ExePath = game.ExePath;
        profile.IconPath = game.Launcher == LauncherKind.Steam
            ? SteamIconResolver.Resolve(SteamProvider.FindSteamDir(Config), game.GameId, game.InstallDir)
            : game.ExePath;
        Save();
        return profile;
    }
}
