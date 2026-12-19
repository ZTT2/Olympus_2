using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The suite assignment part of the unit's Testing tab: the assignment text, New Test and Start from last.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>Resolves the loaded unit's suite assignment and whether it has a completed test to start from.</summary>
    private void LoadAssignment()
    {
        Assignment = _unit is null ? null : ReleaseManager.ResolveFor(GlobalConfig.currentUser, _unit);
        try
        {
            HasLastCompleted = _unit?.id is { } lastId && TestManager.GetLatestCompleted(lastId) is not null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // A failed read is reported by the test sessions load; Start from last just stays disabled.
            HasLastCompleted = false;
        }
    }
    /// <summary>What the suite assignment says for the loaded unit; null before a unit is loaded.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAddTest), nameof(CanStartFromLast), nameof(AssignmentText), nameof(NoticeText),
        nameof(HasNotice), nameof(NewTestTip), nameof(StartFromLastTip), nameof(SuitesNotSetUp), nameof(CanRetest), nameof(RetestTip),
        nameof(OpenText), nameof(OpenTip))]
    private AssignmentResult? _assignment;

    /// <summary>The seed is pending or failed: test sessions can be viewed but not created or edited (spec §2.3).</summary>
    public bool SuitesNotSetUp => Assignment is { NotSetUp: true };

    /// <summary>The tooltip of Retest Failed: its purpose, or why it is disabled.</summary>
    public string RetestTip => SuitesNotSetUp ? ReleaseManager.NotSetUpText : "Start a retest of only the items that failed, linked to this test's follow-ups";

    /// <summary>The tooltip of the open button: its purpose, or why the test opens read-only.</summary>
    public string OpenTip => SuitesNotSetUp && CanEdit ? ReleaseManager.NotSetUpText : "Open the selected test";

    /// <summary>True when the test session opens for viewing only: a client, suites not set up, or an unlinked test session.</summary>
    internal bool OpensReadOnly(TestSession? session) => IsReadOnly || SuitesNotSetUp || IsUnlinked(session) || IsUnitRetired
                                                         || (IsTraineeUser && session is { IsSigned: true }) || IsAwaitingMyReview(session) || _watchWho is not null;

    /// <summary>The loaded unit is retired: its tests stay, read-only, and no new test is started (Return to Service first).</summary>
    public bool IsUnitRetired => _unit?.IsRetired == true;

    public const string RetiredText = "This unit is retired. Return it to service to test it.";

    /// <summary>A test session with no suite version whose unit type is none of the modalities: only the legacy reader can show it (spec §2.3 step 4).</summary>
    private static bool IsUnlinked(TestSession? session) =>
        session is { SuiteVersionId: null } && (Modalities.Normalize(session.UnitType) is not { } modality || Array.IndexOf(Modalities.All, modality) < 0);

    private static string NoSuiteText(TestSession session) => $"This test session's unit type '{session.UnitType}' has no test suite.";

    /// <summary>True when the unit has a completed test that Start from last can copy readings from.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanStartFromLast), nameof(StartFromLastTip))]
    private bool _hasLastCompleted;

    /// <summary>New Test is available to staff when a published suite version is assigned to the unit.</summary>
    public bool CanAddTest => HasUnit && CanEdit && !IsUnitRetired && Assignment is { IsTestable: true };

    /// <summary>Start from last also needs a completed test to start from.</summary>
    public bool CanStartFromLast => CanAddTest && HasLastCompleted;

    /// <summary>The suite assignment line: "CT annual survey v3 · release 'Spring 2027' (pinned) · overrides: Siemens, Siemens Ysio Max", or why there is none.</summary>
    public string AssignmentText => !HasUnit || Assignment is null ? string.Empty
        : Assignment.Assignment is { } a ? DescribeAssignment(a)
        : Assignment.DisabledReason ?? string.Empty;

    /// <summary>The release pin fallback notice, shown beside the assignment.</summary>
    public string NoticeText => Assignment?.Notice ?? string.Empty;

    public bool HasNotice => NoticeText.Length > 0;

    /// <summary>The tooltip of New Test: its purpose, or why it is disabled.</summary>
    public string NewTestTip => CanAddTest ? "Start testing this unit"
        : HasUnit && CanEdit && IsUnitRetired ? RetiredText
        : HasUnit && CanEdit && Assignment?.DisabledReason is { } reason ? reason
        : "Start testing this unit";

    /// <summary>The tooltip of Start from Last Test: its purpose, or why it is disabled.</summary>
    public string StartFromLastTip => CanStartFromLast ? "Start a new test with the readings of this unit's last completed test"
        : HasUnit && CanEdit && IsUnitRetired ? RetiredText
        : HasUnit && CanEdit && Assignment?.DisabledReason is { } reason ? reason
        : HasUnit && CanEdit && CanAddTest ? "This unit has no completed test to start from."
        : "Start a new test with the readings of this unit's last completed test";

    private static string DescribeAssignment(SuiteAssignment a)
    {
        var name = string.IsNullOrWhiteSpace(a.SuiteName) ? "Test suite" : a.SuiteName;
        var text = $"{name} v{a.SuiteVersion.VersionNumber}";
        if (a.Release is { } release)
        {
            var how = a.Source == AssignmentSources.Pin ? "pinned" : "practice default";
            text += $" · release '{release.Name}' ({how})";
        }

        var layers = new[] { a.OverrideMake, a.OverrideModel }.Where(k => !string.IsNullOrWhiteSpace(k)).ToList();
        if (layers.Count > 0) text += " · overrides: " + string.Join(", ", layers);
        return text;
    }

    /// <summary>The unit's assignment, resolved again so a changed pin or practice default applies; null when not testable.</summary>
    private SuiteAssignment? ResolveNow()
    {
        if (_unit is null) return null;
        var result = ReleaseManager.ResolveFor(GlobalConfig.currentUser, _unit);
        Assignment = result;
        if (result.Assignment is null) _notify("Testing", result.DisabledReason ?? "This unit can't be tested yet.", false);
        return result.Assignment;
    }

    private string? CurrentPhysicist => GlobalConfig.currentUser?.DisplayName;

    [RelayCommand]
    private void NewTest()
    {
        if (!CanAddTest || _unit is null || _site is null) return;
        if (ResolveNow() is not { } assignment) return;
        var unitType = Modalities.Normalize(_unit.Modality) ?? _unit.Modality ?? string.Empty;
        var session = TestSessionFactory.NewFromSuite(_unit.id!.Value, unitType, TestSession.TestTypes[0], DateTime.Today, CurrentPhysicist, assignment);
        OpenSuiteEditor(session, assignment);
    }

    /// <summary>Starts a new test from the unit's last completed test, on the suite resolved fresh (spec §6.1).</summary>
    [RelayCommand]
    private void StartFromLast()
    {
        if (!CanStartFromLast || _unit is null || _site is null) return;
        if (ResolveNow() is not { } assignment) return;
        var session = TestSessionFactory.StartFromLast(_unit.id!.Value, DateTime.Today, CurrentPhysicist, assignment);
        if (session is null)
        {
            _notify("Testing", "This unit has no completed test to start from.", false);
            return;
        }

        OpenSuiteEditor(session, assignment);
    }

    // ================================================================== View Suite

    /// <summary>Registers the View Suite dialog before it is ever opened; one the page already registered is left as it is.</summary>
    private void RegisterSuiteViewer()
    {
        try { _dialog.Register<Olympus_2.Views.SuiteViewerView, SuiteViewerViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
    }

    /// <summary>View Suite is read-only; it needs a unit whose suite assignment resolved a suite. The button is hidden from client accounts.</summary>
    public bool CanViewSuite => HasUnit && Assignment is { Assignment.Resolved: not null };

    /// <summary>The tooltip of View Suite: its purpose, or why it is disabled.</summary>
    public string ViewSuiteTip => CanViewSuite ? "View the test suite this unit is tested with: tests, formulas, limits and walkthroughs"
        : HasUnit && Assignment?.DisabledReason is { } reason ? reason
        : "View the test suite this unit is tested with";

    partial void OnAssignmentChanged(AssignmentResult? value)
    {
        OnPropertyChanged(nameof(CanViewSuite));
        OnPropertyChanged(nameof(ViewSuiteTip));
        ViewSuiteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Opens the read-only View Suite dialog on the suite this unit gets for the signed-in user.</summary>
    [RelayCommand(CanExecute = nameof(CanViewSuite))]
    private void ViewSuite()
    {
        if (!CanViewSuite || ResolveNow() is not { Resolved: not null } assignment) return;
        var viewer = new SuiteViewerViewModel(_dialog, assignment, AssignmentText, NoticeText);
        _dialog.CreateDialog(viewer).Dismissible().Show();
    }
}
