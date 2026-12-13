using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.App.Theming;

/// <summary>One color per CEFR level, readable with white text in every theme: green (A) → blue (B) → purple (C).</summary>
public static class LevelColors
{
    private static readonly IImmutableSolidColorBrush[] Brushes =
    [
        new ImmutableSolidColorBrush(Color.Parse("#FF2E8B57")), // A1
        new ImmutableSolidColorBrush(Color.Parse("#FF5E9E2F")), // A2
        new ImmutableSolidColorBrush(Color.Parse("#FF1F7FB8")), // B1
        new ImmutableSolidColorBrush(Color.Parse("#FF3F51B5")), // B2
        new ImmutableSolidColorBrush(Color.Parse("#FF8E44AD")), // C1
        new ImmutableSolidColorBrush(Color.Parse("#FFB03A6F")), // C2
    ];

    public static IImmutableSolidColorBrush Unknown { get; } = new ImmutableSolidColorBrush(Color.Parse("#FF7A7A7A"));

    public static IImmutableSolidColorBrush For(CefrLevel? level)
    {
        return level is { } l ? Brushes[(int)l] : Unknown;
    }

    /// <summary>XAML: Background="{Binding Level, Converter={x:Static t:LevelColors.Converter}}".</summary>
    public static IValueConverter Converter { get; } = new FuncValueConverter<CefrLevel?, IBrush>(l => For(l));
}

/// <summary>Converts a 0–1 share into a bar width.</summary>
public sealed class ShareToWidthConverter : IValueConverter
{
    public double MaxWidth { get; set; } = 140;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is double d ? Math.Max(1, d * MaxWidth) : 0.0;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
