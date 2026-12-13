using System.Text.RegularExpressions;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Analysis;

/// <summary>Finds a level that a name or text states explicitly: "B1", "A2-B1", "Pre-intermediate", "PET", "Level: A2".</summary>
public static partial class LevelMarkers
{
    /// <summary>The level stated in one name (file or folder name), or null.</summary>
    public static (CefrLevel Level, CefrLevel? Max, string Evidence)? InName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var folded = Tokenizer.Fold(name).Replace('_', ' ');
        var range = CodeRange().Match(folded);
        if (range.Success && CefrLevels.TryParse(range.Groups[1].Value, out var low) && CefrLevels.TryParse(range.Groups[2].Value, out var high))
        {
            return Ordered(low, high, range.Value);
        }

        var code = Code().Match(folded);
        if (code.Success && CefrLevels.TryParse(code.Groups[1].Value, out var level))
        {
            return (level, null, code.Value);
        }

        if (Words(folded) is { } words)
        {
            return words;
        }

        // Exam acronyms only in capitals ("PET", not "my pet").
        var exam = ExamAcronym().Match(name);
        if (exam.Success)
        {
            return exam.Value switch
            {
                "KET" => (CefrLevel.A2, null, exam.Value),
                "PET" => (CefrLevel.B1, null, exam.Value),
                "FCE" => (CefrLevel.B2, null, exam.Value),
                "CAE" => (CefrLevel.C1, null, exam.Value),
                _ => (CefrLevel.C2, null, exam.Value),
            };
        }

        return null;
    }

    /// <summary>A level stated near the start of a document ("Level: A2", "CEFR B1", "Elementary").</summary>
    public static (CefrLevel Level, CefrLevel? Max, string Evidence)? InText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var head = Tokenizer.Fold(text.Length > 1500 ? text[..1500] : text);
        var range = TextRange().Match(head);
        if (range.Success && CefrLevels.TryParse(range.Groups[1].Value, out var low) && CefrLevels.TryParse(range.Groups[2].Value, out var high))
        {
            return Ordered(low, high, range.Value.Trim());
        }

        var labeled = LabeledCode().Match(head);
        if (labeled.Success)
        {
            var value = labeled.Groups[1].Success ? labeled.Groups[1].Value : labeled.Groups[2].Value;
            if (CefrLevels.TryParse(value, out var level))
            {
                return (level, null, labeled.Value.Trim());
            }
        }

        var labeledWord = LabeledWord().Match(head);
        if (labeledWord.Success && Words(labeledWord.Groups[1].Value) is { } words)
        {
            return words with { Evidence = labeledWord.Value.Trim() };
        }

        return null;
    }

    private static (CefrLevel Level, CefrLevel? Max, string Evidence)? Words(string folded)
    {
        // Order matters: "upper-intermediate" and "pre-intermediate" before "intermediate".
        if (UpperIntermediate().Match(folded) is { Success: true } m1)
        {
            return (CefrLevel.B2, null, m1.Value);
        }

        if (PreIntermediate().Match(folded) is { Success: true } m2)
        {
            return (CefrLevel.A2, CefrLevel.B1, m2.Value);
        }

        if (Intermediate().Match(folded) is { Success: true } m3)
        {
            return (CefrLevel.B1, null, m3.Value);
        }

        if (Elementary().Match(folded) is { Success: true } m4)
        {
            return (CefrLevel.A2, null, m4.Value);
        }

        if (Beginner().Match(folded) is { Success: true } m5)
        {
            return (CefrLevel.A1, null, m5.Value);
        }

        if (Advanced().Match(folded) is { Success: true } m6)
        {
            return (CefrLevel.C1, null, m6.Value);
        }

        if (Proficiency().Match(folded) is { Success: true } m7)
        {
            return (CefrLevel.C2, null, m7.Value);
        }

        if (YoungLearners().Match(folded) is { Success: true } m8)
        {
            return m8.Value.StartsWith("flyers", StringComparison.Ordinal) ? (CefrLevel.A2, null, m8.Value) : (CefrLevel.A1, null, m8.Value);
        }

        return null;
    }

    private static (CefrLevel Level, CefrLevel? Max, string Evidence) Ordered(CefrLevel a, CefrLevel b, string evidence)
    {
        return a <= b ? (a, b == a ? null : b, evidence) : (b, a, evidence);
    }

    [GeneratedRegex(@"(?<![\p{L}\d])([abc][12])\+?\s*(?:-|–|/|to|\+|&)\s*([abc][12])(?![\p{L}\d])")]
    private static partial Regex CodeRange();

    [GeneratedRegex(@"(?<![\p{L}\d])([abc][12])\+?(?![\p{L}\d])")]
    private static partial Regex Code();

    [GeneratedRegex(@"(?:level|cefr|uroven|urovne)\s*:?\s*([abc][12])\s*(?:-|–|/|to)\s*([abc][12])(?![\p{L}\d])")]
    private static partial Regex TextRange();

    [GeneratedRegex(@"(?:level|cefr|uroven|urovne)\s*:?\s*\(?([abc][12])(?![\p{L}\d])|(?<![\p{L}\d])\(?([abc][12])\)?\s*level")]
    private static partial Regex LabeledCode();

    [GeneratedRegex(@"(?:level|uroven)\s*:?\s*((?:upper|pre)?[- ]?intermediate|elementary|beginners?|advanced|proficiency|starters?)")]
    private static partial Regex LabeledWord();

    [GeneratedRegex(@"(?<![\p{L}])upper[- ]?intermediate|(?<![\p{L}])upper[- ]?int(?![\p{L}])|stredne pokrocil")]
    private static partial Regex UpperIntermediate();

    [GeneratedRegex(@"(?<![\p{L}])pre[- ]?intermediate|(?<![\p{L}])pre[- ]?int(?![\p{L}])|mirne pokrocil")]
    private static partial Regex PreIntermediate();

    [GeneratedRegex(@"(?<![\p{L}])intermediate(?![\p{L}])")]
    private static partial Regex Intermediate();

    [GeneratedRegex(@"(?<![\p{L}])elementary(?![\p{L}])")]
    private static partial Regex Elementary();

    [GeneratedRegex(@"(?<![\p{L}])(?:beginners?|starter|zacatecnic\w*)(?![\p{L}])")]
    private static partial Regex Beginner();

    [GeneratedRegex(@"(?<![\p{L}])(?:advanced|pokrocili)(?![\p{L}])")]
    private static partial Regex Advanced();

    [GeneratedRegex(@"(?<![\p{L}])proficiency(?![\p{L}])")]
    private static partial Regex Proficiency();

    [GeneratedRegex(@"(?<![\p{L}])(?:starters|movers|flyers)(?![\p{L}])")]
    private static partial Regex YoungLearners();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:KET|PET|FCE|CAE|CPE)(?![\p{L}\d])")]
    private static partial Regex ExamAcronym();
}
