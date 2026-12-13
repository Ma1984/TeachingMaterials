using System.Globalization;
using System.Text;

namespace TeachingMaterials.Core.Analysis;

/// <summary>A word of a text, with whether it started with a capital letter in the middle of a sentence.</summary>
public readonly record struct Token(string Lower, bool CapitalizedMidSentence);

/// <summary>Splits text into words and sentences.</summary>
public static class Tokenizer
{
    /// <summary>Words (letters, inner apostrophes and hyphens split into parts), lower-cased.</summary>
    public static List<Token> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = new List<Token>(text.Length / 6);
        var current = new StringBuilder();
        var sentenceStart = true;
        var startsUpper = false;
        for (var i = 0; i <= text.Length; i++)
        {
            var c = i < text.Length ? text[i] : ' ';
            var isApostropheInWord = (c is '\'' or '’') && current.Length > 0 && i + 1 < text.Length && char.IsLetter(text[i + 1]);
            if (char.IsLetter(c) || isApostropheInWord)
            {
                if (current.Length == 0)
                {
                    startsUpper = char.IsUpper(c);
                }

                current.Append(c == '’' ? '\'' : c);
                continue;
            }

            if (current.Length > 0)
            {
                var word = current.ToString().ToLowerInvariant();
                // "don't" → "do" + "n't" is not useful; keep the part before the apostrophe for contractions.
                var apostrophe = word.IndexOf('\'', StringComparison.Ordinal);
                if (apostrophe > 0)
                {
                    var tail = word[apostrophe..];
                    word = tail is "'s" or "'re" or "'m" or "'ll" or "'ve" or "'d" or "'t" ? word[..apostrophe] : word;
                    if (word.EndsWith('n') && tail == "'t")
                    {
                        word = word == "can" || word == "won" ? (word == "won" ? "will" : "can") : word[..^1];
                    }
                }

                tokens.Add(new Token(word, startsUpper && !sentenceStart));
                current.Clear();
                sentenceStart = false;
            }

            if (c is '.' or '!' or '?' or '\n' or ':' or '•' or '\t')
            {
                sentenceStart = true;
            }
            else if (char.IsDigit(c))
            {
                // "1. Read the text" – a numbered line starts a sentence.
                sentenceStart = true;
            }
        }

        return tokens;
    }

    /// <summary>
    /// Average number of words per sentence. Sentences end at . ! ? and at the end of short lines (headings, list
    /// items); a long line that ends without punctuation is a wrapped line (PDF) and the sentence goes on.
    /// </summary>
    public static double AverageSentenceLength(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sentences = 0;
        var words = 0;
        var inSentenceWords = 0;
        var inWord = false;
        var lineLength = 0;
        void End()
        {
            // Only real sentences (3+ words) count: headings and gap-fill lines would skew it.
            if (inSentenceWords >= 3)
            {
                sentences++;
                words += inSentenceWords;
            }

            inSentenceWords = 0;
        }

        foreach (var c in text)
        {
            if (c == '\n')
            {
                inWord = false;
                if (lineLength < 50)
                {
                    End();
                }

                lineLength = 0;
                continue;
            }

            lineLength++;
            if (char.IsLetter(c))
            {
                if (!inWord)
                {
                    inSentenceWords++;
                    inWord = true;
                }

                continue;
            }

            inWord = c is '\'' or '’' && inWord;
            if (c is '.' or '!' or '?')
            {
                End();
            }
        }

        End();
        return sentences == 0 ? 0 : (double)words / sentences;
    }

    /// <summary>Lower case without diacritics, for searching ("Písemka" → "pisemka").</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                result.Append(c);
            }
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
