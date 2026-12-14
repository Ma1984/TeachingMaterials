using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

/// <summary>What the detail panel needs from the main window: the catalog, the basket, showing and opening files.</summary>
public interface IDetailHost
{
    MaterialCatalog? CurrentCatalog { get; }

    CatalogRelations? Relations { get; }

    bool IsInBasket(CatalogEntry entry);

    void ToggleBasket(CatalogEntry entry);

    /// <summary>Selects <paramref name="entry"/> in the list (clearing the filters when it is not shown).</summary>
    void Reveal(CatalogEntry entry);

    void OpenEntry(CatalogEntry entry);

    void SetFolderRule(string folder, CefrLevel level, CefrLevel? levelMax);

    void RemoveFolderRule(string folder);

    void DeclineFolderRule(string folder);
}

/// <summary>A material shown in the detail panel next to the selected one: its key, a version, a similar material.</summary>
public sealed partial class RelatedItemViewModel(CatalogEntry entry, string info, IDetailHost host)
{
    public CatalogEntry Entry { get; } = entry;

    public string Name => Entry.Analysis?.Title is { Length: > 0 } title && title.Length < 80 ? title : Path.GetFileNameWithoutExtension(Entry.FileName);

    public string Info { get; } = info;

    public string LevelText => Entry.EffectiveLevel is null ? "?" : CefrLevels.Format(Entry.EffectiveLevel, Entry.EffectiveLevelMax);

    public IBrush LevelBrush => LevelColors.For(Entry.EffectiveLevel);

    public string ToolTip => Entry.RelativePath;

    [RelayCommand]
    private void Reveal()
    {
        host.Reveal(Entry);
    }

    [RelayCommand]
    private void Open()
    {
        host.OpenEntry(Entry);
    }
}

/// <summary>One of the five rating stars.</summary>
public sealed partial class StarViewModel(int value, Action<int> set) : ObservableObject
{
    public int Value { get; } = value;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [RelayCommand]
    private void Set()
    {
        set(Value);
    }
}

public sealed partial class DetailViewModel
{
    public IDetailHost? Host { get; set; }

    public ObservableCollection<StarViewModel> Stars { get; private set; } = [];

    public ObservableCollection<RelatedItemViewModel> Related { get; } = [];

    public ObservableCollection<RelatedItemViewModel> Similar { get; } = [];

    public bool HasRelated => Related.Count > 0;

    public bool HasSimilar => Similar.Count > 0;

    public bool HasNoSimilar => Entry is not null && Similar.Count == 0;

    // ---- Favourite, rating, basket ----------------------------------------------------------------------------

    public bool IsFavorite
    {
        get => Entry?.Edits.Favorite == true;
        set
        {
            if (Entry is null || Entry.Edits.Favorite == value)
            {
                return;
            }

            Entry.Edits.Favorite = value;
            OnPropertyChanged();
            _edited(Entry);
        }
    }

    public string FavoriteTip => Loc.Instance[IsFavorite ? "FavoriteRemove" : "FavoriteAdd"];

    [RelayCommand]
    private void ToggleFavorite()
    {
        IsFavorite = !IsFavorite;
        OnPropertyChanged(nameof(FavoriteTip));
    }

    public bool IsInBasket => Entry is not null && Host?.IsInBasket(Entry) == true;

    public string BasketButtonText => Loc.Instance[IsInBasket ? "BasketRemoveOne" : "BasketAdd"];

    [RelayCommand]
    private void ToggleBasket()
    {
        if (Entry is not null && Host is not null)
        {
            Host.ToggleBasket(Entry);
            RefreshBasketState();
        }
    }

    internal void RefreshBasketState()
    {
        OnPropertyChanged(nameof(IsInBasket));
        OnPropertyChanged(nameof(BasketButtonText));
    }

    private void SetRating(int value)
    {
        if (Entry is null || IsReadOnly)
        {
            return;
        }

        // Clicking the current rating again clears it.
        Entry.Edits.Rating = Entry.Edits.Rating == value ? 0 : value;
        UpdateStars();
        _edited(Entry);
    }

    private void UpdateStars()
    {
        if (Stars.Count == 0)
        {
            Stars = [.. Enumerable.Range(1, 5).Select(i => new StarViewModel(i, SetRating))];
            OnPropertyChanged(nameof(Stars));
        }

        foreach (var star in Stars)
        {
            star.IsOn = star.Value <= (Entry?.Edits.Rating ?? 0);
        }
    }

    // ---- Exercises --------------------------------------------------------------------------------------------

    public IReadOnlyList<ChipViewModel> ExerciseChips => [.. (Entry?.Analysis?.Exercises ?? []).Select(ExerciseFormats.ById).OfType<ExerciseFormat>().Select(f => ChipViewModel.ForExercise(f, Czech))];

