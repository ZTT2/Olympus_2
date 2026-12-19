using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit timeline (glossary): every stored event of a unit, built by <see cref="UnitTimeline"/>. The Overview's Activity card
/// shows the newest of them (with a site's dose reports and documents); View Timeline on a unit's card opens them all.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The events of every unit in the record, each with its filter kind, as Activity card lines.</summary>
    private List<(TimelineKind Kind, ActivityEvent Event)> UnitEvents(WorkspaceRecordData r)
    {
        var units = r.Unit is { } one ? new[] { one } : r.Units.Select(d => d.Unit).ToArray();
        var result = new List<(TimelineKind, ActivityEvent)>();
        foreach (var unit in units)
        {
            var where = WhereOf(r, unit);
            foreach (var e in TimelineOf(r, unit))
                result.Add((e.Kind, new ActivityEvent(e.When, e.What, r.Unit is null ? where : e.Detail ?? where, BadgeOf(e.Step), IconOf(e.Step),
                    GoFor(r, unit, e))));
        }

        return result;
    }

    /// <summary>One unit's timeline events from the record's data (the Activity card and the lifecycle strip, SWS.09).</summary>
    private static IReadOnlyList<TimelineEvent> TimelineOf(WorkspaceRecordData r, Units unit)
    {
        var id = unit.id;
        var sessions = r.Sessions.Concat(r.ImportedTests).Where(s => s.Unit.id == id).ToList();
        var built = UnitTimeline.Build(new UnitHistory(unit,
            sessions.Select(s => s.Session).ToList(),
            r.FollowUps.Where(i => i.UnitId == id).ToList(),
            r.ServiceCalls.Where(c => c.UnitId == id).ToList(),
            r.Deliveries,
            r.AllSiteUnits,
            r.Unit is null ? Array.Empty<AuditEntry>() : r.UnitChanges,
            sessions.Where(s => s.Count is not null && s.Session.Id is not null).ToDictionary(s => s.Session.Id!.Value, s => s.Count!.Text)));
        // B4.08: the step changes on the unit's QC checks (a unit's record only).
        return r.Unit?.id == id && r.QcSteps.Count > 0 ? UnitTimeline.Newest(built.Concat(r.QcSteps)) : built;
    }

    /// <summary>View Timeline on a unit's Activity card: every event of the unit in a large dialog, by year, with filter chips.</summary>
    private void ShowTimeline(WorkspaceRecordData r)
    {
        if (r.Unit is not { } unit) return;
        var events = UnitEvents(r).Where(x => x.Event.When.Date <= r.Today).ToList();
        var timeline = new UnitTimelineViewModel(Dialog, "Unit Timeline · " + Units.MakeModelLabel(unit), RecordHint, events);
        Dialog.CreateDialog(timeline).Dismissible().Show();
    }

    /// <summary>What a click on an event opens: the test or follow-up on its tab, the service log, or the unit it names.</summary>
    private IRelayCommand GoFor(WorkspaceRecordData r, Units unit, TimelineEvent e)
    {
        switch (e.Target)
        {
            case TimelineTarget.Session when r.Sessions.Concat(r.ImportedTests).FirstOrDefault(s => s.Session.Id == e.TargetId) is { } session:
                return Go(WorkspaceTabKind.Tests, SessionKey(session));
            case TimelineTarget.FollowUp:
                return r.FollowUps.FirstOrDefault(i => i.Id == e.TargetId) is { IsOpen: true } issue
                    ? Go(WorkspaceTabKind.FollowUps, IssueKey(issue))
                    : Go(WorkspaceTabKind.FollowUps);
            case TimelineTarget.ServiceCall:
                // The unit's own Service Log tab, in the hub (EQM-04).
                return r.Unit?.id == unit.id ? Go(WorkspaceTabKind.ServiceLog) : new RelayCommand(() => OpenUnit(unit, WorkspaceTabKind.ServiceLog));
            case TimelineTarget.Unit when r.AllSiteUnits.FirstOrDefault(u => u.id == e.TargetId) is { } other:
                return new RelayCommand(() => OpenUnit(other));
            default:
                return r.Unit is null ? new RelayCommand(() => OpenUnit(unit)) : Go(WorkspaceTabKind.Overview);
        }
    }

    private static string BadgeOf(TimelineStep step) => step switch
    {
        TimelineStep.Tested or TimelineStep.Signed or TimelineStep.Acceptance => StatusBadgeCell.Accent,
        TimelineStep.FollowUpOpened or TimelineStep.ServiceOpened or TimelineStep.QcStepChange => StatusBadgeCell.Warning,
        TimelineStep.SiteTold or TimelineStep.FollowUpResolved or TimelineStep.ServiceClosed or TimelineStep.ReportAcknowledged => StatusBadgeCell.Pass,
        _ => StatusBadgeCell.Neutral
    };

    private static LucideIconKind IconOf(TimelineStep step) => step switch
    {
        TimelineStep.Added => LucideIconKind.Plus,
        TimelineStep.Installed => LucideIconKind.Wrench,
        TimelineStep.Acceptance or TimelineStep.Tested => LucideIconKind.ClipboardCheck,
        TimelineStep.Signed => LucideIconKind.Signature,
        TimelineStep.ReportSent or TimelineStep.SiteTold => LucideIconKind.Send,
        TimelineStep.ReportAcknowledged => LucideIconKind.MailCheck,
        TimelineStep.FollowUpOpened => LucideIconKind.TriangleExclamationPoint,
        TimelineStep.FollowUpResolved => LucideIconKind.CircleCheck,
        TimelineStep.ServiceOpened or TimelineStep.ServiceClosed => LucideIconKind.Hammer,
        TimelineStep.QcStepChange => LucideIconKind.ChartLine,
        TimelineStep.Retired => LucideIconKind.Archive,
        TimelineStep.Replaced => LucideIconKind.Replace,
        _ => LucideIconKind.Pencil
    };
}
