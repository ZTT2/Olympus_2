using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Focus mode's step layouts (glossary: Focus mode): with a layout other than Whole page, the full-screen dialog shows
/// <see cref="FocusSteps"/> over the dialog, one table (row, reading) at a time, over the Data Entry tab's tables and page cells and
/// the test cards' reading boxes (not checklists). The layout and features are kept per account (<see cref="FocusModeStore"/>).
/// </summary>
public partial class TestSessionEditorViewModel
{
    private FocusModeOptions? _focusModeOptions;
    private FocusModeOptionsViewModel? _focusModePanel;

    /// <summary>The steps shown while Focus mode is on with a step layout; null otherwise.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowFocusSteps), nameof(ShowDialogCard))] private FocusModeViewModel? _focusSteps;

    /// <summary>The steps cover the dialog.</summary>
    public bool ShowFocusSteps => FocusSteps is not null;

    /// <summary>The dialog card takes input (not while the steps cover it).</summary>
    public bool ShowDialogCard => FocusSteps is null;

    /// <summary>The account's Focus mode choices (a trial run keeps the defaults and saves nothing).</summary>
    public FocusModeOptions FocusModeOptions => _focusModeOptions ??= IsTrial ? new FocusModeOptions() : FocusModeStore.Load();

    /// <summary>The Focus mode options panel (layout and features).</summary>
    public FocusModeOptionsViewModel FocusModePanel => _focusModePanel ??= new FocusModeOptionsViewModel(FocusModeOptions, ChangeFocusModeOptions,
        () => !VoiceSupported ? "Voice entry works on Windows only, for now" : !CanEdit ? "This test can't be changed" : null,
        () => !CanUsePhone ? "The phone companion needs a test that can be changed" : null);

    /// <summary>Raised when the steps close, with the box the keyboard was in (the view puts the dialog's keyboard there).</summary>
    public event Action<object?>? FocusStepsClosed;

    private void ChangeFocusModeOptions(FocusModeOptions options)
    {
        if (options == FocusModeOptions) return;
        _focusModeOptions = options;
        if (!IsTrial) FocusModeStore.Save(options);
        SyncFocusSteps(rebuild: true);
    }

    /// <summary>Shows or hides the steps: Focus mode on, a step layout, an editable test with something to fill.</summary>
    private void SyncFocusSteps(bool rebuild = false)
    {
        var want = IsFocusMode && FocusModeOptions.IsStepped && CanEdit && !IsClosed && !InSurvey;
        if (want && FocusSteps is not null && !rebuild) return;
        var last = FocusSteps?.CurrentField?.Source;
        CloseFocusSteps();
        if (want)
        {
            var steps = new FocusModeViewModel(FocusModeOptions, FocusModeHostOf());
            if (steps.Groups.Any(g => g.Total > 0))
            {
                steps.IsListening = IsListening;
                steps.PropertyChanged += FocusStepMoved;
                FocusSteps = steps;
                PropertyChanged += RelayVoiceToFocusSteps;
            }
            else steps.Dispose();
        }
        if (FocusSteps is null && last is not null) FocusStepsClosed?.Invoke(last);
    }

    private void CloseFocusSteps()
    {
        if (FocusSteps is not { } steps) return;
        PropertyChanged -= RelayVoiceToFocusSteps;
        FocusSteps = null;
        steps.Dispose();
    }

    private FocusModeHost FocusModeHostOf() => new()
    {
        Title = Title,
        OptionsPanel = FocusModePanel,
        Groups = FocusGroups,
        Shape = FocusShape,
        Result = FocusResult,
        Walkthrough = id => Walkthrough.FirstOrDefault(w => string.Equals(w.Test.Definition.Id, id, StringComparison.Ordinal)),
        Gauge = FocusGauge,
        Exit = _ => IsFocusMode = false,
        Complete = () => { if (FinishCommand.CanExecute(null)) FinishCommand.Execute(null); },
        FieldFocused = FocusFieldFocused,
        ToggleVoice = CanUseVoice && CanEdit ? ToggleFocusVoice : null,
    };

    /// <summary>
    /// The groups Focus mode steps through: each Data Entry table with a box to fill (its "Used by" tests), each page's cells (one
    /// extra step per page), then each test card with reading boxes (not checklists, not Not performed).
    /// </summary>
    internal IReadOnlyList<FocusGroup> FocusGroups()
    {
        var groups = new List<FocusGroup>();
        foreach (var page in DataEntryPages.Where(p => !p.IsReadOnly))
        {
            var owner = Tests.FirstOrDefault(t => t.Definition.Id == page.Definition.Test);
            List<string> Users(string? table)
            {
                var users = Tests.Where(t => Reads(t, page.Definition.Id, table)).Select(t => t.Definition.Id).ToList();
                if (users.Count == 0 && owner is not null) users.Add(owner.Definition.Id);
                return users;
            }
            foreach (var table in page.Tables)
            {
                var columns = table.Columns.Select(c => new FocusColumn(c.Label ?? c.Id, c.Unit ?? string.Empty)).ToList();
                // Rows with the same label ("Large" five times) are told apart by their number in the step's text.
                var repeated = table.Rows.GroupBy(r => r.Label).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
                var rows = table.Rows.Select(r =>
                {
                    var name = repeated.Contains(r.Label) ? $"{r.Label} ({r.Position.ToString(CultureInfo.CurrentCulture)})" : r.Label;
                    return new FocusRow(r.Label, r.Cells.Select((cell, i) => (FocusField?)FocusField.ForCell(cell, columns[i].Title, name)).ToList());
                }).ToList();
                groups.Add(new FocusGroup(page.Definition.Id + "." + table.Definition.Id, page.Name, table.Label, columns, rows, true,
                    Users(table.Definition.Id)));
            }
            if (page.Cells.Any(c => !c.IsCalculated))
            {
                var rows = page.Cells.Select(c => new FocusRow(c.Label, new FocusField?[] { FocusField.ForCell(c, "Value", c.Label) })).ToList();
                groups.Add(new FocusGroup(page.Definition.Id + ".cells", page.Name, "Page cells", new[] { new FocusColumn("Value", string.Empty) },
                    rows, true, Users(null)));
            }
        }
        foreach (var entry in Tests.Where(t => t.TakesReadings && !t.IsChecklist))
        {
            var inputs = entry.Inputs.Where(i => i.IsNumeric && i.Readings.Count > 0).ToList();
            if (inputs.Count == 0) continue;
            var most = inputs.Max(i => i.Readings.Count);
            var columns = Enumerable.Range(1, most)
                .Select(n => new FocusColumn(most == 1 ? "Value" : "Reading " + n.ToString(CultureInfo.CurrentCulture), string.Empty)).ToList();
            var rows = inputs.Select(i => new FocusRow(i.LabelWithUnit, Enumerable.Range(0, most)
                .Select(k => k < i.Readings.Count ? FocusField.ForReading(i.Readings[k], columns[k].Title) : null).ToList())).ToList();
            groups.Add(new FocusGroup("test:" + entry.Definition.Id, entry.Section, entry.Name, columns, rows, false,
                new[] { entry.Definition.Id }, isCard: true));
        }
        return groups;
    }

