using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

/// <summary>A row of the result list.</summary>
public sealed partial class ResultItemViewModel(CatalogEntry entry, CatalogRelations? relations = null) : ObservableObject
{
    public CatalogEntry Entry { get; } = entry;

    /// <summary>Picked for the next lesson (in the basket).</summary>
    [ObservableProperty]
    public partial bool IsInBasket { get; set; }

    public bool IsFavorite => Entry.Edits.Favorite;

    /// <summary>Small notes after the chips: "+ answer key", "3 versions", "copy".</summary>
    public IReadOnlyList<string> Badges
    {
        get
        {
            var badges = new List<string>();
            if (relations?.AnswerKeyFor(Entry) is not null)
            {
                badges.Add(Loc.Instance["BadgeHasKey"]);
            }

            if (relations?.MaterialForKey(Entry) is not null || CatalogRelations.IsAnswerKey(Entry))
            {
                badges.Add(Loc.Instance["BadgeIsKey"]);
            }

            if (relations?.VersionsOf(Entry).Count is > 0 and var versions)
            {
                badges.Add(Loc.Format("BadgeVersions", versions + 1));
            }

            if (relations?.CopiesOf(Entry).Count is > 0 and var copies)
            {
                badges.Add(Loc.Format("BadgeCopies", copies));
            }

            if (Entry.Edits.Rating > 0)
            {
                badges.Add(new string('★', Entry.Edits.Rating));
            }

            return badges;
        }
    }

    public string BadgesText => string.Join("   ", Badges);

    public bool HasBadges => Badges.Count > 0;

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

    /// <summary>The main line of the row: the document's title, or the file name without its extension.</summary>
    public string DisplayName => Title ?? Path.GetFileNameWithoutExtension(Entry.FileName);

    /// <summary>Under the title: where the file is and what it is called.</summary>
    public string LocationText => Title is null ? FolderText : $"{FolderText}  ·  {Entry.FileName}";

    public IReadOnlyList<ChipViewModel> Chips => ChipViewModel.For(Entry, Czech, maxTopics: 3);

    public bool HasChips => Chips.Count > 0;

    /// <summary>A long range ("A2–B1") gets a smaller font in the badge.</summary>
    public double LevelFontSize => LevelText.Length > 2 ? 12 : 16;

    public string LevelText => Entry.EffectiveLevel is null ? "?" : CefrLevels.Format(Entry.EffectiveLevel, Entry.EffectiveLevelMax);

    public IBrush LevelBrush => LevelColors.For(Entry.EffectiveLevel);

    /// <summary>Tooltip of the badge: the level's name and where it comes from.</summary>
    public string LevelTip
    {
        get
        {
            if (Entry.EffectiveLevel is not { } level)
            {
                return Loc.Instance["LevelNameUnknown"];
            }

            var source = Entry.LevelOrigin == LevelOrigin.Manual ? "LevelSourceManual" : Entry.LevelOrigin == LevelOrigin.FolderRule ? "LevelSourceRule" : Entry.Analysis?.LevelSource switch
            {
                LevelSource.Path => "LevelSourcePath",
                LevelSource.Text => "LevelSourceText",
                _ => "LevelSourceEstimate",
            };
            return $"{Labels.LevelName(level, Czech)} — {Loc.Instance[source]}";
        }
    }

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
