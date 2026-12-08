using System.Text;

namespace Aether.Launcher.Core.Installation;

/// <summary>
/// Reads and changes one value in a KeyValues file by editing the text in place,
/// so everything else in the file (order, duplicates, formatting) stays byte-identical.
/// </summary>
public static class VdfEditor
{
    private sealed class Node
    {
        public string Key = "";
        public string? Value;
        public int ValueStart, ValueEnd;   // span of the value token, quotes included
        public int Open = -1, Close = -1;  // positions of '{' and '}' for a block
        public List<Node> Children = new();
        public Node? Child(string key) => Children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    public static string? Get(string text, string[] blockPath, string key)
        => Find(Parse(text), blockPath)?.Child(key)?.Value;

    /// <exception cref="FormatException">The file is malformed or the parent of the last path element does not exist.</exception>
    public static string Set(string text, string[] blockPath, string key, string value)
    {
        var root = Parse(text);
        var quoted = Quote(value);
        var block = Find(root, blockPath);
        if (block != null)
        {
            var existing = block.Child(key);
            if (existing != null && existing.Open < 0)
                return text.Substring(0, existing.ValueStart) + quoted + text.Substring(existing.ValueEnd);
            return text.Insert(block.Open + 1, $"\n\t{Quote(key)}\t\t{quoted}");
        }

        var parent = Find(root, blockPath.Take(blockPath.Length - 1).ToArray());
        if (parent == null || parent.Close < 0)
            throw new FormatException($"VDF has no '{string.Join("/", blockPath.Take(blockPath.Length - 1))}' section to add to.");
        var added = $"\t{Quote(blockPath[^1])}\n\t{{\n\t\t{Quote(key)}\t\t{quoted}\n\t}}\n";
        return text.Insert(parent.Close, added);
    }

    private static Node? Find(Node root, string[] path)
    {
        var node = root;
        foreach (var part in path)
        {
            node = node.Child(part);
            if (node == null || node.Open < 0) return null;
        }
        return node;
    }

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static Node Parse(string text)
    {
        var pos = 0;
        var root = new Node { Open = 0, Close = text.Length };
        ParseChildren(text, ref pos, root, top: true);
        return root;
    }

    private static void ParseChildren(string text, ref int pos, Node into, bool top)
    {
        while (true)
        {
            Skip(text, ref pos);
            if (pos >= text.Length)
            {
                if (top) return;
                throw new FormatException("VDF ended inside a block (missing '}').");
            }
            if (text[pos] == '}')
            {
                if (top) throw new FormatException($"Unexpected '}}' at offset {pos}.");
                into.Close = pos++;
                return;
            }
            var node = new Node { Key = Token(text, ref pos, out _, out _) };
            Skip(text, ref pos);
            if (pos >= text.Length || text[pos] == '}') throw new FormatException($"Key '{node.Key}' has no value.");
            if (text[pos] == '{')
            {
                node.Open = pos++;
                ParseChildren(text, ref pos, node, top: false);
            }
            else
            {
                node.Value = Token(text, ref pos, out node.ValueStart, out node.ValueEnd);
            }
            into.Children.Add(node);
        }
    }

    private static void Skip(string text, ref int pos)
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

    private static string Token(string text, ref int pos, out int start, out int end)
    {
        start = pos;
        var sb = new StringBuilder();
        if (text[pos] == '"')
        {
            pos++;
            while (true)
            {
                if (pos >= text.Length) throw new FormatException("Unterminated string in VDF.");
                var ch = text[pos++];
                if (ch == '"') break;
                if (ch == '\\' && pos < text.Length) { sb.Append(text[pos++]); continue; }
                sb.Append(ch);
            }
        }
        else
        {
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] != '{' && text[pos] != '}' && text[pos] != '"')
                sb.Append(text[pos++]);
            if (sb.Length == 0) throw new FormatException($"Unexpected character '{text[pos]}' at offset {pos}.");
        }
        end = pos;
        return sb.ToString();
    }
}
