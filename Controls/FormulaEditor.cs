using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// A colour-coded formula text editor (formula guide; theme in <c>Controls/FormulaEditor.axaml</c>).
/// A TextBox with transparent text (<c>PART_Input</c>) lies exactly over a TextBlock
/// (<c>PART_Highlight</c>) that draws the same text in Runs coloured from
/// <see cref="FormulaEditorModel.Highlight(string, ValidationContext?)"/>: reference braces
/// in the reference hue at 60 % opacity, the bracket pair at the caret underlined, errors underlined
/// in the error colour. Tokens are recoloured on every keystroke; validation against
/// <see cref="Context"/> runs 150 ms after typing stops and fills <see cref="Errors"/>.
/// <para>
/// The text is kept exactly as typed: the suite lexer reads characters such as <c>×</c>, <c>≤</c> and
/// curly quotes in place, so token and error positions always match the text on screen.
/// </para>
/// <para>
/// Keys: Ctrl+Space opens completions (<c>{</c> and <c>.</c> open them automatically), Up/Down choose,
/// Enter or Tab accepts, Escape closes; Ctrl+. applies the fix of the error at the caret; Ctrl+Enter
/// raises <see cref="FormulaChanged"/>. Hovering an error shows its message; clicking that tooltip
/// applies the error's replacement when it has one.
/// </para>
/// </summary>
[TemplatePart("PART_Input", typeof(TextBox))]
[TemplatePart("PART_Highlight", typeof(TextBlock))]
[TemplatePart("PART_Completions", typeof(Popup))]
[TemplatePart("PART_CompletionList", typeof(ListBox))]
[TemplatePart("PART_ErrorPopup", typeof(Popup))]
[TemplatePart("PART_ErrorTip", typeof(Border))]
public sealed class FormulaEditor : TemplatedControl, IKeepsCtrlSpace
{
    /// <summary>Ctrl+Space completes the word at the caret, so the command bar leaves the key to a formula box.</summary>
    bool IKeepsCtrlSpace.KeepsCtrlSpace(object? source) => true;

    /// <summary>The formula source (two-way).</summary>
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<FormulaEditor, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// What the formula is checked against (its part, the test's inputs, the suite's constants and tests,
    /// unit attributes), also used for completions; null = only parse errors are shown and no names are offered.
    /// </summary>
    public static readonly StyledProperty<ValidationContext?> ContextProperty =
        AvaloniaProperty.Register<FormulaEditor, ValidationContext?>(nameof(Context));

    /// <summary>
    /// Output: the validator's problems for the current text (empty for blank text), for a Problems
    /// strip. Set by the editor only; bind with Mode=OneWayToSource.
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<FormulaError>> ErrorsProperty =
        AvaloniaProperty.Register<FormulaEditor, IReadOnlyList<FormulaError>>(nameof(Errors),
            Array.Empty<FormulaError>());

    private static readonly TimeSpan ValidationDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan TipCloseDelay = TimeSpan.FromMilliseconds(400);
    private const double BraceOpacity = 0.6;

    private TextBox? _input;
    private bool _caretChosen;   // the box had the focus once, so its caret is where the person put it
    private TextBlock? _highlight;
    private Popup? _completionPopup;
    private ListBox? _completionList;
    private Popup? _errorPopup;
    private Border? _errorTip;
    private TextBlock? _errorText;
    private TextBlock? _errorFix;

    private DispatcherTimer? _validationTimer;
    private DispatcherTimer? _tipCloseTimer;

    private IReadOnlyList<HighlightRun> _runs = Array.Empty<HighlightRun>();
    private string _runsText = string.Empty;
    private string _lastText = string.Empty;
    private bool _insertedOneChar;
    private bool _suppressSpace;
    private bool _pointerInTip;
    private bool _syncingInput;
    private FormulaError? _tipError;

