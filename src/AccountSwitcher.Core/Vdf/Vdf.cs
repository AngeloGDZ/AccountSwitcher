using System.Text;

namespace AccountSwitcher.Core.Vdf;

/// <summary>
/// Objeto KeyValues de Valve (formato de loginusers.vdf, libraryfolders.vdf, *.acf).
/// Mantiene el orden original de las claves para reescribir el archivo sin desordenarlo.
/// </summary>
public sealed class VdfObject
{
    private readonly List<KeyValuePair<string, object>> _items = new();

    public IReadOnlyList<KeyValuePair<string, object>> Items => _items;

    /// <summary>Valor (string o VdfObject). Asignar null elimina la clave.</summary>
    public object? this[string key]
    {
        get
        {
            foreach (var kv in _items)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            return null;
        }
        set
        {
            for (var i = 0; i < _items.Count; i++)
            {
                if (!string.Equals(_items[i].Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (value is null) _items.RemoveAt(i);
                else _items[i] = new(_items[i].Key, value);
                return;
            }
            if (value is not null) _items.Add(new(key, value));
        }
    }

    public string? GetString(string key) => this[key] as string;
    public VdfObject? GetObject(string key) => this[key] as VdfObject;
    public void Add(string key, object value) => _items.Add(new(key, value));

    public IEnumerable<KeyValuePair<string, VdfObject>> Children()
    {
        foreach (var kv in _items)
            if (kv.Value is VdfObject o)
                yield return new(kv.Key, o);
    }
}

public static class VdfSerializer
{
    public static VdfObject Parse(string text)
    {
        var root = new VdfObject();
        new Reader(text).ReadInto(root, topLevel: true);
        return root;
    }

    public static VdfObject Load(string path) => Parse(File.ReadAllText(path));

    public static string Serialize(VdfObject root)
    {
        var sb = new StringBuilder();
        Write(sb, root, 0);
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, VdfObject obj, int depth)
    {
        foreach (var kv in obj.Items)
        {
            sb.Append('\t', depth).Append(Quote(kv.Key));
            if (kv.Value is VdfObject child)
            {
                sb.Append('\n').Append('\t', depth).Append("{\n");
                Write(sb, child, depth + 1);
                sb.Append('\t', depth).Append("}\n");
            }
            else
            {
                sb.Append("\t\t").Append(Quote((string)kv.Value)).Append('\n');
            }
        }
    }

    private static string Quote(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private sealed class Reader(string s)
    {
        private int _p;

        public void ReadInto(VdfObject obj, bool topLevel)
        {
            while (true)
            {
                SkipWhitespaceAndComments();
                if (_p >= s.Length)
                {
                    if (!topLevel) throw new FormatException("VDF: fin de archivo inesperado (falta '}').");
                    return;
                }

                if (s[_p] == '}')
                {
                    if (topLevel) throw new FormatException("VDF: '}' sin abrir.");
                    _p++;
                    return;
                }

                var key = ReadToken();
                SkipWhitespaceAndComments();

                if (_p < s.Length && s[_p] == '{')
                {
                    _p++;
                    var child = new VdfObject();
                    ReadInto(child, topLevel: false);
                    obj.Add(key, child);
                }
                else
                {
                    obj.Add(key, ReadToken());
                }
            }
        }

        private void SkipWhitespaceAndComments()
        {
            while (_p < s.Length)
            {
                var c = s[_p];
                if (char.IsWhiteSpace(c)) { _p++; continue; }
                if (c == '/' && _p + 1 < s.Length && s[_p + 1] == '/')
                {
                    while (_p < s.Length && s[_p] != '\n') _p++;
                    continue;
                }
                if (c == '[') // condicionales tipo [$WIN32]: se ignoran
                {
                    while (_p < s.Length && s[_p] != ']') _p++;
                    _p++;
                    continue;
                }
                break;
            }
        }

        private string ReadToken()
        {
            if (_p >= s.Length) throw new FormatException("VDF: se esperaba un valor.");
            var sb = new StringBuilder();

            if (s[_p] == '"')
            {
                _p++;
                while (_p < s.Length && s[_p] != '"')
                {
                    if (s[_p] == '\\' && _p + 1 < s.Length)
                    {
                        _p++;
                        sb.Append(s[_p] switch { 'n' => '\n', 't' => '\t', var e => e });
                    }
                    else sb.Append(s[_p]);
                    _p++;
                }
                _p++; // comilla de cierre
                return sb.ToString();
            }

            while (_p < s.Length && !char.IsWhiteSpace(s[_p]) && s[_p] is not ('{' or '}' or '"'))
                sb.Append(s[_p++]);
            return sb.ToString();
        }
    }
}
