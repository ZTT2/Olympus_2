using System.Windows.Input;
using Avalonia;
using Avalonia.Controls.Primitives;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
/// Empty state (feedback kit, FND-05 / standard S7): what a list or panel with nothing in it shows, and the one next step.
/// A muted icon, a one-line <see cref="Title"/> ("No units yet"), an optional <see cref="Hint"/> (one sentence) and at
/// most one button (<see cref="ActionText"/> + <see cref="ActionCommand"/>: "Add unit"). It is the <c>StackPanel.EmptyState</c>
/// class as one control; new views write <c>&lt;controls:EmptyState Icon="Monitor" Title="No units yet" Hint="Add the
/// site's first unit to plan its tests." ActionText="Add unit" ActionCommand="{Binding AddUnitCommand}" /&gt;</c>.
/// <para>Tell "no data yet" from "all clear": a list filtered to nothing says so ("No units match the filters", action
/// Clear filters); a list that is empty because all is done says that in the ok sense ("All 244 units are up to date",
/// no action). Show it only once the list has loaded (until then a <see cref="Skeleton"/>). The button is Secondary, so
/// the page's one primary stays the only one.</para>
/// </summary>
public class EmptyState : TemplatedControl
{
    public static readonly StyledProperty<LucideIconKind> IconProperty =
        AvaloniaProperty.Register<EmptyState, LucideIconKind>(nameof(Icon), LucideIconKind.Inbox);

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<EmptyState, string?>(nameof(Title));

    public static readonly StyledProperty<string?> HintProperty =
        AvaloniaProperty.Register<EmptyState, string?>(nameof(Hint));

    public static readonly StyledProperty<string?> ActionTextProperty =
        AvaloniaProperty.Register<EmptyState, string?>(nameof(ActionText));

    public static readonly StyledProperty<ICommand?> ActionCommandProperty =
        AvaloniaProperty.Register<EmptyState, ICommand?>(nameof(ActionCommand));

    public static readonly StyledProperty<object?> ActionCommandParameterProperty =
        AvaloniaProperty.Register<EmptyState, object?>(nameof(ActionCommandParameter));

    /// <summary>The muted icon above the title (default: an empty tray).</summary>
    public LucideIconKind Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>One line: what is (not) here.</summary>
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>Optional: one sentence on why, or what the next step does.</summary>
    public string? Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <summary>The next step's label; no button without it (or without <see cref="ActionCommand"/>).</summary>
    public string? ActionText { get => GetValue(ActionTextProperty); set => SetValue(ActionTextProperty, value); }

    public ICommand? ActionCommand { get => GetValue(ActionCommandProperty); set => SetValue(ActionCommandProperty, value); }

    public object? ActionCommandParameter
    {
        get => GetValue(ActionCommandParameterProperty);
        set => SetValue(ActionCommandParameterProperty, value);
    }
}
