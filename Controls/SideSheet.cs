using System;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
/// Side sheet (standards S4): a docked right-hand panel for editing a record beside its list. It sits in the page's own
/// layout (a grid column), so the page's content moves aside instead of being covered. The look is the control theme in
/// <c>Controls/SideSheet.axaml</c>.
/// <para>Anatomy: a header with the <see cref="Title"/>, an optional one-line <see cref="Lead"/>, the ⋯ menu
/// (<see cref="MenuItems"/>: destructive and rare actions, e.g. Delete) and Close; the scrolling body (<c>Content</c>,
/// usually the editor's fields as their own view); and the footer in the fixed order: status on the left
/// (<see cref="Message"/>, else "Unsaved changes" while <see cref="IsDirty"/>), Cancel, the optional
/// <see cref="Secondary"/> buttons, then the one Primary button.</para>
/// <para>Keys, while the focus is inside the sheet: Ctrl+S and Ctrl+Enter (Cmd on a Mac) run the Primary command (after a
/// date still being typed is taken, like a dialog's Ctrl+S); Esc closes. Closing (Esc, Close or Cancel) runs
/// <see cref="CancelCommand"/> straight away when nothing changed; with <see cref="IsDirty"/> it first swaps the footer
/// for "Discard your unsaved changes?" with Keep Editing and Discard (Esc again keeps editing). An open drop-down in the
/// sheet gets Esc first. Opening the sheet moves the focus to its first text box.</para>
/// <para>Use it from a page: hold the editor in a <c>SideSheetState&lt;TEditor&gt;</c> on the page view model, bind
/// <see cref="IsOpen"/>, the texts and the commands to <c>Sheet.Editor</c>, and put the editor's fields view in the body
/// with <c>DataContext="{Binding Sheet.Editor}"</c>. In an Auto grid column give it
/// <c>Width="{DynamicResource SideSheetWidth}"</c>; in a star column (taking the place of a detail pane) leave the width
/// to the column. Test Equipment's instrument editor is the worked example.</para>
/// </summary>
public class SideSheet : ContentControl
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<SideSheet, bool>(nameof(IsOpen));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<SideSheet, string?>(nameof(Title));

    public static readonly StyledProperty<string?> LeadProperty =
        AvaloniaProperty.Register<SideSheet, string?>(nameof(Lead));

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<SideSheet, string?>(nameof(Message));

    public static readonly StyledProperty<bool> IsDirtyProperty =
        AvaloniaProperty.Register<SideSheet, bool>(nameof(IsDirty));

    public static readonly StyledProperty<string> CancelTextProperty =
        AvaloniaProperty.Register<SideSheet, string>(nameof(CancelText), "Cancel");

    public static readonly StyledProperty<ICommand?> CancelCommandProperty =
        AvaloniaProperty.Register<SideSheet, ICommand?>(nameof(CancelCommand));

    public static readonly StyledProperty<string?> PrimaryTextProperty =
        AvaloniaProperty.Register<SideSheet, string?>(nameof(PrimaryText), "Save");

    public static readonly StyledProperty<LucideIconKind> PrimaryIconProperty =
        AvaloniaProperty.Register<SideSheet, LucideIconKind>(nameof(PrimaryIcon), LucideIconKind.Save);

    public static readonly StyledProperty<ICommand?> PrimaryCommandProperty =
        AvaloniaProperty.Register<SideSheet, ICommand?>(nameof(PrimaryCommand));

    public static readonly StyledProperty<bool> IsPrimaryEnabledProperty =
        AvaloniaProperty.Register<SideSheet, bool>(nameof(IsPrimaryEnabled), true);

    public static readonly StyledProperty<object?> SecondaryProperty =
        AvaloniaProperty.Register<SideSheet, object?>(nameof(Secondary));

    public static readonly DirectProperty<SideSheet, bool> IsConfirmingDiscardProperty =
        AvaloniaProperty.RegisterDirect<SideSheet, bool>(nameof(IsConfirmingDiscard), s => s.IsConfirmingDiscard);

    public static readonly DirectProperty<SideSheet, bool> ShowsUnsavedHintProperty =
        AvaloniaProperty.RegisterDirect<SideSheet, bool>(nameof(ShowsUnsavedHint), s => s.ShowsUnsavedHint);

    public static readonly DirectProperty<SideSheet, bool> HasMenuProperty =
        AvaloniaProperty.RegisterDirect<SideSheet, bool>(nameof(HasMenu), s => s.HasMenu);

    private bool _isConfirmingDiscard;
    private bool _showsUnsavedHint;
    private bool _hasMenu;

    static SideSheet()
    {
        // Closed is collapsed: the column it sits in gives its room back to the page.
        IsVisibleProperty.OverrideDefaultValue<SideSheet>(false);
    }

    public SideSheet()
    {
        RequestCloseCommand = new RelayCommand(RequestClose);
        KeepEditingCommand = new RelayCommand(KeepEditing);
        DiscardCommand = new RelayCommand(Discard);
        MenuItems.CollectionChanged += (_, _) => SetAndRaise(HasMenuProperty, ref _hasMenu, MenuItems.Count > 0);

        var save = new SaveKeyCommand(this);
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Enter, KeyModifiers.Control), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Enter, KeyModifiers.Meta), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new EscapeKeyCommand(this) });
    }

    /// <summary>Shows the sheet (collapsed when false, so the page takes the room back).</summary>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <summary>The header's title: what is edited ("Edit Test Equipment").</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>An optional one-line lead under the title.</summary>
    public string? Lead
    {
        get => GetValue(LeadProperty);
        set => SetValue(LeadProperty, value);
    }

    /// <summary>The validation or status message, on the left of the footer in the ErrorText style.</summary>
    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>The editor has unsaved changes: closing asks first, and the footer says "Unsaved changes".</summary>
    public bool IsDirty
    {
        get => GetValue(IsDirtyProperty);
        set => SetValue(IsDirtyProperty, value);
    }

    /// <summary>"Cancel" on editors (the default), "Close" on a read-only sheet.</summary>
    public string CancelText
    {
        get => GetValue(CancelTextProperty);
        set => SetValue(CancelTextProperty, value);
    }

    /// <summary>Closes the sheet without saving (the editor's Cancel). Esc, Close and Cancel all end here.</summary>
    public ICommand? CancelCommand
    {
        get => GetValue(CancelCommandProperty);
        set => SetValue(CancelCommandProperty, value);
    }

    /// <summary>The Primary button's label: the action ("Save Changes", "Add Instrument").</summary>
    public string? PrimaryText
    {
        get => GetValue(PrimaryTextProperty);
        set => SetValue(PrimaryTextProperty, value);
    }

    public LucideIconKind PrimaryIcon
    {
        get => GetValue(PrimaryIconProperty);
        set => SetValue(PrimaryIconProperty, value);
    }

    /// <summary>What the Primary button, Ctrl+S and Ctrl+Enter run; with none the Primary button is hidden.</summary>
    public ICommand? PrimaryCommand
    {
        get => GetValue(PrimaryCommandProperty);
        set => SetValue(PrimaryCommandProperty, value);
    }

    /// <summary>False greys out the Primary button (and its keys) while saving is not possible yet.</summary>
    public bool IsPrimaryEnabled
    {
        get => GetValue(IsPrimaryEnabledProperty);
        set => SetValue(IsPrimaryEnabledProperty, value);
    }

    /// <summary>Secondary footer buttons (Outline), shown between Cancel and the Primary button.</summary>
    public object? Secondary
    {
        get => GetValue(SecondaryProperty);
        set => SetValue(SecondaryProperty, value);
    }

    /// <summary>The header's ⋯ menu (MenuItems); the button shows only when there is at least one.</summary>
    public AvaloniaList<object> MenuItems { get; } = new();

    public bool HasMenu => _hasMenu;

    /// <summary>The footer asks "Discard your unsaved changes?" instead of showing its buttons.</summary>
    public bool IsConfirmingDiscard
    {
        get => _isConfirmingDiscard;
        private set => SetAndRaise(IsConfirmingDiscardProperty, ref _isConfirmingDiscard, value);
    }

    /// <summary>"Unsaved changes" shows on the left of the footer (dirty, and no message to show instead).</summary>
    public bool ShowsUnsavedHint => _showsUnsavedHint;

    /// <summary>Close, Cancel and Esc: ask first when there are unsaved changes, else run <see cref="CancelCommand"/>.</summary>
    public ICommand RequestCloseCommand { get; }

    public ICommand KeepEditingCommand { get; }

    public ICommand DiscardCommand { get; }

    /// <summary>Closes the sheet as Esc, Close and Cancel do.</summary>
    public void RequestClose()
    {
        if (IsConfirmingDiscard) return;
        if (IsDirty)
        {
            IsConfirmingDiscard = true;
            Dispatcher.UIThread.Post(() => FindPart<Button>("PART_KeepEditingButton")?.Focus(), DispatcherPriority.Loaded);
            return;
        }

        RunCancel();
    }

    private void KeepEditing()
    {
        IsConfirmingDiscard = false;
        FocusFirst();
    }

    private void Discard()
    {
        IsConfirmingDiscard = false;
        RunCancel();
    }

    private void RunCancel()
    {
        if (CancelCommand is { } cancel && cancel.CanExecute(null)) cancel.Execute(null);
    }

    /// <summary>The ⋯ menu lists <see cref="MenuItems"/>; it is made here, not in the template, so its items keep the sheet's data context.</summary>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_MenuButton") is { } menu)
            menu.Flyout = new MenuFlyout { ItemsSource = MenuItems, Placement = PlacementMode.BottomEdgeAlignedRight };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty)
        {
            IsConfirmingDiscard = false;
            IsVisible = IsOpen;
            if (IsOpen) Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
        }
        else if (change.Property == ContentProperty && IsOpen)
        {
            // Another record opened in the open sheet: start again from its first box.
            IsConfirmingDiscard = false;
            Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
        }

        if (change.Property == IsDirtyProperty || change.Property == MessageProperty)
        {
            if (!IsDirty) IsConfirmingDiscard = false;
            SetAndRaise(ShowsUnsavedHintProperty, ref _showsUnsavedHint, IsDirty && string.IsNullOrWhiteSpace(Message));
        }
    }

    /// <summary>Moves the focus to the first text box in the body, else the Primary or Cancel button.</summary>
    internal void FocusFirst()
    {
        if (!IsOpen || !IsEffectivelyVisible) return;
        InputElement? target = this.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && !t.IsReadOnly);
        if (target is null)
        {
            var primary = FindPart<Button>("PART_PrimaryButton");
            target = primary is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ? primary : FindPart<Button>("PART_CancelButton");
        }

        target?.Focus();
    }

    private T? FindPart<T>(string name) where T : Control =>
        this.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    /// <summary>Ctrl+S and Ctrl+Enter: always taken (never reach the page), save only when the Primary button allows it.</summary>
    private sealed class SaveKeyCommand(SideSheet sheet) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => sheet.IsOpen;

        public void Execute(object? parameter)
        {
            if (sheet.IsConfirmingDiscard || !sheet.IsPrimaryEnabled || sheet.PrimaryCommand is not { } save) return;
            if (!DateField.CommitPending(sheet)) return;
            if (save.CanExecute(null)) save.Execute(null);
        }
    }

    /// <summary>Esc: left to an open drop-down; keeps editing while the discard question shows; else closes.</summary>
    private sealed class EscapeKeyCommand(SideSheet sheet) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => sheet.IsOpen && !DialogKeys.HasOpenDropDown(sheet);

        public void Execute(object? parameter)
        {
            if (sheet.IsConfirmingDiscard) sheet.KeepEditing();
            else sheet.RequestClose();
        }
    }
}
