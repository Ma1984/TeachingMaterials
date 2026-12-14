using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

/// <summary>A bar of the vocabulary profile: share of words at one level.</summary>
public sealed record ProfileBar(string Label, double Share, IBrush Brush)
{
    public string Percent => Share.ToString("P0", CultureInfo.CurrentCulture);
}

/// <summary>A type the user can switch on or off for the selected document.</summary>
public sealed partial class TypeToggleViewModel(MaterialType type, bool isOn, Action changed) : ObservableObject
{
    private bool _silent;

    public MaterialType Type { get; } = type;

    public string Label => Labels.Of(Type, Loc.Instance.Culture.TwoLetterISOLanguageName == "cs");

    [ObservableProperty]
    public partial bool IsOn { get; set; } = isOn;

    internal void RefreshLabel()
    {
        OnPropertyChanged(nameof(Label));
    }

    internal void Set(bool value)
    {
        _silent = true;
        IsOn = value;
        _silent = false;
    }

    partial void OnIsOnChanged(bool value)
    {
        if (!_silent)
        {
            changed();
        }
    }
}

/// <summary>The right panel: everything about the selected document, and the user's edits.</summary>
public sealed partial class DetailViewModel : ObservableObject
{
    private readonly Action<CatalogEntry> _edited;
    private readonly ICollection<string> _collapsed;
    private readonly Action _sectionsChanged;
    private bool _loading;

    /// <param name="edited">Called after the user changed the entry's edits.</param>
    /// <param name="collapsed">The closed sections (from the settings); changed when the user opens or closes one.</param>
    /// <param name="sectionsChanged">Called after a section was opened or closed, to save the settings.</param>
    public DetailViewModel(Action<CatalogEntry> edited, ICollection<string>? collapsed = null, Action? sectionsChanged = null)
    {
        _edited = edited;
        _collapsed = collapsed ?? new List<string> { "why" };
        _sectionsChanged = sectionsChanged ?? (() => { });
        TypeToggles = [.. Enum.GetValues<MaterialType>().Select(t => new TypeToggleViewModel(t, false, OnTypesToggled))];
        LevelChoices = [new LevelChoice(null, "LevelAutomatic"), .. CefrLevels.All.Select(l => new LevelChoice(l, null))];
        LevelMaxChoices = [new LevelChoice(null, "LevelNoRange"), .. CefrLevels.All.Select(l => new LevelChoice(l, null))];
        Loc.Instance.CultureChanged += (_, _) => Load(Entry, FullPath);
    }

    public CatalogEntry? Entry { get; private set; }

    public string? FullPath { get; private set; }

    public bool HasEntry => Entry is not null;

    public bool CanEdit => Entry is not null && !IsReadOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsReadOnly { get; set; }

    public string Title => Entry?.Analysis?.Title ?? Entry?.FileName ?? "";

    public string FileName => Entry?.FileName ?? "";

    public string LevelText => Entry?.EffectiveLevel is null ? "?" : CefrLevels.Format(Entry.EffectiveLevel, Entry.EffectiveLevelMax);

    public IBrush LevelBrush => LevelColors.For(Entry?.EffectiveLevel);

    /// <summary>The usual name of the level ("Intermediate"), or of both ends of a range.</summary>
    public string LevelName
    {
        get
        {
            if (Entry?.EffectiveLevel is not { } low)
            {
                return Loc.Instance["LevelNameUnknown"];
            }

            var name = Labels.LevelName(low, Czech);
            return Entry.EffectiveLevelMax is { } high && high != low ? $"{name} – {Labels.LevelName(high, Czech)}" : name;
        }
    }

