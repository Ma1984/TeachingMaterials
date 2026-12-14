using System.Text.RegularExpressions;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Catalog;

/// <summary>A material like another one: the same topics at a near level.</summary>
public sealed record SimilarMaterial(CatalogEntry Entry, double Score, IReadOnlyList<string> SharedTopics);

/// <summary>
/// How the files of a catalog belong together: exact copies (same content), versions of one material (same name
/// apart from "v2", "(1)", "copy", another format…), a test and its answer key, and similar materials.
/// </summary>
public sealed partial class CatalogRelations
{
    private static readonly IReadOnlyList<CatalogEntry> None = [];

    private readonly Dictionary<CatalogEntry, List<CatalogEntry>> _copies = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CatalogEntry, List<CatalogEntry>> _versions = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CatalogEntry, CatalogEntry> _keyFor = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CatalogEntry, CatalogEntry> _materialFor = new(ReferenceEqualityComparer.Instance);

    private CatalogRelations()
    {
    }

    /// <summary>Files that have at least one exact copy elsewhere in the catalog.</summary>
    public int FilesWithCopies => _copies.Count;

    /// <summary>Files that have at least one other version.</summary>
    public int FilesWithVersions => _versions.Count;

    public static CatalogRelations Build(MaterialCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var relations = new CatalogRelations();
        var present = catalog.Entries.Where(e => e.Status != EntryStatus.Missing).ToList();

        // Exact copies: the same content.
        foreach (var group in present.Where(e => e.Hash is not null && e.Size > 0).GroupBy(e => (e.Hash!, e.Size)))
        {
            AddGroup(relations._copies, group.ToList());
        }

        // Versions: the same name apart from version marks, in the same folder (or marked as a copy anywhere).
        var named = present.Select(e => (Entry: e, Key: VersionKey(e.FileName, out var marked), Marked: marked)).Where(x => x.Key.Length > 0).ToList();
        foreach (var group in named.GroupBy(x => x.Key, StringComparer.Ordinal))
        {
            var items = group.ToList();
            foreach (var byFolder in items.GroupBy(x => x.Entry.Folder, StringComparer.OrdinalIgnoreCase))
            {
                AddVersions(relations, [.. byFolder.Select(x => x.Entry)]);
            }

            var copies = items.Where(x => x.Marked).ToList();
            if (copies.Count > 0)
            {
                // "Unit 3 test - kopie" in another folder is a version of "Unit 3 test".
                foreach (var copy in copies)
                {
                    AddVersions(relations, [.. items.Where(x => !x.Marked || ReferenceEquals(x.Entry, copy.Entry)).Select(x => x.Entry)]);
                }
            }
        }

        // Answer keys: "Test 3 key" next to "Test 3" (or in a Keys subfolder, or one folder up).
        var materials = present.Where(e => !IsAnswerKey(e)).Select(e => (Entry: e, Key: VersionKey(e.FileName, out var marked), Marked: marked)).ToList();
        foreach (var key in present.Where(IsAnswerKey))
        {
            var baseName = KeyBaseName(key.FileName);
            if (baseName.Length == 0)
            {
                continue;
            }

            // Prefer the same folder, then the plain "Test 3" over "Test 3 v2" / "Test 3 (copy)".
            var candidates = materials.Where(m => m.Key == baseName && FoldersNear(m.Entry.Folder, key.Folder))
                .OrderBy(m => string.Equals(m.Entry.Folder, key.Folder, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(m => m.Marked ? 1 : 0)
                .ThenBy(m => Path.GetFileNameWithoutExtension(m.Entry.FileName).Length)
                .Select(m => m.Entry).ToList();
            if (candidates.Count > 0 && !relations._keyFor.ContainsKey(candidates[0]))
            {
                relations._keyFor[candidates[0]] = key;
                relations._materialFor[key] = candidates[0];
            }
        }

        return relations;
    }

    public IReadOnlyList<CatalogEntry> CopiesOf(CatalogEntry entry)
    {
        return _copies.TryGetValue(entry, out var list) ? list : None;
    }

    public IReadOnlyList<CatalogEntry> VersionsOf(CatalogEntry entry)
    {
        return _versions.TryGetValue(entry, out var list) ? list : None;
    }

    public CatalogEntry? AnswerKeyFor(CatalogEntry entry)
    {
        return _keyFor.GetValueOrDefault(entry);
    }

    public CatalogEntry? MaterialForKey(CatalogEntry entry)
    {
        return _materialFor.GetValueOrDefault(entry);
    }

    public bool HasCopies(CatalogEntry entry)
    {
        return _copies.ContainsKey(entry);
    }

    public bool HasVersions(CatalogEntry entry)
    {
        return _versions.ContainsKey(entry);
    }

    /// <summary>A key, solutions or answers: by its name.</summary>
    public static bool IsAnswerKey(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return KeyWords().IsMatch(Clean(Path.GetFileNameWithoutExtension(entry.FileName)));
    }

    /// <summary>
    /// Materials like <paramref name="entry"/>: sharing topics (or many keywords) at the same or a neighbouring level,
    /// in the same language; another type of material counts a little more ("a game for this grammar test").
    /// </summary>
    public IReadOnlyList<SimilarMaterial> Similar(MaterialCatalog catalog, CatalogEntry entry, int max = 6)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(entry);
        var topics = entry.Analysis?.Topics ?? [];
        var keywords = new HashSet<string>(entry.Analysis?.Keywords ?? [], StringComparer.Ordinal);
        var exclude = new HashSet<CatalogEntry>(ReferenceEqualityComparer.Instance) { entry };
        exclude.UnionWith(CopiesOf(entry));
        exclude.UnionWith(VersionsOf(entry));
        if (AnswerKeyFor(entry) is { } key)
        {
            exclude.Add(key);
        }

        if (MaterialForKey(entry) is { } material)
        {
            exclude.Add(material);
        }

        var results = new List<SimilarMaterial>();
        foreach (var other in catalog.Entries)
        {
            if (exclude.Contains(other) || other.Status == EntryStatus.Missing || IsAnswerKey(other) || _copies.TryGetValue(other, out var copies) && copies.Any(exclude.Contains))
            {
                continue;
            }

            var language = entry.Analysis?.Language;
            var otherLanguage = other.Analysis?.Language;
            if (language is not null && otherLanguage is not null && language != otherLanguage)
            {
                continue;
            }

            var shared = (other.Analysis?.Topics ?? []).Where(topics.Contains).ToList();
            var sharedKeywords = (other.Analysis?.Keywords ?? []).Count(keywords.Contains);
            if (shared.Count == 0 && sharedKeywords < 3)
            {
                continue;
            }

            var score = 0.0;
            foreach (var id in shared)
            {
                score += Topics.ById(id)?.Category == TopicCategory.Exam ? 2 : 3;
            }

            score += Math.Min(3, sharedKeywords) * 0.7;
            score += (other.Analysis?.Exercises ?? []).Count(x => entry.Analysis?.Exercises.Contains(x) == true) * 0.5;
            switch (LevelDistance(entry, other))
            {
                case 0:
                    score += 2;
                    break;
                case 1:
                    score += 0.5;
                    break;
                case > 1:
                    continue;
            }

            if (!other.EffectiveTypes.Intersect(entry.EffectiveTypes).Any())
            {
                score += 0.5;
            }

            if (other.Edits.Favorite)
            {
                score += 0.3;
            }

            results.Add(new SimilarMaterial(other, score, shared));
        }

        return [.. results.OrderByDescending(r => r.Score).ThenBy(r => r.Entry.FileName, StringComparer.CurrentCultureIgnoreCase).Take(max)];
    }

    /// <summary>Levels apart (0 when the ranges overlap), or null when either level is unknown.</summary>
    public static int? LevelDistance(CatalogEntry a, CatalogEntry b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.EffectiveLevel is not { } aLow || b.EffectiveLevel is not { } bLow)
        {
            return null;
        }

        var aHigh = a.EffectiveLevelMax ?? aLow;
        var bHigh = b.EffectiveLevelMax ?? bLow;
        if (aHigh < bLow)
        {
            return bLow - aHigh;
        }

        return bHigh < aLow ? aLow - bHigh : 0;
    }

