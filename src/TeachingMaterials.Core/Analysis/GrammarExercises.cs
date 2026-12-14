using System.Text.RegularExpressions;

namespace TeachingMaterials.Core.Analysis;

/// <summary>
/// Finds the grammar point of an exercise that never names it: from the lines with gaps, what is offered in
/// brackets ("(a / an / the)", "(go)") and the time words around them ("yesterday", "since", "at the moment").
/// </summary>
public static partial class GrammarExercises
{
    /// <summary>Lines with a cue a grammar point needs before it counts.</summary>
    public const int MinLines = 3;

    private static readonly (string Topic, Regex Cue)[] VerbCues =
    [
        ("past-simple", new Regex(@"\b(?:yesterday|ago|last (?:week|month|year|night|summer|winter|weekend|monday|tuesday|wednesday|thursday|friday|saturday|sunday|time)|in (?:19|20)\d\d|when (?:i|he|she|we|they) was|when (?:i|he|she|we|they) were)\b", RegexOptions.Compiled)),
        ("present-perfect", new Regex(@"\b(?:since|already|yet|ever|just|so far|how long|recently|for (?:\d+|two|three|four|five|ten|many|a long time|ages|years|months|weeks))\b", RegexOptions.Compiled)),
        ("present-continuous", new Regex(@"\b(?:now|right now|at the moment|at present|currently|look!|listen!|today)\b|\b(?:look|listen)\s*!", RegexOptions.Compiled)),
        ("present-simple", new Regex(@"\b(?:every (?:day|week|morning|evening|year|weekend|summer|monday|sunday)|usually|always|often|sometimes|rarely|seldom|on (?:mondays|tuesdays|wednesdays|thursdays|fridays|saturdays|sundays)|once a|twice a)\b", RegexOptions.Compiled)),
        ("future", new Regex(@"\b(?:tomorrow|next (?:week|month|year|summer|weekend|monday|friday)|in the future|soon|tonight|in \d+ years)\b", RegexOptions.Compiled)),
        ("past-continuous", new Regex(@"\b(?:while|at \d+(?::\d\d)? (?:o'clock )?(?:yesterday|last))\b", RegexOptions.Compiled)),
        ("conditionals", new Regex(@"\bif\b|\bunless\b", RegexOptions.Compiled)),
        ("passive", new Regex(@"\b(?:by|was|were|is|are|been|be)\s+(?:_{3,}|\.{5,}|…{2,})|(?:_{3,}|\.{5,}|…{2,})\s*\(\w+\)\s*(?:by|in (?:19|20)\d\d)\b", RegexOptions.Compiled)),
        ("comparatives", new Regex(@"\bthan\b|\bthe (?:_{3,}|\.{5,}|…{2,}).{0,30}\bin the\b", RegexOptions.Compiled)),
        ("reported-speech", new Regex(@"\b(?:said|told|asked)\b.{0,40}(?:_{3,}|\.{5,}|…{2,})", RegexOptions.Compiled)),
    ];

    /// <summary>Sets of words offered in brackets or as options, and the grammar point they test.</summary>
    private static readonly (string Topic, HashSet<string> Words, int Need)[] OptionSets =
    [
        ("articles", ["a", "an", "the", "-", "x", "0", "nothing"], 2),
        ("countable", ["some", "any", "much", "many", "a lot of", "few", "a few", "little", "a little", "no", "lots of"], 2),
        ("prepositions", ["in", "on", "at", "under", "behind", "next to", "between", "opposite", "into", "onto", "from", "to", "by", "for", "since", "during"], 2),
        ("relative-clauses", ["who", "which", "that", "whose", "where", "when", "whom"], 2),
        ("modals", ["must", "mustn't", "have to", "don't have to", "should", "shouldn't", "can", "can't", "could", "may", "might", "needn't"], 2),
        ("to-be", ["am", "is", "are", "isn't", "aren't", "'m", "'s", "'re"], 2),
        ("there-is", ["there is", "there are", "is there", "are there", "there isn't", "there aren't"], 2),
        ("have-got", ["have got", "has got", "haven't got", "hasn't got"], 2),
        ("used-to", ["used to", "use to", "didn't use to"], 1),
        ("pronouns", ["my", "your", "his", "her", "its", "our", "their", "mine", "yours", "hers", "ours", "theirs", "me", "him", "us", "them", "myself", "yourself", "himself", "herself"], 2),
        ("questions", ["do", "does", "did", "what", "where", "when", "who", "why", "how", "which"], 2),
    ];