    public FormulaEditor()
    {
        WritingAids.SetOff(this, true);   // a formula is not prose: no spell check, no ;shortcuts (and so for the box inside)
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnPreviewTextInput, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnPreviewPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        PointerExited += (_, _) => ScheduleTipClose();
        // Recolour from the other variant's brushes when the app switches between dark and light.
        ActualThemeVariantChanged += (_, _) => RebuildHighlight();
        // A theme that keeps the variant (Dark to Nord Dark) changes the colours too: see ThemeService.Changed.
        _themeChanged = RebuildHighlight;
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public ValidationContext? Context
    {
        get => GetValue(ContextProperty);
        set => SetValue(ContextProperty, value);
    }

    public IReadOnlyList<FormulaError> Errors
    {
        get => GetValue(ErrorsProperty);
        private set => SetCurrentValue(ErrorsProperty, value);
    }

    /// <summary>Raised on Ctrl+Enter (callers use it to reformat or apply the formula).</summary>
    public event EventHandler? FormulaChanged;

    /// <summary>
    /// Pick From Page (redesign C1, stage 2): puts <paramref name="reference"/> in at the caret (the box keeps its caret when the focus
    /// left it for the page), replacing a selection. After a value (a number, a name, a closing brace or bracket) it adds ", " first,
    /// so a click after <c>max(a</c> gives <c>max(a, b</c>. The caret ends after the reference and the box takes the focus back.
    /// </summary>
    public void InsertReference(string reference)
    {
        var text = Text ?? string.Empty;
        var start = text.Length;
        var end = start;
        // A box that never had the focus has no caret the person chose (it sits at 0): the reference goes at the end.
        if (_input is not null && _caretChosen)
        {
            var a = Math.Clamp(Math.Min(_input.SelectionStart, _input.SelectionEnd), 0, text.Length);
            var b = Math.Clamp(Math.Max(_input.SelectionStart, _input.SelectionEnd), 0, text.Length);
            if (b > a) { start = a; end = b; }
            else start = end = Math.Clamp(_input.CaretIndex, 0, text.Length);
        }
        var before = text[..start].TrimEnd();
        var last = before.Length > 0 ? before[^1] : '\0';
        // Inside a bracket a value before or after is joined with ", " (a function's next argument); outside one a space only.
        var inBracket = before.Count(c => c == '(') > before.Count(c => c == ')');
        var afterValue = char.IsLetterOrDigit(last) || last is '}' or ')' or ']' or '"';
        var joiner = afterValue ? inBracket ? ", " : " " : before.Length < start || last is '\0' or '(' or '{' or '[' ? string.Empty : " ";
        var after = text[end..].TrimStart();
        var next = after.Length > 0 ? after[0] : '\0';
        var trailer = char.IsLetterOrDigit(next) || next is '{' or '(' or '"' ? inBracket ? ", " : " " : string.Empty;
        var inserted = joiner + reference + trailer;
        SetCurrentValue(TextProperty, text[..start] + inserted + text[end..]);
        SyncInputText();
        if (_input is null) return;
        _input.CaretIndex = start + joiner.Length + reference.Length;
        _input.SelectionStart = _input.SelectionEnd = _input.CaretIndex;
        _input.Focus();
    }

    // ------------------------------------------------------------------ template

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_input is not null) { _input.PropertyChanged -= OnInputPropertyChanged; _input.GotFocus -= OnInputGotFocus; }
        if (_completionList is not null) _completionList.Tapped -= OnCompletionTapped;
        if (_errorTip is not null)
        {
            _errorTip.PointerPressed -= OnErrorTipPressed;
            _errorTip.PointerEntered -= OnErrorTipEntered;
            _errorTip.PointerExited -= OnErrorTipExited;
        }

        _input = e.NameScope.Find<TextBox>("PART_Input");
        _highlight = e.NameScope.Find<TextBlock>("PART_Highlight");
        _completionPopup = e.NameScope.Find<Popup>("PART_Completions");
        _completionList = e.NameScope.Find<ListBox>("PART_CompletionList");
        _errorPopup = e.NameScope.Find<Popup>("PART_ErrorPopup");
        _errorTip = e.NameScope.Find<Border>("PART_ErrorTip");
        _errorText = e.NameScope.Find<TextBlock>("PART_ErrorText");
        _errorFix = e.NameScope.Find<TextBlock>("PART_ErrorFix");

