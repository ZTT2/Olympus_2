using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>One test's result as Focus mode shows it (live result, review, map state).</summary>
public sealed record FocusTestResult(string Id, string Name, string Status, string ResultText, string LimitText, string PreviousText)
{
    public bool IsPass => Status == TestStatus.Pass;
    public bool IsFail => Status == TestStatus.Fail;
    public bool IsPending => !IsPass && !IsFail;
    public bool HasLimit => LimitText.Length > 0;
    public bool HasPrevious => PreviousText.Length > 0;
}

/// <summary>A tolerance gauge for one reading: the limit band, the scale, the reading and the previous test's value.</summary>
public sealed record FocusGauge(double Low, double High, double Min, double Max, string Label, double? Previous)
{
    /// <summary>Where a value sits on the scale, from 0 (Min) to 1 (Max), clamped.</summary>
    public double At(double value) => Max > Min ? Math.Clamp((value - Min) / (Max - Min), 0, 1) : 0.5;

    public bool Inside(double value) => value >= Low && value <= High;
}

/// <summary>
/// What Focus mode needs from the testing dialog, as values and delegates (D52: the child knows nothing of its parent).
/// </summary>
public sealed class FocusModeHost
{
    /// <summary>The groups to step through, built again when the shape changes (an open table grows a row).</summary>
    public required Func<IReadOnlyList<FocusGroup>> Groups { get; init; }

    /// <summary>A text that changes when the groups would come out with other rows or boxes.</summary>
    public Func<string> Shape { get; init; } = () => string.Empty;

    /// <summary>A test's result by id; null when not in the session.</summary>
    public Func<string, FocusTestResult?> Result { get; init; } = _ => null;

    /// <summary>A test's walkthrough by id.</summary>
    public Func<string, WalkthroughEntryViewModel?> Walkthrough { get; init; } = _ => null;

    /// <summary>The gauge of a box; null when it has no limit.</summary>
    public Func<FocusField, FocusGauge?> Gauge { get; init; } = _ => null;

    /// <summary>Leaves Focus mode (Esc, Exit): the dialog keeps every value.</summary>
    public Action<FocusField?> Exit { get; init; } = _ => { };

    /// <summary>Completes the test (the dialog's Complete).</summary>
    public Action Complete { get; init; } = () => { };

    /// <summary>Starts or stops voice entry into the box the keyboard is in; null when voice entry can't be used.</summary>
    public Action? ToggleVoice { get; init; }

    /// <summary>The box the keyboard is in now (voice entry fills it).</summary>
    public Action<FocusField?> FieldFocused { get; init; } = _ => { };

    /// <summary>The dialog's title line.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The Focus mode options panel (layout and features), shown from the steps' header.</summary>
    public FocusModeOptionsViewModel? OptionsPanel { get; init; }
}

/// <summary>One line of the progress map: an input page heading or a table (card) with its state and count.</summary>
public sealed partial class FocusMapItem : ObservableObject
{
    public FocusMapItem(string title, FocusGroup? group)
    {
        Title = title; Group = group;
    }

    public string Title { get; }
    public FocusGroup? Group { get; }
    public bool IsHeading => Group is null;
    public bool IsEntry => Group is not null;
    [ObservableProperty] private string _countText = string.Empty;
    [ObservableProperty] private string _state = FocusModeViewModel.NotStarted;
    [ObservableProperty] private bool _isCurrent;

    public bool IsPassed => State is FocusModeViewModel.Passed or FocusModeViewModel.Done;
    public bool IsFailed => State == FocusModeViewModel.Failed;
    public bool IsStarted => State == FocusModeViewModel.InProgress;
    public bool IsNotStarted => State == FocusModeViewModel.NotStarted;

    partial void OnStateChanged(string value)
    {
        OnPropertyChanged(nameof(IsPassed)); OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(IsStarted)); OnPropertyChanged(nameof(IsNotStarted));
    }
}

/// <summary>One line of the review step: a table (card) with its count, state and problems.</summary>
public sealed record FocusReviewItem(FocusGroup Group, string Title, string PageName, string CountText, string State, IReadOnlyList<string> Problems)
{
    public bool HasProblems => Problems.Count > 0;
    public bool IsPassed => State is FocusModeViewModel.Passed or FocusModeViewModel.Done;
    public bool IsFailed => State == FocusModeViewModel.Failed;
    public bool IsPending => !IsPassed && !IsFailed;
    public string ProblemText => string.Join("\n", Problems);
}

