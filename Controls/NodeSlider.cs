using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// A slider on a Pipeline canvas node (step 6.12c, plan §3.0) for one number of the set-up that is held as text (a Set-up field's
/// <c>Text</c>, e.g. mAs): dragging it writes the value as invariant text, rounded to <see cref="Slider.TickFrequency"/>; text typed in the
/// field moves it. Presentation only: the field itself checks the range and reports errors. The look is the Slider's.
/// </summary>
public sealed class NodeSlider : Slider
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<NodeSlider, string?>(nameof(Text), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private bool _syncing;

    public NodeSlider()
    {
        Classes.Add("NodeSlider");
        IsSnapToTickEnabled = true;
    }

    /// <summary>Uses the Slider template.</summary>
    protected override Type StyleKeyOverride => typeof(Slider);

    /// <summary>The field's text (invariant number); bound two-way to the set-up field.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_syncing) return;
        _syncing = true;
        try
        {
            // Set the range in markup (it is fixed): a range that changed later would move the value and write it to the field.
            if (change.Property == TextProperty)
            {
                if (double.TryParse(Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
                    Value = Math.Clamp(value, Minimum, Maximum);
            }
            else if (change.Property == ValueProperty && IsInitialized)
            {
                Text = Value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }
        finally
        {
            _syncing = false;
        }
    }
}
