using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>The suite assignment part of the unit's Testing tab: the assignment text, New Test and Start from last.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>Resolves the loaded unit's suite assignment and whether it has a completed test to start from.</summary>
    private void LoadAssignment()
    {
        Assignment = _unit is null ? null : new ReleaseManager().ResolveFor(GlobalConfig.currentUser, _unit);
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
        nameof(HasNotice), nameof(NewTestTip), nameof(StartFromLastTip))]
    private AssignmentResult? _assignment;

    /// <summary>True when the unit has a completed test that Start from last can copy readings from.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanStartFromLast), nameof(StartFromLastTip))]
    private bool _hasLastCompleted;

    /// <summary>New Test is available to staff when a published suite version is assigned to the unit.</summary>
    public bool CanAddTest => HasUnit && CanEdit && Assignment is { IsTestable: true };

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
        : HasUnit && CanEdit && Assignment?.DisabledReason is { } reason ? reason
        : "Start testing this unit";

    /// <summary>The tooltip of Start from Last Test: its purpose, or why it is disabled.</summary>
    public string StartFromLastTip => CanStartFromLast ? "Start a new test with the readings of this unit's last completed test"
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
        var result = new ReleaseManager().ResolveFor(GlobalConfig.currentUser, _unit);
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

}