    /// <summary>Grammar topics with the number of exercise lines that point to them, strongest first.</summary>
    public static List<(string Topic, int Lines)> Detect(string foldedText)
    {
        ArgumentNullException.ThrowIfNull(foldedText);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in foldedText.Split('\n'))
        {
            if (!ExerciseFormats.Gap().IsMatch(line) && !Options().IsMatch(line))
            {
                continue;
            }

            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match options in Options().Matches(line))
            {
                var words = options.Groups[1].Value.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(w => w.Replace('’', '\'')).ToList();
                if (words.Count < 2)
                {
                    continue;
                }

                foreach (var (topic, set, need) in OptionSets)
                {
                    if (words.Count(set.Contains) >= Math.Min(need, words.Count) && words.All(w => set.Contains(w) || w.Length > 12))
                    {
                        found.Add(topic);
                    }
                }

                // Verb forms offered: "(went / has gone)", "(to swim / swimming)", "(bigger / more big)".
                if (words.Any(w => w.StartsWith("have ", StringComparison.Ordinal) || w.StartsWith("has ", StringComparison.Ordinal)))
                {
                    found.Add("present-perfect");
                }

                if (words.Any(w => w.StartsWith("to ", StringComparison.Ordinal)) && words.Any(w => w.EndsWith("ing", StringComparison.Ordinal)))
                {
                    found.Add("gerund-infinitive");
                }

                if (words.Any(w => w.StartsWith("more ", StringComparison.Ordinal) || w.StartsWith("most ", StringComparison.Ordinal) || w.EndsWith("er", StringComparison.Ordinal) && w.Length > 4))
                {
                    if (words.Any(w => w.StartsWith("more ", StringComparison.Ordinal) || w.StartsWith("most ", StringComparison.Ordinal) || w.StartsWith("the ", StringComparison.Ordinal)))
                    {
                        found.Add("comparatives");
                    }
                }

                if (words.Any(w => w.StartsWith("was ", StringComparison.Ordinal) || w.StartsWith("were ", StringComparison.Ordinal)) && words.Any(w => w.EndsWith("ing", StringComparison.Ordinal)))
                {
                    found.Add("past-continuous");
                }

                if (words.Any(w => w is "will" || w.StartsWith("will ", StringComparison.Ordinal)) && words.Any(w => w.Contains("going to", StringComparison.Ordinal)))
                {
                    found.Add("future");
                }
            }

            // A verb to put in the right form: "She ____ (go) to school yesterday."
            if (VerbInBrackets().IsMatch(line))
            {
                foreach (var (topic, cue) in VerbCues)
                {
                    if (cue.IsMatch(line))
                    {
                        found.Add(topic);
                    }
                }
            }
            else if (ExerciseFormats.Gap().IsMatch(line))
            {
                // Gaps without a verb in brackets: only the cues that need no verb (comparatives, passive, reported speech).
                foreach (var (topic, cue) in VerbCues.Where(c => c.Topic is "comparatives" or "passive" or "reported-speech"))
                {
                    if (cue.IsMatch(line))
                    {
                        found.Add(topic);
                    }
                }
            }

            foreach (var topic in found)
            {
                counts[topic] = counts.GetValueOrDefault(topic) + 1;
            }
        }

        var best = counts.Count > 0 ? counts.Values.Max() : 0;
        return [.. counts.Where(kv => kv.Value >= MinLines && kv.Value >= best * 0.3).OrderByDescending(kv => kv.Value).Select(kv => (kv.Key, kv.Value))];
    }

    /// <summary>Options in brackets: "(a / an / the)", "(much/many)".</summary>
    [GeneratedRegex(@"\(([^()/\n]{1,20}(?:/[^()/\n]{1,20}){1,4})\)")]
    private static partial Regex Options();

    /// <summary>A gap next to a verb in brackets: "____ (go)", "(go) ____" or "____ (already / finish)".</summary>
    [GeneratedRegex(@"(?:_{3,}|\.{5,}|…{2,})\s*\((?:not\s)?[a-z']+(?:\s?/\s?[a-z']+|\s[a-z']+)?\)|\((?:not\s)?[a-z']+(?:\s?/\s?[a-z']+|\s[a-z']+)?\)\s*(?:_{3,}|\.{5,}|…{2,})")]
    private static partial Regex VerbInBrackets();
}
