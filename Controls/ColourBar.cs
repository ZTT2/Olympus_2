using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// The colour bar of an A − B difference map: a strip from <c>DivergingLowColor</c> through <c>DivergingMidColor</c> to
/// <c>DivergingHighColor</c> (blue, white, orange) with a label under each end and the middle. The strip follows the theme
/// (colour-only themes set the three colours too). The template is the <c>controls|ColourBar</c> style in Styles/Controls.axaml.
/// </summary>
public sealed class ColourBar : TemplatedControl
{
    public const string LowKey = "DivergingLowColor";
    public const string MidKey = "DivergingMidColor";
    public const string HighKey = "DivergingHighColor";

    public static readonly StyledProperty<string?> LowLabelProperty = AvaloniaProperty.Register<ColourBar, string?>(nameof(LowLabel));
    public static readonly StyledProperty<string?> MidLabelProperty = AvaloniaProperty.Register<ColourBar, string?>(nameof(MidLabel));
    public static readonly StyledProperty<string?> HighLabelProperty = AvaloniaProperty.Register<ColourBar, string?>(nameof(HighLabel));

    private Border? _bar;

    public ColourBar() => ActualThemeVariantChanged += (_, _) => UpdateGradient();

    /// <summary>The label under the low (blue) end, e.g. "−50 HU".</summary>
    public string? LowLabel
    {
        get => GetValue(LowLabelProperty);
        set => SetValue(LowLabelProperty, value);
    }

    /// <summary>The label under the middle (white), e.g. "0".</summary>
    public string? MidLabel
    {
        get => GetValue(MidLabelProperty);
        set => SetValue(MidLabelProperty, value);
    }

    /// <summary>The label under the high (orange) end, e.g. "+50 HU".</summary>
    public string? HighLabel
    {
        get => GetValue(HighLabelProperty);
        set => SetValue(HighLabelProperty, value);
    }

    /// <summary>The strip's brush as last drawn (tests read it).</summary>
    public LinearGradientBrush? Gradient => _bar?.Background as LinearGradientBrush;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _bar = e.NameScope.Find<Border>("PART_Bar");
        UpdateGradient();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.Changed += UpdateGradient;
        UpdateGradient();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.Changed -= UpdateGradient;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LowLabelProperty || change.Property == MidLabelProperty || change.Property == HighLabelProperty)
            AutomationProperties.SetName(this, $"Colour scale: {LowLabel} blue, {MidLabel} white, {HighLabel} orange");
    }

    private void UpdateGradient()
    {
        if (_bar is null) return;
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(Colour(LowKey), 0));
        brush.GradientStops.Add(new GradientStop(Colour(MidKey), 0.5));
        brush.GradientStops.Add(new GradientStop(Colour(HighKey), 1));
        _bar.Background = brush;
    }

    private Color Colour(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is Color colour ? colour : Colors.Transparent;
}
