using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels.PastResults;

namespace Olympus_2.ViewModels;

/// <summary>
/// Imported tests in the hub (Q37): rows of the Tests tab among the completed tests, each with an Imported badge and who imported it and
/// when, opened read only. Also the unit's actions that import past results.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    private PastResultFlow? _pastResults;

    private PastResultFlow PastResults => _pastResults ??= new PastResultFlow(Dialog, (title, message, ok) => NotifyUser(title, message, ok), ReloadRecord);

    /// <summary>The Tests tab's rows under the drafts: completed and imported tests, newest first.</summary>
    private IEnumerable<WorkspaceRow> TestRows(WorkspaceRecordData r, bool isUnit) => r.Sessions.Concat(r.ImportedTests)
        .OrderByDescending(s => s.Session.TestDate).ThenByDescending(s => s.Session.Id)
        .Select(s => isUnit
            ? new WorkspaceRow(SessionKey(s), s.Session.TestDate.ToIsoDay(), LineOf(s), new[] { TestCell(s), new WorkspaceCell(s.Session.Physicist ?? "—") }, TestActions(r, s))
            : new WorkspaceRow(SessionKey(s), Units.MakeModelLabel(s.Unit), $"{UnitLine(s.Unit)} · {LineOf(s)}",
                new[] { new WorkspaceCell(s.Session.TestDate.ToIsoDay()), TestCell(s) }, TestActions(r, s)));

    private static string LineOf(WorkspaceSession s) => s.Session.ImportedText is { } imported ? string.Join(" · ", new[] { s.Session.TestType, s.Count?.Text, imported }.Where(t => !string.IsNullOrWhiteSpace(t))) : SessionLine(s);

    private static WorkspaceCell TestCell(WorkspaceSession s) => !s.Session.IsImported ? ResultCell(s)
        : WorkspaceCell.Badge(StatusBadgeCell.Neutral, TestSession.Imported);   // short: the column grows to its widest badge

    private WorkspaceAction[] TestActions(WorkspaceRecordData r, WorkspaceSession s) => s.Session.IsImported ? ImportedActions(r, s, primary: false) : SessionActions(r, s);

    private WorkspaceAction[] ImportedActions(WorkspaceRecordData r, WorkspaceSession s, bool primary) => new[]
    {
        WorkspaceAction.Of("Open", () => OpenImported(r, s), primary),
        WorkspaceAction.Of("View PDF", () => _ = ViewReport(r.Site, s))
    };

    private void OpenImported(WorkspaceRecordData r, WorkspaceSession s)
    {
        TestSession? session = null;
        if (Try("Imported Test", () => session = TestManager.GetSession(s.Session.Id!.Value) ?? throw new InvalidOperationException("The test no longer exists."),
                failure: "Could not open the imported test.")) PastResults.ShowTest(r.Site, s.Unit, session!);
    }

    /// <summary>The details pane of an imported test; null when the key is not one's.</summary>
    private WorkspaceDetail? ImportedDetail(WorkspaceRecordData r, string key)
    {
        if (r.ImportedTests.FirstOrDefault(s => SessionKey(s) == key) is not { } s) return null;
        var session = s.Session;
        var actions = new List<WorkspaceAction>(ImportedActions(r, s, primary: true));
        if (r.Unit is null) actions.Add(OpenUnitRecordAction(s.Unit));
        return new WorkspaceDetail($"{session.TestType} · {session.TestDate.ToIsoDay()}", $"{Units.MakeModelLabel(s.Unit)} · {UnitLine(s.Unit)}",
            new[] { WorkspaceBadge.Of(StatusBadgeCell.Neutral, TestSession.Imported) },
            new[]
            {
                new WorkspaceFact("Unit", Units.MakeModelLabel(s.Unit)),
                new WorkspaceFact("Test date", session.TestDate.ToIsoDay()),
                new WorkspaceFact("Date in the source", session.OriginalDateText),
                new WorkspaceFact("Physicist in the source", session.Physicist.TextOr("Not given")),
                new WorkspaceFact("Results", s.Count?.Text),
                new WorkspaceFact("Signed", "Not done or signed in Olympus")
            },
            new[] { new WorkspaceSection(TestSession.Imported, new[] { session.ImportedText + ".", session.Notes }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!).ToArray()) },
            actions);
    }

    /// <summary>"3 completed tests", with " · 2 imported" when there are some.</summary>
    private static string TestCountText(WorkspaceRecordData r) =>
        r.Sessions.Count.Plural("completed test") + (r.ImportedTests.Count == 0 ? string.Empty : $" · {r.ImportedTests.Count} imported");

    /// <summary>Hand Over Unit History… (Q99): reads the unit's history off the UI thread and opens the dialog.</summary>
    private Task HandOver(Units unit) => TryAsync("Unit History", async () =>
    {
        var sources = await Loader.Heavy(() => Services.UnitHandoverData.Read(unit.id!.Value)) ?? throw new InvalidOperationException("The unit no longer exists.");
        UnitHandoverViewModel.Show(Dialog, sources, (title, message) => NotifyUser(title, message));
    }, failure: "Could not read the unit's history.");

    /// <summary>The unit's handover and past result actions of the ⋯ menu, for staff who may edit.</summary>
    private IEnumerable<WorkspaceAction> PastResultActions(Units unit)
    {
        if (!PastResultFlow.Allowed) yield break;
        yield return WorkspaceAction.Of("Hand Over Unit History…", () => _ = HandOver(unit));
        yield return WorkspaceAction.Of("Import Past Results…", () => _ = PastResults.ImportSpreadsheet(null, unit));
        yield return WorkspaceAction.Of("Import Provider Report…", () => PastResults.ImportReport(unit));
        yield return WorkspaceAction.Of("Past Result Imports…", () => PastResults.ShowImports(unit));
    }
}
