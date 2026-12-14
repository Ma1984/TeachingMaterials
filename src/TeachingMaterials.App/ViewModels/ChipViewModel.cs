using Avalonia.Media;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.ViewModels;

public enum ChipKind
{
    Type,
    Topic,
    Grammar,
    Exercise,
    Tag,
}

/// <summary>A small rounded label: a type (colored), a topic (outlined), a grammar point or a tag.</summary>
public sealed record ChipViewModel(string Label, ChipKind Kind, IBrush Background, IBrush Border, string? ToolTip = null)
{
    public bool IsType => Kind == ChipKind.Type;

    public static ChipViewModel ForType(MaterialType type, bool czech)
    {
        var color = TypeColors.For(type);
        return new ChipViewModel(Labels.Of(type, czech), ChipKind.Type, TypeColors.Tint(color), TypeColors.Solid(color));
    }

    public static ChipViewModel ForTopic(Topic topic, bool czech)
    {
        var grammar = topic.Category == TopicCategory.Grammar;
        return new ChipViewModel(topic.Label(czech), grammar ? ChipKind.Grammar : ChipKind.Topic, Brushes.Transparent, grammar ? GrammarBorder : TopicBorder);
    }

    public static ChipViewModel ForExercise(ExerciseFormat format, bool czech)
    {
        return new ChipViewModel(format.Label(czech), ChipKind.Exercise, Brushes.Transparent, ExerciseBorder);
    }

    public static ChipViewModel ForTag(string tag)
    {
        return new ChipViewModel("#" + tag, ChipKind.Tag, TypeColors.Tint(TypeColors.TagColor), TypeColors.Solid(TypeColors.TagColor));
    }

    /// <summary>Types, then topics, then the user's tags.</summary>
    public static List<ChipViewModel> For(CatalogEntry entry, bool czech, int maxTopics = int.MaxValue)
    {
        var chips = new List<ChipViewModel>();
        chips.AddRange(entry.EffectiveTypes.Select(t => ForType(t, czech)));
        chips.AddRange((entry.Analysis?.Topics ?? []).Select(Topics.ById).OfType<Topic>().Take(maxTopics).Select(t => ForTopic(t, czech)));
        chips.AddRange(entry.Edits.Tags.Select(ForTag));
        return chips;
    }

    private static readonly IBrush TopicBorder = new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x80, 0x80));
    private static readonly IBrush ExerciseBorder = new SolidColorBrush(Color.FromArgb(0xC0, 0x2E, 0x86, 0xC1));
    private static readonly IBrush GrammarBorder = TypeColors.Solid(TypeColors.For(MaterialType.Grammar));
}
