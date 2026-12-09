using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The survey of a site visit: one full-window screen that walks through the visit's units in turn. The rail lists the units in the
/// plan's order (most urgent first) with where each stands (<see cref="SiteSurvey"/>); the main area is the current unit's testing
/// dialog, shown in place (<see cref="TestSessionEditorViewModel.ShowInSurvey"/>): a draft is resumed, otherwise a new test starts
/// with the previous unit's test equipment ticked. Complete &amp; Next moves to the next unit still to test; moving to another unit
/// saves what was entered as a draft. The finish step (<c>SiteSurveyViewModel.Finish.cs</c>) sums up the visit with Sign All,
/// Visit Report and Mark Reports Sent of the site visit plan. Physicists and administrators: the entry points are hidden from
/// clients and trainees, and a test opens read-only for them.
/// </summary>
public sealed partial class SiteSurveyViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action? _closed;

    /// <summary>The units skipped in this survey, with their reasons (kept by the open survey only).</summary>
    private readonly Dictionary<int, string> _skipped = new();

    /// <summary>The survey's units in the order it started with, so a unit that leaves the plan once tested keeps its place.</summary>
    private List<int> _order = new();

    /// <summary>The test equipment ticked on the last test left or saved: ticked again on the next new test.</summary>
    private IReadOnlySet<int> _lastInstruments = new HashSet<int>();

    /// <summary>True while the survey itself sets the rail's selection (no unit is opened for it).</summary>
    private bool _switching;

    /// <param name="dialog">The page's dialog manager, which shows the survey.</param>
    /// <param name="site">The site visited.</param>
    /// <param name="day">The visit day; null: today.</param>
    /// <param name="closed">Called once the survey has closed (the page re-reads its tests).</param>
    /// <param name="chooseUnits">Opens on the Choose units step (Start Visit in the Site Workspace) instead of the first unit.</param>
    public SiteSurveyViewModel(DialogManager dialog, Sites site, DateTime? day = null, Action? closed = null, bool chooseUnits = false)
    {
        _dialog = dialog;
        _closed = closed;
        Site = site;
        Day = (day ?? DateTime.Today).Date;
        Visit = new SiteVisitViewModel(InnerDialog, site, _ => { }, Day, changed: Refresh);
        Refresh();
        if (chooseUnits) ShowChoices();
        else if (Units.Count > 0) GoToNext(-1);
    }

    public Sites Site { get; }
    public DateTime Day { get; }
    public string Title => $"Survey · {Site.Name}";
    public string DayText => Day.ToString("D", CultureInfo.CurrentCulture);

    /// <summary>Questions asked over the survey (Recover or Discard autosaved work) and the finish step's Sign All.</summary>
    public DialogManager InnerDialog { get; } = new();

    /// <summary>Physicists and administrators test, skip and sign; anyone else sees the tests read-only.</summary>
    public bool CanEdit => ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>The rail: the survey's units in order, with where each stands.</summary>
    public BulkObservableCollection<SurveyUnitRow> Units { get; } = new();

    public bool HasUnits => Units.Count > 0;

    /// <summary>"3 of 7 units done · 1 skipped".</summary>
    public string ProgressText
    {
        get
        {
            var done = Units.Count(r => r.Item.IsDone);
            var skipped = Units.Count(r => r.Item.State == SurveyUnitState.Skipped);
            return $"{done} of {Units.Count.Plural("unit")} done" + (skipped > 0 ? $" · {skipped} skipped" : "");
        }
    }

    /// <summary>The unit on screen (the rail's selection); null on the finish step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoPrevious), nameof(CanGoNext), nameof(CanSkip), nameof(IsCurrentSkipped), nameof(CurrentSkipReason))]
    private SurveyUnitRow? _currentRow;

    /// <summary>The current unit's testing dialog, shown in place; null for a skipped unit, a unit that can't be tested, or the finish step.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasEditor))]
    private TestSessionEditorViewModel? _editor;

    public bool HasEditor => Editor is not null;

    /// <summary>Why the current unit has no test to show (no suite released for it, no protocol …).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasUnitProblem))]
    private string? _unitProblem;

    public bool HasUnitProblem => !string.IsNullOrWhiteSpace(UnitProblem);

    /// <summary>What the last step did, or why it could not ("Test completed", "Enter why this unit is skipped.").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    public bool IsCurrentSkipped => CurrentRow?.Item.State == SurveyUnitState.Skipped;
    public string? CurrentSkipReason => CurrentRow?.Item.SkipReason;

    private int CurrentIndex => CurrentRow is { } row ? Units.IndexOf(row) : -1;
    public bool CanGoPrevious => CurrentIndex > 0;
    public bool CanGoNext => CurrentIndex >= 0 && CurrentIndex < Units.Count - 1;

    /// <summary>Reads where each unit stands again; the rail keeps its rows (and selection) while the units are the same.</summary>
    internal void Refresh()
    {
        List<SurveyUnit> items = new();
        if (Attempt(() => items = SiteSurvey.Read(Site.SiteID ?? 0, Day, _order, _skipped), "Could not read the units of the survey.") is { } failure)
        {
            Message = failure;
            return;
        }

        if (items.Select(i => i.Unit.id ?? 0).SequenceEqual(Units.Select(r => r.UnitId)))
            for (var i = 0; i < items.Count; i++) Units[i].Item = items[i];
        else
        {
            var current = CurrentRow?.UnitId;
            _switching = true;
            Units.ReplaceAll(items.Select(i => new SurveyUnitRow(i)));
            CurrentRow = Units.FirstOrDefault(r => r.UnitId == current);
            _switching = false;
        }

        _order = Units.Select(r => r.UnitId).ToList();
        OnPropertyChanged(nameof(HasUnits));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(IsCurrentSkipped));
        OnPropertyChanged(nameof(CurrentSkipReason));
        OnPropertyChanged(nameof(CanSkip));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        RefreshSummary();
    }

    // ------------------------------------------------------------------ moving between units

    /// <summary>A unit picked on the rail: the test on screen is saved (it stays if it can't be), then the unit opens.</summary>
    partial void OnCurrentRowChanged(SurveyUnitRow? oldValue, SurveyUnitRow? newValue)
    {
        if (_switching || newValue is null) return;
        Message = null;
        if (!LeaveEditor())
        {
            // The rail is changing its selection now: it goes back once that is over.
            Dispatcher.UIThread.Post(() => SetCurrent(oldValue));
            return;
        }

        IsFinishing = false;
        IsChoosing = false;
        Open(newValue);
    }

    private void SetCurrent(SurveyUnitRow? row)
    {
        _switching = true;
        CurrentRow = row;
        _switching = false;
    }

    /// <summary>Shows a unit: its draft or test of the day, a new test, or why it can't be tested.</summary>
    internal void Select(SurveyUnitRow row)
    {
        SetCurrent(row);
        IsFinishing = false;
        IsChoosing = false;
        Open(row);
    }

    /// <summary>The next unit still to test after the one at <paramref name="after"/>; the finish step when none is left.</summary>
    private void GoToNext(int after)
    {
        if (SiteSurvey.NextOpen(Units.Select(r => r.Item).ToList(), after) is { } next) Select(Units[next]);
        else ShowFinish();
    }

    /// <summary>Saves and leaves the test on screen, re-reads the units, then shows the unit at <paramref name="index"/>.</summary>
    private void MoveTo(int index)
    {
        Message = null;
        if (!LeaveEditor()) return;
        Refresh();
        if (index >= 0 && index < Units.Count) Select(Units[index]);
    }

    [RelayCommand]
    private void PreviousUnit()
    {
        if (CanGoPrevious) MoveTo(CurrentIndex - 1);
    }

    [RelayCommand]
    private void NextUnit()
    {
        if (CanGoNext) MoveTo(CurrentIndex + 1);
    }

    /// <summary>Images: the testing dialog's Images tab (the unit's image series, Add from unit library, open in the DICOM Viewer).</summary>
    [RelayCommand]
    private void OpenImages()
    {
        if (Editor is { } editor) editor.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
    }

    /// <summary>
    /// Leaves the test on screen: what was entered is saved (<see cref="TestSessionEditorViewModel.LeaveForSurvey"/>). False, with
    /// the test's message, when it can't be saved: the test stays on screen.
    /// </summary>
    internal bool LeaveEditor()
    {
        if (Editor is not { } editor) return true;
        if (!editor.LeaveForSurvey())
        {
            Message = editor.ValidationMessage ?? "This test can't be saved yet: see the test for what is missing.";
            return false;
        }

        Remember(editor);
        Editor = null;
        return true;
    }

    /// <summary>Close (and Esc, and the testing dialog's Close): saves the test on screen, then closes the survey.</summary>
    [RelayCommand]
    private void Close()
    {
        if (!LeaveEditor()) return;
        if (PageClose is { } page) page();
        else _dialog.Close(this);
        _closed?.Invoke();
    }

    /// <summary>
    /// Set when a page shows the survey in its own area (the Site Workspace's record area, SWS-04) instead of as a dialog: Close
    /// calls it instead of closing a dialog.
    /// </summary>
    public Action? PageClose { get; set; }

    /// <summary>Shown inside a page: the survey fills the space it is given instead of the window.</summary>
    public bool IsEmbedded => PageClose is not null;

    // ------------------------------------------------------------------ the test on screen

    private void Open(SurveyUnitRow row)
    {
        UnitProblem = null;
        Editor = null;
        if (row.Item.State == SurveyUnitState.Skipped) return;
        TestSessionEditorViewModel? editor = null;
        if (Attempt(() => editor = CreateEditor(row.Item), "Could not open the unit's test.") is { } failure)
        {
            UnitProblem = failure;
            return;
        }

        if (editor is null) return;
        if (editor.PendingRecovery() is { } recovered)
        {
            OfferRecovery(editor, recovered);
            return;
        }

        Present(editor);
    }

    /// <summary>
    /// The testing dialog of a unit: its draft or its test of the day (stamped suite version, else its protocol; a signed one
    /// read-only), or a new test on the unit's suite assignment. Null, with <see cref="UnitProblem"/>, when there is nothing to open.
    /// </summary>
    private TestSessionEditorViewModel? CreateEditor(SurveyUnit item)
    {
        var unit = item.Unit;
        if (item.Session?.Id is { } id)
        {
            var session = TestManager.GetSession(id);
            if (session is null)
            {
                UnitProblem = "The test no longer exists.";
                return null;
            }

            var readOnly = session.IsSigned || !CanEdit;
            if (session.SuiteVersionId is not null && ReleaseManager.AssignmentFor(session) is { Resolved: { } stamped })
                return new TestSessionEditorViewModel(InnerDialog, Site, unit, stamped, session, readOnly);
            if (TestProtocolService.For(session.UnitType) is not { } protocol)
            {
                UnitProblem = "No test protocol is defined for this unit's modality.";
                return null;
            }

            return new TestSessionEditorViewModel(InnerDialog, Site, unit, protocol, session, readOnly)
            {
                ProtocolProblem = TestProtocolService.ProblemFor(protocol.UnitType)
            };
        }

        if (!CanEdit)
        {
            UnitProblem = "This unit has no test today.";
            return null;
        }

        var result = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit);
        if (result.Assignment is not { Resolved: { } resolved } assignment)
        {
            UnitProblem = result.DisabledReason ?? "This unit can't be tested yet.";
            return null;
        }

        var unitType = Modalities.Normalize(unit.Modality) ?? unit.Modality ?? string.Empty;
        var fresh = TestSessionFactory.NewFromSuite(unit.id!.Value, unitType, TestSession.TestTypes[0], Day,
            GlobalConfig.currentUser?.DisplayName, assignment);
        var editor = new TestSessionEditorViewModel(InnerDialog, Site, unit, resolved, fresh);
        editor.CarryInstruments(_lastInstruments);
        return editor;
    }

    /// <summary>"Recover unsaved changes from …?", as on the Test Results tab: Recover opens the autosaved work, Discard deletes it.</summary>
    private void OfferRecovery(TestSessionEditorViewModel editor, RecoveredSession recovered)
    {
        var when = recovered.SavedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        InnerDialog.CreateDialog($"Recover unsaved changes from {when}?",
                "Olympus closed before this test was saved. Recover opens it with the readings, Not performed marks, notes and test equipment entered then; Discard deletes them.")
            .WithPrimaryButton("Recover", () =>
            {
                InnerDialog.Close(true);
                var next = editor;
                if (Attempt(() => next = editor.Recover(recovered), "Could not recover the autosaved changes.") is { } failure)
                    Message = failure + " The test opens as it was saved.";
                Present(next);
            })
            .WithSecondaryButton("Discard", () =>
            {
                InnerDialog.Close(true);
                editor.DiscardRecovery();
                Present(editor);
            }, DialogButtonStyle.Destructive)
            .Show();
    }

    private void Present(TestSessionEditorViewModel editor)
    {
        editor.ShowInSurvey(OnSaved, () => CloseCommand.Execute(null));
        editor.Replaced += Present;   // an amendment reopened on the test list of the newest formula rules, or reloaded after a sync
        Editor = editor;
    }

    /// <summary>
    /// Save Draft or Complete &amp; Next in the testing dialog: a completed test moves to the next unit still to test (the finish step
    /// when none is left); a draft opens again, saved.
    /// </summary>
    private void OnSaved(TestSessionEditorViewModel editor)
    {
        Remember(editor);
        if (!ReferenceEquals(Editor, editor)) return;
        Editor = null;
        var index = CurrentIndex;
        var saved = editor.Result;
        Refresh();
        if (saved is { IsComplete: true })
        {
            GoToNext(index);
            var failed = saved.CountedResults.Count(r => r.Status == TestStatus.Fail);
            Message = failed > 0 ? $"Test completed: {failed.Plural("failed item")} added to Follow-ups" : "Test completed";
            return;
        }

        if (CurrentRow is { } row) Open(row);
        Message = "Test saved as a draft";
    }

    /// <summary>Keeps the test equipment ticked on a test that could be edited, for the next new test.</summary>
    private void Remember(TestSessionEditorViewModel editor)
    {
        if (editor.IsReadOnly) return;
        var ids = editor.SessionEquipment.Selected().Select(i => i.InstrumentId).ToHashSet();
        if (ids.Count > 0) _lastInstruments = ids;
    }

    /// <summary>Test seam: the instruments the next new test starts with.</summary>
    internal IReadOnlySet<int> CarriedInstruments => _lastInstruments;
}
