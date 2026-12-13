namespace TeachingMaterials.Core.Model;

/// <summary>Common European Framework of Reference levels, in order of difficulty.</summary>
public enum CefrLevel
{
    A1,
    A2,
    B1,
    B2,
    C1,
    C2,
}

public static class CefrLevels
{
    public static IReadOnlyList<CefrLevel> All { get; } = [CefrLevel.A1, CefrLevel.A2, CefrLevel.B1, CefrLevel.B2, CefrLevel.C1, CefrLevel.C2];

    /// <summary>Parses "A1" … "C2" (case-insensitive, also "a 2", "B-1").</summary>
    public static bool TryParse(string? text, out CefrLevel level)
    {
        level = CefrLevel.A1;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var compact = new string([.. text.Where(char.IsLetterOrDigit)]).ToUpperInvariant();
        return compact.Length == 2 && Enum.TryParse(compact, out level) && Enum.IsDefined(level);
    }

    /// <summary>"A2" or "A2–B1".</summary>
    public static string Format(CefrLevel? level, CefrLevel? max)
    {
        if (level is null)
        {
            return "";
        }

        return max is { } m && m != level ? $"{level}–{m}" : level.Value.ToString();
    }
}
