using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Util;

namespace AccountSwitcher.Core.Storage;

/// <summary>JSON con source generator: compatible con Native AOT (sin reflexión).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppConfig))]
internal partial class CoreJsonContext : JsonSerializerContext;

public sealed class ConfigStore(string? path = null)
{
    private readonly string _path = path ?? AppPaths.ConfigFile;

    public AppConfig Load()
    {
        if (!File.Exists(_path)) return new AppConfig();
        try
        {
            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize(json, CoreJsonContext.Default.AppConfig) ?? new AppConfig();
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            File.Copy(_path, _path + ".corrupt", overwrite: true);
            return new AppConfig();
        }
        // TODO: migraciones según SchemaVersion
    }

    public void Save(AppConfig config) =>
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(config, CoreJsonContext.Default.AppConfig));
}

/// <summary>
/// Respaldos de sesión cifrados con DPAPI (solo el mismo usuario de Windows puede descifrarlos).
/// </summary>
public sealed class SecureVault(string? root = null)
{
    private static readonly byte[] Entropy = "AccountSwitcher.vault.v1"u8.ToArray();
    private readonly string _root = root ?? AppPaths.VaultDir;

    public void Save(LauncherKind launcher, string accountId, byte[] data)
    {
        var enc = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
        AtomicFile.WriteAllBytes(PathFor(launcher, accountId), enc);
    }

    public byte[]? Load(LauncherKind launcher, string accountId)
    {
        var path = PathFor(launcher, accountId);
        if (!File.Exists(path)) return null;
        return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
    }

    public bool Exists(LauncherKind launcher, string accountId) => File.Exists(PathFor(launcher, accountId));

    public void Delete(LauncherKind launcher, string accountId)
    {
        var path = PathFor(launcher, accountId);
        if (File.Exists(path)) File.Delete(path);
    }

    private string PathFor(LauncherKind launcher, string accountId)
    {
        var safe = string.Concat(accountId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(_root, launcher.ToString().ToLowerInvariant(), safe + ".bin");
    }
}