    public bool HasExercises => ExerciseChips.Count > 0;

    public string? ExamPartText => Entry?.Analysis?.ExamPart;

    public bool HasExamPart => !string.IsNullOrEmpty(ExamPartText);

    // ---- Folder rules -----------------------------------------------------------------------------------------

    /// <summary>The level comes from a folder rule: it can be removed.</summary>
    public bool HasRule => Entry?.LevelOrigin == LevelOrigin.FolderRule;

    public string RuleText => Entry?.RuleFolder is { } folder ? Loc.Format("RuleActive", FolderName(folder)) : "";

    [RelayCommand]
    private void RemoveRule()
    {
        if (Entry?.RuleFolder is { } folder)
        {
            Host?.RemoveFolderRule(folder);
        }
    }

    /// <summary>A level set by hand that could be set for the whole folder.</summary>
    public bool CanApplyToFolder => Entry?.Edits.Level is not null && Host?.CurrentCatalog is { } catalog
                                    && !catalog.FolderRules.Any(r => string.Equals(r.Folder, Entry.Folder, StringComparison.OrdinalIgnoreCase));

    public string ApplyToFolderText
    {
        get
        {
            if (Entry is null || Host?.CurrentCatalog is not { } catalog)
            {
                return "";
            }

            return Loc.Format("RuleApply", LevelText, FolderName(Entry.Folder), FolderRules.CountIn(catalog, Entry.Folder));
        }
    }

    [RelayCommand]
    private void ApplyToFolder()
    {
        if (Entry?.Edits.Level is { } level)
        {
            Host?.SetFolderRule(Entry.Folder, level, Entry.Edits.LevelMax);
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion), nameof(SuggestionText))]
    public partial RuleSuggestion? Suggestion { get; set; }

    public bool HasSuggestion => Suggestion is not null;

    public string SuggestionText => Suggestion is { } s
        ? Loc.Format("RuleSuggestion", s.Corrected, FolderName(s.Folder), CefrLevels.Format(s.Level, s.LevelMax), s.WouldChange)
        : "";

    [RelayCommand]
    private void AcceptSuggestion()
    {
        if (Suggestion is { } s)
        {
            Suggestion = null;
            Host?.SetFolderRule(s.Folder, s.Level, s.LevelMax);
        }
    }

    [RelayCommand]
    private void DeclineSuggestion()
    {
        if (Suggestion is { } s)
        {
            Suggestion = null;
            Host?.DeclineFolderRule(s.Folder);
        }
    }

    private void UpdateSuggestion()
    {
        Suggestion = Entry is not null && Host?.CurrentCatalog is { } catalog ? FolderRules.Suggest(catalog, Entry) : null;
        OnPropertyChanged(nameof(CanApplyToFolder));
        OnPropertyChanged(nameof(ApplyToFolderText));
    }

    private static string FolderName(string folder)
    {
        return folder.Length == 0 ? "/" : folder;
    }

    // ---- Related and similar ----------------------------------------------------------------------------------

    private void LoadRelated()
    {
        Related.Clear();
        Similar.Clear();
        UpdateStars();
        if (Entry is null || Host is null || Host.CurrentCatalog is not { } catalog || Host.Relations is not { } relations)
        {
            return;
        }

        if (relations.AnswerKeyFor(Entry) is { } key)
        {
            Related.Add(new RelatedItemViewModel(key, Loc.Instance["RelatedKey"], Host));
        }

        if (relations.MaterialForKey(Entry) is { } material)
        {
            Related.Add(new RelatedItemViewModel(material, Loc.Instance["RelatedMaterial"], Host));
        }

        foreach (var version in relations.VersionsOf(Entry))
        {
            Related.Add(new RelatedItemViewModel(version, Loc.Format("RelatedVersion", VersionInfo(version)), Host));
        }

        foreach (var copy in relations.CopiesOf(Entry))
        {
            Related.Add(new RelatedItemViewModel(copy, Loc.Format("RelatedCopy", FolderName(copy.Folder)), Host));
        }

        var czech = Czech;
        foreach (var similar in relations.Similar(catalog, Entry))
        {
            var topics = similar.SharedTopics.Select(Topics.ById).OfType<Topic>().Select(t => t.Label(czech)).ToList();
            var types = string.Join(", ", similar.Entry.EffectiveTypes.Take(2).Select(t => Labels.Of(t, czech)));
            var info = string.Join(" · ", new[] { types, string.Join(", ", topics) }.Where(x => x.Length > 0));
            Similar.Add(new RelatedItemViewModel(similar.Entry, info, Host));
        }
    }

    private static string VersionInfo(CatalogEntry version)
    {
        var format = Path.GetExtension(version.FileName).TrimStart('.').ToUpperInvariant();
        var date = version.LastWriteUtc.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture);
        return $"{format}, {date}";
    }
}
