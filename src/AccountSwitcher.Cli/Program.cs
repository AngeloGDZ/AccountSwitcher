using System.Runtime.InteropServices;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Services;
using AccountSwitcher.Core.Util;

namespace AccountSwitcher.Cli;

/// <summary>
/// AccSwitch.exe: proceso efímero, sin ventana. Lo ejecutan los accesos directos.
///
///   AccSwitch launch &lt;perfil&gt;                      ej: launch steam-730
///   AccSwitch launch &lt;launcher&gt;:&lt;juego&gt; [--account X]   ej: launch steam:730 --account main
///   AccSwitch switch &lt;launcher&gt; &lt;cuenta&gt;            ej: switch epic "Cuenta 2"
///   AccSwitch save   &lt;launcher&gt; [--name X]          guarda la sesión actual
///   AccSwitch list
/// </summary>
internal static partial class Program
{
    private const string Usage = """
        Uso:
          AccSwitch launch <perfil>
          AccSwitch launch <steam|epic>:<juego> [--account <cuenta>]
          AccSwitch switch <steam|epic> <cuenta>
          AccSwitch save   <steam|epic> [--name <nombre>]
          AccSwitch list
        """;

    private static async Task<int> Main(string[] args)
    {
        // Si se ejecuta desde una terminal, mostrar salida ahí; desde un acceso directo no hace nada.
        AttachConsole(-1);

        try
        {
            var a = Args.Parse(args);
            if (a.Command is null) { Console.WriteLine(Usage); return 0; }

            var svc = SwitcherService.Create();
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

            switch (a.Command)
            {
                case "launch":
                {
                    var target = a.Positional(0, "perfil o launcher:juego");
                    var sep = target.IndexOf(':');
                    if (sep > 0)
                        await svc.LaunchGameAsync(ParseLauncher(target[..sep]), target[(sep + 1)..], a.Option("account"), cts.Token);
                    else
                        await svc.LaunchProfileAsync(target, cts.Token);
                    return 0;
                }
                case "switch":
                    await svc.SwitchAsync(ParseLauncher(a.Positional(0, "launcher")), a.Positional(1, "cuenta"), cts.Token);
                    return 0;

                case "save":
                {
                    var acc = await svc.SaveCurrentAsync(ParseLauncher(a.Positional(0, "launcher")), a.Option("name"), cts.Token);
                    Console.WriteLine($"Guardada: {acc} ({acc.Id})");
                    return 0;
                }
                case "list":
                    foreach (var acc in svc.Config.Accounts) Console.WriteLine($"{acc.Id,-40} {acc}");
                    foreach (var g in svc.Config.Games) Console.WriteLine($"{g.Id,-40} [juego] {g.Name} -> {g.AccountId}");
                    return 0;

                default:
                    throw new ArgumentException($"Comando desconocido: {a.Command}\n\n{Usage}");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            Console.Error.WriteLine(ex.Message);
            MessageBox(0, ex.Message, "AccountSwitcher", 0x10 /* MB_ICONERROR */);
            return 1;
        }
    }

    private static LauncherKind ParseLauncher(string s) => s.ToLowerInvariant() switch
    {
        "steam" => LauncherKind.Steam,
        "epic" => LauncherKind.Epic,
        _ => throw new ArgumentException($"Launcher desconocido: {s}"),
    };

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint hWnd, string text, string caption, uint type);
}

/// <summary>Parser mínimo de argumentos (sin dependencias, compatible con AOT).</summary>
internal sealed class Args
{
    private readonly List<string> _positional = new();
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);

    public string? Command { get; private set; }

    public static Args Parse(string[] args)
    {
        var a = new Args();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                var key = args[i][2..];
                a._options[key] = i + 1 < args.Length ? args[++i] : "";
            }
            else if (a.Command is null) a.Command = args[i].ToLowerInvariant();
            else a._positional.Add(args[i]);
        }
        return a;
    }

    public string Positional(int index, string name) =>
        index < _positional.Count ? _positional[index] : throw new ArgumentException($"Falta el argumento: {name}");

    public string? Option(string key) => _options.TryGetValue(key, out var v) ? v : null;
}