    /// <summary>In plain words: where the level comes from.</summary>
    public string LevelExplanation
    {
        get
        {
            if (Entry is null)
            {
                return "";
            }

            if (Entry.Edits.Level is not null)
            {
                return Loc.Instance["LevelWhyManual"];
            }

            if (Entry.RuleFolder is { } ruleFolder && Entry.LevelOrigin == LevelOrigin.FolderRule)
            {
                return Loc.Format("LevelWhyRule", ruleFolder.Length == 0 ? "/" : ruleFolder);
            }

            var a = Entry.Analysis;
            return a?.LevelSource switch
            {
                LevelSource.Path => Loc.Format(
                    string.Equals(a.LevelMarkerIn, Path.GetFileNameWithoutExtension(Entry.FileName), StringComparison.Ordinal) ? "LevelWhyFile" : "LevelWhyFolder",
                    a.LevelMarkerIn ?? ""),
                LevelSource.Text => Loc.Format("LevelWhyText", a.LevelMarker ?? ""),
                LevelSource.Vocabulary => Loc.Format("LevelWhyContent", Loc.Instance[a.LevelConfidence switch
                {
                    >= 0.65 => "ReliabilityHigh",
                    >= 0.45 => "ReliabilityMedium",
                    _ => "ReliabilityLow",
                }]),
                _ => Loc.Instance["LevelWhyNone"],
            };
        }
    }

    /// <summary>The level of the text alone, shown on a scale A1–C2 (also when the name states a level).</summary>
    public bool HasContentLevel => Entry?.Analysis?.ContentScore is not null;

    public string ContentLevelText => Entry?.Analysis?.ContentLevel is { } level ? $"{level} · {Labels.LevelName(level, Czech)}" : "";

    /// <summary>Position of the marker on the scale: <see cref="ScaleWidth"/> wide, one sixth per level.</summary>
    public Thickness ContentMarkerMargin
    {
        get
        {
            var score = Entry?.Analysis?.ContentScore ?? 0;
            var x = Math.Clamp((score + 0.5) / 6 * ScaleWidth, 0, ScaleWidth) - 6;
            return new Thickness(x, 0, 0, 0);
        }
    }

    public const double ScaleWidth = 300;

    public IReadOnlyList<IBrush> ScaleBrushes { get; } = [.. CefrLevels.All.Select(l => (IBrush)LevelColors.For(l))];

    /// <summary>A note when the text looks two or more levels easier or harder than the level from the name.</summary>
    public string? MismatchText
    {
        get
        {
            if (Entry?.EffectiveLevel is not { } low || Entry.Analysis?.ContentLevel is not { } content
                || (Entry.LevelOrigin == LevelOrigin.Analysis && Entry.Analysis.LevelSource == LevelSource.Vocabulary))
            {
                return null;
            }

            var high = Entry.EffectiveLevelMax ?? low;
            if (content <= low - 2)
            {
                return Loc.Format("ContentEasier", content);
            }

            return content >= high + 2 ? Loc.Format("ContentHarder", content) : null;
        }
    }

    public bool HasMismatch => MismatchText is not null;

    public string LanguageText
    {
        get
        {
            var a = Entry?.Analysis;
            if (a?.Language is null)
            {
                return "—";
            }

            var czech = Czech;
            var main = Labels.Language(a.Language, czech);
            return a.OtherLanguages.Count == 0 ? main : $"{main} (+ {string.Join(", ", a.OtherLanguages.Select(l => Labels.Language(l, czech)))})";
        }
    }

    public string TypesText => Entry is null ? "" : JoinOrDash(Entry.EffectiveTypes.Select(t => Labels.Of(t, Czech)));

    public string TopicsText => JoinOrDash((Entry?.Analysis?.Topics ?? []).Select(Topics.ById).OfType<Topic>().Select(t => t.Label(Czech)));

    public IReadOnlyList<ChipViewModel> TypeChips => Entry is null ? [] : [.. Entry.EffectiveTypes.Select(t => ChipViewModel.ForType(t, Czech))];

    public IReadOnlyList<ChipViewModel> TopicChips => [.. (Entry?.Analysis?.Topics ?? []).Select(Topics.ById).OfType<Topic>().Select(t => ChipViewModel.ForTopic(t, Czech))];

