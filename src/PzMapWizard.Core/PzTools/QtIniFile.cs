using System.Text;

namespace PzMapWizard.Core.PzTools;

/// <summary>
/// Reads and writes the INI files Qt's QSettings uses, keeping sections, keys
/// and lines the wizard doesn't touch exactly as they were.
/// </summary>
public sealed class QtIniFile
{
    private readonly List<Line> _lines = new();

    private sealed class Line
    {
        public string Raw = "";
        public string? Section;
        public string? Key;
    }

    public static QtIniFile Load(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : new QtIniFile();

    public static QtIniFile Parse(string text)
    {
        var file = new QtIniFile();
        string section = "General";
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = raw.Trim();
            var line = new Line { Raw = raw };
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                section = trimmed[1..^1].Trim();
                line.Section = section;
            }
            else if (trimmed.Length > 0 && trimmed[0] is not (';' or '#'))
            {
                var eq = trimmed.IndexOf('=');
                if (eq > 0)
                {
                    line.Section = section;
                    line.Key = trimmed[..eq].Trim();
                }
            }
            file._lines.Add(line);
        }

        // Drop the empty entry produced by a trailing newline; Save adds it back.
        if (file._lines.Count > 0 && file._lines[^1].Raw.Length == 0)
            file._lines.RemoveAt(file._lines.Count - 1);
        return file;
    }

    public string? Get(string section, string key)
    {
        var line = _lines.LastOrDefault(l => Matches(l, section, key));
        if (line is null)
            return null;
        var eq = line.Raw.IndexOf('=');
        return DecodeValue(line.Raw[(eq + 1)..].Trim());
    }

    public void Set(string section, string key, string value)
    {
        var newRaw = $"{key}={EncodeValue(value)}";
        var existing = _lines.FindLastIndex(l => Matches(l, section, key));
        if (existing >= 0)
        {
            _lines[existing].Raw = newRaw;
            return;
        }

        var header = _lines.FindIndex(l => l.Key is null && IsSection(l, section));
        var newLine = new Line { Raw = newRaw, Section = section, Key = key };
        if (header < 0)
        {
            if (_lines.Count > 0 && _lines[^1].Raw.Trim().Length > 0)
                _lines.Add(new Line());
            _lines.Add(new Line { Raw = $"[{section}]", Section = section });
            _lines.Add(newLine);
            return;
        }

        // Insert after the last key of that section.
        var insertAt = header + 1;
        for (var i = header + 1; i < _lines.Count; i++)
        {
            if (_lines[i].Key is null && _lines[i].Section is not null)
                break; // next section header
            if (_lines[i].Key is not null)
                insertAt = i + 1;
        }
        _lines.Insert(insertAt, newLine);
    }

    /// <summary>Removes a key if present. Returns true if anything was removed.</summary>
    public bool Remove(string section, string key) =>
        _lines.RemoveAll(l => Matches(l, section, key)) > 0;

    public string ToText()
    {
        var sb = new StringBuilder();
        foreach (var line in _lines)
            sb.Append(line.Raw).Append('\n');
        return sb.ToString();
    }

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToText(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, path, overwrite: true);
    }

    private static bool IsSection(Line line, string section) =>
        string.Equals(line.Section, section, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(Line line, string section, string key) =>
        line.Key is not null && IsSection(line, section) &&
        string.Equals(line.Key, key, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Qt treats commas as list separators and backslashes as escapes, so values
    /// that contain them, or start or end with spaces, are written quoted and escaped.
    /// </summary>
    internal static string EncodeValue(string value)
    {
        var needsQuotes = value.Length > 0 &&
            (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) ||
             value.IndexOfAny(new[] { ',', ';', '=', '"', '\\' }) >= 0);
        if (!needsQuotes)
            return value;
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    internal static string DecodeValue(string raw)
    {
        if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
            raw = raw[1..^1];
        var sb = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == '\\' && i + 1 < raw.Length)
            {
                i++;
                sb.Append(raw[i]);
            }
            else
            {
                sb.Append(raw[i]);
            }
        }
        return sb.ToString();
    }
}
