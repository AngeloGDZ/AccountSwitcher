using System.IO;
using System.Runtime.InteropServices;
using AccountSwitcher.Core.Models;

namespace AccountSwitcher.Manager.Services;

/// <summary>
/// Crea accesos directos .lnk que apuntan a AccSwitch.exe con "launch &lt;perfil&gt;".
/// Vive en el Manager (no en el CLI) porque usa COM dinámico, que no es compatible con Native AOT.
/// </summary>
public sealed class ShortcutService
{
    /// <summary>AccSwitch.exe se publica en la misma carpeta que el Manager.</summary>
    public string CliPath => Path.Combine(AppContext.BaseDirectory, "AccSwitch.exe");

    public string CreateDesktopShortcut(GameProfile profile) =>
        CreateShortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), profile);

    public string CreateStartMenuShortcut(GameProfile profile) =>
        CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AccountSwitcher"), profile);

    private string CreateShortcut(string folder, GameProfile profile)
    {
        if (!File.Exists(CliPath))
            throw new FileNotFoundException("No se encontró AccSwitch.exe junto al Manager.", CliPath);

        Directory.CreateDirectory(folder);
        var safeName = string.Concat(profile.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var lnkPath = Path.Combine(folder, safeName + ".lnk");

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new InvalidOperationException("WScript.Shell no está disponible.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = CliPath;
            sc.Arguments = $"launch {profile.Id}";
            sc.WorkingDirectory = AppContext.BaseDirectory;
            sc.Description = $"{profile.Name} (cambia de cuenta automáticamente)";
            var icon = profile.IconPath ?? profile.ExePath;
            if (icon is not null && File.Exists(icon))
                sc.IconLocation = icon + ",0";
            sc.Save();
            Marshal.FinalReleaseComObject(sc);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
        return lnkPath;
    }

    // TODO: "Reemplazar accesos directos existentes" → buscar .lnk que apunten a steam://rungameid/<id>
    //       o al .exe del juego y redirigirlos a AccSwitch.
}
