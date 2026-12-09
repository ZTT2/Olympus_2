using System;
using System.Globalization;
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
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// Editor frame (standards S11): the one frame for large editors (the report designer, Test Suites' designer, shielding
/// design and verification, the dose report editor, reference models). It wraps the editor; it never replaces it: the
/// editor's own surface (a WYSIWYG page canvas, a worksheet, a floor plan) is the <c>Content</c> and keeps its own
/// toolbars and scrolling. The look is the control theme in <c>Controls/EditorFrame.axaml</c>.
/// <para>Anatomy, all in one header above the editor: Back with the path (<see cref="BackText"/>, e.g. "Dosimetry · North
/// Clinic"); the <see cref="Title"/> with the state pill (<see cref="StateText"/> in <see cref="StateTone"/>); the save-state
/// line (<see cref="SaveStateText"/>: "Unsaved changes, last saved 14:02", or the <see cref="Message"/> in the ErrorText
/// style when there is one); on the right the optional <see cref="Secondary"/> buttons, the ⋯ menu (<see cref="MenuItems"/>)
/// and the one Primary button, whose text follows the editor's stage (Save, Sign, Publish).</para>
/// <para>Keys, while the focus is inside the frame (an editor's own handler of the same key wins): Ctrl+S (Cmd+S) runs
/// <see cref="SaveCommand"/>, or the Primary command when there is no separate save (after a date still being typed is
/// taken); Esc goes back unless <see cref="BackOnEscape"/> is off (an open drop-down gets Esc first). Going back (Esc or the
/// Back button) runs <see cref="BackCommand"/> straight away when nothing changed; with <see cref="IsDirty"/> the header
/// first asks "Discard your unsaved changes?" with Keep Editing and Discard (Esc again keeps editing). The frame moves the
/// focus to its first text box when it is shown, unless the focus is already inside.</para>
/// <para>Use it from a page: make the editor view's root (or the editor area of the page) an EditorFrame and bind its
/// texts and commands to the editor's view model; the editor's own layout goes inside as the content. The dose report
/// editor (Views/DoseReportEditorView.axaml) is the worked example.</para>
/// </summary>
public class EditorFrame : ContentControl
{
    public static readonly StyledProperty<string?> BackTextProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(BackText), "Back");

    public static readonly StyledProperty<ICommand?> BackCommandProperty =
        AvaloniaProperty.Register<EditorFrame, ICommand?>(nameof(BackCommand));

    public static readonly StyledProperty<bool> BackOnEscapeProperty =
        AvaloniaProperty.Register<EditorFrame, bool>(nameof(BackOnEscape), true);

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(Title));

    public static readonly StyledProperty<string?> StateTextProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(StateText));

    public static readonly StyledProperty<string?> StateToneProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(StateTone), StatusBadgeCell.Neutral);

    public static readonly StyledProperty<bool> IsDirtyProperty =
        AvaloniaProperty.Register<EditorFrame, bool>(nameof(IsDirty));

    public static readonly StyledProperty<bool> IsSavingProperty =
        AvaloniaProperty.Register<EditorFrame, bool>(nameof(IsSaving));

    public static readonly StyledProperty<DateTime?> LastSavedProperty =
        AvaloniaProperty.Register<EditorFrame, DateTime?>(nameof(LastSaved));

    public static readonly StyledProperty<string?> CleanTextProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(CleanText), "No unsaved changes");

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(Message));

    public static readonly StyledProperty<string?> PrimaryTextProperty =
        AvaloniaProperty.Register<EditorFrame, string?>(nameof(PrimaryText), "Save");

    public static readonly StyledProperty<LucideIconKind> PrimaryIconProperty =
        AvaloniaProperty.Register<EditorFrame, LucideIconKind>(nameof(PrimaryIcon), LucideIconKind.Save);

    public static readonly StyledProperty<ICommand?> PrimaryCommandProperty =
        AvaloniaProperty.Register<EditorFrame, ICommand?>(nameof(PrimaryCommand));

    public static readonly StyledProperty<bool> IsPrimaryEnabledProperty =
        AvaloniaProperty.Register<EditorFrame, bool>(nameof(IsPrimaryEnabled), true);

    public static readonly StyledProperty<string> PrimaryKeysProperty =
        AvaloniaProperty.Register<EditorFrame, string>(nameof(PrimaryKeys), KeyMap.EditorSave.Keys[0]);

    public static readonly StyledProperty<ICommand?> SaveCommandProperty =
        AvaloniaProperty.Register<EditorFrame, ICommand?>(nameof(SaveCommand));

    public static readonly StyledProperty<object?> SecondaryProperty =
        AvaloniaProperty.Register<EditorFrame, object?>(nameof(Secondary));

    public static readonly DirectProperty<EditorFrame, string?> SaveStateTextProperty =
        AvaloniaProperty.RegisterDirect<EditorFrame, string?>(nameof(SaveStateText), f => f.SaveStateText);

    public static readonly DirectProperty<EditorFrame, bool> IsConfirmingDiscardProperty =
        AvaloniaProperty.RegisterDirect<EditorFrame, bool>(nameof(IsConfirmingDiscard), f => f.IsConfirmingDiscard);

    public static readonly DirectProperty<EditorFrame, bool> HasMenuProperty =
        AvaloniaProperty.RegisterDirect<EditorFrame, bool>(nameof(HasMenu), f => f.HasMenu);

    public static readonly DirectProperty<EditorFrame, string> BackTipProperty =
        AvaloniaProperty.RegisterDirect<EditorFrame, string>(nameof(BackTip), f => f.BackTip);

    private string _backTip = KeyMap.Tip("Back", KeyMap.EditorBack);
    private string? _saveStateText;
    private bool _isConfirmingDiscard;
    private bool _hasMenu;

    public EditorFrame()
    {
        RequestBackCommand = new RelayCommand(RequestBack);
        KeepEditingCommand = new RelayCommand(KeepEditing);
        DiscardCommand = new RelayCommand(Discard);
        MenuItems.CollectionChanged += (_, _) => SetAndRaise(HasMenuProperty, ref _hasMenu, MenuItems.Count > 0);

        var save = new SaveKeyCommand(this);
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta), Command = save });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new EscapeKeyCommand(this) });
        Loaded += (_, _) => Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
        UpdateSaveState();
    }

    /// <summary>The Back button's text: where Back goes, with the path ("Dosimetry · North Clinic"). Default "Back".</summary>
    public string? BackText
    {
        get => GetValue(BackTextProperty);
        set => SetValue(BackTextProperty, value);
    }

    /// <summary>Leaves the editor without saving (the editor's Cancel or Close). Back and Esc end here.</summary>
    public ICommand? BackCommand
    {
        get => GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }

    /// <summary>Esc goes back (the default). Turn it off for an editor whose surface uses Esc itself.</summary>
    public bool BackOnEscape
    {
        get => GetValue(BackOnEscapeProperty);
        set => SetValue(BackOnEscapeProperty, value);
    }

    /// <summary>The editor's title: what is edited ("Edit Dose Report").</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The state pill's word (Draft, Published, Signed, New); no pill when empty.</summary>
    public string? StateText
    {
        get => GetValue(StateTextProperty);
        set => SetValue(StateTextProperty, value);
    }

    /// <summary>The state pill's tone: Ok, Warn, Bad, Info or Neutral (standards S5).</summary>
    public string? StateTone
    {
        get => GetValue(StateToneProperty);
        set => SetValue(StateToneProperty, value);
    }

    /// <summary>The editor has unsaved changes: going back asks first, and the save-state line says so.</summary>
    public bool IsDirty
    {
        get => GetValue(IsDirtyProperty);
        set => SetValue(IsDirtyProperty, value);
    }

    /// <summary>A save is running: the save-state line says "Saving…".</summary>
    public bool IsSaving
    {
        get => GetValue(IsSavingProperty);
        set => SetValue(IsSavingProperty, value);
    }

    /// <summary>When the editor last saved (local time), for the save-state line; null when it has not saved yet.</summary>
    public DateTime? LastSaved
    {
        get => GetValue(LastSavedProperty);
        set => SetValue(LastSavedProperty, value);
    }

    /// <summary>The save-state line with no changes and no last save ("Not saved yet" on a new record). Default "No unsaved changes".</summary>
    public string? CleanText
    {
        get => GetValue(CleanTextProperty);
        set => SetValue(CleanTextProperty, value);
    }

    /// <summary>A validation or failure message; it takes the save-state line's place, in the ErrorText style.</summary>
    public string? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>The Primary button's text, which follows the editor's stage: Save, Sign, Publish.</summary>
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

    /// <summary>What the Primary button runs; with none the button is hidden.</summary>
    public ICommand? PrimaryCommand
    {
        get => GetValue(PrimaryCommandProperty);
        set => SetValue(PrimaryCommandProperty, value);
    }

    /// <summary>False greys out the Primary button (and Ctrl+S when it saves through the Primary command).</summary>
    public bool IsPrimaryEnabled
    {
        get => GetValue(IsPrimaryEnabledProperty);
        set => SetValue(IsPrimaryEnabledProperty, value);
    }

    /// <summary>The Primary button's key, named in its tooltip: "Ctrl+S" (the default), "Ctrl+P" for Publish.</summary>
    public string PrimaryKeys
    {
        get => GetValue(PrimaryKeysProperty);
        set => SetValue(PrimaryKeysProperty, value);
    }

    /// <summary>What Ctrl+S runs when the stage's primary is not Save (Publish, Sign); null: Ctrl+S runs the Primary command.</summary>
    public ICommand? SaveCommand
    {
        get => GetValue(SaveCommandProperty);
        set => SetValue(SaveCommandProperty, value);
    }

    /// <summary>Secondary header buttons (Secondary or Ghost style), shown left of the ⋯ menu and the Primary button.</summary>
    public object? Secondary
    {
        get => GetValue(SecondaryProperty);
        set => SetValue(SecondaryProperty, value);
    }

    /// <summary>The header's ⋯ menu: rare and destructive actions; the button shows only when there is at least one.</summary>
    public AvaloniaList<object> MenuItems { get; } = new();

    public bool HasMenu => _hasMenu;

    /// <summary>The Back button's tooltip: "Back (Esc)", or "Back" when <see cref="BackOnEscape"/> is off.</summary>
    public string BackTip => _backTip;

    /// <summary>The save-state line, worked out from <see cref="IsDirty"/>, <see cref="IsSaving"/>, <see cref="LastSaved"/> and <see cref="CleanText"/>.</summary>
    public string? SaveStateText => _saveStateText;

    /// <summary>The header asks "Discard your unsaved changes?" instead of showing its buttons.</summary>
    public bool IsConfirmingDiscard
    {
        get => _isConfirmingDiscard;
        private set => SetAndRaise(IsConfirmingDiscardProperty, ref _isConfirmingDiscard, value);
    }

    /// <summary>Back and Esc: ask first when there are unsaved changes, else run <see cref="BackCommand"/>.</summary>
    public ICommand RequestBackCommand { get; }

    public ICommand KeepEditingCommand { get; }

    public ICommand DiscardCommand { get; }

    /// <summary>
    /// The save-state line (standards S11): "Saving…", "Unsaved changes, last saved 14:02", "Unsaved changes", "Saved 14:02",
    /// else <paramref name="cleanText"/>. A save on another day shows its date ("Saved 8 Dec 2026 14:02").
    /// </summary>
    public static string? DescribeSaveState(bool dirty, bool saving, DateTime? lastSaved, string? cleanText, DateTime now)
    {
        if (saving) return "Saving…";
        var when = lastSaved is { } t
            ? t.ToString(t.Date == now.Date ? "HH:mm" : "d MMM yyyy HH:mm", CultureInfo.CurrentCulture)
            : null;
        if (dirty) return when is null ? "Unsaved changes" : $"Unsaved changes, last saved {when}";
        return when is null ? cleanText : $"Saved {when}";
    }

    /// <summary>Goes back as Esc and the Back button do.</summary>
    public void RequestBack()
    {
        if (IsConfirmingDiscard) return;
        if (IsDirty)
        {
            IsConfirmingDiscard = true;
            Dispatcher.UIThread.Post(() => FindPart<Button>("PART_KeepEditingButton")?.Focus(), DispatcherPriority.Loaded);
            return;
        }

        RunBack();
    }

    private void KeepEditing()
    {
        IsConfirmingDiscard = false;
        FocusFirst(force: true);
    }

    private void Discard()
    {
        IsConfirmingDiscard = false;
        RunBack();
    }

    private void RunBack()
    {
        if (BackCommand is { } back && back.CanExecute(null)) back.Execute(null);
    }

    /// <summary>The ⋯ menu lists <see cref="MenuItems"/>; it is made here, not in the template, so its items keep the frame's data context.</summary>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_MenuButton") is { } menu)
            menu.Flyout = new MenuFlyout { ItemsSource = MenuItems, Placement = PlacementMode.BottomEdgeAlignedRight };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsDirtyProperty && !IsDirty) IsConfirmingDiscard = false;
        if (change.Property == BackOnEscapeProperty)
            SetAndRaise(BackTipProperty, ref _backTip, BackOnEscape ? KeyMap.Tip("Back", KeyMap.EditorBack) : "Back");
        if (change.Property == IsDirtyProperty || change.Property == IsSavingProperty || change.Property == LastSavedProperty ||
            change.Property == CleanTextProperty)
            UpdateSaveState();
    }

    private void UpdateSaveState() =>
        SetAndRaise(SaveStateTextProperty, ref _saveStateText, DescribeSaveState(IsDirty, IsSaving, LastSaved, CleanText, DateTime.Now));

    /// <summary>Moves the focus to the first text box in the editor, else the Primary or Back button; nothing if the focus is already inside.</summary>
    internal void FocusFirst() => FocusFirst(force: false);

    private void FocusFirst(bool force)
    {
        if (!IsEffectivelyVisible || (!force && IsKeyboardFocusWithin)) return;
        InputElement? target = this.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && t.IsEffectivelyEnabled && !t.IsReadOnly);
        if (target is null)
        {
            var primary = FindPart<Button>("PART_PrimaryButton");
            target = primary is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ? primary : FindPart<Button>("PART_BackButton");
        }

        target?.Focus();
    }

    private T? FindPart<T>(string name) where T : Control =>
        this.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    /// <summary>Ctrl+S: always taken (never reaches the page behind); saves unless the discard question shows or saving is not allowed.</summary>
    private sealed class SaveKeyCommand(EditorFrame frame) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            if (frame.IsConfirmingDiscard) return;
            var save = frame.SaveCommand;
            if (save is null)
            {
                if (!frame.IsPrimaryEnabled) return;
                save = frame.PrimaryCommand;
            }

            if (save is null || !DateField.CommitPending(frame)) return;
            if (save.CanExecute(null)) save.Execute(null);
        }
    }

    /// <summary>Esc: left to an open drop-down and to editors that turn it off; keeps editing while the discard question shows; else goes back.</summary>
    private sealed class EscapeKeyCommand(EditorFrame frame) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) =>
            (frame.BackOnEscape || frame.IsConfirmingDiscard) && !DialogKeys.HasOpenDropDown(frame);

        public void Execute(object? parameter)
        {
            if (frame.IsConfirmingDiscard) frame.KeepEditing();
            else frame.RequestBack();
        }
    }
}
