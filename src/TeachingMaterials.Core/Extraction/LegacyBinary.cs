using System.Text;

namespace TeachingMaterials.Core.Extraction;

/// <summary>
/// Best-effort text of old binary Office files (.doc, .ppt, .xls). They are not parsed: the file is searched for runs
/// of readable characters, stored either as UTF-16 or as single bytes. Good enough to tell language, level and topic;
/// the result is marked <see cref="ExtractedText.Approximate"/>.
/// </summary>
internal static class LegacyBinary
{
    private const int MinRun = 4;
    private const int MaxBytes = 20 * 1024 * 1024;

    public static ExtractedText Extract(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > MaxBytes)
        {
            Array.Resize(ref bytes, MaxBytes);
        }

        var wide = Utf16Runs(bytes);
        var narrow = ByteRuns(bytes);
        // Word 97+ stores text as UTF-16 when it has non-Latin-1 characters, otherwise as single bytes; take the richer one.
        var text = Letters(wide) >= Letters(narrow) ? wide : narrow;
        return new ExtractedText { Text = text, Approximate = true };
    }

    private static int Letters(string text)
    {
        return text.Count(char.IsLetter);
    }

    private static string Utf16Runs(byte[] bytes)
    {
        var result = new StringBuilder();
        var run = new StringBuilder();
        for (var i = 0; i + 1 < bytes.Length; i += 2)
        {
            var c = (char)(bytes[i] | (bytes[i + 1] << 8));
            if (IsTextChar(c))
            {
                run.Append(c == '\r' ? '\n' : c);
            }
            else
            {
                Flush(run, result);
            }
        }

        Flush(run, result);
        return result.ToString();
    }

    private static string ByteRuns(byte[] bytes)
    {
        var result = new StringBuilder();
        var run = new StringBuilder();
        foreach (var b in bytes)
        {
            var c = (char)b;
            if (b >= 0x20 && b < 0x7F || b is (byte)'\r' or (byte)'\n' or (byte)'\t' || b >= 0xC0)
            {
                run.Append(c == '\r' ? '\n' : c);
            }
            else
            {
                Flush(run, result);
            }
        }

        Flush(run, result);
        return result.ToString();
    }

    private static bool IsTextChar(char c)
    {
        return c is '\r' or '\n' or '\t' || (c >= ' ' && c < 0x7F) || (c >= 0xA0 && c < 0x2000 && char.IsLetterOrDigit(c)) || c is '’' or '‘' or '“' or '”' or '–' or '—' or '…';
    }

    /// <summary>Keeps a run only when it looks like words (enough letters and a space), not binary noise.</summary>
    private static void Flush(StringBuilder run, StringBuilder result)
    {
        if (run.Length >= MinRun)
        {
            var letters = 0;
            var spaces = 0;
            for (var i = 0; i < run.Length; i++)
            {
                if (char.IsLetter(run[i]))
                {
                    letters++;
                }
                else if (run[i] == ' ')
                {
                    spaces++;
                }
            }

            if (letters >= run.Length * 0.6 && (spaces > 0 || run.Length >= 12) && run.Length >= 8)
            {
                result.Append(run).Append('\n');
            }
        }

        run.Clear();
    }
}