    public IReadOnlyList<ChipViewModel> TagChips => Entry is null ? [] : [.. Entry.Edits.Tags.Select(ChipViewModel.ForTag)];

    public bool HasTypes => TypeChips.Count > 0;

    public bool HasNoTypes => Entry is not null && !HasTypes;

    public bool HasTopics => TopicChips.Count > 0;

    public bool HasNoTopics => Entry is not null && !HasTopics;

    public bool HasTags => TagChips.Count > 0;

    public string FormatText => Entry is null ? "" : $"{Labels.Of(Entry.Kind, Czech)} ({Path.GetExtension(Entry.FileName).TrimStart('.').ToUpperInvariant()})";

    public string? PagesText => Entry?.Analysis?.PageCount?.ToString(CultureInfo.CurrentCulture);

    public bool HasPages => PagesText is not null;

    public string? WordsText => Entry?.Analysis?.WordCount is > 0 and var words ? words.ToString("N0", CultureInfo.CurrentCulture) : null;

    public bool HasWords => WordsText is not null;

    public string SizeText => Entry is null ? "" : Size(Entry.Size);

    public string ModifiedText => Entry?.LastWriteUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "";

    public string FolderText => Entry is null ? "" : (Entry.Folder.Length == 0 ? "/" : Entry.Folder);

    /// <summary>Why there is little to say about the document: no text (Google file, picture, scan) or an error.</summary>
    public string? NoTextInfo
    {
        get
        {
            if (Entry is null || Entry.Analysis?.WordCount > 0)
            {
                return null;
            }

            return Entry.Kind switch
            {
                FileKind.GoogleDoc or FileKind.GoogleSheet or FileKind.GoogleSlides => Loc.Instance["NoTextGoogle"],
                FileKind.Image or FileKind.Audio or FileKind.Video => Loc.Instance["NoTextMedia"],
                FileKind.Pdf => Loc.Instance["NoTextPdf"],
                _ => Entry.Status == EntryStatus.Error ? Loc.Format("NoTextError", Entry.Error ?? "") : Loc.Instance["NoTextEmpty"],
            };
        }
    }

    public bool HasNoTextInfo => NoTextInfo is not null;

    /// <summary>How the document was classified, in plain sentences (the "Why" section).</summary>
    public IReadOnlyList<string> WhyItems
    {
        get
        {
            var a = Entry?.Analysis;
            if (Entry is null || a is null)
            {
                return [];
            }

            var czech = Czech;
            var items = new List<string> { Loc.Format("WhyLevel", LevelExplanation) };
            if (a.ContentScore is { } score)
            {
                items.Add(Loc.Format("WhyContent", score.ToString("0.0", CultureInfo.CurrentCulture), a.AverageSentenceLength.ToString("0.#", CultureInfo.CurrentCulture)));
            }

            foreach (var type in Entry.EffectiveTypes)
            {
                var key = Entry.Edits.Types is not null ? "WhyTypeManual" : a.TypesFromName.Contains(type) ? "WhyTypeName"
                    : type == MaterialType.Grammar && a.TopicHits.Any(h => h.FromExercises) ? "WhyTypeExercises" : "WhyTypeText";
                items.Add(Loc.Format(key, Labels.Of(type, czech)));
            }

            foreach (var hit in a.TopicHits)
            {
                if (Topics.ById(hit.Id) is not { } topic)
                {
                    continue;
                }

                items.Add(hit.FromName ? Loc.Format("WhyTopicName", topic.Label(czech))
                    : hit.FromExercises ? Loc.Format("WhyTopicExercises", topic.Label(czech), hit.Count)
                    : Loc.Format("WhyTopicText", topic.Label(czech), hit.Count, string.Join(", ", hit.Words)));
            }

            if (a.Exercises.Count > 0)
            {
                items.Add(Loc.Format("WhyExercises", string.Join(", ", a.Exercises.Select(ExerciseFormats.ById).OfType<ExerciseFormat>().Select(f => f.Label(czech)))));
            }

            if (a.Keywords.Count > 0)
            {
                items.Add(Loc.Format("WhyKeywords", string.Join(", ", a.Keywords.Take(10))));
            }

            return items;
        }
    }

