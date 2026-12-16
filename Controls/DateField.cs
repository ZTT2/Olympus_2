using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// The one date field of the app's dialogs and forms: a label above a date picker (ShadUI-themed
/// <see cref="CalendarDatePicker" />) that also takes a typed date, and an error line under it. The calendar prevents
/// format errors; typing still works for people who type dates: the box shows and reads <c>yyyy-MM-dd</c>
/// (<see cref="DateFormat" />), a complete typed date is taken at once (so Ctrl+S right after typing saves it), and
/// anything else is read when the box loses focus or on Enter. Text that is not a date is put back to the last date
/// (or emptied) by the picker, and the field says so under the box until the date changes or the box is focused again.
/// The label is ShadUI's <c>ControlAssist.Label</c> on the inner picker, the same label text boxes have, so the picker
/// (the focusable part) is also named by it (<see cref="Services.AccessibleNames" />). The look is the
/// <c>controls|DateField</c> template in <c>Styles/Controls.axaml</c>.
/// </summary>
public partial class DateField : TemplatedControl
{
    /// <summary>The format the box shows a date in and reads a typed date in.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>The message shown when the typed text is not a date.</summary>
    public const string NotADateMessage = "That is not a date. Type it as yyyy-mm-dd, or as fri, +2w or eom, or pick it from the calendar.";

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<DateField, string?>(nameof(Label));

