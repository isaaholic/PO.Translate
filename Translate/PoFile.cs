using System.Globalization;
using System.Text;

namespace isaaholic.POTranslate.Core;

/// <summary>One <c>msgstr</c> and the lines it takes in the file.</summary>
internal sealed class PoString(int? index, int start)
{
    /// <summary>The number in <c>msgstr[N]</c>, or null for a plain <c>msgstr</c>.</summary>
    public int? Index { get; } = index;
    public string Value { get; set; } = "";
    public int Start { get; } = start;
    public int End { get; set; } = start + 1;
}

internal sealed class PoEntry
{
    public int Line { get; set; }
    public string? Context { get; set; }
    public string? Id { get; set; }
    public string? IdPlural { get; set; }
    public List<PoString> Strings { get; } = [];

    public bool IsHeader => Context is null && Id == "";
}

/// <summary>
/// A .po file that changes only the lines of the translations it is given.
/// Comments, obsolete entries, wrapping and line endings stay as they are.
/// </summary>
internal sealed class PoFile
{
    private readonly List<string> _lines;
    private readonly string _newLine;
    private readonly bool _addedNewLine;
    // Replaces the lines [key, End) with Text.
    private readonly SortedDictionary<int, (int End, string Text)> _edits = [];

    public List<PoEntry> Entries { get; } = [];
    public PoEntry? Header { get; }

    public PoFile(string text)
    {
        _newLine = text.Contains("\r\n") ? "\r\n" : "\n";
        _addedNewLine = text.Length > 0 && !text.EndsWith('\n');
        if (_addedNewLine)
        {
            text += _newLine;
        }

        _lines = SplitLines(text);
        Parse();
        Header = Entries.Find(entry => entry.IsHeader);
    }

    public string? GetHeader(string name)
    {
        var field = HeaderFields().Find(line => IsField(line, name));
        return field?[(name.Length + 1)..].Trim();
    }

    public void SetHeader(string name, string value)
    {
        if (Header is not { Strings.Count: > 0 })
        {
            return;
        }

        var fields = HeaderFields();
        var index = fields.FindIndex(line => IsField(line, name));
        var field = $"{name}: {value}";
        if (index < 0)
        {
            fields.Add(field);
        }
        else
        {
            fields[index] = field;
        }

        var header = Header.Strings[0];
        header.Value = string.Concat(fields.Select(line => line + "\n"));
        _edits[header.Start] = (header.End, Format("msgstr", header.Value, multiline: true));
    }

    public void SetTranslation(PoEntry entry, string value)
    {
        var target = entry.Strings[0];
        target.Value = value;
        _edits[target.Start] = (target.End, Format("msgstr", value));
    }

    /// <summary>Writes the plural forms. The entry then has exactly this many.</summary>
    public void SetPlurals(PoEntry entry, IReadOnlyList<string> values)
    {
        var last = entry.Strings.MaxBy(item => item.Start)!;
        foreach (var item in entry.Strings)
        {
            var text = item.Index < values.Count
                ? Format($"msgstr[{item.Index}]", values[item.Index.Value])
                : "";
            if (item == last)
            {
                var known = entry.Strings.Select(other => other.Index).ToHashSet();
                text += string.Concat(Enumerable.Range(0, values.Count)
                    .Where(index => !known.Contains(index))
                    .Select(index => Format($"msgstr[{index}]", values[index])));
            }
            _edits[item.Start] = (item.End, text);
        }
    }

    public override string ToString()
    {
        var result = new StringBuilder();
        for (var line = 0; line < _lines.Count;)
        {
            if (_edits.TryGetValue(line, out var edit))
            {
                result.Append(edit.Text);
                line = edit.End;
            }
            else
            {
                result.Append(_lines[line++]);
            }
        }
        if (_addedNewLine)
        {
            result.Length -= _newLine.Length;
        }
        return result.ToString();
    }

