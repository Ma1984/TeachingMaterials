using Avalonia.Media;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

/// <summary>A material in the basket ("for the next lesson").</summary>
public sealed class BasketItemViewModel(CatalogEntry entry)
{
    public CatalogEntry Entry { get; } = entry;

    public string Name => Entry.Analysis?.Title is { Length: > 0 and < 80 } title ? title : Path.GetFileNameWithoutExtension(Entry.FileName);

    public string FileName => Entry.FileName;

    public string LevelText => Entry.EffectiveLevel is null ? "?" : CefrLevels.Format(Entry.EffectiveLevel, Entry.EffectiveLevelMax);

    public IBrush LevelBrush => LevelColors.For(Entry.EffectiveLevel);

    public bool IsMissing => Entry.Status == EntryStatus.Missing;
}
