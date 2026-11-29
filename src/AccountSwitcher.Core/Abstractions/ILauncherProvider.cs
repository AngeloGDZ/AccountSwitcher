using AccountSwitcher.Core.Models;

namespace AccountSwitcher.Core.Abstractions;

/// <summary>
/// Contrato que implementa cada launcher (Steam, Epic, ...).
/// Agregar un launcher nuevo = una clase nueva que implemente esto.
/// </summary>
public interface ILauncherProvider
{
    LauncherKind Kind { get; }

    /// <summary>Se encontró el ejecutable del launcher.</summary>
    bool IsInstalled { get; }

    bool IsRunning();

    /// <summary>Cuentas que el launcher ya recuerda (Steam sí; Epic no expone lista).</summary>
    IReadOnlyList<Account> DiscoverAccounts();

    /// <summary>Intenta identificar la sesión iniciada ahora mismo (null si no se puede).</summary>
    Account? DetectCurrentSession();

    /// <summary>Respalda los datos de sesión actuales bajo esa cuenta (Epic: copia del token).</summary>
    Task SaveCurrentAsync(Account account, CancellationToken ct = default);

    /// <summary>
    /// Cierra el launcher, deja lista la sesión de <paramref name="account"/> y lo vuelve a abrir.
    /// Si <paramref name="gameId"/> no es null, lanza ese juego al abrir.
    /// </summary>
    /// <param name="previousAccount">Cuenta que estaba activa (para refrescar su respaldo antes de cambiar).</param>
    Task SwitchToAsync(Account account, Account? previousAccount, string? gameId, CancellationToken ct = default);

    /// <summary>Lanza un juego con la sesión que esté activa.</summary>
    void LaunchGame(string gameId);

    /// <summary>Abre el launcher sin cambiar nada.</summary>
    void StartLauncher();

    Task CloseAsync(CancellationToken ct = default);
}
