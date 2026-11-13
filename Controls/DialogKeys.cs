using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Olympus_2.Controls;

/// <summary>
///     Dialog keys: the keys every dialog shares. Attach the commands to the dialog view's root:
///     Ctrl+S (or Cmd+S) runs <c>SaveCommand</c>, Esc runs <c>CancelCommand</c>, each only if its <c>CanExecute</c>
///     allows it. They are key bindings on the root, so they win over the bindings of the page behind the dialog
///     (a page's own Ctrl+S) while the focus is in the dialog; when the dialog opens, the focus moves to its first
///     text box (or its default button), so the keys work at once.
///     Esc is left to an open drop-down (combo box, auto-complete box, date picker) inside the dialog, which closes.
///     Esc runs the same command as Cancel, so an unsaved-changes check in that command is never skipped.
///     Enter runs the footer's Primary button of the innermost dialog (see <c>OnKeyDown</c>); a text box with
///     <c>AcceptsReturn</c> keeps Enter for itself (it marks the key handled first).
/// </summary>
public sealed class DialogKeys : AvaloniaObject
{
    public static readonly AttachedProperty<ICommand?> SaveCommandProperty =
        AvaloniaProperty.RegisterAttached<DialogKeys, Control, ICommand?>("SaveCommand");

    public static readonly AttachedProperty<ICommand?> CancelCommandProperty =
        AvaloniaProperty.RegisterAttached<DialogKeys, Control, ICommand?>("CancelCommand");

    /// <summary>The key bindings this class added to the root, so a changed command replaces them.</summary>
    private static readonly AttachedProperty<KeyBinding[]?> AddedBindingsProperty =
        AvaloniaProperty.RegisterAttached<DialogKeys, Control, KeyBinding[]?>("AddedBindings");

    private static readonly AttachedProperty<bool> IsHookedProperty =
        AvaloniaProperty.RegisterAttached<DialogKeys, Control, bool>("IsHooked");

    static DialogKeys()
    {
        SaveCommandProperty.Changed.AddClassHandler<Control>((owner, _) => Apply(owner));
        CancelCommandProperty.Changed.AddClassHandler<Control>((owner, _) => Apply(owner));
    }

    private DialogKeys()
    {
    }

    public static ICommand? GetSaveCommand(Control owner) => owner.GetValue(SaveCommandProperty);
    public static void SetSaveCommand(Control owner, ICommand? value) => owner.SetValue(SaveCommandProperty, value);
    public static ICommand? GetCancelCommand(Control owner) => owner.GetValue(CancelCommandProperty);
    public static void SetCancelCommand(Control owner, ICommand? value) => owner.SetValue(CancelCommandProperty, value);

    private static void Apply(Control owner)
    {
        foreach (var old in owner.GetValue(AddedBindingsProperty) ?? []) owner.KeyBindings.Remove(old);

        var added = new List<KeyBinding>();
        if (GetSaveCommand(owner) is { } save)
        {
            added.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = save });
            added.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta), Command = save });
        }

        if (GetCancelCommand(owner) is { } cancel)
            added.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new EscapeCommand(owner, cancel) });

        owner.KeyBindings.AddRange(added);
        owner.SetValue(AddedBindingsProperty, added.ToArray());

        if (owner.GetValue(IsHookedProperty)) return;
        owner.SetValue(IsHookedProperty, true);
        owner.Loaded += OnLoaded;
        owner.AddHandler(InputElement.KeyDownEvent, OnKeyDown);
    }

    private static void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Control owner) FocusFirst(owner);
    }

    /// <summary>
    ///     Enter runs the footer's Primary button. It is handled here, as the key bubbles up from the focused control,
    ///     and not with <c>IsDefault</c>: when one dialog opens over another (the black-out editor over Save Series),
    ///     both would have a default button in the same window and the outer one would win. Here the innermost dialog
    ///     sees the key first and marks it handled. A control that uses Enter itself (a multi-line text box, a focused
    ///     button, an open drop-down) has already marked it handled by then. A footer without a Primary command (a
    ///     viewer, Sign Test) leaves Enter alone.
    /// </summary>
    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key is not (Key.Enter or Key.Return) || e.KeyModifiers != KeyModifiers.None) return;
        if (sender is not Control owner || HasOpenDropDown(owner)) return;
        // The key belongs to the innermost dialog: it is handled either way, so an outer dialog never acts on it.
        e.Handled = true;
        var primary = PrimaryButton(owner);
        if (primary is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Command: { } command } && command.CanExecute(primary.CommandParameter))
            command.Execute(primary.CommandParameter);
    }

    /// <summary>The Primary button of this dialog's own footer (not of a dialog opened inside it).</summary>
    internal static Button? PrimaryButton(Control owner) =>
        owner.GetVisualDescendants().OfType<DialogFooter>()
            .Where(f => f.PrimaryCommand is not null && ReferenceEquals(DialogRoot(f), owner))
            .SelectMany(f => f.GetVisualDescendants().OfType<Button>())
            .FirstOrDefault(b => b.Name == "PART_PrimaryButton");

    /// <summary>The nearest ancestor that carries dialog keys: the dialog a control belongs to.</summary>
    private static Control? DialogRoot(Visual visual) =>
        visual.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.GetValue(IsHookedProperty));

    /// <summary>Moves the focus into the dialog: its first text box, else its Primary button. Nothing if the focus is already inside.</summary>
    internal static void FocusFirst(Control owner)
    {
        if (owner.IsKeyboardFocusWithin) return;
        var descendants = owner.GetVisualDescendants().ToList();
        InputElement? target = descendants.OfType<TextBox>()
                                   .FirstOrDefault(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && !t.IsReadOnly)
                               ?? (PrimaryButton(owner) is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } primary ? (InputElement)primary : null);
        target?.Focus();
    }

    /// <summary>True when a drop-down inside <paramref name="owner" /> is open (Esc then belongs to it).</summary>
    internal static bool HasOpenDropDown(Control owner) =>
        owner.GetVisualDescendants().Any(v => v is ComboBox { IsDropDownOpen: true }
            or AutoCompleteBox { IsDropDownOpen: true }
            or CalendarDatePicker { IsDropDownOpen: true });

    /// <summary>The cancel command for Esc: declines while a drop-down in the dialog is open.</summary>
    private sealed class EscapeCommand(Control owner, ICommand cancel) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => cancel.CanExecuteChanged += value;
            remove => cancel.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => !HasOpenDropDown(owner) && cancel.CanExecute(parameter);

        public void Execute(object? parameter) => cancel.Execute(parameter);
    }
}
