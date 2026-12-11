using Avalonia;
using Avalonia.Controls;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
///     Modality tag (item 9, glossary "Modality tag"): a unit's modality group as a short monospace code (CT, MR, MG, DX, RF,
///     NM, US, DEN, BMD) in an outline of the modality's own hue; filled with its tint only at the Bold colour coding level.
///     Never a status colour, and its shape and code tell it apart from a status pill even in grey. Hidden for an unknown
///     modality. The look is <c>Border.ModalityTag</c> in Styles/ColourCoding.axaml (a neutral code chip at Off).
/// </summary>
public class ModalityTag : Border
{
    public static readonly StyledProperty<string?> ModalityProperty =
        AvaloniaProperty.Register<ModalityTag, string?>(nameof(Modality));

    private readonly TextBlock _code = new();

    public ModalityTag()
    {
        Classes.Add("ModalityTag");
        Child = _code;
        IsVisible = false;
    }

    /// <summary>A unit modality (any spelling), a modality group or a code.</summary>
    public string? Modality
    {
        get => GetValue(ModalityProperty);
        set => SetValue(ModalityProperty, value);
    }

    protected override System.Type StyleKeyOverride => typeof(Border);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModalityProperty) return;
        var hue = ColourCodingService.FindModality(Modality);
        _code.Text = hue?.Code;
        IsVisible = hue is not null;
        ToolTip.SetTip(this, hue?.Group);
        Avalonia.Automation.AutomationProperties.SetName(this, hue?.Group);
        ColourCoding.SetModality(this, hue?.Code);
    }
}
