using System.Collections.ObjectModel;
using System.Globalization;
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
    private bool _loading;

    public DetailViewModel(Action<CatalogEntry> edited)
    {
        _edited = edited;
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

    public string LevelSourceText
    {
        get
        {
            if (Entry is null)
            {
                return "";
            }

            if (Entry.Edits.Level is not null)
            {
                return Loc.Instance["LevelSourceManual"];
            }

            var a = Entry.Analysis;
            return a?.LevelSource switch
            {
                LevelSource.Path => Loc.Instance["LevelSourcePath"],
                LevelSource.Text => Loc.Instance["LevelSourceText"],
                LevelSource.Vocabulary => Loc.Format("LevelSourceVocabulary", a.LevelConfidence.ToString("P0", CultureInfo.CurrentCulture)),
                _ => Loc.Instance["LevelSourceNone"],
            };
        }
    }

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

    public string KeywordsText => JoinOrDash(Entry?.Analysis?.Keywords ?? []);

    public string StatsText
    {
        get
        {
            if (Entry is null)
            {
                return "";
            }

            var parts = new List<string>();
            if (Entry.Analysis?.PageCount is { } pages)
            {
                parts.Add(Loc.Format("StatsPages", pages));
            }

            if (Entry.Analysis?.WordCount is > 0 and var words)
            {
                parts.Add(Loc.Format("StatsWords", words));
            }

            parts.Add(Size(Entry.Size));
            parts.Add(Entry.LastWriteUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
            return string.Join(" · ", parts);
        }
    }

    public string FolderText => Entry is null ? "" : (Entry.Folder.Length == 0 ? "/" : Entry.Folder);

    public string? Excerpt => Entry?.Analysis?.Excerpt;

    public bool HasExcerpt => !string.IsNullOrEmpty(Excerpt);

    public string? NoTextInfo
    {
        get
        {
            if (Entry is null || HasExcerpt)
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

    public string EvidenceText => string.Join("\n", Entry?.Analysis?.Evidence ?? []);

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
        OnPropertyChanged(string.Empty);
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
        OnPropertyChanged(nameof(LevelSourceText));
        OnPropertyChanged(nameof(TypesText));
        OnPropertyChanged(nameof(TypesAreManual));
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
