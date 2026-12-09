using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
///     List shortcuts: the keys and the double-click that act on a list, the same on every page. Attach the
///     commands to the panel that holds the list (or to the list itself) and they work while the focus is
///     anywhere inside it:
///     Ctrl+N add, Ctrl+Shift+N the second add, F2 edit, Delete delete, F5 reload, Enter or a double-click on a row
///     open, Ctrl+F go to the filter box. The keys are the key map's (<see cref="KeyMap"/>: Create, CreateSecondary, Edit,
///     Delete, Refresh, Open, Filter). A command runs only if its <c>CanExecute</c> allows it, with a null parameter.
///     Keys typed in a text box, button, check box or combo box keep their usual meaning (Delete, Enter and F2
///     are left to the focused control: Enter presses the button or opens the combo), and a double-click on a
///     button, check box or text box inside a row is left to that control.
///     A list inside the panel can set a shortcut of its own (usually its open command): it then wins for that
///     shortcut only.
/// </summary>
public sealed class ListShortcuts : AvaloniaObject
{
    public static readonly AttachedProperty<ICommand?> AddCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("AddCommand");

    /// <summary>The page's second add (Ctrl+Shift+N), such as Start Verification beside New Design.</summary>
    public static readonly AttachedProperty<ICommand?> SecondaryAddCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("SecondaryAddCommand");

    public static readonly AttachedProperty<ICommand?> EditCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("EditCommand");

    public static readonly AttachedProperty<ICommand?> DeleteCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("DeleteCommand");

    public static readonly AttachedProperty<ICommand?> ReloadCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("ReloadCommand");

    /// <summary>The default action of a row: Enter, or a double-click on the row.</summary>
    public static readonly AttachedProperty<ICommand?> OpenCommandProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, ICommand?>("OpenCommand");

    /// <summary>The list's filter box, which Ctrl+F focuses: a text box, or a <see cref="FilterBar" /> (its search box).</summary>
    public static readonly AttachedProperty<Control?> FilterBoxProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, Control?>("FilterBox");

    private static readonly AttachedProperty<bool> IsHookedProperty =
        AvaloniaProperty.RegisterAttached<ListShortcuts, Control, bool>("IsHooked");

    static ListShortcuts()
    {
        foreach (var property in new AvaloniaProperty[]
                 {
                     AddCommandProperty, SecondaryAddCommandProperty, EditCommandProperty, DeleteCommandProperty, ReloadCommandProperty,
                     OpenCommandProperty, FilterBoxProperty
                 })
            property.Changed.AddClassHandler<Control>((owner, _) => Hook(owner));
    }

    private ListShortcuts()
    {
    }

    public static ICommand? GetAddCommand(Control owner) => owner.GetValue(AddCommandProperty);
    public static void SetAddCommand(Control owner, ICommand? value) => owner.SetValue(AddCommandProperty, value);
    public static ICommand? GetSecondaryAddCommand(Control owner) => owner.GetValue(SecondaryAddCommandProperty);
    public static void SetSecondaryAddCommand(Control owner, ICommand? value) => owner.SetValue(SecondaryAddCommandProperty, value);
    public static ICommand? GetEditCommand(Control owner) => owner.GetValue(EditCommandProperty);
    public static void SetEditCommand(Control owner, ICommand? value) => owner.SetValue(EditCommandProperty, value);
    public static ICommand? GetDeleteCommand(Control owner) => owner.GetValue(DeleteCommandProperty);
    public static void SetDeleteCommand(Control owner, ICommand? value) => owner.SetValue(DeleteCommandProperty, value);
    public static ICommand? GetReloadCommand(Control owner) => owner.GetValue(ReloadCommandProperty);
    public static void SetReloadCommand(Control owner, ICommand? value) => owner.SetValue(ReloadCommandProperty, value);
    public static ICommand? GetOpenCommand(Control owner) => owner.GetValue(OpenCommandProperty);
    public static void SetOpenCommand(Control owner, ICommand? value) => owner.SetValue(OpenCommandProperty, value);
    public static Control? GetFilterBox(Control owner) => owner.GetValue(FilterBoxProperty);
    public static void SetFilterBox(Control owner, Control? value) => owner.SetValue(FilterBoxProperty, value);