        if (_input is not null)
        {
            // Synchronised in code rather than by a template binding, so a caller's binding on Text
            // is never replaced by a value written back from the template.
            SyncInputText();
            _input.PropertyChanged += OnInputPropertyChanged;
            _input.GotFocus += OnInputGotFocus;
        }
        if (_completionList is not null) _completionList.Tapped += OnCompletionTapped;
        if (_errorTip is not null)
        {
            _errorTip.PointerPressed += OnErrorTipPressed;
            _errorTip.PointerEntered += OnErrorTipEntered;
            _errorTip.PointerExited += OnErrorTipExited;
        }
        if (_completionPopup is not null) _completionPopup.PlacementTarget = _input;
        if (_errorPopup is not null) _errorPopup.PlacementTarget = _input;

        RebuildHighlight();
    }

    private readonly Action _themeChanged;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.Changed += _themeChanged;
        // A validation still pending when the editor was detached (its timer was stopped) is not lost.
        if (!string.IsNullOrEmpty(Text)) ValidateNow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.Changed -= _themeChanged;
        _validationTimer?.Stop();
        _tipCloseTimer?.Stop();
        CloseCompletions();
        CloseTip();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty) OnTextChanged();
        else if (change.Property == ContextProperty) ScheduleValidation();
    }

    private void OnInputGotFocus(object? sender, FocusChangedEventArgs e) => _caretChosen = true;

    private void OnInputPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty && !_syncingInput && _input is not null)
        {
            var typed = _input.Text ?? string.Empty;
            if (!string.Equals(typed, Text ?? string.Empty, StringComparison.Ordinal))
                SetCurrentValue(TextProperty, typed);
        }
        // The underlined bracket pair follows the caret.
        else if (e.Property == TextBox.CaretIndexProperty) RebuildHighlight();
    }

    private void SyncInputText()
    {
        if (_input is null) return;
        var text = Text ?? string.Empty;
        if (string.Equals(_input.Text ?? string.Empty, text, StringComparison.Ordinal)) return;
        _syncingInput = true;
        try
        {
            _input.Text = text;
        }
        finally
        {
            _syncingInput = false;
        }
    }

    // ------------------------------------------------------------------ text changes

    private void OnTextChanged()
    {
        var text = Text ?? string.Empty;
        var previous = _lastText;
        _lastText = text;
        SyncInputText();

        _insertedOneChar = text.Length == previous.Length + 1;
        _runs = FormulaEditorModel.HighlightWithErrors(text, Array.Empty<FormulaError>());
        _runsText = text;
        RebuildHighlight();
        CloseTip();
        ScheduleValidation();
        Dispatcher.UIThread.Post(AfterEdit);
    }

    // Runs after the keystroke has been handled, when the caret is where the user sees it.
    private void AfterEdit()
    {
        if (_input is null) return;
        if (_completionPopup?.IsOpen == true)
        {
            OpenCompletions();
            return;
        }
        if (!_insertedOneChar || !IsKeyboardFocusWithin) return;
        var text = Text ?? string.Empty;
        var caret = _input.CaretIndex;
        if (caret > 0 && caret <= text.Length && text[caret - 1] is '{' or '.') OpenCompletions();
    }

    // ------------------------------------------------------------------ validation

    private void ScheduleValidation()
    {
        if (_validationTimer is null)
        {
            _validationTimer = new DispatcherTimer { Interval = ValidationDelay };
            _validationTimer.Tick += (_, _) => ValidateNow();
        }
        _validationTimer.Stop();
        _validationTimer.Start();
    }

    /// <summary>Validates the current text at once (the debounce timer calls this; tests call it directly).</summary>
    internal void ValidateNow()
    {
        _validationTimer?.Stop();
        var text = Text ?? string.Empty;
        var errors = FormulaEditorModel.ErrorsOf(text, Context);
        Errors = errors;
        _runs = FormulaEditorModel.HighlightWithErrors(text, errors);
        _runsText = text;
        RebuildHighlight();
    }

    // ------------------------------------------------------------------ highlight layer

    private void RebuildHighlight()
    {
        if (_highlight is null) return;
        var text = Text ?? string.Empty;
        if (!string.Equals(text, _runsText, StringComparison.Ordinal))
        {
            _runs = FormulaEditorModel.HighlightWithErrors(text, Array.Empty<FormulaError>());
            _runsText = text;
        }

        var match = _input is null ? null : FormulaEditorModel.MatchingBracket(text, _input.CaretIndex);
        var inlines = new InlineCollection();
        foreach (var run in _runs)
        {
            var end = Math.Min(text.Length, run.Start + run.Length);
            var segmentStart = run.Start;
            for (var i = run.Start; i < end; i++)
            {
                var key = RunStyleKey(text, i, run.Class, match);
                if (i + 1 < end && RunStyleKey(text, i + 1, run.Class, match) == key) continue;
                inlines.Add(MakeRun(text.Substring(segmentStart, i + 1 - segmentStart), run.Class, key.Brace, key.Matched));
                segmentStart = i + 1;
            }
        }
        _highlight.Inlines = inlines;
    }

    private static (bool Brace, bool Matched) RunStyleKey(string text, int index, HighlightClass cls,
                                                      (int Start, int Length)? match)
    {
        var brace = text[index] is '{' or '}'
                    && cls is HighlightClass.Input or HighlightClass.Test or HighlightClass.Unit or HighlightClass.Const;
        var matched = match is { } m && (index == m.Start || index == m.Start + m.Length - 1);
        return (brace, matched);
    }

    private Run MakeRun(string text, HighlightClass cls, bool brace, bool matched)
    {
        var run = new Run(text);
        var brush = BrushFor(cls);
        if (brace && brush is not null) brush = Faded(brush);
        if (brush is not null) run.Foreground = brush;
        if (cls == HighlightClass.Function) run.FontWeight = FontWeight.Bold;
        if (cls == HighlightClass.String) run.FontStyle = FontStyle.Italic;
        if (cls == HighlightClass.Error || matched) run.TextDecorations = TextDecorations.Underline;
        return run;
    }

    // Run has no Opacity, so the brace chip uses the reference brush's colour at 60 % alpha.
    private static IBrush Faded(IBrush brush) =>
        brush is ISolidColorBrush solid ? new ImmutableSolidColorBrush(solid.Color, solid.Opacity * BraceOpacity) : brush;

    // Null = the TextBlock's own foreground (ForegroundColor).
    private IBrush? BrushFor(HighlightClass cls) => cls switch
    {
        HighlightClass.Input => FindBrush("FormulaInputColor"),
        HighlightClass.Test => FindBrush("FormulaTestColor"),
        HighlightClass.Unit => FindBrush("FormulaUnitColor"),
        HighlightClass.Const => FindBrush("FormulaConstantColor"),
        HighlightClass.Function => FindBrush("FormulaFunctionColor"),
        HighlightClass.Number => FindBrush("FormulaNumberColor"),
        HighlightClass.String => FindBrush("FormulaStringColor"),
        HighlightClass.Comment => FindBrush("FormulaCommentColor"),
        HighlightClass.Error => FindBrush("FormulaErrorColor"),
        _ => null,
    };

    private IBrush? FindBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : null;

    // ------------------------------------------------------------------ keys

    /// <summary>
    /// Runs the editor's key handling for a key press as the tunnelling KeyDown handler would, and
    /// returns whether the editor handled it (tests; raising real key events headlessly is awkward).
    /// </summary>
    internal bool HandleKey(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, KeyModifiers = modifiers };
        OnPreviewKeyDown(this, args);
        return args.Handled;
    }

    /// <summary>True while the completion list is open (tests).</summary>
    internal bool IsCompletionOpen => _completionPopup?.IsOpen == true;

    /// <summary>The completion list (tests).</summary>
    internal ListBox? CompletionList => _completionList;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        _suppressSpace = false;
        var ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0 || (e.KeyModifiers & KeyModifiers.Meta) != 0;

        if (ctrl && e.Key == Key.Space)
        {
            OpenCompletions();
            _suppressSpace = true;
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.Enter)
        {
            CloseCompletions();
            ValidateNow();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.OemPeriod)
        {
            ApplyFixAtCaret();
            e.Handled = true;
            return;
        }

        if (_completionPopup?.IsOpen == true && _completionList is not null)
        {
            var count = _completionList.ItemCount;
            switch (e.Key)
            {
                case Key.Down:
                    if (count > 0) _completionList.SelectedIndex = Math.Min(count - 1, _completionList.SelectedIndex + 1);
                    ScrollSelectionIntoView();
                    e.Handled = true;
                    return;
                case Key.Up:
                    if (count > 0) _completionList.SelectedIndex = Math.Max(0, _completionList.SelectedIndex - 1);
                    ScrollSelectionIntoView();
                    e.Handled = true;
                    return;
                case Key.Enter:
                case Key.Tab:
                    // Handled only when an entry was accepted; otherwise the list closes and the key
                    // goes on to the TextBox (newline / focus move).
                    if (AcceptCompletion()) e.Handled = true;
                    return;
                case Key.Escape:
                    CloseCompletions();
                    e.Handled = true;
                    return;
                case Key.Left:
                case Key.Right:
                case Key.Home:
                case Key.End:
                    CloseCompletions();
                    return;
            }
        }

        if (e.Key == Key.Escape && _errorPopup?.IsOpen == true)
        {
            CloseTip();
            e.Handled = true;
        }
    }

    // Some platforms also deliver Ctrl+Space as a typed space; it must not reach the text.
    private void OnPreviewTextInput(object? sender, TextInputEventArgs e)
    {
        if (_suppressSpace && e.Text == " ") e.Handled = true;
        _suppressSpace = false;
    }

    // ------------------------------------------------------------------ completions

    private void OpenCompletions()
    {
        if (_input is null || _completionPopup is null || _completionList is null) return;
        var text = Text ?? string.Empty;
        var caret = Math.Clamp(_input.CaretIndex, 0, text.Length);
        var items = FormulaEditorModel.Completions(text, caret, Context);
        if (items.Count == 0)
        {
            CloseCompletions();
            return;
        }
        _completionList.ItemsSource = items;
        _completionList.SelectedIndex = 0;
        if (_completionList.SelectedItem is null) _completionList.SelectedItem = items[0];
        _completionPopup.IsOpen = true;
        ScrollSelectionIntoView();
    }

    private void CloseCompletions()
    {
        if (_completionPopup is not null) _completionPopup.IsOpen = false;
    }

    private void ScrollSelectionIntoView()
    {
        if (_completionList?.SelectedItem is { } item) _completionList.ScrollIntoView(item);
    }

    private void OnCompletionTapped(object? sender, TappedEventArgs e)
    {
        // Only an entry takes a tap; the scroll bar and the empty padding of the list do not insert the selected one.
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is null) return;
        AcceptCompletion();
        _input?.Focus();
    }

    // Inserts the selected entry; false (and the list closed) when nothing is selected.
    private bool AcceptCompletion()
    {
        if (_input is null || _completionList?.SelectedItem is not Completion item)
        {
            CloseCompletions();
            return false;
        }
        var text = Text ?? string.Empty;
        var caret = Math.Clamp(_input.CaretIndex, 0, text.Length);
        var start = FormulaEditorModel.PrefixStart(text, caret);
        CloseCompletions();
        SetCurrentValue(TextProperty, text.Substring(0, start) + item.Insert + text.Substring(caret));
        _input.CaretIndex = start + item.Insert.Length;
        // "test." / "unit." / "const." go straight on to the names in that namespace.
        if (item.Insert.EndsWith('.')) Dispatcher.UIThread.Post(OpenCompletions);
        return true;
    }

    // ------------------------------------------------------------------ errors: tooltip and fixes

    private void OnPreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_highlight is null) return;
        var index = CharacterIndexAt(e.GetPosition(_highlight));
        HighlightRun? run = null;
        if (index is int i)
            run = _runs.FirstOrDefault(r => r.Class == HighlightClass.Error && r.Message is not null
                                            && i >= r.Start && i < r.Start + r.Length);
        if (run is null)
        {
            ScheduleTipClose();
            return;
        }
        ShowTip(run);
    }

    // The character under a point of PART_Highlight, from its TextLayout (the same layout as the input's text).
    private int? CharacterIndexAt(Point point)
    {
        if (_highlight is null) return null;
        try
        {
            var layout = _highlight.TextLayout;
            var padding = _highlight.Padding;
            var local = new Point(point.X - padding.Left, point.Y - padding.Top);
            if (local.X < 0 || local.Y < 0 || local.Y > layout.Height) return null;
            var hit = layout.HitTestPoint(local);
            if (!hit.IsInside) return null;
            return hit.IsTrailing ? Math.Max(0, hit.TextPosition - 1) : hit.TextPosition;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void ShowTip(HighlightRun run)
    {
        if (_errorPopup is null || _errorText is null) return;
        _tipCloseTimer?.Stop();
        _tipError = Errors.FirstOrDefault(err => err.Message == run.Message
                                                 && err.Start < run.Start + run.Length
                                                 && err.Start + Math.Max(1, err.Length) > run.Start);
        _errorText.Text = run.Message;
        if (_errorFix is not null)
        {
            var replacement = _tipError is null ? null : FormulaEditorModel.FixFor(Text ?? string.Empty, _tipError);
            _errorFix.Text = replacement is null ? string.Empty : $"Click to replace with {replacement} (Ctrl+.)";
            _errorFix.IsVisible = replacement is not null;
        }
        if (_errorTip is not null) _errorTip.Cursor = _tipError is null || FormulaEditorModel.FixFor(Text ?? string.Empty, _tipError) is null ? null : new Cursor(StandardCursorType.Hand);
        _errorPopup.IsOpen = true;
    }

    private void ScheduleTipClose()
    {
        if (_errorPopup?.IsOpen != true || _pointerInTip) return;
        if (_tipCloseTimer is null)
        {
            _tipCloseTimer = new DispatcherTimer { Interval = TipCloseDelay };
            _tipCloseTimer.Tick += (_, _) =>
            {
                _tipCloseTimer?.Stop();
                if (!_pointerInTip) CloseTip();
            };
        }
        if (!_tipCloseTimer.IsEnabled) _tipCloseTimer.Start();
    }

    private void CloseTip()
    {
        _tipCloseTimer?.Stop();
        _pointerInTip = false;
        _tipError = null;
        if (_errorPopup is not null) _errorPopup.IsOpen = false;
    }

    private void OnErrorTipEntered(object? sender, PointerEventArgs e)
    {
        _pointerInTip = true;
        _tipCloseTimer?.Stop();
    }

    private void OnErrorTipExited(object? sender, PointerEventArgs e)
    {
        _pointerInTip = false;
        ScheduleTipClose();
    }

    private void OnErrorTipPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_tipError is { } error && FormulaEditorModel.FixFor(Text ?? string.Empty, error) is not null)
        {
            ApplyFix(error);
            e.Handled = true;
        }
    }

    private void ApplyFixAtCaret()
    {
        if (_input is null) return;
        if (_validationTimer?.IsEnabled == true) ValidateNow(); // errors must match the current text
        var caret = _input.CaretIndex;
        var current = Text ?? string.Empty;
        var error = Errors.FirstOrDefault(err => FormulaEditorModel.FixFor(current, err) is not null
                                                 && caret >= err.Start && caret <= err.Start + err.Length);
        if (error is not null) ApplyFix(error);
    }

    private void ApplyFix(FormulaError error)
    {
        var fixedText = FormulaEditorModel.ApplyFix(Text ?? string.Empty, error);
        var replacement = FormulaEditorModel.FixFor(Text ?? string.Empty, error);
        if (fixedText is null || replacement is null) return;
        CloseTip();
        SetCurrentValue(TextProperty, fixedText);
        if (_input is not null)
        {
            _input.CaretIndex = Math.Min(fixedText.Length, error.Start + replacement.Length);
            _input.Focus();
        }
        ValidateNow();
    }
}
