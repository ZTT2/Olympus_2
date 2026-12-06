using System.Windows.Input;
using Avalonia;
using Avalonia.Controls.Primitives;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
/// The footer of a dialog: the validation or status message on the left, the key hints, then Cancel (or Close)
/// and the one Primary button, which is the default button (Enter). The look is the <c>controls|DialogFooter</c>
/// template in <c>Styles/Controls.axaml</c>.
/// <para>How a dialog is put together (check each point when converting one):</para>
/// <list type="number">
/// <item>Root: a <c>shadUi:Card</c> whose <c>Width</c> is a <c>DialogWidth*</c> token, never a number.</item>
/// <item>Header: <c>controls:DialogHeader</c> with <c>Title</c>, a one-line <c>Lead</c>, <c>CloseCommand</c> = the Cancel/Close command, <c>ShowRequiredLegend</c> when fields are marked *.</item>
/// <item>Body: a <c>ScrollViewer MaxHeight="{DynamicResource DialogBodyMaxHeight}"</c>; rows spaced with <c>Space*</c> tokens, no literal margins.</item>
/// <item>Footer: <c>controls:DialogFooter</c> with <c>Message</c>, <c>CancelCommand</c>, <c>PrimaryText</c> (the action, e.g. "Save"), <c>PrimaryIcon</c>, <c>PrimaryCommand</c>. Viewers: <c>CancelText="Close"</c> and no <c>PrimaryCommand</c>.</item>
/// <item>Keys: <c>controls:DialogKeys.SaveCommand</c> (Ctrl+S) and <c>controls:DialogKeys.CancelCommand</c> (Esc) on the view's root; Enter runs the Primary button (handled by <c>DialogKeys</c>, so the innermost dialog wins), never in a multi-line box.</item>
/// <item>Esc and Close run the same command as Cancel, so an unsaved-changes check in it is never skipped.</item>
/// <item>Validation: the footer message plus, per field, <c>Classes.Error</c> on the box and an <c>ErrorText</c> line under it, from <c>&lt;Field&gt;Error</c> properties in the view model.</item>
/// <item>Key hints are off by default: the Cancel and Primary buttons' tooltips name Esc and Ctrl+S. <c>ShowKeyHints="True"</c> brings the hint chips back.</item>
/// </list>
/// </summary>
public class DialogFooter : TemplatedControl
{
    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<DialogFooter, string?>(nameof(Message));

    public static readonly StyledProperty<string> CancelTextProperty =
        AvaloniaProperty.Register<DialogFooter, string>(nameof(CancelText), "Cancel");

    public static readonly StyledProperty<ICommand?> CancelCommandProperty =
        AvaloniaProperty.Register<DialogFooter, ICommand?>(nameof(CancelCommand));

    public static readonly StyledProperty<string?> PrimaryTextProperty =
        AvaloniaProperty.Register<DialogFooter, string?>(nameof(PrimaryText));

    public static readonly StyledProperty<LucideIconKind> PrimaryIconProperty =
        AvaloniaProperty.Register<DialogFooter, LucideIconKind>(nameof(PrimaryIcon), LucideIconKind.Save);

    public static readonly StyledProperty<ICommand?> PrimaryCommandProperty =
        AvaloniaProperty.Register<DialogFooter, ICommand?>(nameof(PrimaryCommand));

    public static readonly StyledProperty<bool> IsPrimaryEnabledProperty =
        AvaloniaProperty.Register<DialogFooter, bool>(nameof(IsPrimaryEnabled), true);

    public static readonly StyledProperty<bool> ShowKeyHintsProperty =
        AvaloniaProperty.Register<DialogFooter, bool>(nameof(ShowKeyHints), false);

    /// <summary>The validation or status message; shown in the ErrorText style when not empty.</summary>
    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>"Cancel" on editors (the default), "Close" on viewers.</summary>
    public string CancelText
    {
        get => GetValue(CancelTextProperty);
        set => SetValue(CancelTextProperty, value);
    }

    public ICommand? CancelCommand
    {
        get => GetValue(CancelCommandProperty);
        set => SetValue(CancelCommandProperty, value);
    }

    /// <summary>The Primary button's label: the action ("Save", "Add Report", "Link").</summary>
    public string? PrimaryText
    {
        get => GetValue(PrimaryTextProperty);
        set => SetValue(PrimaryTextProperty, value);
    }

    /// <summary>The Primary button's icon (Save by default).</summary>
    public LucideIconKind PrimaryIcon
    {
        get => GetValue(PrimaryIconProperty);
        set => SetValue(PrimaryIconProperty, value);
    }

    /// <summary>What the Primary button runs; with none (a viewer) the Primary button and its key hint are hidden.</summary>
    public ICommand? PrimaryCommand
    {
        get => GetValue(PrimaryCommandProperty);
        set => SetValue(PrimaryCommandProperty, value);
    }

    /// <summary>
    /// False greys out the Primary button (and Enter, its default key) while the action is not possible yet, for a
    /// dialog whose command has no CanExecute of its own (e.g. Publish until the errors are fixed). True by default.
    /// </summary>
    public bool IsPrimaryEnabled
    {
        get => GetValue(IsPrimaryEnabledProperty);
        set => SetValue(IsPrimaryEnabledProperty, value);
    }

    /// <summary>
    /// Shows the "Ctrl+S" and "Esc" key hints before the buttons. False by default (Zack, 2026-12-06: the hints repeated the
    /// buttons beside them); the buttons' tooltips name the keys instead.
    /// </summary>
    public bool ShowKeyHints
    {
        get => GetValue(ShowKeyHintsProperty);
        set => SetValue(ShowKeyHintsProperty, value);
    }
}
