using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Controls;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Tests still in Draft on the Tests tab (item 27): Save Draft closes the testing screen, so the draft must be easy to find
/// again. Each draft is a row above the completed tests, with a Draft badge and Continue, which opens it in the testing screen.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The row key of a draft (never the same as a completed test's key).</summary>
    internal static string DraftKey(WorkspaceDraft d) => "draft:" + d.SessionId;

    /// <summary>The Draft badge with the draft's progress ("Draft · 3 / 10 done").</summary>
    private static WorkspaceCell DraftCell(WorkspaceDraft d) =>
        WorkspaceCell.Badge(StatusBadgeCell.Pending, d.Total == 0 ? "Draft" : $"Draft · {d.Done} / {d.Total} done");

    /// <summary>The record's drafts as Tests rows (unit record: date first; site record: the unit first).</summary>
    private IEnumerable<WorkspaceRow> DraftRows(WorkspaceRecordData r, bool isUnit) => r.Drafts
        .Select(d => (Draft: d, Unit: r.Unit ?? r.UnitById(d.UnitId)))
        .Where(x => x.Unit is not null)
        .Select(x => isUnit
            ? new WorkspaceRow(DraftKey(x.Draft), x.Draft.TestDate.ToIsoDay(), x.Draft.Text,
                new[] { DraftCell(x.Draft), new WorkspaceCell(x.Draft.Physicist ?? "—") }, DraftActions(x.Draft, x.Unit!, primary: true))
            : new WorkspaceRow(DraftKey(x.Draft), Units.MakeModelLabel(x.Unit!), $"{UnitLine(x.Unit!)} · {x.Draft.Text}",
                new[] { new WorkspaceCell(x.Draft.TestDate.ToIsoDay()), DraftCell(x.Draft) }, DraftActions(x.Draft, x.Unit!, primary: true)));

    private WorkspaceAction[] DraftActions(WorkspaceDraft d, Units unit, bool primary) =>
        new[] { WorkspaceAction.Of("Continue", () => ContinueDraft(d, unit), primary) };

    /// <summary>The details pane of a draft row; null when the key is not a draft's.</summary>
    private WorkspaceDetail? DraftDetail(WorkspaceRecordData r, string key)
    {
        if (r.Drafts.FirstOrDefault(d => DraftKey(d) == key) is not { } draft || (r.Unit ?? r.UnitById(draft.UnitId)) is not { } unit) return null;
        var actions = new List<WorkspaceAction>(DraftActions(draft, unit, primary: true));
        if (r.Unit is null) actions.Add(OpenUnitRecordAction(unit));
        return new WorkspaceDetail($"Draft · {draft.TestDate.ToIsoDay()}", $"{Units.MakeModelLabel(unit)} · {UnitLine(unit)}",
            new[] { WorkspaceBadge.Of(StatusBadgeCell.Pending, "Draft") },
            new[]
            {
                new WorkspaceFact("Unit", Units.MakeModelLabel(unit)),
                new WorkspaceFact("Test date", draft.TestDate.ToIsoDay()),
                new WorkspaceFact("Physicist", draft.Physicist),
                new WorkspaceFact("Progress", draft.Total == 0 ? null : $"{draft.Done} / {draft.Total} done")
            },
            new[] { new WorkspaceSection("Draft", new[] { "Saved as a draft. Continue opens it in the testing screen with everything entered so far." }) },
            actions);
    }

    /// <summary>"2 drafts · " before the Tests tab's count of completed tests; empty without drafts.</summary>
    private static string DraftsPrefix(WorkspaceRecordData r) => r.Drafts.Count == 0 ? string.Empty : r.Drafts.Count.Plural("draft") + " · ";

    /// <summary>
    /// Start Test on a unit that has a draft: asks first, so a saved draft is continued rather than left behind for a new,
    /// empty test. True when the question is showing (Start Test then waits for the answer).
    /// </summary>
    private bool AskAboutDraft(WorkspaceDraft draft, Units unit, int unitId, Sites site)
    {
        Dialog.CreateDialog("Continue the draft?",
                $"This unit has a test saved as a draft ({draft.Text}). Continue it, or start a new test beside it.")
            .WithPrimaryButton("Continue Draft", () =>
            {
                Dialog.Close(true);
                ContinueDraft(draft, unit);
            })
            .WithSecondaryButton("Start New Test", () =>
            {
                Dialog.Close(true);
                if (IsHostingEditor) return;
                UnitTabs.Testing.StartNewTest(unitId);
                UnitTabs.UseTestingUnit(unit, site);
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
        return true;
    }

    /// <summary>Continue on a draft row: the draft in the hub's testing screen.</summary>
    private void ContinueDraft(WorkspaceDraft draft, Units unit)
    {
        if (IsHostingEditor || _record is not { } r) return;
        UnitTabs.Testing.RevealSession(draft.UnitId, draft.SessionId, open: true);
        UnitTabs.UseTestingUnit(unit, r.Site);
    }
}