    private List<string> HeaderFields() =>
        Header is { Strings.Count: > 0 }
            ? [.. Header.Strings[0].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries)]
            : [];

    private static bool IsField(string line, string name) =>
        line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase);

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        for (var start = 0; start < text.Length;)
        {
            var end = text.IndexOf('\n', start) + 1;
            lines.Add(text[start..end]);
            start = end;
        }
        return lines;
    }

    private void Parse()
    {
        PoEntry? entry = null;
        // Adds the text of a continuation line to the field above it.
        Action<string, int>? append = null;

        for (var i = 0; i < _lines.Count; i++)
        {
            var number = i + 1;
            // The first line may start with a byte order mark.
            var line = _lines[i].Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '"')
            {
                if (append is null)
                {
                    throw Error(number, "text without a msgid or msgstr");
                }
                append(Unquote(line, number), i);
                continue;
            }

            var quote = line.IndexOf('"');
            if (quote < 0)
            {
                throw Error(number, $"cannot read \"{line}\"");
            }
            var keyword = line[..quote].TrimEnd();
            var value = Unquote(line[quote..], number);

            if (keyword is "msgctxt" or "msgid" && entry is null or { Id: not null })
            {
                CheckComplete(entry);
                entry = new PoEntry();
                Entries.Add(entry);
            }
            if (entry is null)
            {
                throw Error(number, $"{keyword} without a msgid");
            }

            var current = entry;
            switch (keyword)
            {
                case "msgctxt":
                    current.Context = value;
                    current.Line = number;
                    append = (text, _) => current.Context += text;
                    break;
                case "msgid":
                    current.Id = value;
                    current.Line = number;
                    append = (text, _) => current.Id += text;
                    break;
                case "msgid_plural":
                    current.IdPlural = value;
                    append = (text, _) => current.IdPlural += text;
                    break;
                default:
                    var item = new PoString(ReadIndex(keyword, number), i) { Value = value };
                    if (current.Id is null
                        || (item.Index is null) != (current.IdPlural is null)
                        || current.Strings.Exists(other => other.Index == item.Index))
                    {
                        throw Error(number, $"{keyword} does not belong here");
                    }
                    current.Strings.Add(item);
                    append = (text, at) =>
                    {
                        item.Value += text;
                        item.End = at + 1;
                    };
                    break;
            }
        }
        CheckComplete(entry);
    }

    private static void CheckComplete(PoEntry? entry)
    {
        if (entry is { Strings.Count: 0 })
        {
            throw Error(entry.Line, "msgid without a msgstr");
        }
    }

    private static int? ReadIndex(string keyword, int number)
    {
        if (keyword == "msgstr")
        {
            return null;
        }
        if (keyword.StartsWith("msgstr[")
            && keyword.EndsWith(']')
            && int.TryParse(keyword[7..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            return index;
        }
        throw Error(number, $"unknown keyword \"{keyword}\"");
    }

    private static PoFormatException Error(int line, string problem) => new($"Line {line}: {problem}.");

    private static string Unquote(string quoted, int number)
    {
        var result = new StringBuilder();
        for (var i = 1; i < quoted.Length; i++)
        {
            var c = quoted[i];
            if (c == '"')
            {
                return i == quoted.Length - 1
                    ? result.ToString()
                    : throw Error(number, "text after the closing quote");
            }
            if (c != '\\')
            {
                result.Append(c);
                continue;
            }
            if (++i == quoted.Length)
            {
                break;
            }
            switch (quoted[i])
            {
                case 'n': result.Append('\n'); break;
                case 't': result.Append('\t'); break;
                case 'r': result.Append('\r'); break;
                case 'a': result.Append('\a'); break;
                case 'b': result.Append('\b'); break;
                case 'f': result.Append('\f'); break;
                case 'v': result.Append('\v'); break;
                case '\\' or '"' or '\'' or '?': result.Append(quoted[i]); break;
                case >= '0' and <= '7':
                    // An octal code of up to three digits, such as \033.
                    var code = 0;
                    var end = Math.Min(i + 3, quoted.Length);
                    for (; i < end && quoted[i] is >= '0' and <= '7'; i++)
                    {
                        code = code * 8 + quoted[i] - '0';
                    }
                    i--;
                    result.Append(code < 128
                        ? (char)code
                        : throw Error(number, "escape code outside ASCII"));
                    break;
                default: throw Error(number, $"unknown escape \\{quoted[i]}");
            }
        }
        throw Error(number, "missing closing quote");
    }

    private string Format(string keyword, string value, bool multiline = false)
    {
        // Text with line breaks gets one line in the file for each of its lines.
        var firstBreak = value.IndexOf('\n');
        if (!multiline && (firstBreak < 0 || firstBreak == value.Length - 1))
        {
            return $"{keyword} \"{Escape(value)}\"{_newLine}";
        }
        var parts = SplitLines(value.EndsWith('\n') ? value : value + '\n');
        if (!value.EndsWith('\n'))
        {
            parts[^1] = parts[^1][..^1];
        }
        return $"{keyword} \"\"{_newLine}"
            + string.Concat(parts.Select(part => $"\"{Escape(part)}\"{_newLine}"));
    }

    private static string Escape(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            result.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\t' => "\\t",
                '\r' => "\\r",
                '\a' => "\\a",
                '\b' => "\\b",
                '\f' => "\\f",
                '\v' => "\\v",
                < ' ' => "\\" + Convert.ToString(c, 8).PadLeft(3, '0'),
                _ => c.ToString(),
            });
        }
        return result.ToString();
    }
}
