using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The test plan (TST.14): a sheet before the readings start with what is going on with the unit (unit context, shared block 10), the
/// test equipment with its calibration on the test date, the typical time from earlier tests (time entries, shared block 20) and the
/// tests by section; a test can be skipped up front with a reason (it is marked Not performed and the reason goes in its notes).
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The Test Plan button: an editable test that is not signed yet.</summary>
    public bool CanPlan => CanEdit && !IsSigned;

    [RelayCommand]
    private void OpenPlan()
    {
        if (!CanPlan) return;
        InnerDialog.Register<Views.TestPlanView, TestPlanViewModel>();
        var plan = new TestPlanViewModel(InnerDialog, Title, PlanContext(), PlanInstruments(), PlanRows(), TypicalTimeText());
        InnerDialog.CreateDialog(plan)
            .WithSuccessCallback(_ => ApplySkips(plan.Rows))
            .Dismissible()
            .Show();
    }

    /// <summary>One row per test not marked Not performed yet.</summary>
    internal IReadOnlyList<TestPlanRow> PlanRows() =>
        Tests.Where(t => !t.NotPerformed).Select(t => new TestPlanRow(t.Definition.Id, t.Name, t.Definition.Section ?? string.Empty)).ToList();

    internal IReadOnlyList<TestPlanInstrument> PlanInstruments() =>
        SessionEquipment.Instruments.Where(i => i.IsSelected || !i.IsExpired)
            .Select(i => new TestPlanInstrument(i.Name, i.StatusText, i.IsExpired ? "Bad" : i.IsDueSoon ? "Warn" : i.IsCurrent ? "Ok" : "Neutral"))
            .ToList();

    /// <summary>Marks the skipped tests Not performed and puts "Skipped before the test: reason" in their notes. Returns how many.</summary>
    internal int ApplySkips(IEnumerable<TestPlanRow> rows)
    {
        var skipped = 0;
        foreach (var row in rows.Where(r => r.Skip))
        {
            var entry = Tests.FirstOrDefault(t => string.Equals(t.Definition.Id, row.TestId, StringComparison.OrdinalIgnoreCase));
            if (entry is null || !entry.CanEdit) continue;
            entry.NotPerformed = true;
            var note = $"Skipped before the test: {(string.IsNullOrWhiteSpace(row.Reason) ? "no reason given" : row.Reason.Trim())}";
            entry.Notes = string.IsNullOrWhiteSpace(entry.Notes) ? note : entry.Notes.TrimEnd() + Environment.NewLine + note;
            skipped++;
        }
        if (skipped > 0) ValidationMessage = $"{skipped.Plural("test")} skipped before the test.";
        return skipped;
    }

    /// <summary>The unit's open follow-ups, last signed test and next visit, as lines; empty when they can't be read (logged).</summary>
    private IReadOnlyList<string> PlanContext()
    {
        if (Unit.id is not { } unitId) return [];
        try
        {
            var context = UnitContext.Read(unitId);
            var lines = new List<string>();
            lines.Add(context.OpenFollowUps.Count == 0 ? "No open follow-ups"
                : $"{context.OpenFollowUps.Count.Plural("open follow-up")}: {string.Join(", ", context.OpenFollowUps.Take(4).Select(f => f.TestName))}");
            if (context.LastSignedTest is { } last) lines.Add($"Last signed test {last:yyyy-MM-dd}");
            if (context.OpenServiceCalls.Count > 0) lines.Add(context.OpenServiceCalls.Count.Plural("open service call"));
            lines.Add($"QC: {context.QcTrendText}");
            return lines;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("The unit context could not be read for the test plan.", e);
            return [];
        }
    }

    /// <summary>"About 1 h 20 min (typical of 4 earlier tests)", or empty without timed earlier tests.</summary>
    private string TypicalTimeText()
    {
        if (Unit.id is not { } unitId) return string.Empty;
        try
        {
            var ids = TestManager.GetSessions(unitId).Where(s => s.Id is { } id && id != _sessionId).Select(s => s.Id!.Value).ToList();
            return TimeEntries.TypicalMinutes("TestSessions", ids) is { } minutes
                ? $"About {TimeEntries.Text(minutes * 60)} (typical of the timed earlier tests of this unit)"
                : string.Empty;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("The typical test time could not be read for the test plan.", e);
            return string.Empty;
        }
    }
}

/// <summary>One test of the plan: skip it up front with a reason.</summary>
public sealed partial class TestPlanRow(string testId, string name, string section) : ObservableObject
{
    public string TestId { get; } = testId;
    public string Name { get; } = name;
    public string Section { get; } = section;

    [ObservableProperty] private bool _skip;
    [ObservableProperty] private string? _reason;
}

/// <summary>One instrument of the plan with its calibration on the test date; Tone is a <c>StatusPill</c> tone.</summary>
public sealed record TestPlanInstrument(string Name, string Status, string Tone);

/// <summary>The Test plan sheet (TST.14).</summary>
public sealed partial class TestPlanViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public TestPlanViewModel(DialogManager dialog, string title, IReadOnlyList<string> context, IReadOnlyList<TestPlanInstrument> instruments,
        IReadOnlyList<TestPlanRow> rows, string typicalTime)
    {
        _dialog = dialog;
        Title = $"Test plan: {title}";
        Context = context;
        Instruments = instruments;
        Rows = rows;
        TypicalTime = typicalTime;
    }

    public string Title { get; }
    public IReadOnlyList<string> Context { get; }
    public IReadOnlyList<TestPlanInstrument> Instruments { get; }
    public bool HasInstruments => Instruments.Count > 0;
    public IReadOnlyList<TestPlanRow> Rows { get; }
    public string TypicalTime { get; }
    public bool HasTypicalTime => TypicalTime.Length > 0;

    [RelayCommand]
    private void Begin() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