    // Sections of the panel: open or closed, remembered in the settings.
    public bool OverviewExpanded
    {
        get => IsOpen("overview");
        set => SetOpen("overview", value);
    }

    public bool LevelExpanded
    {
        get => IsOpen("level");
        set => SetOpen("level", value);
    }

    public bool EditExpanded
    {
        get => IsOpen("edit");
        set => SetOpen("edit", value);
    }

    public bool FileExpanded
    {
        get => IsOpen("file");
        set => SetOpen("file", value);
    }

    public bool RelatedExpanded
    {
        get => IsOpen("related");
        set => SetOpen("related", value);
    }

    public bool SimilarExpanded
    {
        get => IsOpen("similar");
        set => SetOpen("similar", value);
    }

    public bool WhyExpanded
    {
        get => IsOpen("why");
        set => SetOpen("why", value);
    }

    public bool HasUrl => Entry?.Url is not null;

    public bool IsMissing => Entry?.Status == EntryStatus.Missing;

    public ObservableCollection<ProfileBar> Profile { get; } = [];

    public bool HasProfile => Profile.Count > 0;

    public ObservableCollection<TypeToggleViewModel> TypeToggles { get; }

    public IReadOnlyList<LevelChoice> LevelChoices { get; }

    public IReadOnlyList<LevelChoice> LevelMaxChoices { get; }

    [ObservableProperty]
    public partial LevelChoice? SelectedLevel { get; set; }

    [ObservableProperty]
    public partial LevelChoice? SelectedLevelMax { get; set; }

    [ObservableProperty]
    public partial string TagsText { get; set; } = "";

    [ObservableProperty]
    public partial string NoteText { get; set; } = "";

    public bool TypesAreManual => Entry?.Edits.Types is not null;

    public void Load(CatalogEntry? entry, string? fullPath)
    {
        _loading = true;
        Entry = entry;
        FullPath = fullPath;
        Profile.Clear();
        if (entry?.Analysis is { LevelProfile.Length: 7 } a && a.WordCount > 0)
        {
            for (var i = 0; i < 6; i++)
            {
                Profile.Add(new ProfileBar(((CefrLevel)i).ToString(), a.LevelProfile[i], LevelColors.For((CefrLevel)i)));
            }

            Profile.Add(new ProfileBar(Loc.Instance["ProfileOffList"], a.LevelProfile[6], LevelColors.Unknown));
        }

        var types = entry?.EffectiveTypes ?? [];
        foreach (var toggle in TypeToggles)
        {
            toggle.Set(types.Contains(toggle.Type));
            toggle.RefreshLabel();
        }

        SelectedLevel = LevelChoices.First(c => c.Level == entry?.Edits.Level);
        SelectedLevelMax = LevelMaxChoices.First(c => c.Level == entry?.Edits.LevelMax);
        TagsText = string.Join(", ", entry?.Edits.Tags ?? []);
        NoteText = entry?.Edits.Note ?? "";
        _loading = false;
        Suggestion = null;
        LoadRelated();
        OnPropertyChanged(string.Empty);
    }

    private bool IsOpen(string section)
    {
        return !_collapsed.Contains(section);
    }

    private void SetOpen(string section, bool open)
    {
        if (open == IsOpen(section))
        {
            return;
        }

        if (open)
        {
            _collapsed.Remove(section);
        }
        else
        {
            _collapsed.Add(section);
        }

        OnPropertyChanged(section switch
        {
            "overview" => nameof(OverviewExpanded),
            "level" => nameof(LevelExpanded),
            "edit" => nameof(EditExpanded),
            "file" => nameof(FileExpanded),
            "related" => nameof(RelatedExpanded),
            "similar" => nameof(SimilarExpanded),
            _ => nameof(WhyExpanded),
        });
        _sectionsChanged();
    }

