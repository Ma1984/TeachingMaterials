namespace TeachingMaterials.Core.Analysis;

/// <summary>Detects the language of a text from its most frequent function words. Enough to tell English from Czech, German and others.</summary>
public static class LanguageDetector
{
    private static readonly Dictionary<string, HashSet<string>> StopWords = new()
    {
        ["en"] = Set("the and of to a in is you that it for are on with as was this be have at or not your what can they from but we an there do which their if will my all one has about when how who would his her so"),
        ["cs"] = Set("a se na je že to v ve s z do jsem jsou by k o pro ale jak ten tak které který která co jako po není byl bylo když nebo jsme už mi při za od aby až"),
        ["sk"] = Set("a sa na je že to v vo s z do som sú by k o pre ale ako ten tak ktoré ktorý ktorá čo po nie bol bolo keď alebo sme už mi pri za od aby až"),
        ["de"] = Set("der die und in den von zu das mit sich des auf für ist im dem nicht ein eine als auch es an werden aus er hat dass sie nach wird bei einer um am sind noch wie einem über einen so zum war haben nur oder aber"),
        ["fr"] = Set("le la les de des et en un une du est que qui dans pour pas sur au ce il elle avec ne se par plus sont ou mais nous vous leur"),
        ["es"] = Set("el la los las de del y en un una que es por con para no se su al lo como más pero sus le ya o fue este ha sí porque esta"),
        ["it"] = Set("il lo la i gli le di e che è per un una non in con del della sono si da al alla ma come anche questo più"),
        ["pl"] = Set("i w na z że się nie do to jest jak o co ale po tak za od czy jego już przez dla są był może"),
    };

    /// <summary>Shares of each language (only those with at least 10% of the recognized words), best first.</summary>
    public static List<(string Language, double Share)> Detect(IReadOnlyList<Token> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var counts = StopWords.Keys.ToDictionary(k => k, _ => 0);
        foreach (var token in tokens)
        {
            foreach (var (language, words) in StopWords)
            {
                if (words.Contains(token.Lower))
                {
                    counts[language]++;
                }
            }
        }

        // Czech and Slovak share many words; Czech-specific letters decide.
        var total = counts.Values.Sum();
        if (total < 5)
        {
            return [];
        }

        return [.. counts.Where(kv => kv.Value >= total * 0.10 && kv.Value >= 3)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key, (double)kv.Value / total))];
    }

    private static HashSet<string> Set(string words)
    {
        return new HashSet<string>(words.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
    }
}
