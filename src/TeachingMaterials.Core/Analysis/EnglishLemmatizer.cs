namespace TeachingMaterials.Core.Analysis;

/// <summary>
/// Possible base forms of an English word form ("studied" → "study", "running" → "run", "went" → "go").
/// Rule-based and generous: callers look the candidates up in a word list, so wrong candidates do no harm.
/// </summary>
public static class EnglishLemmatizer
{
    private static readonly Dictionary<string, string> Irregular = BuildIrregular();

    public static IEnumerable<string> Candidates(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (Irregular.TryGetValue(word, out var baseForm))
        {
            yield return baseForm;
        }

        if (word.EndsWith("'s", StringComparison.Ordinal) || word.EndsWith("’s", StringComparison.Ordinal))
        {
            yield return word[..^2];
        }

        var n = word.Length;
        if (n <= 3)
        {
            yield break;
        }

        // Plurals and 3rd person: cities → city, boxes → box, cats → cat
        if (word.EndsWith("ies", StringComparison.Ordinal))
        {
            yield return word[..^3] + "y";
        }

        if (word.EndsWith("es", StringComparison.Ordinal))
        {
            yield return word[..^2];
        }

        if (word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal))
        {
            yield return word[..^1];
        }

        // Past: studied → study, liked → like, stopped → stop, played → play
        if (word.EndsWith("ied", StringComparison.Ordinal))
        {
            yield return word[..^3] + "y";
        }

        if (word.EndsWith("ed", StringComparison.Ordinal))
        {
            var stem = word[..^2];
            yield return stem;
            yield return stem + "e";
            if (DoubledEnding(stem))
            {
                yield return stem[..^1];
            }
        }

        // -ing: running → run, making → make, playing → play, lying → lie
        if (word.EndsWith("ing", StringComparison.Ordinal) && n > 4)
        {
            var stem = word[..^3];
            yield return stem;
            yield return stem + "e";
            if (DoubledEnding(stem))
            {
                yield return stem[..^1];
            }

            if (stem.EndsWith('y'))
            {
                yield return stem[..^1] + "ie";
            }
        }

        // Comparatives: bigger → big, nicer → nice, happier → happy, taller → tall
        foreach (var suffix in new[] { "er", "est" })
        {
            if (word.EndsWith("i" + suffix, StringComparison.Ordinal))
            {
                yield return word[..^(suffix.Length + 1)] + "y";
            }

            if (word.EndsWith(suffix, StringComparison.Ordinal))
            {
                var stem = word[..^suffix.Length];
                yield return stem;
                yield return stem + "e";
                if (DoubledEnding(stem))
                {
                    yield return stem[..^1];
                }
            }
        }

        // Adverbs: quickly → quick, happily → happy, gently → gentle
        if (word.EndsWith("ily", StringComparison.Ordinal))
        {
            yield return word[..^3] + "y";
        }

        if (word.EndsWith("ly", StringComparison.Ordinal))
        {
            yield return word[..^2];
            yield return word[..^1] + "e";
        }

        // Nouns and adjectives built on a listed word count as that word's level at least.
        foreach (var suffix in new[] { "ness", "ment", "ful", "less" })
        {
            if (word.EndsWith(suffix, StringComparison.Ordinal) && n > suffix.Length + 2)
            {
                yield return word[..^suffix.Length];
            }
        }
    }

    private static bool DoubledEnding(string stem)
    {
        return stem.Length >= 3 && stem[^1] == stem[^2] && "bdgklmnprtz".Contains(stem[^1], StringComparison.Ordinal);
    }

    private static Dictionary<string, string> BuildIrregular()
    {
        // base: forms separated by spaces
        const string Table = """
            be: am is are was were been being 's 're 'm
            have: has had having
            do: does did done doing
            go: goes went gone
            say: said
            make: made
            get: got gotten
            know: knew known
            think: thought
            take: took taken
            see: saw seen
            come: came
            give: gave given
            find: found
            tell: told
            become: became
            leave: left
            feel: felt
            bring: brought
            begin: began begun
            keep: kept
            hold: held
            write: wrote written
            stand: stood
            hear: heard
            let: lets
            mean: meant
            meet: met
            run: ran
            pay: paid
            sit: sat
            speak: spoke spoken
            lie: lay lain
            lead: led
            read: reads
            grow: grew grown
            lose: lost
            fall: fell fallen
            send: sent
            build: built
            understand: understood
            draw: drew drawn
            break: broke broken
            spend: spent
            cut: cuts
            rise: rose risen
            drive: drove driven
            buy: bought
            wear: wore worn
            choose: chose chosen
            seek: sought
            throw: threw thrown
            catch: caught
            deal: dealt
            win: won
            forget: forgot forgotten
            sell: sold
            fight: fought
            teach: taught
            eat: ate eaten
            sing: sang sung
            swim: swam swum
            drink: drank drunk
            fly: flew flown flies
            ride: rode ridden
            sleep: slept
            wake: woke woken
            steal: stole stolen
            hide: hid hidden
            shake: shook shaken
            bite: bit bitten
            blow: blew blown
            know: knew
            freeze: froze frozen
            feed: fed
            hang: hung
            light: lit
            shine: shone
            shoot: shot
            sink: sank sunk
            spin: spun
            stick: stuck
            sting: stung
            strike: struck
            swear: swore sworn
            tear: tore torn
            weep: wept
            bend: bent
            bleed: bled
            dig: dug
            forgive: forgave forgiven
            lend: lent
            ring: rang rung
            arise: arose arisen
            bear: bore born borne
            beat: beaten
            bet: bets
            bind: bound
            dream: dreamt
            learn: learnt
            burn: burnt
            smell: smelt
            spell: spelt
            spill: spilt
            child: children
            man: men
            woman: women
            person: people
            foot: feet
            tooth: teeth
            mouse: mice
            goose: geese
            knife: knives
            wife: wives
            life: lives
            leaf: leaves
            wolf: wolves
            half: halves
            shelf: shelves
            good: better best
            bad: worse worst
            far: further farther furthest farthest
            many: more most
            little: less least
            i: me my mine myself
            you: your yours yourself yourselves
            he: him his himself
            she: her hers herself
            it: its itself
            we: us our ours ourselves
            they: them their theirs themselves
            """;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var baseForm = line[..colon];
            foreach (var form in line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                map.TryAdd(form, baseForm);
            }
        }

        return map;
    }
}