    /// <summary>Back to the detected types.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ResetTypes()
    {
        if (Entry is null)
        {
            return;
        }

        Entry.Edits.Types = null;
        Load(Entry, FullPath);
        _edited(Entry);
    }

    partial void OnSelectedLevelChanged(LevelChoice? value)
    {
        if (_loading || Entry is null)
        {
            return;
        }

        Entry.Edits.Level = value?.Level;
        if (value?.Level is null)
        {
            Entry.Edits.LevelMax = null;
        }

        Changed();
    }

    partial void OnSelectedLevelMaxChanged(LevelChoice? value)
    {
        if (_loading || Entry is null)
        {
            return;
        }

        Entry.Edits.LevelMax = value?.Level is { } max && Entry.Edits.Level is { } low && max > low ? max : null;
        Changed();
    }

    partial void OnTagsTextChanged(string value)
    {
        if (_loading || Entry is null)
        {
            return;
        }

        // A new list (not changed in place): a search may be reading the old one on another thread.
        Entry.Edits.Tags = [.. (value ?? "").Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        _edited(Entry);
        OnPropertyChanged(nameof(TagChips));
        OnPropertyChanged(nameof(HasTags));
    }

    partial void OnNoteTextChanged(string value)
    {
        if (_loading || Entry is null)
        {
            return;
        }

        Entry.Edits.Note = string.IsNullOrWhiteSpace(value) ? null : value;
        _edited(Entry);
    }

    private void OnTypesToggled()
    {
        if (_loading || Entry is null)
        {
            return;
        }

        Entry.Edits.Types = [.. TypeToggles.Where(t => t.IsOn).Select(t => t.Type)];
        Changed();
    }

    private void Changed()
    {
        if (Entry is null)
        {
            return;
        }

        _edited(Entry);
        // Refresh the computed texts (level badge, types) but keep the edit controls as they are.
        OnPropertyChanged(nameof(LevelText));
        OnPropertyChanged(nameof(LevelBrush));
        OnPropertyChanged(nameof(LevelName));
        OnPropertyChanged(nameof(LevelExplanation));
        OnPropertyChanged(nameof(MismatchText));
        OnPropertyChanged(nameof(HasMismatch));
        OnPropertyChanged(nameof(TypesText));
        OnPropertyChanged(nameof(TypeChips));
        OnPropertyChanged(nameof(HasTypes));
        OnPropertyChanged(nameof(HasNoTypes));
        OnPropertyChanged(nameof(TypesAreManual));
        OnPropertyChanged(nameof(WhyItems));
        OnPropertyChanged(nameof(HasRule));
        UpdateSuggestion();
    }

    private static bool Czech => Loc.Instance.Culture.TwoLetterISOLanguageName == "cs";

    private static string JoinOrDash(IEnumerable<string> values)
    {
        var text = string.Join(", ", values);
        return text.Length == 0 ? "—" : text;
    }

    private static string Size(long bytes)
    {
        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => (bytes / 1024.0).ToString("0 'kB'", CultureInfo.CurrentCulture),
            _ => (bytes / 1024.0 / 1024.0).ToString("0.0 'MB'", CultureInfo.CurrentCulture),
        };
    }
}

/// <summary>A choice of the level combo boxes: a level, or "automatic"/"no range". Follows language changes.</summary>
public sealed class LevelChoice : ObservableObject
{
    private readonly string? _labelKey;

    public LevelChoice(CefrLevel? level, string? labelKey)
    {
        Level = level;
        _labelKey = labelKey;
        if (labelKey is not null)
        {
            // Choices live as long as the detail panel, which lives as long as the window.
            Loc.Instance.CultureChanged += (_, _) => OnPropertyChanged(nameof(Label));
        }
    }

    public CefrLevel? Level { get; }

    public string Label => _labelKey is null ? Level!.Value.ToString() : Loc.Instance[_labelKey];

    public override string ToString()
    {
        return Label;
    }
}
