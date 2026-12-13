using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;

namespace TeachingMaterials.App.Controls;

/// <summary>
/// A collapsible panel section in the style of Lightroom's right panel: a header bar that opens and closes the content.
/// </summary>
public sealed class Section : HeaderedContentControl
{
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<Section, bool>(nameof(IsExpanded), true, defaultBindingMode: BindingMode.TwoWay);

    private Control? _header;

    static Section()
    {
        FocusableProperty.OverrideDefaultValue<Section>(true);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Section);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_header is not null)
        {
            _header.PointerPressed -= OnHeaderPressed;
        }

        _header = e.NameScope.Find<Control>("PART_Header");
        if (_header is not null)
        {
            _header.PointerPressed += OnHeaderPressed;
        }

        PseudoClasses.Set(":expanded", IsExpanded);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty)
        {
            PseudoClasses.Set(":expanded", IsExpanded);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Source == this && e.Key is Key.Enter or Key.Space)
        {
            IsExpanded = !IsExpanded;
            e.Handled = true;
        }
    }

    private void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            IsExpanded = !IsExpanded;
            e.Handled = true;
        }
    }
}
