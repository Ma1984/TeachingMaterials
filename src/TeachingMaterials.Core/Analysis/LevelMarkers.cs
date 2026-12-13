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
            return (level, null, code.Value.Trim());
        }

        if (Words(folded) is { } words)
        {
            return words;
        }

        if (CzechGrade().Match(folded) is { Success: true } grade && int.TryParse(grade.Groups[1].Value, out var g) && g is >= 1 and <= 9)
        {
            // Czech basic school (RVP ZV: A1 by the end of grade 5, A2 by the end of grade 9).
            return g switch
            {
                <= 5 => (CefrLevel.A1, null, grade.Value),
                <= 7 => (CefrLevel.A1, CefrLevel.A2, grade.Value),
                _ => (CefrLevel.A2, null, grade.Value),
            };
        }

        if (Series().Match(folded) is { Success: true } series)
        {
            return SeriesLevel(series);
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

        return InHeading(text.Length > 600 ? text[..600] : text);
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

    /// <summary>Course books whose numbers or names stand for a level.</summary>
    private static (CefrLevel Level, CefrLevel? Max, string Evidence)? SeriesLevel(Match match)
    {
        var text = match.Value;
        if (match.Groups["project"].Success && int.TryParse(match.Groups["project"].Value, out var n))
        {
            return n switch
            {
                1 => (CefrLevel.A1, null, text),
                2 => (CefrLevel.A1, CefrLevel.A2, text),
                3 => (CefrLevel.A2, null, text),
                4 => (CefrLevel.A2, CefrLevel.B1, text),
                5 => (CefrLevel.B1, null, text),
                _ => null,
            };
        }

        return (CefrLevel.A1, null, text);
    }

    /// <summary>A level stated in a heading line ("English A2 – Unit 3", "ELEMENTARY"), in capitals for codes.</summary>
    private static (CefrLevel Level, CefrLevel? Max, string Evidence)? InHeading(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(4);
        foreach (var line in lines)
        {
            if (line.Length > 80 || ExerciseLabel().IsMatch(line))
            {
                continue;
            }

            var range = HeadingRange().Match(line);
            if (range.Success && CefrLevels.TryParse(range.Groups[1].Value, out var low) && CefrLevels.TryParse(range.Groups[2].Value, out var high))
            {
                return Ordered(low, high, range.Value);
            }

            var code = HeadingCode().Match(line);
            if (code.Success && CefrLevels.TryParse(code.Groups[1].Value, out var level))
            {
                return (level, null, code.Value);
            }

            if (Words(Tokenizer.Fold(line)) is { } words)
            {
                return words;
            }
        }

        return null;
    }

    private static (CefrLevel Level, CefrLevel? Max, string Evidence) Ordered(CefrLevel a, CefrLevel b, string evidence)
    {
        return a <= b ? (a, b == a ? null : b, evidence) : (b, a, evidence);
    }

    [GeneratedRegex(@"(?<![\p{L}\d])([abc][12])\+?\s*(?:-|–|/|to|\+|&|\s)\s*([abc][12])(?:\+|plus)?(?![\p{L}\d])")]
    private static partial Regex CodeRange();

    [GeneratedRegex(@"(?<![\p{L}\d])([abc][12])(?:\+|\s?plus)?(?![\p{L}\d])")]
    private static partial Regex Code();

    [GeneratedRegex(@"(?<![\p{L}\d])([1-9])\s*\.?\s*(?:trida|tr\.|rocnik zs|tř)(?![\p{L}])")]
    private static partial Regex CzechGrade();

    [GeneratedRegex(@"(?<![\p{L}])project\s*(?<project>[1-5])(?![\d])|(?<![\p{L}])(?:kid'?s box|happy house|happy street|chit chat|super minds|hello kids)(?![\p{L}])")]
    private static partial Regex Series();

    [GeneratedRegex(@"(?<![\p{L}\d])([ABC][12])\+?\s*(?:-|–|/)\s*([ABC][12])(?![\p{L}\d])")]
    private static partial Regex HeadingRange();

    [GeneratedRegex(@"(?<![\p{L}\d])([ABC][12])\+?(?![\p{L}\d)\.])")]
    private static partial Regex HeadingCode();

    [GeneratedRegex(@"(?i)\b(?:exercise|ex\.|task|part|question|cviceni|cvičení|úkol|ukol|answer)\b")]
    private static partial Regex ExerciseLabel();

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