    /// <summary>
    /// The name without extension, version marks ("v2", "(1)", "final", "kopie", "copy of"), case, accents and
    /// punctuation: "Unit 3 test_v2 (1).docx" → "unit 3 test". <paramref name="marked"/> tells whether a copy mark was removed.
    /// </summary>
    public static string VersionKey(string fileName, out bool marked)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        // "file (1).docx": the copy mark of Windows and Google Drive.
        var raw = Path.GetFileNameWithoutExtension(fileName);
        var numbered = NumberedCopy().Replace(raw, "");
        var name = Clean(numbered);
        var withoutCopy = CopyMarks().Replace(name, " ");
        marked = withoutCopy != name || numbered != raw;
        var key = VersionMarks().Replace(withoutCopy, " ");
        return Spaces().Replace(key, " ").Trim();
    }

    /// <summary>The name of a key without the key words: "Test 3 – key" → "test 3".</summary>
    public static string KeyBaseName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var key = VersionKey(fileName, out _);
        return Spaces().Replace(KeyWords().Replace(key, " "), " ").Trim();
    }

    private static string Clean(string name)
    {
        return Spaces().Replace(Separators().Replace(Tokenizer.Fold(name), " "), " ").Trim();
    }

    private static bool FoldersNear(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // One folder down or up: "Tests" and "Tests/Keys".
        var aParent = Parent(a);
        var bParent = Parent(b);
        return string.Equals(aParent, b, StringComparison.OrdinalIgnoreCase) || string.Equals(bParent, a, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Parent(string folder)
    {
        if (folder.Length == 0)
        {
            return null;
        }

        var slash = folder.LastIndexOf('/');
        return slash < 0 ? "" : folder[..slash];
    }

    private static void AddGroup(Dictionary<CatalogEntry, List<CatalogEntry>> map, List<CatalogEntry> group)
    {
        if (group.Count < 2)
        {
            return;
        }

        foreach (var entry in group)
        {
            var others = map.TryGetValue(entry, out var list) ? list : map[entry] = [];
            foreach (var other in group)
            {
                if (!ReferenceEquals(other, entry) && !others.Contains(other))
                {
                    others.Add(other);
                }
            }
        }
    }

    private static void AddVersions(CatalogRelations relations, List<CatalogEntry> group)
    {
        // Exact copies are not versions of each other; a group of copies only is no version group.
        if (group.Count < 2 || group.Select(e => e.Hash ?? e.Id).Distinct(StringComparer.Ordinal).Count() < 2)
        {
            return;
        }

        foreach (var entry in group)
        {
            var others = relations._versions.TryGetValue(entry, out var list) ? list : relations._versions[entry] = [];
            foreach (var other in group)
            {
                if (!ReferenceEquals(other, entry) && !others.Contains(other) && (other.Hash is null || other.Hash != entry.Hash))
                {
                    others.Add(other);
                }
            }

            if (others.Count == 0)
            {
                relations._versions.Remove(entry);
            }
        }
    }

    [GeneratedRegex(@"[_\-–—.,;:+()\[\]{}'""!?]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\s*\(\d{1,2}\)\s*$")]
    private static partial Regex NumberedCopy();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:copy of|copy|kopie|kopie souboru|duplicate)(?![\p{L}\d])(?:\s?\d+)?")]
    private static partial Regex CopyMarks();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:v|ver|verze|version)\s?\d+(?![\p{L}\d])|(?<![\p{L}\d])(?:final|finalni|konecna|konecny|new|nova|novy|nove|old|stara|stary|upraveno|upravena|upraveny|edited|updated|draft|oprava|opraveno)(?![\p{L}\d])")]
    private static partial Regex VersionMarks();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:answer key|answer keys|answers|answer sheet|key|keys|solutions?|klic|klice|klic k testu|reseni|spravne odpovedi|odpovedi)(?![\p{L}\d])")]
    private static partial Regex KeyWords();
}
