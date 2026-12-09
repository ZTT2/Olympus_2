using System;
using Avalonia;

namespace Olympus_2.Controls;

/// <summary>
///     The status pill (FND-02, standard S5): a word in one of five tones, <see cref="StatusBadgeCell.Ok" />,
///     <see cref="StatusBadgeCell.Warn" />, <see cref="StatusBadgeCell.Bad" />, <see cref="StatusBadgeCell.Info" /> or
///     <see cref="StatusBadgeCell.Neutral" />. It is the <see cref="StatusBadge" /> control under its new name: the same
///     template and styles, with <see cref="Tone" /> in place of <see cref="StatusBadge.Kind" />. Write
///     <c>&lt;controls:StatusPill Tone="Warn" Text="Due soon" /&gt;</c> in new views; StatusBadge stays as an alias until
///     the page waves move off it.
/// </summary>
public class StatusPill : StatusBadge
{
    public static readonly StyledProperty<string?> ToneProperty =
        AvaloniaProperty.Register<StatusPill, string?>(nameof(Tone), StatusBadgeCell.Neutral);

    /// <summary>The tone: Ok, Warn, Bad, Info or Neutral (the old names Pass, Warning and Fail also work).</summary>
    public string? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    // Draws with StatusBadge's control theme (Styles/Controls.axaml), so the two can never drift.
    protected override Type StyleKeyOverride => typeof(StatusBadge);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == ToneProperty) Kind = Tone;
        base.OnPropertyChanged(change);
    }
}