/// <summary>
/// Focus mode's steps (glossary: Focus mode): the testing dialog's Data Entry tables and test card readings one step at a time,
/// with the features the account switched on. Values are typed into the page cells' and readings' own view models, so leaving
/// (Esc) keeps them all.
/// </summary>
public sealed partial class FocusModeViewModel : ObservableObject, IDisposable
{
    public const string NotStarted = "Not started";
    public const string InProgress = "In progress";
    public const string Passed = "Pass";
    public const string Failed = "Fail";
    public const string Done = "Done";

    private readonly FocusModeHost _host;
    private IReadOnlyList<FocusGroup> _groups = Array.Empty<FocusGroup>();
    private string _shape = string.Empty;
    private bool _refreshing;

    public FocusModeViewModel(FocusModeOptions options, FocusModeHost host)
    {
        Options = options;
        _host = host;
        Build();
        GoToStep(FirstStepToFill());
    }

    public FocusModeOptions Options { get; }
    public string Title => _host.Title;
    public FocusModeOptionsViewModel? OptionsPanel => _host.OptionsPanel;
    public IReadOnlyList<FocusGroup> Groups => _groups;
    public IReadOnlyList<FocusStep> Steps { get; private set; } = Array.Empty<FocusStep>();
    public ObservableCollection<FocusMapItem> Map { get; } = new();
    public ObservableCollection<FocusField> Skipped { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStep), nameof(IsTableStep), nameof(IsRowStep), nameof(IsReadingStep), nameof(IsSkippedStep),
        nameof(IsReviewStep), nameof(IsDoneStep), nameof(IsGridStep), nameof(StepTitle), nameof(StepCrumb), nameof(StepLabel),
        nameof(StepColumns), nameof(StepRows), nameof(CanGoBack), nameof(CanGoNext), nameof(NextText), nameof(ShowLive),
        nameof(ShowWalkthrough), nameof(StepWalkthrough), nameof(IsLastStep))]
    private int _stepIndex;

    [ObservableProperty] private FocusField? _currentField;

    [ObservableProperty] private string _readingsText = string.Empty;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private IReadOnlyList<FocusReviewItem> _review = Array.Empty<FocusReviewItem>();
    [ObservableProperty] private IReadOnlyList<FocusTestResult> _liveResults = Array.Empty<FocusTestResult>();
    [ObservableProperty] private string _nowText = string.Empty;
    [ObservableProperty] private string _upNextText = string.Empty;
    [ObservableProperty] private FocusGauge? _gauge;
    [ObservableProperty] private string _gaugeText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;

    /// <summary>The dialog's voice entry is listening (Voice first: the microphone button shows it).</summary>
    [ObservableProperty] private bool _isListening;

    /// <summary>What voice entry heard or is doing, from the dialog.</summary>
    [NotifyPropertyChangedFor(nameof(HasVoiceStatus))]
    [ObservableProperty] private string _voiceStatus = string.Empty;

    public bool ShowVoice => Options.VoiceFirst && _host.ToggleVoice is not null;
    public bool HasVoiceStatus => ShowVoice && VoiceStatus.Length > 0;
    public string VoiceText => IsListening ? "Stop and Fill" : "Say the Reading";

    partial void OnIsListeningChanged(bool value) => OnPropertyChanged(nameof(VoiceText));

    /// <summary>Voice first: starts listening for the box the keyboard is in, or stops and fills it (also Ctrl+Space).</summary>
    [RelayCommand]
    private void ToggleVoice() => _host.ToggleVoice?.Invoke();

    /// <summary>Asks the view to put the keyboard in a box (or, with null, on the step's main button).</summary>
    public event Action<FocusField?>? FocusRequested;

    public FocusStep CurrentStep => Steps[Math.Clamp(StepIndex, 0, Steps.Count - 1)];
    public bool IsTableStep => CurrentStep.Kind == FocusStepKind.Table;
    public bool IsRowStep => CurrentStep.Kind == FocusStepKind.Row;
    public bool IsGridStep => IsTableStep || IsRowStep;
    public bool IsReadingStep => CurrentStep.Kind == FocusStepKind.Reading;
    public bool IsSkippedStep => CurrentStep.Kind == FocusStepKind.Skipped;
    public bool IsReviewStep => CurrentStep.Kind == FocusStepKind.Review;
    public bool IsDoneStep => CurrentStep.Kind == FocusStepKind.Done;
    public bool IsLastStep => StepIndex >= Steps.Count - 1;
    public bool CanGoBack => StepIndex > 0;
    public bool CanGoNext => StepIndex < Steps.Count - 1;
    public bool ShowMap => Options.ProgressMap;
    public bool ShowTicker => Options.KeyboardRhythm;
    public bool ShowGauge => Options.ToleranceGauge;
    public bool ShowSkip => Options.SkipQueue;
    public bool ShowLive => Options.LiveResult && CurrentStep.Group is not null;
    public bool ShowWalkthrough => Options.Walkthrough && StepWalkthrough is not null;
    public bool HasGauge => Gauge is not null;
    public bool HasMessage => Message.Length > 0;

    /// <summary>The walkthrough of the first test that reads the step's table.</summary>
    public WalkthroughEntryViewModel? StepWalkthrough =>
        Options.Walkthrough && CurrentStep.Group is { } g ? g.Tests.Select(_host.Walkthrough).FirstOrDefault(w => w is not null) : null;

    /// <summary>The step's heading: the table's (card's) name, "Skipped readings" or "Review".</summary>
    public string StepTitle => CurrentStep.Kind switch
    {
        FocusStepKind.Skipped => "Skipped readings",
        FocusStepKind.Review => "Review",
        FocusStepKind.Done => "All steps done",
        FocusStepKind.Row => $"{CurrentStep.Group!.Title}: {CurrentStep.Group.Rows[CurrentStep.Row].Label}",
        _ => CurrentStep.Group!.Title,
    };

    /// <summary>The input page (or section) over the heading.</summary>
    public string StepCrumb => CurrentStep.Group?.PageName ?? string.Empty;

    /// <summary>"Table 2 of 6", "Row 3 of 20", "Reading 5 of 33", or the end step's name.</summary>
    public string StepLabel
    {
        get
        {
            var kind = CurrentStep.Kind;
            if (kind is not (FocusStepKind.Table or FocusStepKind.Row or FocusStepKind.Reading)) return StepTitle;
            var same = Steps.Where(s => s.Kind == kind).ToList();
            var noun = kind switch { FocusStepKind.Row => "Row", FocusStepKind.Reading => "Reading", _ => "Table" };
            return $"{noun} {same.IndexOf(CurrentStep) + 1} of {same.Count}";
        }
    }

    public IReadOnlyList<FocusColumn> StepColumns => CurrentStep.Group?.Columns ?? Array.Empty<FocusColumn>();

    /// <summary>The rows the grid shows: the whole table, or the one row of a Row step.</summary>
    public IReadOnlyList<FocusRow> StepRows => CurrentStep.Kind switch
    {
        FocusStepKind.Table => CurrentStep.Group!.Rows,
        FocusStepKind.Row => new[] { CurrentStep.Group!.Rows[CurrentStep.Row] },
        _ => Array.Empty<FocusRow>(),
    };

    /// <summary>The boxes the current step fills, in Enter order (the skipped list: those still empty).</summary>
    public IReadOnlyList<FocusField> StepFields => IsSkippedStep ? Skipped.Where(f => f.IsEmpty).ToList() : CurrentStep.Fields;

    /// <summary>Next: the step after this one.</summary>
    public string NextText => CanGoNext ? "Next: " + TitleOf(Steps[StepIndex + 1]) : string.Empty;

    private static string TitleOf(FocusStep step) => step.Kind switch
    {
        FocusStepKind.Skipped => "Skipped readings",
        FocusStepKind.Review => "Review",
        FocusStepKind.Done => "Finish",
        FocusStepKind.Row => $"{step.Group!.Title}, {step.Group.Rows[step.Row].Label}",
        FocusStepKind.Reading => step.Field!.Description,
        _ => step.Group!.Title,
    };

    // ------------------------------------------------------------------ building

    private void Build()
    {
        foreach (var field in AllFields()) Unhook(field);
        _groups = _host.Groups();
        _shape = _host.Shape();
        Steps = FocusModePlan.Steps(_groups, Options);
        foreach (var field in AllFields()) Hook(field);
        Map.Clear();
        if (Options.ProgressMap)
        {
            string? page = null;
            foreach (var group in _groups.Where(g => g.Total > 0))
            {
                if (group.PageName != page) Map.Add(new FocusMapItem(group.PageName, null));
                page = group.PageName;
                Map.Add(new FocusMapItem(group.Title, group));
            }
        }
        RefreshStatus();
    }

    private IEnumerable<FocusField> AllFields() => _groups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).Where(c => c is not null).Select(c => c!);

    private void Hook(FocusField field)
    {
        field.PropertyChanged += FieldChanged;
        field.ChangedOutside += FieldChangedOutside;
        field.Committed += FieldCommitted;
    }

    private void Unhook(FocusField field)
    {
        field.PropertyChanged -= FieldChanged;
        field.ChangedOutside -= FieldChangedOutside;
        field.Committed -= FieldCommitted;
        field.Detach();
    }

    /// <summary>Builds the steps again when the dialog's shape changed (an open table grew a row), keeping the step and box.</summary>
    private void RebuildIfShapeChanged()
    {
        if (_host.Shape() == _shape) return;
        var key = CurrentField?.Key;
        var group = CurrentStep.Group?.Id;
        var skipped = Skipped.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        Build();
        Skipped.Clear();
        foreach (var field in AllFields().Where(f => skipped.Contains(f.Key))) { field.IsSkipped = true; Skipped.Add(field); }
        var again = AllFields().FirstOrDefault(f => f.Key == key);
        if (again is not null && FocusModePlan.StepOf(Steps, again) is >= 0 and var i)
        {
            StepIndex = i;
            SetCurrent(again);
        }
        else
        {
            var g = _groups.FirstOrDefault(x => x.Id == group);
            StepIndex = g is null ? Math.Min(StepIndex, Steps.Count - 1) : Math.Max(0, FocusModePlan.StepOf(Steps, g));
        }
        OnPropertyChanged(nameof(StepIndex));
    }

    private void FieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FocusField.Text) || _refreshing) return;
        if (sender is FocusField { IsSkipped: true, IsEmpty: false } field) field.IsSkipped = false;
        RefreshStatus();
    }

    /// <summary>A value came from elsewhere: with Phone drives, the steps follow it; with voice entry into the current box, Enter is pressed.</summary>
    private void FieldChangedOutside(FocusField field)
    {
        RebuildIfShapeChanged();
        if (field.IsEmpty) return;
        if (Options.PhoneDrives && !ReferenceEquals(field, CurrentField))
        {
            GoTo(field);
            Enter();
        }
        else if (Options.VoiceFirst && ReferenceEquals(field, CurrentField)) Enter();
    }

    private void FieldCommitted(FocusField field)
    {
        if (Options.AutoAdvance && ReferenceEquals(field, CurrentField)) Enter();
    }

    // ------------------------------------------------------------------ status

    /// <summary>A group's state: Not started, In progress, Fail (a test that reads it fails), Pass, or Done (filled, no limits).</summary>
    public string StateOf(FocusGroup group)
    {
        var filled = group.Filled;
        if (filled == 0) return NotStarted;
        var results = group.Tests.Select(_host.Result).Where(r => r is not null).Select(r => r!).ToList();
        if (results.Any(r => r.IsFail)) return Failed;
        if (filled < group.Total) return InProgress;
        return results.Count > 0 && results.All(r => r.IsPass) ? Passed : Done;
    }

    /// <summary>Counts, map, review, live results, ticker and gauge after any change.</summary>
    internal void RefreshStatus()
    {
        _refreshing = true;
        try
        {
            var live = _groups.Where(g => g.Total > 0).ToList();
            var filled = live.Sum(g => g.Filled);
            var total = live.Sum(g => g.Total);
            ReadingsText = $"{filled} / {total} readings";
            Progress = total == 0 ? 0 : (double)filled / total;
            foreach (var item in Map.Where(m => m.Group is not null))
            {
                item.CountText = $"{item.Group!.Filled}/{item.Group.Total}";
                item.State = StateOf(item.Group);
                item.IsCurrent = ReferenceEquals(item.Group, CurrentStep.Group);
            }
            if (Options.ReviewPage) Review = live.Select(ReviewOf).ToList();
            LiveResults = Options.LiveResult && CurrentStep.Group is { } group
                ? group.Tests.Select(_host.Result).Where(r => r is not null).Select(r => r!).ToList()
                : Array.Empty<FocusTestResult>();
            RefreshTicker();
            RefreshGauge();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private FocusReviewItem ReviewOf(FocusGroup group)
    {
        var problems = new List<string>();
        var empty = group.Total - group.Filled;
        if (empty > 0) problems.Add(empty == 1 ? "1 reading is empty" : $"{empty} readings are empty");
        foreach (var result in group.Tests.Select(_host.Result).Where(r => r is { IsFail: true }))
            problems.Add($"{result!.Name}: Fail{(result.LimitText.Length > 0 ? " (limit " + result.LimitText + ")" : string.Empty)}");
        return new FocusReviewItem(group, group.Title, group.PageName, $"{group.Filled} / {group.Total}", StateOf(group), problems);
    }

    private void RefreshTicker()
    {
        if (!Options.KeyboardRhythm) return;
        var fields = StepFields;
        var index = CurrentField is null ? -1 : IndexOf(fields, CurrentField);
        NowText = CurrentField?.Description ?? string.Empty;
        var next = fields.Skip(index + 1).Take(3).Select(f => f.Description).ToList();
        if (next.Count < 3 && CanGoNext) next.Add((IsReadingStep ? string.Empty : "Then: ") + TitleOf(Steps[StepIndex + 1]));
        UpNextText = next.Count == 0 ? "Next: finish" : "Next: " + string.Join("  ·  ", next);
    }

    private void RefreshGauge()
    {
        if (!Options.ToleranceGauge) return;
        Gauge = CurrentField is { } field ? _host.Gauge(field) : null;
        GaugeText = CurrentField is null ? string.Empty
            : Gauge is null ? "No limit on this reading. It is recorded for the report."
            : Gauge.Label;
    }

    partial void OnGaugeChanged(FocusGauge? value) => OnPropertyChanged(nameof(HasGauge));
    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    partial void OnStepIndexChanged(int value)
    {
        OnPropertyChanged(nameof(StepFields));
        RefreshStatus();
    }

    partial void OnCurrentFieldChanged(FocusField? oldValue, FocusField? newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        if (newValue is not null) newValue.IsCurrent = true;
        _host.FieldFocused(newValue);
        RefreshTicker();
        RefreshGauge();
    }

    // ------------------------------------------------------------------ moving

    private static int IndexOf(IReadOnlyList<FocusField> fields, FocusField field)
    {
        for (var i = 0; i < fields.Count; i++) if (ReferenceEquals(fields[i], field)) return i;
        return -1;
    }

    /// <summary>The first step with an empty box (else the first step).</summary>
    private int FirstStepToFill()
    {
        for (var i = 0; i < Steps.Count; i++)
            if (Steps[i].Fields.Any(f => f.CanEdit && f.IsEmpty)) return i;
        return 0;
    }

    /// <summary>Shows a step and puts the keyboard in its first empty box (its first box when all are filled).</summary>
    public void GoToStep(int index)
    {
        StepIndex = Math.Clamp(index, 0, Steps.Count - 1);
        var fields = StepFields.Where(f => f.CanEdit).ToList();
        SetCurrent(fields.FirstOrDefault(f => f.IsEmpty && !f.IsSkipped) ?? fields.FirstOrDefault(f => f.IsEmpty) ?? fields.FirstOrDefault());
    }

    /// <summary>Shows the step that holds a box and puts the keyboard in it.</summary>
    public void GoTo(FocusField field)
    {
        var index = FocusModePlan.StepOf(Steps, field);
        if (index < 0) return;
        if (index != StepIndex) StepIndex = index;
        SetCurrent(field);
    }

    /// <summary>The box the keyboard is in (the view calls this when a box gets focus too).</summary>
    public void SetCurrent(FocusField? field)
    {
        CurrentField = field;
        FocusRequested?.Invoke(field);
    }

    /// <summary>The view tells which box got the keyboard focus (a click); nothing else moves.</summary>
    public void FieldFocused(FocusField field)
    {
        if (ReferenceEquals(field, CurrentField)) return;
        if (StepFields.Any(f => ReferenceEquals(f, field))) CurrentField = field;
    }

    /// <summary>
    /// Enter: the next box of the step, in Enter order (with Moves on by itself: the next empty one); after the last box (or when
    /// the step is full), the next step.
    /// </summary>
    [RelayCommand]
    public void Enter()
    {
        RebuildIfShapeChanged();
        var fields = StepFields.Where(f => f.CanEdit).ToList();
        var index = CurrentField is null ? -1 : IndexOf(fields, CurrentField);
        FocusField? next;
        if (Options.AutoAdvance)
            next = fields.Skip(index + 1).FirstOrDefault(f => f.IsEmpty && !f.IsSkipped)
                   ?? fields.Take(Math.Max(index, 0)).FirstOrDefault(f => f.IsEmpty && !f.IsSkipped);
        else
            next = index >= 0 && index + 1 < fields.Count ? fields[index + 1] : null;
        if (next is not null) SetCurrent(next);
        else NextStep();
    }

    /// <summary>Shift+Enter: the box before; from the first box, the last box of the step before.</summary>
    [RelayCommand]
    public void Back()
    {
        var fields = StepFields.Where(f => f.CanEdit).ToList();
        var index = CurrentField is null ? -1 : IndexOf(fields, CurrentField);
        if (index > 0)
        {
            SetCurrent(fields[index - 1]);
            return;
        }
        if (StepIndex == 0) return;
        StepIndex--;
        SetCurrent(StepFields.Where(f => f.CanEdit).LastOrDefault());
    }

    /// <summary>Next (PgDn): the next step.</summary>
    [RelayCommand]
    public void NextStep()
    {
        if (StepIndex >= Steps.Count - 1)
        {
            SetCurrent(null);
            return;
        }
        GoToStep(StepIndex + 1);
    }

    /// <summary>Back (PgUp): the step before.</summary>
    [RelayCommand]
    public void PreviousStep()
    {
        if (StepIndex > 0) GoToStep(StepIndex - 1);
    }

    /// <summary>A line of the progress map was clicked: its first step.</summary>
    [RelayCommand]
    private void Jump(FocusMapItem? item)
    {
        if (item?.Group is not { } group) return;
        var index = FocusModePlan.StepOf(Steps, group);
        if (index < 0) return;
        var empty = group.EntryFields.FirstOrDefault(f => f.CanEdit && f.IsEmpty);
        if (empty is not null && Options.Layout != FocusModeLayout.TablePages) GoTo(empty);
        else GoToStep(index);
    }

    /// <summary>Fix on the review: the first empty box of the table, else its first box.</summary>
    [RelayCommand]
    private void Fix(FocusReviewItem? item)
    {
        if (item is null) return;
        var fields = item.Group.EntryFields.Where(f => f.CanEdit).ToList();
        var target = fields.FirstOrDefault(f => f.IsEmpty) ?? fields.FirstOrDefault();
        if (target is not null) GoTo(target);
    }

    /// <summary>Skip reading (Alt+S): the box goes on the skipped list and the keyboard moves on.</summary>
    [RelayCommand]
    public void Skip()
    {
        if (!Options.SkipQueue || CurrentField is not { CanEdit: true } field || IsSkippedStep) return;
        field.IsSkipped = true;
        if (!Skipped.Contains(field)) Skipped.Add(field);
        Message = $"Skipped: {field.Description}. It waits in Skipped readings.";
        var fields = StepFields.Where(f => f.CanEdit).ToList();
        var index = IndexOf(fields, field);
        var next = fields.Skip(index + 1).FirstOrDefault(f => !f.IsSkipped && (!Options.AutoAdvance || f.IsEmpty));
        if (next is not null) SetCurrent(next);
        else NextStep();
    }

    /// <summary>= (Keyboard rhythm): the reading above in the same column (a card: the reading before) is typed again, then Enter.</summary>
    [RelayCommand]
    public void RepeatAbove()
    {
        if (CurrentField is not { CanEdit: true } field) return;
        var group = _groups.FirstOrDefault(g => FocusModePlan.RowOf(g, field) >= 0);
        if (group?.Above(field) is not { IsEmpty: false } above) return;
        field.Text = above.Text;
        Enter();
    }

    /// <summary>Exit (Esc): back to the dialog, every value kept.</summary>
    [RelayCommand]
    private void Exit() => _host.Exit(CurrentField);

    /// <summary>Complete on the review: the dialog's Complete.</summary>
    [RelayCommand]
    private void Complete() => _host.Complete();

    public void Dispose()
    {
        foreach (var field in AllFields()) Unhook(field);
        _host.FieldFocused(null);
    }
}
