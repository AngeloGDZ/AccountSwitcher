namespace AccountSwitcher.Core.Models;

public enum LauncherKind
{
    Steam,
    Epic,
    // TODO: GOG, BattleNet, Ubisoft, EA... (un provider nuevo por cada uno)
}

/// <summary>Una cuenta guardada de algún launcher.</summary>
public sealed class Account
{
    /// <summary>Id interno estable (ej: "steam-7656119...", "epic-3f2a...").</summary>
    public string Id { get; set; } = "";
    public LauncherKind Launcher { get; set; }
    /// <summary>Nombre de inicio de sesión (Steam: AccountName). En Epic puede quedar vacío.</summary>
    public string Login { get; set; } = "";
    /// <summary>Nombre visible elegido por el usuario o el alias del perfil.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>Id del launcher (Steam: SteamID64; Epic: AccountId si se logra detectar).</summary>
    public string? ExternalId { get; set; }
    public DateTime? LastUsed { get; set; }

    public override string ToString() => $"[{Launcher}] {DisplayName}";
}

/// <summary>Un juego marcado para usar siempre una cuenta concreta.</summary>
public sealed class GameProfile
{
    /// <summary>Id estable usado por el acceso directo: "steam-730", "epic-fortnite".</summary>
    public string Id { get; set; } = "";
    public LauncherKind Launcher { get; set; }
    /// <summary>Steam: AppID. Epic: AppName del manifiesto.</summary>
    public string GameId { get; set; } = "";
    public string Name { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string? ExePath { get; set; }
    /// <summary>Archivo del que sale el icono del acceso directo (.ico o .exe).</summary>
    public string? IconPath { get; set; }
}

/// <summary>Juego detectado en disco (no necesariamente asignado a una cuenta).</summary>
public sealed record InstalledGame(
    LauncherKind Launcher,
    string GameId,
    string Name,
    string? InstallDir,
    string? ExePath)
{
    public override string ToString() => $"[{Launcher}] {Name}";
}

public sealed class AppConfig
{
    public int SchemaVersion { get; set; } = 1;
    public List<Account> Accounts { get; set; } = new();
    public List<GameProfile> Games { get; set; } = new();

    /// <summary>Cuenta activa por launcher (clave = nombre del LauncherKind).</summary>
    public Dictionary<string, string> ActiveAccountIds { get; set; } = new();

    /// <summary>Rutas manuales (si la detección automática falla).</summary>
    public string? SteamPath { get; set; }
    public string? EpicLauncherPath { get; set; }

    /// <summary>Abrir Steam sin mostrar la ventana principal.</summary>
    public bool SteamSilent { get; set; } = true;
    public int ShutdownTimeoutSeconds { get; set; } = 15;

    public string? GetActive(LauncherKind kind) =>
        ActiveAccountIds.TryGetValue(kind.ToString(), out var id) ? id : null;

    public void SetActive(LauncherKind kind, string accountId) =>
        ActiveAccountIds[kind.ToString()] = accountId;
}
