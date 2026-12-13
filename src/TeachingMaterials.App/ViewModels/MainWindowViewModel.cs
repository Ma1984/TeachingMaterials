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
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IUiServices? _ui;
    private readonly SettingsStore _settingsStore;
    private readonly CatalogStore _catalogStore;
    private readonly IAppearance _appearance;
    private readonly SearchEngine _engine = new();
    private readonly DispatcherTimer _searchDelay;
    private readonly DispatcherTimer _saveDelay;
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

        Detail = new DetailViewModel(OnEntryEdited, Settings.CollapsedSections, SaveSettings);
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

        SortChoices = [new SortChoice(SortOrder.Relevance, "SortRelevance"), new SortChoice(SortOrder.Name, "SortName"), new SortChoice(SortOrder.Level, "SortLevel"),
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

    /// <summary>The groups below the level chips, in panel order.</summary>
    public IReadOnlyList<FacetGroupViewModel> OtherFacets => [TypeFacet, TopicFacet, GrammarFacet, TagFacet, LanguageFacet, KindFacet, FolderFacet, StatusFacet];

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
        HasCatalog = true;
        RootDisplay = normalized;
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
    public async Task CheckAsync()
    {
        if (_catalog is null || IsScanning)
        {
            return;
        }

        SaveNow();
        IsScanning = true;
        Detail.IsReadOnly = true;
        ScanProgressIndeterminate = true;
        StatusText = Loc.Instance["ScanListing"];
        var work = CatalogStore.Clone(_catalog);
        var isNew = _catalog.SavedUtc is null;
        var progress = new Progress<ScanProgress>(p =>
        {
            if (p.Phase == ScanPhase.Analyzing && p.Total > 0)
            {
                ScanProgressIndeterminate = false;
                ScanProgressValue = 100.0 * p.Done / p.Total;
                StatusText = Loc.Format("ScanAnalyzing", p.Done + 1, p.Total, p.CurrentFile);
            }
        });
        try
        {
            var options = new ScanOptions { IncludeMedia = Settings.IncludeMedia };
            var result = await Task.Run(() => CatalogScanner.ScanAsync(work, options, progress)).ConfigureAwait(true);
            _catalog = work;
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

                StatusText = Summary(result);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = Loc.Format("ScanFailed", ex.Message);
        }
        finally
        {
            IsScanning = false;
            Detail.IsReadOnly = false;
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
        return filter;
    }

    /// <summary>Runs the search in the background and shows the results (a newer search wins over an older one).</summary>
    public void Refresh()
    {
        _searchDelay.Stop();
        HasFilters = FacetGroups.Any(g => g.HasSelection) || !string.IsNullOrWhiteSpace(SearchText);
        if (_catalog is null)
        {
            Results.Clear();
            return;
        }

        var catalog = _catalog;
        var filter = CurrentFilter();
        var sort = SelectedSort.Order;
        var version = ++_searchVersion;
        var task = Task.Run(() => _engine.Search(catalog, filter, sort));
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
        foreach (var hit in result.Hits)
        {
            Results.Add(new ResultItemViewModel(hit.Entry));
        }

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

        SelectedResult = Results.FirstOrDefault(r => r.Entry.RelativePath == selectedPath) ?? Results.FirstOrDefault();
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
        _applyingSavedSearch = false;
        Refresh();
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
        _catalogStore.Save(_catalog);
        StatusText = Loc.Format("Reanalyzed", _catalog.Entries.Count);
        Refresh();
    }

    // ---- Edits and saving -------------------------------------------------------------------------------------

    private void OnEntryEdited(CatalogEntry entry)
    {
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
        FolderFacet.SetChecked([]);
        StatusFacet.SetChecked([]);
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
}
