using System.Text;

namespace PzMapWizard.Core.Steam;

/// <summary>
/// A node in a Valve KeyValues (VDF) text file, such as libraryfolders.vdf.
/// A node holds either a string value or child nodes.
/// </summary>
public sealed class VdfNode
{
    public string? Value { get; }
    public IReadOnlyDictionary<string, VdfNode> Children { get; }

    internal VdfNode(string value)
    {
        Value = value;
        Children = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
    }

    internal VdfNode(Dictionary<string, VdfNode> children)
    {
        Children = children;
    }

    public VdfNode? this[string key] => Children.TryGetValue(key, out var node) ? node : null;
}

/// <summary>
/// Minimal parser for Steam's text KeyValues format: quoted keys and values,
/// nested braces, backslash escapes and // comments.
/// </summary>
public static class VdfParser
{
    public static VdfNode Parse(string text)
    {
        var pos = 0;
        var root = ParseObject(text, ref pos, topLevel: true);
        return new VdfNode(root);
    }

    private static Dictionary<string, VdfNode> ParseObject(string text, ref int pos, bool topLevel)
    {
        var result = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            SkipWhitespaceAndComments(text, ref pos);
            if (pos >= text.Length)
            {
                if (topLevel)
                    return result;
                throw new FormatException("Unexpected end of VDF text: missing '}'.");
            }

            if (text[pos] == '}')
            {
                if (topLevel)
                    throw new FormatException($"Unexpected '}}' at offset {pos}.");
                pos++;
                return result;
            }

            var key = ReadToken(text, ref pos);
            SkipWhitespaceAndComments(text, ref pos);
            if (pos >= text.Length)
                throw new FormatException($"Missing value for key '{key}'.");

            if (text[pos] == '{')
            {
                pos++;
                result[key] = new VdfNode(ParseObject(text, ref pos, topLevel: false));
            }
            else
            {
                result[key] = new VdfNode(ReadToken(text, ref pos));
            }
        }
    }

    private static string ReadToken(string text, ref int pos)
    {
        if (text[pos] != '"')
        {
            var start = pos;
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] is not ('{' or '}' or '"'))
                pos++;
            if (pos == start)
                throw new FormatException($"Expected a token at offset {pos}.");
            return text[start..pos];
        }

        pos++;
        var sb = new StringBuilder();
        while (pos < text.Length && text[pos] != '"')
        {
            var c = text[pos++];
            if (c == '\\' && pos < text.Length)
            {
                var next = text[pos++];
                sb.Append(next switch
                {
                    'n' => '\n',
                    't' => '\t',
                    _ => next,
                });
            }
            else
            {
                sb.Append(c);
            }
        }
        if (pos >= text.Length)
            throw new FormatException("Unterminated quoted string in VDF text.");
        pos++;
        return sb.ToString();
    }

    private static void SkipWhitespaceAndComments(string text, ref int pos)
    {
        while (pos < text.Length)
        {
            if (char.IsWhiteSpace(text[pos]))
            {
                pos++;
            }
            else if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n')
                    pos++;
            }
            else
            {
                return;
            }
        }
    }
}
