using System.Diagnostics;
using System.Text;

namespace AccountSwitcher.Core.Util;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AccountSwitcher");

    public static string ConfigFile => Path.Combine(Root, "config.json");
    public static string VaultDir => Path.Combine(Root, "vault");
    public static string LogDir => Path.Combine(Root, "logs");
}

public static class ProcessHelper
{
    public static bool IsRunning(params string[] names)
    {
        foreach (var name in names)
        {
            var procs = Process.GetProcessesByName(name);
            var any = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    /// <summary>Espera a que los procesos terminen. Polling corto: solo corre durante el cambio.</summary>
    public static async Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken ct, params string[] names)
    {
        var sw = Stopwatch.StartNew();
        while (IsRunning(names))
        {
            if (sw.Elapsed > timeout) return false;
            await Task.Delay(200, ct);
        }
        return true;
    }

    public static void Kill(params string[] names)
    {
        foreach (var name in names)
        foreach (var p in Process.GetProcessesByName(name))
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
            catch (Exception ex) { Log.Warn($"No se pudo cerrar {name}: {ex.Message}"); }
            finally { p.Dispose(); }
        }
    }

    public static void Start(string exe, string args = "")
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        };
        Process.Start(psi)?.Dispose();
    }

    /// <summary>Abre un protocolo registrado (steam://, com.epicgames.launcher://).</summary>
    public static void OpenUri(string uri) =>
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
}

public static class AtomicFile
{
    /// <summary>Escribe a un temporal y luego reemplaza: nunca deja un archivo a medias.</summary>
    public static void WriteAllBytes(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    public static void WriteAllText(string path, string text) =>
        WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
}

/// <summary>Log mínimo a archivo (el CLI no tiene consola cuando se abre desde un acceso directo).</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(Exception ex) => Write("ERROR", ex.ToString());

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                var file = Path.Combine(AppPaths.LogDir, $"{DateTime.Now:yyyy-MM}.log");
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* el log nunca debe romper la app */ }
    }
}