    public static readonly StyledProperty<DateTime?> SelectedDateProperty =
        AvaloniaProperty.Register<DateField, DateTime?>(nameof(SelectedDate), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> ErrorProperty =
        AvaloniaProperty.Register<DateField, string?>(nameof(Error));

    public static readonly StyledProperty<string?> PlaceholderTextProperty =
        AvaloniaProperty.Register<DateField, string?>(nameof(PlaceholderText), "yyyy-mm-dd");

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<DateField, bool>(nameof(IsReadOnly));

    public static readonly DirectProperty<DateField, string?> UnderstoodProperty =
        AvaloniaProperty.RegisterDirect<DateField, string?>(nameof(Understood), f => f.Understood);

    public static readonly DirectProperty<DateField, string?> ShownErrorProperty =
        AvaloniaProperty.RegisterDirect<DateField, string?>(nameof(ShownError), f => f.ShownError);

    private CalendarDatePicker? _picker;
    private TextBox? _textBox;
    private string? _pickerText;   // the picker's text as it last reported it (see OnPickerPropertyChanged)
    private string? _typedError;
    private string? _shownError;
    private string? _understood;
    private bool _took;            // words were just taken: the picker may still report the words it read before, which is not an error
    private DateTime? _candidate;   // the date the words typed so far mean, taken when the box is left or Enter is pressed

    /// <summary>The label above the box, e.g. "Exam date *" (with " *" when the date is required).</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>The date (time of day 00:00), or null when the box is empty. Binds two-way by default.</summary>
    public DateTime? SelectedDate
    {
        get => GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    /// <summary>The view model's message about this field (its <c>&lt;Field&gt;Error</c>): red edge and the line under the box.</summary>
    public string? Error
    {
        get => GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    /// <summary>Shown in the empty box; "yyyy-mm-dd" unless the field needs a longer hint.</summary>
    public string? PlaceholderText
    {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    /// <summary>Shows the date without letting it be changed (ShadUI's read-only look).</summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>The line under the box: <see cref="Error" />, else the "not a date" message for typed text.</summary>
    public string? ShownError
    {
        get => _shownError;
        private set => SetAndRaise(ShownErrorProperty, ref _shownError, value);
    }

    /// <summary>
    ///     Q2: the date the words typed in the box mean, shown under the box before it is left ("Friday 18 Dec 2026"); null when the box
    ///     holds a complete date, nothing, or text that is not a date.
    /// </summary>
    public string? Understood
    {
        get => _understood;
        private set => SetAndRaise(UnderstoodProperty, ref _understood, value);
    }

    /// <summary>The day the words count from; tests replace it.</summary>
    internal static Func<DateTime> Today { get; set; } = () => DateTime.Today;

    /// <summary>
    ///     A date typed in the box: a complete yyyy-MM-dd date, else the words and offsets of <see cref="DateWords" /> (<c>fri</c>,
    ///     <c>+2w</c>, <c>eom</c>, <c>3/1</c> in the day and month order of the computer's culture), else a date the culture reads.
    /// </summary>
    public static DateTime? ParseAny(string? text, DateTime today, CultureInfo culture)
    {
        if (ParseTyped(text) is { } iso) return iso;
        if (DateWords.TryParse(text, today, culture, out var words)) return words;
        return DateTime.TryParse(text, culture, DateTimeStyles.None, out var parsed) ? parsed.Date : null;
    }

    /// <summary>A complete typed date in <see cref="DateFormat" />, e.g. "2026-11-13"; null for anything else.</summary>
    public static DateTime? ParseTyped(string? text)
    {
        var trimmed = text?.Trim();
        if (trimmed is null || !CompleteDate().IsMatch(trimmed)) return null;
        return DateTime.TryParseExact(trimmed, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.Date
            : null;
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex CompleteDate();

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_picker is not null)
        {
            _picker.DateValidationError -= OnDateValidationError;
            _picker.TemplateApplied -= OnPickerTemplateApplied;
            _picker.GotFocus -= OnPickerGotFocus;
            _picker.PropertyChanged -= OnPickerPropertyChanged;
        }

        SetTextBox(null);
        _picker = e.NameScope.Find<CalendarDatePicker>("PART_Picker");
        if (_picker is not null)
        {
            _picker.DateValidationError += OnDateValidationError;
            _picker.TemplateApplied += OnPickerTemplateApplied;
            _picker.GotFocus += OnPickerGotFocus;
            _picker.PropertyChanged += OnPickerPropertyChanged;
        }

        UpdateShownError();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ErrorProperty)
        {
            UpdateShownError();
        }
        else if (change.Property == SelectedDateProperty)
        {
            _typedError = null;
            UpdateShownError();
        }
    }

    private void OnPickerTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<TextBox>("PART_TextBox") is { } textBox) SetTextBox(textBox);
    }

    private void SetTextBox(TextBox? textBox)
    {
        if (_textBox is not null)
        {
            _textBox.PropertyChanged -= OnTextBoxPropertyChanged;
            _textBox.LostFocus -= OnTextBoxLostFocus;
            _textBox.RemoveHandler(KeyDownEvent, OnTextBoxKeyDown);
        }

        _textBox = textBox;
        _pickerText = _picker?.Text;
        _candidate = null;
        Understood = null;
        if (_textBox is not null)
        {
            _textBox.PropertyChanged += OnTextBoxPropertyChanged;
            // After the picker's own handler on the same box, so what was typed wins over the picker putting the old date back.
            _textBox.LostFocus += OnTextBoxLostFocus;
            _textBox.AddHandler(KeyDownEvent, OnTextBoxKeyDown, RoutingStrategies.Tunnel);
        }
    }

    // Tells typing from the picker writing its own date into the box. Typing: the picker takes the box's text first (it listened to
    // the box before this field did) and reports it here, then the box's change is handled below. The picker's own writing: the box
    // changes while the picker is still setting its text, before it reports it.
    private void OnPickerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == CalendarDatePicker.TextProperty) _pickerText = e.NewValue as string;
    }

    // A complete date typed into the box is taken at once; the picker itself only reads the text on Enter or when the
    // box loses focus, which Ctrl+S (save) does not do. Words and offsets (fri, +2w, eom, 3/1) are taken when the box is left or
    // Enter is pressed, and the date they mean is shown under the box meanwhile (Q2).
    private void OnTextBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _picker is null || IsReadOnly) return;
        var typed = e.NewValue as string;
        // The picker writes a date it was given a moment later. After two changes of the date, the first text comes when the second date
        // is set already: taken as typed, it would set the first date again, and the two would take turns for ever.
        if (typed == _pickerText && ParseTyped(typed) is { } date && date != _picker.SelectedDate?.Date)
            _picker.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, date);
        // Only while the box has the focus: when it is left, the picker may put the old date back, and that is not typing.
        if (_textBox is not { IsFocused: true }) return;
        _took = false;
        if (ParseTyped(typed) is null && !string.IsNullOrWhiteSpace(typed) &&
            DateWords.TryParse(typed, Today(), CultureInfo.CurrentCulture, out var words))
        {
            _candidate = words;
            Understood = "= " + DateWords.Describe(words, CultureInfo.CurrentCulture);
        }
        else
        {
            _candidate = null;
            Understood = null;
        }
    }

    private void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return) TakeCandidate();
    }

    private void OnTextBoxLostFocus(object? sender, RoutedEventArgs e) => TakeCandidate();

    private void TakeCandidate()
    {
        if (_candidate is not { } date || _picker is null || IsReadOnly) return;
        _candidate = null;
        _took = true;
        Understood = null;
        if (date != _picker.SelectedDate?.Date) _picker.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, date);
        _typedError = null;
        UpdateShownError();
    }

    /// <summary>
    ///     Takes the text still being typed in the box as the date, as leaving the box would: empty text clears the
    ///     date. False (and the "not a date" message under the box) when the text is not a date. Ctrl+S calls this
    ///     before it saves, because the focus stays in the box.
    /// </summary>
    internal bool CommitPending()
    {
        if (_picker is null || _textBox is null || IsReadOnly) return true;
        var text = _textBox.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (_picker.SelectedDate is not null) _picker.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, null);
            return true;
        }

        var date = ParseAny(text, Today(), CultureInfo.CurrentCulture);
        if (date is null)
        {
            _typedError = NotADateMessage;
            UpdateShownError();
            return false;
        }

        if (date != _picker.SelectedDate?.Date) _picker.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, date);
        return true;
    }

    /// <summary>Runs <see cref="CommitPending()" /> on every date field in <paramref name="owner" />; false if any holds text that is not a date.</summary>
    internal static bool CommitPending(Control owner)
    {
        var ok = true;
        foreach (var field in owner.GetVisualDescendants().OfType<DateField>()) ok &= field.CommitPending();
        return ok;
    }

    private void OnDateValidationError(object? sender, CalendarDatePickerDateValidationErrorEventArgs e)
    {
        if (_took) return;
        _typedError = NotADateMessage;
        UpdateShownError();
    }

    private void OnPickerGotFocus(object? sender, FocusChangedEventArgs e)
    {
        _took = false;
        if (_typedError is null) return;
        _typedError = null;
        UpdateShownError();
    }

    private void UpdateShownError()
    {
        ShownError = string.IsNullOrEmpty(Error) ? _typedError : Error;
        if (_picker is null) return;
        var hasError = !string.IsNullOrEmpty(ShownError);
        if (hasError && !_picker.Classes.Contains("Error")) _picker.Classes.Add("Error");
        else if (!hasError) _picker.Classes.Remove("Error");
    }
}