    /// <summary>Changes when <see cref="FocusGroups"/> would come out with other rows or boxes.</summary>
    private string FocusShape() =>
        string.Join(",", DataEntryPages.Select(p => (p.IsReadOnly ? "r" : "w") + string.Join(".", p.Tables.Select(t => t.Rows.Count)))) + "|" +
        string.Join(",", Tests.Select(t => (t.TakesReadings ? "p" : "n") + string.Join(".", t.Inputs.Select(i => i.Readings.Count))));

    private FocusTestResult? FocusResult(string id) =>
        Tests.FirstOrDefault(t => string.Equals(t.Definition.Id, id, StringComparison.Ordinal)) is { } t
            ? new FocusTestResult(id, t.Name, t.NotPerformed ? TestStatus.NotPerformed : t.Status, t.ResultText, t.LimitText, t.PreviousText)
            : null;

    /// <summary>
    /// The gauge of a test card reading whose test has limits: a Value test's limits; a percent-error or deviation test's limits
    /// around the input's target. The previous test's value marks a Value test. Page cells have no limit of their own: null.
    /// </summary>
    private FocusGauge? FocusGauge(FocusField field)
    {
        if (field.Source is not ReadingViewModel reading) return null;
        var entry = reading.Input.Entry;
        var definition = entry.Definition;
        if (definition.Limits is not { } limits || limits.Min is null && limits.Max is null) return null;
        double low, high;
        double? previous = null;
        if (TestMethods.Is(definition.Method, TestMethods.Value))
        {
            low = limits.Min ?? limits.Max!.Value - Math.Abs(limits.Max.Value);
            high = limits.Max ?? limits.Min!.Value + Math.Abs(limits.Min.Value);
            previous = entry.PreviousValue;
        }
        else if (TestFormat.TryParse(reading.Input.Target, out var target) &&
                 (TestMethods.Is(definition.Method, TestMethods.PercentError) || TestMethods.Is(definition.Method, TestMethods.Deviation)))
        {
            var percent = TestMethods.Is(definition.Method, TestMethods.PercentError);
            double Around(double limit) => percent ? target * (1 + limit / 100) : target + limit;
            low = Around(limits.Min ?? -Math.Abs(limits.Max!.Value));
            high = Around(limits.Max ?? Math.Abs(limits.Min!.Value));
        }
        else return null;
        if (high < low) (low, high) = (high, low);
        var span = Math.Max(high - low, Math.Abs(high) * 0.02 + 1e-9);
        var unit = string.IsNullOrWhiteSpace(reading.Input.Unit) ? string.Empty : " " + reading.Input.Unit;
        return new FocusGauge(low, high, low - span / 2, high + span / 2,
            $"Limit {TestFormat.Number(low, definition.Decimals)} to {TestFormat.Number(high, definition.Decimals)}{unit}", previous);
    }

    /// <summary>The box the keyboard is in now: voice entry fills it (a test card reading or a Data Entry cell).</summary>
    private void FocusFieldFocused(FocusField? field) => SetVoiceField(VoiceFieldOf(field));

    /// <summary>The voice entry field of a Focus mode box, or null when voice can't fill it.</summary>
    internal static VoiceField? VoiceFieldOf(FocusField? field) => field?.Source switch
    {
        ReadingViewModel reading => VoiceField.ForReading(reading),
        PageCellViewModel cell => VoiceField.ForPageCell(cell),
        _ => null,
    };

    /// <summary>Voice first: the microphone button of the steps starts or stops the dialog's voice entry.</summary>
    private void ToggleFocusVoice()
    {
        if (IsListening) StopVoiceCommand.Execute(null);
        else StartVoiceCommand.Execute(null);
    }

    /// <summary>Shows the dialog's voice entry state on the steps.</summary>
    private void RelayVoiceToFocusSteps(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (FocusSteps is not { } steps) return;
        if (e.PropertyName == nameof(IsListening)) steps.IsListening = IsListening;
        else if (e.PropertyName == nameof(VoiceStatus)) steps.VoiceStatus = VoiceStatus ?? string.Empty;
    }
}
