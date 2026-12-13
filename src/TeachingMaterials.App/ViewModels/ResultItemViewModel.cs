using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

/// <summary>A row of the result list.</summary>
public sealed class ResultItemViewModel(CatalogEntry entry) : ObservableObject
{
    public CatalogEntry Entry { get; } = entry;

    public string FileName => Entry.FileName;

    /// <summary>The document's title when it says more than the file name.</summary>
    public string? Title
    {
        get
        {
            var title = Entry.Analysis?.Title;
            var name = Path.GetFileNameWithoutExtension(Entry.FileName);
            return string.IsNullOrWhiteSpace(title) || Tokenizer.Fold(title).Replace('_', ' ') == Tokenizer.Fold(name).Replace('_', ' ') ? null : title;
        }
    }

    public bool HasTitle => Title is not null;

    public string LevelText => Entry.EffectiveLevel is null ? "?" : CefrLevels.Format(Entry.EffectiveLevel, Entry.EffectiveLevelMax);

    public IBrush LevelBrush => LevelColors.For(Entry.EffectiveLevel);

    /// <summary>Hand-set level: shown with a marker.</summary>
    public bool LevelIsManual => Entry.Edits.Level is not null;

    public string TypesText => string.Join(" · ", Entry.EffectiveTypes.Select(t => Labels.Of(t, Czech)));

    public string TopicsText => string.Join(" · ", (Entry.Analysis?.Topics ?? []).Select(Topics.ById).OfType<Topic>().Select(t => t.Label(Czech)));

    public string FolderText => Entry.Folder.Length == 0 ? "/" : Entry.Folder;

    public string KindText => Path.GetExtension(Entry.FileName).TrimStart('.').ToUpperInvariant();

    public string TagsText => string.Join(", ", Entry.Edits.Tags);

    public bool HasTags => Entry.Edits.Tags.Count > 0;

    public bool IsMissing => Entry.Status == EntryStatus.Missing;

    public bool IsError => Entry.Status == EntryStatus.Error;

    public double RowOpacity => IsMissing ? 0.5 : 1;

    public string? StatusText => Entry.Status switch
    {
        EntryStatus.Missing => Loc.Instance["StatusMissing"],
        EntryStatus.Error => Loc.Instance["StatusError"],
        _ => null,
    };

    private static bool Czech => Loc.Instance.Culture.TwoLetterISOLanguageName == "cs";

    /// <summary>After an edit or a language change.</summary>
    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
    }
}