    private static void Hook(Control owner)
    {
        if (owner.GetValue(IsHookedProperty)) return;
        owner.SetValue(IsHookedProperty, true);
        // Tunnel: the shortcut is seen before the grid's own key handling can swallow it.
        owner.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        owner.AddHandler(InputElement.DoubleTappedEvent, OnDoubleTapped);
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not Control owner) return;
        if (HandleKey(owner, e.Key, e.KeyModifiers, e.Source as Visual)) e.Handled = true;
    }

    private static void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Handled || sender is not Control owner) return;
        if (HandleDoubleTap(owner, e.Source as Visual)) e.Handled = true;
    }

    /// <summary>Runs the shortcut for a key pressed inside <paramref name="owner" />. True if it did something.</summary>
    internal static bool HandleKey(Control owner, Key key, KeyModifiers modifiers, Visual? source)
    {
        if (KeyMap.Filter.Matches(key, modifiers))
        {
            if (IsSetCloser(FilterBoxProperty, owner, source)) return false;
            if (GetFilterBox(owner) is not { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } box) return false;
            if (box is FilterBar bar) return bar.FocusSearch();
            box.Focus();
            (box as TextBox)?.SelectAll();
            return true;
        }

        AvaloniaProperty? action = null;
        if (KeyMap.Create.Matches(key, modifiers)) action = AddCommandProperty;
        else if (KeyMap.CreateSecondary.Matches(key, modifiers)) action = SecondaryAddCommandProperty;
        else if (KeyMap.Refresh.Matches(key, modifiers)) action = ReloadCommandProperty;
        else if (!TakesEditingKeys(source, owner))
            // Editing keys: on a text box, button, check box or combo box they belong to that control.
            action = KeyMap.Edit.Matches(key, modifiers) ? EditCommandProperty
                : KeyMap.Delete.Matches(key, modifiers) ? DeleteCommandProperty
                : KeyMap.Open.Matches(key, modifiers) ? OpenCommandProperty
                : null;

        return action is not null && !IsSetCloser(action, owner, source) && Run(owner.GetValue(action) as ICommand);
    }

    /// <summary>Runs the open command for a double-click inside <paramref name="owner" />, if it was on a row.</summary>
    internal static bool HandleDoubleTap(Control owner, Visual? source) =>
        !IsSetCloser(OpenCommandProperty, owner, source) && IsOnRow(source, owner) && Run(GetOpenCommand(owner));

    /// <summary>
    ///     True if <paramref name="source" /> is in a grid row or list item of <paramref name="owner" /> and not on
    ///     a control inside the row that takes the click itself (a column header is not a row).
    /// </summary>
    internal static bool IsOnRow(Visual? source, Visual owner)
    {
        for (var visual = source; visual is not null && !ReferenceEquals(visual, owner); visual = visual.GetVisualParent())
        {
            if (visual is Button or ToggleButton or TextBox) return false;
            if (visual is TreeDataGridRow or ListBoxItem) return true;
        }

        return false;
    }

    /// <summary>
    ///     True when a control between the source and the owner sets the same shortcut itself: the inner one wins
    ///     for that shortcut, and the owner still handles the shortcuts the inner control leaves out.
    /// </summary>
    private static bool IsSetCloser(AvaloniaProperty shortcut, Control owner, Visual? source)
    {
        for (var visual = source; visual is not null && !ReferenceEquals(visual, owner); visual = visual.GetVisualParent())
            if (visual is Control control && control.GetValue(shortcut) is not null)
                return true;
        return false;
    }

    /// <summary>
    ///     True if <paramref name="source" /> is, or is inside, a control between it and <paramref name="owner" />
    ///     that uses Enter, Delete or F2 itself: a text box, a button (a check box and a radio button are toggle
    ///     buttons), or a combo box.
    /// </summary>
    internal static bool TakesEditingKeys(Visual? source, Visual owner)
    {
        for (var visual = source; visual is not null && !ReferenceEquals(visual, owner); visual = visual.GetVisualParent())
            if (visual is TextBox or Button or ToggleButton or ComboBox)
                return true;
        return false;
    }

    private static bool Run(ICommand? command)
    {
        if (command is null || !command.CanExecute(null)) return false;
        command.Execute(null);
        return true;
    }
}
