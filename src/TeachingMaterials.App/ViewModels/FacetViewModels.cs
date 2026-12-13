using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using TeachingMaterials.App.Localization;
using TeachingMaterials.Core.Analysis;

namespace TeachingMaterials.App.ViewModels;

/// <summary>One value of a filter with its count, e.g. "Game (12)".</summary>
public sealed partial class FacetItemViewModel : ObservableObject
{
    private readonly Func<string> _label;
    private bool _silent;

    public FacetItemViewModel(object? key, Func<string> label, IBrush? color, string sortKey)
    {
        Key = key;
        _label = label;
        Color = color;
        SortKey = sortKey;
    }

    internal event EventHandler? Toggled;

    public object? Key { get; }

    public string Label => _label();

    public IBrush? Color { get; }

    public bool HasColor => Color is not null;

    internal string SortKey { get; }

    [ObservableProperty]
    public partial int Count { get; set; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    internal void SetChecked(bool value)
    {
        _silent = true;
        IsChecked = value;
        _silent = false;
    }

    internal void RefreshLabel()
    {
        OnPropertyChanged(nameof(Label));
    }

    partial void OnIsCheckedChanged(bool value)
    {
        if (!_silent)
        {
            Toggled?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>A filter of the left panel: its values with counts. Checked values are alternatives.</summary>
public sealed partial class FacetGroupViewModel : ObservableObject
{
    private readonly Func<object?, string> _labelOf;
    private readonly Func<object?, IBrush?> _colorOf;
    private readonly Func<object?, string> _sortKeyOf;
    private readonly bool _singleChoice;

    public FacetGroupViewModel(string titleKey, Func<object?, string> labelOf, Func<object?, string>? sortKeyOf = null, Func<object?, IBrush?>? colorOf = null,
        bool showFilter = false, bool singleChoice = false, bool expanded = true)
    {
        TitleKey = titleKey;
        _labelOf = labelOf;
        _colorOf = colorOf ?? (_ => null);
        _sortKeyOf = sortKeyOf ?? labelOf;
        ShowFilter = showFilter;
        _singleChoice = singleChoice;
        IsExpanded = expanded;
        Loc.Instance.CultureChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Title));
            foreach (var item in Items)
            {
                item.RefreshLabel();
            }
        };
    }

    public event EventHandler? Changed;

    public string TitleKey { get; }

    public string Title => Loc.Instance[TitleKey];

    public ObservableCollection<FacetItemViewModel> Items { get; } = [];

    public bool ShowFilter { get; }

    [ObservableProperty]
    public partial string FilterText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool HasVisibleItems { get; set; }

    public bool HasSelection => Items.Any(i => i.IsChecked);

    public IEnumerable<object?> CheckedKeys => Items.Where(i => i.IsChecked).Select(i => i.Key);

    /// <summary>Sets the counts from a search. Values not in <paramref name="values"/> count 0 (hidden unless checked).</summary>
    public void Update(IEnumerable<(object? Key, int Count)> values)
    {
        var counts = values.ToDictionary(v => v.Key ?? NullKey.Instance, v => v.Count);
        foreach (var item in Items)
        {
            item.Count = counts.Remove(item.Key ?? NullKey.Instance, out var c) ? c : 0;
        }

        foreach (var (key, count) in counts)
        {
            var realKey = key is NullKey ? null : key;
            var item = new FacetItemViewModel(realKey, () => _labelOf(realKey), _colorOf(realKey), _sortKeyOf(realKey)) { Count = count };
            item.Toggled += OnItemToggled;
            var index = 0;
            while (index < Items.Count && string.CompareOrdinal(Items[index].SortKey, item.SortKey) <= 0)
            {
                index++;
            }

            Items.Insert(index, item);
        }

        ApplyVisibility();
    }

    /// <summary>Checks exactly the given keys (from a saved search) without raising <see cref="Changed"/>.</summary>
    public void SetChecked(IEnumerable<object?> keys)
    {
        var set = keys.Select(k => k ?? NullKey.Instance).ToHashSet();
        foreach (var item in Items)
        {
            item.SetChecked(set.Remove(item.Key ?? NullKey.Instance));
        }

        // Keys that have no item yet (no document has them now) get one, so the filter is visible and can be removed.
        foreach (var key in set)
        {
            var realKey = key is NullKey ? null : key;
            var item = new FacetItemViewModel(realKey, () => _labelOf(realKey), _colorOf(realKey), _sortKeyOf(realKey));
            item.SetChecked(true);
            item.Toggled += OnItemToggled;
            Items.Add(item);
        }

        ApplyVisibility();
        OnPropertyChanged(nameof(HasSelection));
    }

    public void Clear()
    {
        foreach (var item in Items)
        {
            item.SetChecked(false);
        }

        ApplyVisibility();
        OnPropertyChanged(nameof(HasSelection));
    }

    partial void OnFilterTextChanged(string value)
    {
        ApplyVisibility();
    }

    private void OnItemToggled(object? sender, EventArgs e)
    {
        if (_singleChoice && sender is FacetItemViewModel { IsChecked: true } chosen)
        {
            foreach (var other in Items.Where(i => i != chosen))
            {
                other.SetChecked(false);
            }
        }

        ApplyVisibility();
        OnPropertyChanged(nameof(HasSelection));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyVisibility()
    {
        var filter = Tokenizer.Fold(FilterText ?? "").Trim();
        foreach (var item in Items)
        {
            item.IsVisible = item.IsChecked || (item.Count > 0 && (filter.Length == 0 || Tokenizer.Fold(item.Label).Contains(filter, StringComparison.Ordinal)));
        }

        HasVisibleItems = Items.Any(i => i.IsVisible);
    }

    /// <summary>Dictionary key standing for null (unknown level).</summary>
    private sealed class NullKey
    {
        public static readonly NullKey Instance = new();
    }
}
