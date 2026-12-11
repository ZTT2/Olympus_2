using System;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// What a Follow-ups row shows beyond its stored fields (the follow-up ideas wave): the fix-by day (FUP.01), what it waits on
// (FUP.03), a repeat failure (FUP.05), the clinical impact (FUP.08), a later passing test (FUP.13), the root cause it is grouped
// under (FUP.04) and its stage on the board (FUP.11).
public sealed partial class IssueRow
{
    // ------------------------------------------------------------------ Fix-by day (FUP.01)

    /// <summary>The fix-by day: the one set, else the day it opened plus its severity's default.</summary>
    public DateTime DueDate => FollowUpDue.DueOf(Issue);

    /// <summary>The fix-by day was set by hand (not the severity's default).</summary>
    public bool HasOwnDueDate => Issue.Track.DueDate is not null;

    /// <summary>Days from today to the fix-by day (negative once it has passed).</summary>
    public int DueDaysLeft => (DueDate - DateTime.Today).Days;

    /// <summary>Open and past its fix-by day: an Overdue pill, and listed earlier.</summary>
    public bool IsOverdue => Issue.IsOpen && DueDaysLeft < 0;

    /// <summary>"Overdue 3 d", "Due today", "7 days left"; empty once resolved.</summary>
    public string DueText => !Issue.IsOpen ? string.Empty
        : DueDaysLeft < 0 ? $"Overdue {-DueDaysLeft} d"
        : DueDaysLeft == 0 ? "Due today"
        : $"{DueDaysLeft.Plural("day")} left";

    public string DueTone => IsOverdue ? StatusBadgeCell.Bad : Issue.IsOpen && DueDaysLeft <= 3 ? StatusBadgeCell.Warn : StatusBadgeCell.Neutral;

    /// <summary>"Fix by 2026-12-18 (default for Critical: 7 days)".</summary>
    public string DueTip => $"Fix by {DueDate.ToIsoDay()}" + (HasOwnDueDate ? string.Empty
        : $" (default for {Issue.Severity}: {FollowUpDue.DefaultDays(Issue.Severity)} days from opening)");

    // ------------------------------------------------------------------ Waiting on (FUP.03)

    public bool IsWaiting => Issue.IsOpen && Issue.Track.IsWaiting;

    /// <summary>Waiting and the reminder day has not come yet: not escalated, so it does not look stale.</summary>
    public bool IsParked => IsWaiting && (Issue.Track.RemindDate is not { } remind || remind.Date > DateTime.Today);

    /// <summary>Waiting and the reminder day has come: a Reminder due pill.</summary>
    public bool IsReminderDue => IsWaiting && Issue.Track.RemindDate is { } remind && remind.Date <= DateTime.Today;

    public string ReminderTip => Issue.Track.RemindDate is { } remind ? $"Reminder set for {remind.ToIsoDay()}: check on it" : string.Empty;

    // ------------------------------------------------------------------ Repeat failure (FUP.05)

    /// <summary>The same test failed on the same unit in an earlier session (null when it did not).</summary>
    public RepeatFailure? Repeat { get; init; }

    public bool IsRepeat => Repeat is not null;

    /// <summary>"Repeat · 2026-10-01".</summary>
    public string RepeatText => Repeat is { } r ? $"Repeat · {r.LastEarlier.ToLocalTime().ToIsoDay()}" : string.Empty;

    public string RepeatTip => Repeat is { } r
        ? $"This test failed on this unit before: {r.EarlierCount.Plural("earlier failure")}, the last opened {r.LastEarlier.ToLocalTime().ToIsoDay()}"
        : string.Empty;

    // ------------------------------------------------------------------ Later passing test (FUP.13)

    /// <summary>The day of a later signed test of the unit that passed this test (open follow-ups only), or null.</summary>
    public DateTime? PassedOn { get; init; }

    public bool HasPassedSince => Issue.IsOpen && PassedOn is not null;

    /// <summary>"Passed 2026-12-08".</summary>
    public string PassedText => PassedOn is { } d ? $"Passed {d.ToIsoDay()}" : string.Empty;

    // ------------------------------------------------------------------ Clinical impact (FUP.08)

    /// <summary>Open and the unit is restricted or out of use (No restriction shows no pill).</summary>
    public bool HasImpact => Issue.IsOpen && Issue.Track.ClinicalImpact is { } impact && impact != ClinicalImpacts.NoRestriction;

    public string ImpactText => Issue.Track.ClinicalImpact ?? string.Empty;

    public string ImpactTone => Issue.Track.ClinicalImpact == ClinicalImpacts.RemoveFromUse ? StatusBadgeCell.Bad : StatusBadgeCell.Warn;

    public string ImpactTip => Issue.Track.ClinicalImpactNote is { } note ? $"{ImpactText}: {note}" : ImpactText;

    // ------------------------------------------------------------------ Root cause (FUP.04)

    /// <summary>The follow-up this one is grouped under (set after a read), or null.</summary>
    public IssueRow? RootCause { get; set; }

    /// <summary>How many follow-ups are grouped under this one (set after a read).</summary>
    public int LinkedCount { get; set; }

    public bool HasRootCause => RootCause is not null;
    public bool HasLinked => LinkedCount > 0;

    /// <summary>"Root cause: X-ray tube output".</summary>
    public string RootCauseText => RootCause is { } root ? "Root cause: " + root.Issue.TestName : string.Empty;

    /// <summary>"3 linked".</summary>
    public string LinkedText => $"{LinkedCount} linked";

    // ------------------------------------------------------------------ Stage on the board (FUP.11)

    /// <summary>The unit's retest is on the calendar (an open calendar task of the unit; read for the board only).</summary>
    public bool IsRetestBooked { get; init; }

    /// <summary>Waiting on the service engineer or parts, or an open service call fixes it.</summary>
    public bool IsAwaitingService => IsWaiting && Issue.Track.WaitingOn is WaitingReasons.ServiceEngineer or WaitingReasons.Parts
                                     || Issue.IsOpen && ServiceCall is { IsOpen: true };

    /// <summary>The board lane: Not told, Told, Awaiting service, Retest booked or Resolved.</summary>
    public string Stage => !Issue.IsOpen ? FollowUpStages.Resolved
        : Issue.NotifiedDate is null ? FollowUpStages.NotTold
        : IsAwaitingService ? FollowUpStages.AwaitingService
        : IsRetestBooked || Issue.RetestSessionId is not null ? FollowUpStages.RetestBooked
        : FollowUpStages.Told;
}

/// <summary>The lanes of the Follow-ups board (FUP.11), in order.</summary>
public static class FollowUpStages
{
    public const string NotTold = "Not told", Told = "Told", AwaitingService = "Awaiting service", RetestBooked = "Retest booked", Resolved = "Resolved";

    public static readonly string[] All = { NotTold, Told, AwaitingService, RetestBooked, Resolved };
}
