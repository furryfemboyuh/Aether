using System.Text;

namespace Aether.Launcher.Core.Steam;

/// <summary>A node of Valve's KeyValues text format: either a string value or a block of children.</summary>
public sealed class VdfNode
{
    private readonly Dictionary<string, VdfNode> _children = new(StringComparer.OrdinalIgnoreCase);
    public string? Value { get; }
    public IReadOnlyDictionary<string, VdfNode> Children => _children;

    public VdfNode(string? value = null) => Value = value;
    public VdfNode? this[string key] => _children.TryGetValue(key, out var node) ? node : null;
    internal void Add(string key, VdfNode node) => _children[key] = node;
}

/// <summary>Parser for libraryfolders.vdf, appmanifest_*.acf and localconfig.vdf.</summary>
public static class VdfParser
{
    /// <exception cref="FormatException">The text is not well-formed KeyValues.</exception>
    public static VdfNode Parse(string text)
    {
        var pos = 0;
        var root = new VdfNode();
        ParseBlock(text, ref pos, root, topLevel: true);
        return root;
    }

    private static void ParseBlock(string text, ref int pos, VdfNode into, bool topLevel)
    {
        while (true)
        {
            SkipSpace(text, ref pos);
            if (pos >= text.Length)
            {
                if (topLevel) return;
                throw new FormatException("VDF ended inside a block (missing '}').");
            }
            if (text[pos] == '}')
            {
                if (topLevel) throw new FormatException($"Unexpected '}}' at offset {pos}.");
                pos++;
                return;
            }

            var key = ReadToken(text, ref pos);
            SkipSpace(text, ref pos);
            if (pos >= text.Length) throw new FormatException($"Key '{key}' has no value.");
            if (text[pos] == '{')
            {
                pos++;
                var child = new VdfNode();
                ParseBlock(text, ref pos, child, topLevel: false);
                into.Add(key, child);
            }
            else if (text[pos] == '}')
            {
                throw new FormatException($"Key '{key}' has no value.");
            }
            else
            {
                into.Add(key, new VdfNode(ReadToken(text, ref pos)));
            }
        }
    }

    private static void SkipSpace(string text, ref int pos)
    {
        while (pos < text.Length)
        {
            if (char.IsWhiteSpace(text[pos])) { pos++; continue; }
            if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n') pos++;
                continue;
            }
            break;
        }
    }

    private static string ReadToken(string text, ref int pos)
    {
        var sb = new StringBuilder();
        if (text[pos] == '"')
        {
            pos++;
            while (true)
            {
                if (pos >= text.Length) throw new FormatException("Unterminated string in VDF.");
                var ch = text[pos++];
                if (ch == '"') return sb.ToString();
                if (ch == '\\' && pos < text.Length)
                {
                    var next = text[pos++];
                    sb.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
                    continue;
                }
                sb.Append(ch);
            }
        }
        while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] != '{' && text[pos] != '}' && text[pos] != '"')
            sb.Append(text[pos++]);
        if (sb.Length == 0) throw new FormatException($"Unexpected character '{text[pos]}' at offset {pos}.");
        return sb.ToString();
    }
}
