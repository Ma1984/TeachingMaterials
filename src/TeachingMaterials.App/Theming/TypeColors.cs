using Avalonia.Media;
using Avalonia.Media.Immutable;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.Theming;

/// <summary>A hue per material type, for the chips in the result list and the detail panel.</summary>
public static class TypeColors
{
    private static readonly Dictionary<MaterialType, Color> Colors = new()
    {
        [MaterialType.Test] = Color.Parse("#D64541"),
        [MaterialType.Game] = Color.Parse("#E67E22"),
        [MaterialType.Grammar] = Color.Parse("#16A085"),
        [MaterialType.Vocabulary] = Color.Parse("#27AE60"),
        [MaterialType.Reading] = Color.Parse("#2E86C1"),
        [MaterialType.Listening] = Color.Parse("#8E44AD"),
        [MaterialType.Writing] = Color.Parse("#5D6D7E"),
        [MaterialType.Speaking] = Color.Parse("#C0392B"),
        [MaterialType.Pronunciation] = Color.Parse("#AF7AC5"),
        [MaterialType.Worksheet] = Color.Parse("#7F8C8D"),
        [MaterialType.LessonPlan] = Color.Parse("#2874A6"),
        [MaterialType.Flashcards] = Color.Parse("#D4AC0D"),
        [MaterialType.Song] = Color.Parse("#E84393"),
        [MaterialType.Presentation] = Color.Parse("#CA6F1E"),
        [MaterialType.ExamPrep] = Color.Parse("#B03A2E"),
        [MaterialType.AnswerKey] = Color.Parse("#626567"),
    };

    public static Color TagColor { get; } = Color.Parse("#D4A017");

    public static Color For(MaterialType type)
    {
        return Colors.GetValueOrDefault(type, Color.Parse("#7F8C8D"));
    }

    /// <summary>A tint of the color for a chip's background: readable with the normal text color in light and dark themes.</summary>
    public static IBrush Tint(Color color)
    {
        return new ImmutableSolidColorBrush(Color.FromArgb(0x38, color.R, color.G, color.B));
    }

    public static IBrush Solid(Color color)
    {
        return new ImmutableSolidColorBrush(color);
    }
}
