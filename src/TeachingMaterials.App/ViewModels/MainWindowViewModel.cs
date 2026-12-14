using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Services;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;
using TeachingMaterials.Core.Platform;
using TeachingMaterials.Core.Search;
using TeachingMaterials.Core.Settings;

namespace TeachingMaterials.App.ViewModels;

/// <summary>A choice of the sort combo box.</summary>
public sealed class SortChoice(SortOrder order, string labelKey) : LocalizedOption(labelKey)
{
    public SortOrder Order { get; } = order;
}

/// <summary>
/// The main window: one catalog (the chosen folder), the search box, the filters on the left, the results in the
/// middle and the selected document on the right.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDetailHost
{
    private readonly IUiServices? _ui;
    private readonly SettingsStore _settingsStore;
    private readonly CatalogStore _catalogStore;
    private readonly IAppearance _appearance;
    private readonly SearchEngine _engine = new();
    private readonly DispatcherTimer _searchDelay;
    private readonly DispatcherTimer _saveDelay;
    private readonly DispatcherTimer _autoCheckDelay;
    private readonly DispatcherTimer _autoCheckTimer;
    private readonly HashSet<string> _editedDuringScan = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CatalogEntry> _byId = new(StringComparer.Ordinal);
    private FileSystemWatcher? _watcher;
    private bool _autoCheckEnabled;
    private string? _pendingSelectId;
    private MaterialCatalog? _catalog;
    private int _searchVersion;
    private bool _applyingSavedSearch;
    private bool _dirty;

    public MainWindowViewModel(IUiServices? ui = null, SettingsStore? settingsStore = null, CatalogStore? catalogStore = null, IAppearance? appearance = null)
    {
        _ui = ui;
        _settingsStore = settingsStore ?? new SettingsStore();
        _catalogStore = catalogStore ?? new CatalogStore();
        _appearance = appearance ?? new AppearanceService();
        Settings = _settingsStore.Load();
        _appearance.ApplyLanguage(Settings.Language);
        _appearance.ApplyTheme(Settings.Theme);

        Detail = new DetailViewModel(OnEntryEdited, Settings.CollapsedSections, SaveSettings) { Host = this };
        _autoCheckDelay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _autoCheckDelay.Tick += (_, _) =>
        {
            _autoCheckDelay.Stop();
            _ = AutoCheckAsync();
        };
        _autoCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _autoCheckTimer.Tick += (_, _) => _ = AutoCheckAsync();
        _searchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Refresh();
        };
        _saveDelay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _saveDelay.Tick += (_, _) =>
        {
            _saveDelay.Stop();
            SaveNow();
        };

        var czech = () => Loc.Instance.Culture.TwoLetterISOLanguageName == "cs";
        LevelFacet = new FacetGroupViewModel("FilterLevel", k => k is CefrLevel l ? l.ToString() : Loc.Instance["LevelUnknown"],
            k => k is CefrLevel l ? ((int)l).ToString(System.Globalization.CultureInfo.InvariantCulture) : "9", k => LevelColors.For(k as CefrLevel?));
        TypeFacet = new FacetGroupViewModel("FilterType", k => Labels.Of((MaterialType)k!, czech()), k => ((int)(MaterialType)k!).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
        GrammarFacet = new FacetGroupViewModel("FilterGrammar", k => Topics.ById((string)k!)?.Label(czech()) ?? (string)k!, TopicSortKey, showFilter: true, expanded: false);
        TopicFacet = new FacetGroupViewModel("FilterTopic", k => Topics.ById((string)k!)?.Label(czech()) ?? (string)k!, TopicSortKey, showFilter: true);
        LanguageFacet = new FacetGroupViewModel("FilterLanguage", k => (string)k! == SearchFilter.Unknown ? Loc.Instance["LanguageUnknown"] : Labels.Language((string)k!, czech()),
            k => (string)k! == "en" ? "0" : "1" + k, expanded: false);
        KindFacet = new FacetGroupViewModel("FilterFormat", k => Labels.Of((FileKind)k!, czech()), k => ((int)(FileKind)k!).ToString("00", System.Globalization.CultureInfo.InvariantCulture), expanded: false);
        FolderFacet = new FacetGroupViewModel("FilterFolder", k => (string)k! == "" ? Loc.Instance["FolderRootFiles"] : (string)k!,
            k => Tokenizer.Fold((string)k!), showFilter: true, singleChoice: true, expanded: false);
        ExerciseFacet = new FacetGroupViewModel("FilterExercises", k => ExerciseFormats.ById((string)k!)?.Label(czech()) ?? (string)k!,
            k => Tokenizer.Fold(ExerciseFormats.ById((string)k!)?.Label(czech()) ?? (string)k!), expanded: false);
        CleanupFacet = new FacetGroupViewModel("FilterCleanup", k => Loc.Instance[(CleanupFilter)k! == CleanupFilter.Copies ? "CleanupCopies" : "CleanupVersions"],
            k => ((int)(CleanupFilter)k!).ToString(System.Globalization.CultureInfo.InvariantCulture), singleChoice: true, expanded: false);
        TagFacet = new FacetGroupViewModel("FilterTags", k => (string)k!, k => Tokenizer.Fold((string)k!), expanded: true);
        StatusFacet = new FacetGroupViewModel("FilterStatus", k => (EntryStatus)k! switch
        {
            EntryStatus.Missing => Loc.Instance["StatusMissing"],
            EntryStatus.Error => Loc.Instance["StatusError"],
            _ => Loc.Instance["StatusOk"],
        }, k => ((int)(EntryStatus)k!).ToString(System.Globalization.CultureInfo.InvariantCulture), expanded: false);
        foreach (var group in FacetGroups)
        {
            group.Changed += (_, _) => Refresh();
        }

        SortChoices = [new SortChoice(SortOrder.Relevance, "SortRelevance"), new SortChoice(SortOrder.Rating, "SortRating"), new SortChoice(SortOrder.Name, "SortName"), new SortChoice(SortOrder.Level, "SortLevel"),
            new SortChoice(SortOrder.Modified, "SortModified"), new SortChoice(SortOrder.Folder, "SortFolder")];
        SelectedSort = SortChoices[0];
        SavedSearches = [.. Settings.SavedSearches];
        Loc.Instance.CultureChanged += (_, _) =>
        {
            foreach (var row in Results)
            {
                row.Refresh();
            }

            UpdateTexts();
        };
        UpdateTexts();
    }

    public AppSettings Settings { get; }

    public DetailViewModel Detail { get; }

    public FacetGroupViewModel LevelFacet { get; }

    public FacetGroupViewModel TypeFacet { get; }

    public FacetGroupViewModel GrammarFacet { get; }

    public FacetGroupViewModel TopicFacet { get; }

    public FacetGroupViewModel LanguageFacet { get; }

    public FacetGroupViewModel KindFacet { get; }

    public FacetGroupViewModel FolderFacet { get; }

    public FacetGroupViewModel TagFacet { get; }

    public FacetGroupViewModel StatusFacet { get; }

    public FacetGroupViewModel ExerciseFacet { get; }

    /// <summary>Tidying up: files with exact copies, files with several versions.</summary>
    public FacetGroupViewModel CleanupFacet { get; }

    /// <summary>The groups below the level chips, in panel order.</summary>
    public IReadOnlyList<FacetGroupViewModel> OtherFacets => [TypeFacet, TopicFacet, GrammarFacet, ExerciseFacet, TagFacet, LanguageFacet, KindFacet, FolderFacet, StatusFacet, CleanupFacet];

    /// <summary>The materials picked for the next lesson.</summary>
    public ObservableCollection<BasketItemViewModel> Basket { get; } = [];

    public ObservableCollection<LessonSet> LessonSets { get; } = [];

    public bool HasBasket => Basket.Count > 0;

    public bool HasLessonSets => LessonSets.Count > 0;

    public string BasketButtonText => Basket.Count == 0 ? Loc.Instance["BasketButtonEmpty"] : Loc.Format("BasketButton", Basket.Count);

    [ObservableProperty]
    public partial string NewSetName { get; set; } = "";

    [ObservableProperty]
    public partial string BasketMessage { get; set; } = "";

    /// <summary>Only favourites.</summary>
    [ObservableProperty]
    public partial bool FavoritesOnly { get; set; }

    [ObservableProperty]
    public partial int FavoriteCount { get; set; }

    [ObservableProperty]
    public partial bool HasNoResults { get; set; }

    public CatalogRelations? Relations { get; private set; }

    MaterialCatalog? IDetailHost.CurrentCatalog => _catalog;

    private IEnumerable<FacetGroupViewModel> FacetGroups => [LevelFacet, .. OtherFacets];

    public ObservableCollection<ResultItemViewModel> Results { get; } = [];

    public IReadOnlyList<SortChoice> SortChoices { get; }

    public ObservableCollection<SavedSearch> SavedSearches { get; }

    internal MaterialCatalog? Catalog => _catalog;

    [ObservableProperty]
    public partial SortChoice SelectedSort { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial ResultItemViewModel? SelectedResult { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    public partial bool HasCatalog { get; set; }

    public bool ShowWelcome => !HasCatalog;

    [ObservableProperty]
    public partial string RootDisplay { get; set; } = "";

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial double ScanProgressValue { get; set; }

    [ObservableProperty]
    public partial bool ScanProgressIndeterminate { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial string ResultSummary { get; set; } = "";

    [ObservableProperty]
    public partial bool HasFilters { get; set; }

    [ObservableProperty]
    public partial int MissingCount { get; set; }

    [ObservableProperty]
    public partial string NewSavedSearchName { get; set; } = "";

    /// <summary>Called once the window is shown: opens the last folder and checks it against the disk.</summary>
    public async Task StartAsync()
    {
        if (!string.IsNullOrWhiteSpace(Settings.CatalogRoot))
        {
            await OpenRootAsync(Settings.CatalogRoot).ConfigureAwait(true);
        }
    }

    /// <summary>Makes <paramref name="root"/> the current folder: loads its saved catalog (or starts one) and checks it.</summary>
    public async Task OpenRootAsync(string root)
    {
        SaveNow();
        var normalized = AppPaths.NormalizeRoot(root);
        _catalog = _catalogStore.Load(normalized) ?? new MaterialCatalog { RootPath = normalized, CreatedUtc = DateTime.UtcNow };
        Settings.CatalogRoot = normalized;
        Settings.RecentRoots.RemoveAll(r => AppPaths.PathComparer.Equals(r, normalized));
        Settings.RecentRoots.Insert(0, normalized);
        if (Settings.RecentRoots.Count > 8)
        {
            Settings.RecentRoots.RemoveRange(8, Settings.RecentRoots.Count - 8);
        }

        SaveSettings();
        FolderRules.Apply(_catalog);
        CatalogChanged();
        HasCatalog = true;
        RootDisplay = normalized;
        FavoritesOnly = false;
        RestartWatcher();
        foreach (var group in FacetGroups)
        {
            group.Clear();
        }

        SearchText = "";
        Refresh();
        await CheckAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (_ui is null || IsScanning)
        {
            return;
        }

        var folder = await _ui.PickFolderAsync(Settings.CatalogRoot).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            await OpenRootAsync(folder).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Compares the catalog with the folder (in the background, on a copy, so searching goes on) and saves the new
    /// catalog when anything changed.
    /// </summary>
    [RelayCommand]
    public Task CheckAsync()
    {
        return CheckAsync(quiet: false);
    }

    /// <summary>The check; a quiet one (automatic) reports only when something changed.</summary>
    public async Task CheckAsync(bool quiet)
    {
        if (_catalog is null || IsScanning)
        {
            return;
        }

        SaveNow();
        IsScanning = true;
        _editedDuringScan.Clear();
        ScanProgressIndeterminate = true;
        if (!quiet)
        {
            StatusText = Loc.Instance["ScanListing"];
        }

        var work = CatalogStore.Clone(_catalog);
        var isNew = _catalog.SavedUtc is null;
        var progress = new Progress<ScanProgress>(p =>
        {
            if (p.Phase == ScanPhase.Analyzing && p.Total > 0)
            {
                ScanProgressIndeterminate = false;
                ScanProgressValue = 100.0 * p.Done / p.Total;
                StatusText = Loc.Format(quiet ? "ScanAnalyzingAuto" : "ScanAnalyzing", p.Done + 1, p.Total, p.CurrentFile);
            }
        });
        try
        {
            var options = new ScanOptions { IncludeMedia = Settings.IncludeMedia };
            var result = await Task.Run(() => CatalogScanner.ScanAsync(work, options, progress)).ConfigureAwait(true);
            MergeChangesMadeDuringScan(_catalog, work);
            _catalog = work;
            CatalogChanged();
            if (result.RootUnavailable)
            {
                StatusText = Loc.Format("ScanRootUnavailable", work.RootPath);
            }
            else
            {
                if (result.AnythingChanged || isNew)
                {
                    _catalogStore.Save(work);
                }

                if (!quiet || result.AnythingChanged)
                {
                    StatusText = quiet ? Loc.Format("AutoChecked", Summary(result)) : Summary(result);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = Loc.Format("ScanFailed", ex.Message);
        }
        finally
        {
            IsScanning = false;
            ScanProgressValue = 0;
            ScanProgressIndeterminate = false;
        }

        Refresh();
    }

    private static string Summary(ScanResult r)
    {
        if (!r.AnythingChanged)
        {
            return Loc.Format("ScanNoChanges", r.Total);
        }

        var parts = new List<string>();
        void Add(int n, string key)
        {
            if (n > 0)
            {
                parts.Add(Loc.Format(key, n));
            }
        }

        Add(r.Added, "ScanAdded");
        Add(r.Changed, "ScanChanged");
        Add(r.Moved, "ScanMoved");
        Add(r.Missing, "ScanMissing");
        Add(r.Restored, "ScanRestored");
        Add(r.Reanalyzed, "ScanReanalyzed");
        Add(r.Errors, "ScanErrors");
        return Loc.Format("ScanDone", r.Total, string.Join(", ", parts));
    }

    // ---- Search -----------------------------------------------------------------------------------------------

    partial void OnSearchTextChanged(string value)
    {
        if (_applyingSavedSearch)
        {
            return;
        }

        _searchDelay.Stop();
        _searchDelay.Start();
    }

    partial void OnSelectedSortChanged(SortChoice value)
    {
        Refresh();
    }

    partial void OnSelectedResultChanged(ResultItemViewModel? value)
    {
        Detail.Load(value?.Entry, value is null || _catalog is null ? null : _catalog.FullPath(value.Entry));
    }

    internal SearchFilter CurrentFilter()
    {
        var filter = new SearchFilter { Text = SearchText ?? "" };
        foreach (var key in LevelFacet.CheckedKeys)
        {
            if (key is CefrLevel level)
            {
                filter.Levels.Add(level);
            }
            else
            {
                filter.UnknownLevel = true;
            }
        }

        filter.Types.UnionWith(TypeFacet.CheckedKeys.Cast<MaterialType>());
        filter.Topics.UnionWith(TopicFacet.CheckedKeys.Cast<string>());
        filter.Topics.UnionWith(GrammarFacet.CheckedKeys.Cast<string>());
        filter.Languages.UnionWith(LanguageFacet.CheckedKeys.Cast<string>());
        filter.Kinds.UnionWith(KindFacet.CheckedKeys.Cast<FileKind>());
        filter.Tags.UnionWith(TagFacet.CheckedKeys.Cast<string>());
        filter.Statuses.UnionWith(StatusFacet.CheckedKeys.Cast<EntryStatus>());
        filter.Folder = FolderFacet.CheckedKeys.Cast<string>().FirstOrDefault();
        filter.Exercises.UnionWith(ExerciseFacet.CheckedKeys.Cast<string>());
        filter.Cleanup = CleanupFacet.CheckedKeys.Cast<CleanupFilter>().FirstOrDefault();
        filter.FavoritesOnly = FavoritesOnly;
        return filter;
    }

    /// <summary>Runs the search in the background and shows the results (a newer search wins over an older one).</summary>
    public void Refresh()
    {
        _searchDelay.Stop();
        HasFilters = FacetGroups.Any(g => g.HasSelection) || !string.IsNullOrWhiteSpace(SearchText) || FavoritesOnly;
        if (_catalog is null)
        {
            Results.Clear();
            return;
        }

        var catalog = _catalog;
        var filter = CurrentFilter();
        var sort = SelectedSort.Order;
        var version = ++_searchVersion;
        var relations = Relations;
        var task = Task.Run(() => _engine.Search(catalog, filter, sort, relations));
        _ = task.ContinueWith(t =>
        {
            if (version != _searchVersion || t.IsFaulted)
            {
                if (t.Exception is { } ex)
                {
                    Debug.WriteLine(ex);
                }

                return;
            }

            Show(catalog, t.Result);
        }, TaskScheduler.FromCurrentSynchronizationContext());
        LastSearch = task;
    }

    /// <summary>The last search started, for tests.</summary>
    internal Task<SearchResult>? LastSearch { get; private set; }

    private void Show(MaterialCatalog catalog, SearchResult result)
    {
        var selectedPath = SelectedResult?.Entry.RelativePath;
        Results.Clear();
        var basket = new HashSet<string>(catalog.Basket, StringComparer.Ordinal);
        foreach (var hit in result.Hits)
        {
            Results.Add(new ResultItemViewModel(hit.Entry, Relations) { IsInBasket = basket.Contains(hit.Entry.Id) });
        }

        ExerciseFacet.Update(result.Exercises.Select(v => ((object?)v.Value, v.Count)));
        CleanupFacet.Update(new (object?, int)[] { (CleanupFilter.Copies, Relations?.FilesWithCopies ?? 0), (CleanupFilter.Versions, Relations?.FilesWithVersions ?? 0) }.Where(v => v.Item2 > 0));
        FavoriteCount = result.Favorites;
        HasNoResults = result.Hits.Count == 0 && catalog.Entries.Count > 0;

        LevelFacet.Update(result.Levels.Select(v => ((object?)v.Value, v.Count)));
        TypeFacet.Update(result.Types.Select(v => ((object?)v.Value, v.Count)));
        var topicCounts = result.Topics.Select(v => (Topic: Topics.ById(v.Value), v.Value, v.Count)).Where(t => t.Topic is not null).ToList();
        GrammarFacet.Update(topicCounts.Where(t => t.Topic!.Category == TopicCategory.Grammar).Select(t => ((object?)t.Value, t.Count)));
        TopicFacet.Update(topicCounts.Where(t => t.Topic!.Category != TopicCategory.Grammar).Select(t => ((object?)t.Value, t.Count)));
        LanguageFacet.Update(result.Languages.Select(v => ((object?)v.Value, v.Count)));
        KindFacet.Update(result.Kinds.Select(v => ((object?)v.Value, v.Count)));
        FolderFacet.Update(result.Folders.Select(v => ((object?)v.Value, v.Count)));
        TagFacet.Update(result.Tags.Select(v => ((object?)v.Value, v.Count)));
        StatusFacet.Update(result.Statuses.Select(v => ((object?)v.Value, v.Count)));

        var pending = _pendingSelectId;
        _pendingSelectId = null;
        SelectedResult = (pending is null ? null : Results.FirstOrDefault(r => r.Entry.Id == pending))
                         ?? Results.FirstOrDefault(r => r.Entry.RelativePath == selectedPath) ?? Results.FirstOrDefault();
        MissingCount = catalog.Entries.Count(e => e.Status == EntryStatus.Missing);
        _lastShown = (result.Hits.Count, catalog.Entries.Count);
        UpdateTexts();
    }

    private (int Shown, int Total) _lastShown;

    private void UpdateTexts()
    {
        ResultSummary = _catalog is null ? "" : Loc.Format("ResultSummary", _lastShown.Shown, _lastShown.Total);
        if (!IsScanning && string.IsNullOrEmpty(StatusText) && _catalog?.CheckedUtc is { } checkedUtc)
        {
            StatusText = Loc.Format("LastChecked", checkedUtc.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture));
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        foreach (var group in FacetGroups)
        {
            group.Clear();
        }

        _applyingSavedSearch = true;
        SearchText = "";
        FavoritesOnly = false;
        _applyingSavedSearch = false;
        Refresh();
    }

    partial void OnFavoritesOnlyChanged(bool value)
    {
        if (!_applyingSavedSearch)
        {
            Refresh();
        }
    }

    /// <summary>Shows only the documents of the selected document's folder (and below).</summary>
    [RelayCommand]
    private void FilterBySelectedFolder()
    {
        if (SelectedResult is null)
        {
            return;
        }

        _applyingSavedSearch = true;
        SearchText = $"folder:\"{SelectedResult.Entry.Folder}\"";
        _applyingSavedSearch = false;
        Refresh();
    }

    // ---- Files ------------------------------------------------------------------------------------------------

    [RelayCommand]
    private void OpenSelected()
    {
        if (SelectedResult is null || _catalog is null)
        {
            return;
        }

        if (SelectedResult.Entry.Url is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            Report(SystemOpener.OpenUrl(uri));
            return;
        }

        Report(SystemOpener.Open(_catalog.FullPath(SelectedResult.Entry)));
    }

    [RelayCommand]
    private void ShowSelectedInFolder()
    {
        if (SelectedResult is not null && _catalog is not null)
        {
            Report(SystemOpener.ShowInFolder(_catalog.FullPath(SelectedResult.Entry)));
        }
    }

    private void Report(string? error)
    {
        if (error is not null)
        {
            StatusText = Loc.Format("OpenFailed", error);
        }
    }

    /// <summary>Drops the files that are gone from the catalog (with their edits).</summary>
    [RelayCommand]
    private void RemoveMissing()
    {
        if (_catalog is null || IsScanning)
        {
            return;
        }

        var removed = _catalog.Entries.RemoveAll(e => e.Status == EntryStatus.Missing);
        if (removed > 0)
        {
            CatalogChanged();
            _catalogStore.Save(_catalog);
            StatusText = Loc.Format("RemovedMissing", removed);
        }

        Refresh();
    }

    /// <summary>Re-runs the analysis on the stored texts (after an update of the app), without reading the files.</summary>
    public void ReanalyzeAll()
    {
        if (_catalog is null || IsScanning)
        {
            return;
        }

        CatalogScanner.ReanalyzeAll(_catalog);
        CatalogChanged();
        _catalogStore.Save(_catalog);
        StatusText = Loc.Format("Reanalyzed", _catalog.Entries.Count);
        Refresh();
    }

    // ---- Edits and saving -------------------------------------------------------------------------------------

    private void OnEntryEdited(CatalogEntry entry)
    {
        if (IsScanning)
        {
            _editedDuringScan.Add(entry.Id);
        }

        _dirty = true;
        _saveDelay.Stop();
        _saveDelay.Start();
        Results.FirstOrDefault(r => r.Entry == entry)?.Refresh();
    }

    /// <summary>Saves pending edits now (also when the app closes).</summary>
    public void SaveNow()
    {
        _saveDelay.Stop();
        if (_dirty && _catalog is not null)
        {
            _dirty = false;
            try
            {
                _catalogStore.Save(_catalog);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusText = Loc.Format("SaveFailed", ex.Message);
            }
        }
    }

    internal void SaveSettings()
    {
        try
        {
            _settingsStore.Save(Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = Loc.Format("SaveFailed", ex.Message);
        }
    }

    // ---- Saved searches ---------------------------------------------------------------------------------------

    [RelayCommand]
    private void SaveSearch()
    {
        var name = NewSavedSearchName.Trim();
        if (name.Length == 0)
        {
            return;
        }

        var filter = CurrentFilter();
        var saved = new SavedSearch
        {
            Name = name,
            Text = filter.Text,
            Levels = [.. filter.Levels.Select(l => l.ToString())],
            UnknownLevel = filter.UnknownLevel,
            Types = [.. filter.Types.Select(t => t.ToString())],
            Topics = [.. filter.Topics],
            Languages = [.. filter.Languages],
            Kinds = [.. filter.Kinds.Select(k => k.ToString())],
            Tags = [.. filter.Tags],
            Exercises = [.. filter.Exercises],
            FavoritesOnly = filter.FavoritesOnly,
        };
        var existing = SavedSearches.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SavedSearches.Remove(existing);
        }

        SavedSearches.Insert(0, saved);
        Settings.SavedSearches = [.. SavedSearches];
        SaveSettings();
        NewSavedSearchName = "";
    }

    [RelayCommand]
    private void ApplySavedSearch(SavedSearch? saved)
    {
        if (saved is null)
        {
            return;
        }

        _applyingSavedSearch = true;
        SearchText = saved.Text;
        _applyingSavedSearch = false;
        var levels = saved.Levels.Select(l => CefrLevels.TryParse(l, out var level) ? (object?)level : null).Where(l => l is not null).ToList();
        if (saved.UnknownLevel)
        {
            levels.Add(null);
        }

        LevelFacet.SetChecked(levels);
        TypeFacet.SetChecked(saved.Types.Select(t => Enum.TryParse<MaterialType>(t, out var type) ? (object?)type : null).Where(t => t is not null));
        var topics = saved.Topics.Select(Topics.ById).OfType<Topic>().ToList();
        GrammarFacet.SetChecked(topics.Where(t => t.Category == TopicCategory.Grammar).Select(t => (object?)t.Id));
        TopicFacet.SetChecked(topics.Where(t => t.Category != TopicCategory.Grammar).Select(t => (object?)t.Id));
        LanguageFacet.SetChecked(saved.Languages.Select(l => (object?)l));
        KindFacet.SetChecked(saved.Kinds.Select(k => Enum.TryParse<FileKind>(k, out var kind) ? (object?)kind : null).Where(k => k is not null));
        TagFacet.SetChecked(saved.Tags.Select(t => (object?)t));
        ExerciseFacet.SetChecked(saved.Exercises.Select(t => (object?)t));
        FolderFacet.SetChecked([]);
        StatusFacet.SetChecked([]);
        CleanupFacet.SetChecked([]);
        _applyingSavedSearch = true;
        FavoritesOnly = saved.FavoritesOnly;
        _applyingSavedSearch = false;
        Refresh();
    }

    [RelayCommand]
    private void DeleteSavedSearch(SavedSearch? saved)
    {
        if (saved is not null && SavedSearches.Remove(saved))
        {
            Settings.SavedSearches = [.. SavedSearches];
            SaveSettings();
        }
    }

    // ---- Settings ---------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        if (_ui is not null)
        {
            await _ui.ShowSettingsAsync().ConfigureAwait(true);
        }
    }

    internal void ApplyAppearance()
    {
        _appearance.ApplyLanguage(Settings.Language);
        _appearance.ApplyTheme(Settings.Theme);
        SaveSettings();
    }

    internal string? CatalogFilePath => _catalog is null ? null : _catalogStore.PathFor(_catalog.RootPath);

    private static string TopicSortKey(object? key)
    {
        var topic = Topics.ById((string)key!);
        return topic is null ? "~" : $"{(int)topic.Category}{Tokenizer.Fold(topic.Label(Loc.Instance.Culture.TwoLetterISOLanguageName == "cs"))}";
    }

    // ---- Relations, detail host ---------------------------------------------------------------------------------

    /// <summary>After the catalog or its files changed: relations, the id index and the basket.</summary>
    private void CatalogChanged()
    {
        if (_catalog is null)
        {
            return;
        }

        Relations = CatalogRelations.Build(_catalog);
        _byId.Clear();
        foreach (var entry in _catalog.Entries)
        {
            _byId[entry.Id] = entry;
        }

        _catalog.Basket.RemoveAll(id => !_byId.ContainsKey(id));
        LoadBasket();
        LessonSets.Clear();
        foreach (var set in _catalog.LessonSets.OrderByDescending(s => s.CreatedUtc))
        {
            LessonSets.Add(set);
        }

        OnPropertyChanged(nameof(HasLessonSets));
    }

    public bool IsInBasket(CatalogEntry entry)
    {
        return _catalog?.Basket.Contains(entry.Id) == true;
    }

    public void ToggleBasket(CatalogEntry entry)
    {
        if (_catalog is null)
        {
            return;
        }

        if (!_catalog.Basket.Remove(entry.Id))
        {
            _catalog.Basket.Add(entry.Id);
        }

        BasketChanged();
    }

    public void Reveal(CatalogEntry entry)
    {
        if (Results.FirstOrDefault(r => ReferenceEquals(r.Entry, entry)) is { } row)
        {
            SelectedResult = row;
            return;
        }

        // Not among the results: show everything, then select it.
        _pendingSelectId = entry.Id;
        foreach (var group in FacetGroups)
        {
            group.Clear();
        }

        _applyingSavedSearch = true;
        SearchText = "";
        FavoritesOnly = false;
        _applyingSavedSearch = false;
        Refresh();
    }

    public void OpenEntry(CatalogEntry entry)
    {
        if (_catalog is null)
        {
            return;
        }

        if (entry.Url is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            Report(SystemOpener.OpenUrl(uri));
            return;
        }

        Report(SystemOpener.Open(_catalog.FullPath(entry)));
    }

    public void SetFolderRule(string folder, CefrLevel level, CefrLevel? levelMax)
    {
        if (_catalog is null)
        {
            return;
        }

        FolderRules.Set(_catalog, folder, level, levelMax);
        StatusText = Loc.Format("RuleSet", CefrLevels.Format(level, levelMax), folder.Length == 0 ? "/" : folder, FolderRules.CountIn(_catalog, folder));
        RulesChanged();
    }

    public void RemoveFolderRule(string folder)
    {
        if (_catalog is null)
        {
            return;
        }

        FolderRules.Remove(_catalog, folder);
        StatusText = Loc.Format("RuleRemoved", folder.Length == 0 ? "/" : folder);
        RulesChanged();
    }

    public void DeclineFolderRule(string folder)
    {
        if (_catalog is not null)
        {
            FolderRules.Decline(_catalog, folder);
            MarkDirty();
        }
    }

    private void RulesChanged()
    {
        MarkDirty();
        Detail.Load(SelectedResult?.Entry, SelectedResult is null || _catalog is null ? null : _catalog.FullPath(SelectedResult.Entry));
        Refresh();
    }

    private void MarkDirty()
    {
        _dirty = true;
        _saveDelay.Stop();
        _saveDelay.Start();
    }

    // ---- Favourites -------------------------------------------------------------------------------------------

    [RelayCommand]
    private void ToggleFavorite(ResultItemViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        row.Entry.Edits.Favorite = !row.Entry.Edits.Favorite;
        OnEntryEdited(row.Entry);
        if (ReferenceEquals(row, SelectedResult))
        {
            Detail.Load(row.Entry, _catalog?.FullPath(row.Entry));
        }

        FavoriteCount += row.Entry.Edits.Favorite ? 1 : -1;
    }

    // ---- Basket and lesson sets -------------------------------------------------------------------------------

    [RelayCommand]
    private void ToggleBasketRow(ResultItemViewModel? row)
    {
        if (row is not null)
        {
            ToggleBasket(row.Entry);
        }
    }

    [RelayCommand]
    private void RemoveFromBasket(BasketItemViewModel? item)
    {
        if (item is not null && _catalog is not null && _catalog.Basket.Remove(item.Entry.Id))
        {
            BasketChanged();
        }
    }

    [RelayCommand]
    private void ClearBasket()
    {
        if (_catalog is not null && _catalog.Basket.Count > 0)
        {
            _catalog.Basket.Clear();
            BasketChanged();
        }
    }

    /// <summary>Copies the basket's files to a folder the user picks.</summary>
    [RelayCommand]
    private async Task CopyBasketAsync()
    {
        if (_ui is null || Basket.Count == 0)
        {
            return;
        }

        var folder = await _ui.PickFolderAsync(null, Loc.Instance["BasketCopyPick"]).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(folder) && CopyBasketTo(folder) is { Copied: > 0 })
        {
            // Show the copied files.
            SystemOpener.Open(folder);
        }
    }

    internal ExportResult? CopyBasketTo(string folder)
    {
        if (_catalog is null)
        {
            return null;
        }

        try
        {
            var result = BasketExport.CopyTo(_catalog, Basket.Select(b => b.Entry), folder);
            BasketMessage = result.Errors.Count > 0 ? Loc.Format("BasketCopyErrors", result.Copied, string.Join("; ", result.Errors))
                : result.Missing > 0 ? Loc.Format("BasketCopiedMissing", result.Copied, result.Missing)
                : Loc.Format("BasketCopied", result.Copied, folder);
            StatusText = BasketMessage;
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BasketMessage = Loc.Format("BasketCopyErrors", 0, ex.Message);
            return null;
        }
    }

    [RelayCommand]
    private void OpenBasket()
    {
        foreach (var item in Basket.Take(12))
        {
            OpenEntry(item.Entry);
        }
    }

    [RelayCommand]
    private void RevealBasketItem(BasketItemViewModel? item)
    {
        if (item is not null)
        {
            Reveal(item.Entry);
        }
    }

    [RelayCommand]
    private void SaveBasketAsSet()
    {
        if (_catalog is null || Basket.Count == 0)
        {
            return;
        }

        var name = NewSetName.Trim();
        if (name.Length == 0)
        {
            name = Loc.Format("SetDefaultName", DateTime.Now.ToString("d", System.Globalization.CultureInfo.CurrentCulture));
        }

        _catalog.LessonSets.RemoveAll(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        _catalog.LessonSets.Add(new LessonSet { Name = name, CreatedUtc = DateTime.UtcNow, EntryIds = [.. _catalog.Basket] });
        NewSetName = "";
        BasketMessage = Loc.Format("SetSaved", name, Basket.Count);
        CatalogChanged();
        MarkDirty();
    }

    /// <summary>Puts a saved set into the basket (replacing what is there).</summary>
    [RelayCommand]
    private void LoadSet(LessonSet? set)
    {
        if (_catalog is null || set is null)
        {
            return;
        }

        _catalog.Basket = [.. set.EntryIds.Where(_byId.ContainsKey)];
        var gone = set.EntryIds.Count - _catalog.Basket.Count;
        BasketMessage = gone > 0 ? Loc.Format("SetLoadedMissing", set.Name, gone) : Loc.Format("SetLoaded", set.Name);
        BasketChanged();
    }

    [RelayCommand]
    private void DeleteSet(LessonSet? set)
    {
        if (_catalog is not null && set is not null && _catalog.LessonSets.Remove(set))
        {
            LessonSets.Remove(set);
            OnPropertyChanged(nameof(HasLessonSets));
            MarkDirty();
        }
    }

    private void BasketChanged()
    {
        LoadBasket();
        var ids = new HashSet<string>(_catalog?.Basket ?? [], StringComparer.Ordinal);
        foreach (var row in Results)
        {
            row.IsInBasket = ids.Contains(row.Entry.Id);
        }

        Detail.RefreshBasketState();
        MarkDirty();
    }

    private void LoadBasket()
    {
        Basket.Clear();
        foreach (var id in _catalog?.Basket ?? [])
        {
            if (_byId.TryGetValue(id, out var entry))
            {
                Basket.Add(new BasketItemViewModel(entry));
            }
        }

        OnPropertyChanged(nameof(HasBasket));
        OnPropertyChanged(nameof(BasketButtonText));
    }

    // ---- Automatic check --------------------------------------------------------------------------------------

    /// <summary>
    /// Starts checking the folder by itself (when the setting is on): a few seconds after files change, and every
    /// ten minutes for folders whose changes are not reported (some network and cloud drives).
    /// </summary>
    public void EnableAutoCheck()
    {
        _autoCheckEnabled = true;
        RestartWatcher();
    }

    internal void RestartWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
        _autoCheckTimer.Stop();
        if (!_autoCheckEnabled || !Settings.AutoCheck || _catalog is null || !Directory.Exists(_catalog.RootPath))
        {
            return;
        }

        _autoCheckTimer.Start();
        try
        {
            var watcher = new FileSystemWatcher(_catalog.RootPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            FileSystemEventHandler changed = (_, e) => OnFileEvent(e.Name);
            watcher.Created += changed;
            watcher.Changed += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, e) => OnFileEvent(e.Name);
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            // The ten-minute check still runs.
            Debug.WriteLine(ex);
        }
    }

    private void OnFileEvent(string? name)
    {
        var file = Path.GetFileName(name ?? "");
        // Office lock files and temporary files come and go while a document is open.
        if (file.StartsWith("~$", StringComparison.Ordinal) || file.StartsWith(".~", StringComparison.Ordinal)
            || file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            _autoCheckDelay.Stop();
            _autoCheckDelay.Start();
        });
    }

    private async Task AutoCheckAsync()
    {
        if (IsScanning)
        {
            // Try again once the running check is done.
            _autoCheckDelay.Start();
            return;
        }

        if (_catalog is not null && Settings.AutoCheck)
        {
            await CheckAsync(quiet: true).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// The check runs on a copy of the catalog; what the user changed meanwhile (edits, favourites, the basket,
    /// sets, folder rules) is carried over to the new catalog.
    /// </summary>
    private void MergeChangesMadeDuringScan(MaterialCatalog? before, MaterialCatalog after)
    {
        if (before is null)
        {
            return;
        }

        var newById = after.Entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        foreach (var id in _editedDuringScan)
        {
            var old = before.Entries.FirstOrDefault(e => e.Id == id);
            if (old is not null && newById.TryGetValue(id, out var updated))
            {
                updated.Edits = old.Edits;
            }
        }

        _editedDuringScan.Clear();
        after.Basket = [.. before.Basket];
        after.LessonSets = before.LessonSets;
        after.FolderRules = before.FolderRules;
        after.DeclinedRuleFolders = before.DeclinedRuleFolders;
        FolderRules.Apply(after);
    }
}
