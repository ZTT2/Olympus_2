using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
///     One status chip: <see cref="Kind" /> is the style class (one of the <see cref="StatusBadgeCell" /> constants) and
///     <see cref="Icon" /> an optional icon that replaces the one <see cref="StatusBadgeCell.IconFor" /> gives that class.
///     The template root is <c>Border.StatusBadge</c> plus the kind class, so Styles/Controls.axaml styles it exactly as it
///     styles the chips built in code. Views place one per state in a Panel and bind each one's <c>IsVisible</c>.
/// </summary>
public class StatusBadge : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StatusBadge, string?>(nameof(Text));
    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<StatusBadge, string?>(nameof(Kind), StatusBadgeCell.Neutral);
    public static readonly StyledProperty<LucideIconKind?> IconProperty = AvaloniaProperty.Register<StatusBadge, LucideIconKind?>(nameof(Icon));

    public static readonly StyledProperty<bool> IsTagProperty = AvaloniaProperty.Register<StatusBadge, bool>(nameof(IsTag));

    private Border? _root;
    private LucideIcon? _icon;
    private string? _appliedKind;

    /// <summary>The word in the chip.</summary>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>The style class: a tone (Ok, Warn, Bad, Info, Neutral) or an old name (Pass, Fail, Warning, Pending, Accent).</summary>
    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>The icon; null takes the class's own icon (none for Neutral and Accent).</summary>
    public LucideIconKind? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>A tag (Q70): its colour is a choice of the practice, not a result, so the class's status icon is left out.</summary>
    public bool IsTag { get => GetValue(IsTagProperty); set => SetValue(IsTagProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _root = e.NameScope.Find<Border>("PART_Root");
        _icon = e.NameScope.Find<LucideIcon>("PART_Icon");
        _appliedKind = null;
        Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty || change.Property == IconProperty || change.Property == IsTagProperty) Refresh();
    }

    private void Refresh()
    {
        if (_root is null || _icon is null) return;
        var kind = Kind ?? StatusBadgeCell.Neutral;
        if (_appliedKind is not null) _root.Classes.Remove(_appliedKind);
        _root.Classes.Add(kind);
        _appliedKind = kind;

        var icon = Icon ?? (IsTag ? null : StatusBadgeCell.IconFor(kind));
        _icon.IsVisible = icon is not null;
        if (icon is { } shown) _icon.Kind = shown;
    }
}
