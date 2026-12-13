using System.Globalization;
using TeachingMaterials.Core.Analysis;

// Input (stdin): one text per line, "<level 1-6><TAB><text>". Output (stdout): "<level>,<feature vector>" per text
// that has enough listed words, in the order of TextFeatures.Vector().
var culture = CultureInfo.InvariantCulture;
while (Console.ReadLine() is { } line)
{
    var tab = line.IndexOf('\t', StringComparison.Ordinal);
    if (tab < 0)
    {
        continue;
    }

    var text = line[(tab + 1)..].Replace(" || ", "\n", StringComparison.Ordinal);
    var tokens = Tokenizer.Words(text);
    if (ContentLevel.Features(tokens, Tokenizer.AverageSentenceLength(text)) is { } features)
    {
        Console.WriteLine(line[..tab] + "," + string.Join(",", features.Vector().Select(v => v.ToString("0.#####", culture))));
    }
}
