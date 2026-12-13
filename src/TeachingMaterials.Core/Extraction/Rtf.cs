using System.Globalization;
using System.Text;

namespace TeachingMaterials.Core.Extraction;

/// <summary>A small RTF-to-text converter: paragraphs, tabs, \'hh (Windows-1252) and \uN escapes; skips non-text groups.</summary>
internal static class Rtf
{
    private static readonly HashSet<string> SkippedDestinations =
    [
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "header", "footer", "headerl", "headerr", "footerl", "footerr",
        "listtable", "listoverridetable", "rsidtbl", "generator", "xmlnstbl", "themedata", "colorschememapping", "datastore",
        "latentstyles", "pgdsctbl", "fldinst", "bkmkstart", "bkmkend", "filetbl", "revtbl", "mmathPr", "wgrffmtfilter",
    ];

    public static string ToText(string rtf)
    {
        ArgumentNullException.ThrowIfNull(rtf);
        if (!rtf.StartsWith(@"{\rtf", StringComparison.Ordinal))
        {
            return rtf;
        }

        var text = new StringBuilder(rtf.Length / 2);
        // Per group: skipped? and how many characters to drop after \uN (\ucN).
        var stack = new Stack<(bool Skip, int Uc)>();
        var skip = false;
        var uc = 1;
        var dropChars = 0;
        var i = 0;
        while (i < rtf.Length)
        {
            var c = rtf[i];
            switch (c)
            {
                case '{':
                    stack.Push((skip, uc));
                    i++;
                    break;
                case '}':
                    if (stack.Count > 0)
                    {
                        (skip, uc) = stack.Pop();
                    }

                    i++;
                    break;
                case '\\':
                    i = ControlWord(rtf, i + 1, text, ref skip, ref uc, ref dropChars);
                    break;
                case '\r' or '\n':
                    i++;
                    break;
                default:
                    if (dropChars > 0)
                    {
                        dropChars--;
                    }
                    else if (!skip)
                    {
                        text.Append(c);
                    }

                    i++;
                    break;
            }
        }

        return text.ToString();
    }

    private static int ControlWord(string rtf, int i, StringBuilder text, ref bool skip, ref int uc, ref int dropChars)
    {
        if (i >= rtf.Length)
        {
            return i;
        }

        var c = rtf[i];
        if (c == '*')
        {
            // {\*\dest …}: an optional destination the reader does not know: skip the group.
            skip = true;
            return i + 1;
        }

        if (c == '\'')
        {
            if (i + 2 < rtf.Length && byte.TryParse(rtf.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                if (dropChars > 0)
                {
                    dropChars--;
                }
                else if (!skip)
                {
                    text.Append(Cp1252(b));
                }
            }

            return i + 3;
        }

        if (!char.IsAsciiLetter(c))
        {
            // Control symbols: \\ \{ \} \~ (non-breaking space) \- (optional hyphen) \_ (non-breaking hyphen).
            if (!skip)
            {
                switch (c)
                {
                    case '\\' or '{' or '}':
                        text.Append(c);
                        break;
                    case '~':
                        text.Append(' ');
                        break;
                    case '_':
                        text.Append('-');
                        break;
                    case '\n' or '\r':
                        text.AppendLine();
                        break;
                }
            }

            return i + 1;
        }

        var start = i;
        while (i < rtf.Length && char.IsAsciiLetter(rtf[i]))
        {
            i++;
        }

        var word = rtf[start..i];
        int? parameter = null;
        var paramStart = i;
        if (i < rtf.Length && (rtf[i] == '-' || char.IsAsciiDigit(rtf[i])))
        {
            i++;
            while (i < rtf.Length && char.IsAsciiDigit(rtf[i]))
            {
                i++;
            }

            if (int.TryParse(rtf.AsSpan(paramStart, i - paramStart), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var p))
            {
                parameter = p;
            }
        }

        if (i < rtf.Length && rtf[i] == ' ')
        {
            i++;
        }

        if (SkippedDestinations.Contains(word))
        {
            skip = true;
            return i;
        }

        if (skip)
        {
            return i;
        }

        switch (word)
        {
            case "par" or "line" or "sect" or "page" or "row":
                text.AppendLine();
                break;
            case "tab" or "cell":
                text.Append('\t');
                break;
            case "uc" when parameter is { } n:
                uc = n;
                break;
            case "u" when parameter is { } code:
                text.Append((char)(code < 0 ? code + 65536 : code));
                dropChars = uc;
                break;
            case "emdash":
                text.Append('—');
                break;
            case "endash":
                text.Append('–');
                break;
            case "bullet":
                text.Append('•');
                break;
            case "lquote" or "rquote":
                text.Append('\'');
                break;
            case "ldblquote" or "rdblquote":
                text.Append('"');
                break;
        }

        return i;
    }

    private static char Cp1252(byte b)
    {
        // Latin-1 is the same as Windows-1252 except 0x80–0x9F; the common punctuation there is mapped here.
        return b switch
        {
            0x91 or 0x92 => '\'',
            0x93 or 0x94 => '"',
            0x96 => '–',
            0x97 => '—',
            0x85 => '…',
            0x80 => '€',
            _ => (char)b,
        };
    }
}
