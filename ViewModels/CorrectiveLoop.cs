using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One line of the service call editor's "Follow-ups this call fixes" checklist.</summary>
public sealed partial class FollowUpChoice : ObservableObject
{
    public FollowUpChoice(TestIssue issue, bool isChecked)
    {
        Issue = issue;
        _isChecked = isChecked;
    }

    public TestIssue Issue { get; }

    [ObservableProperty] private bool _isChecked;

    public string Text => Issue.TestName;

    /// <summary>"Major · opened 2026-11-20", or "Resolved 2026-12-01" for a linked follow-up that is closed.</summary>
    public string Detail => Issue.IsOpen
        ? $"{Issue.Severity} · opened {Issue.OpenedDate.ToLocalTime().ToIsoDay()}"
        : $"Resolved {Issue.ResolvedDate?.ToLocalTime().ToIsoDay()}";
}

/// <summary>
/// The corrective action loop's *Book retest* offer: after a service call that fixes follow-ups is closed, asks whether to put
/// the unit's retest on the calendar today (<see cref="RetestBooking"/>). Used by the Service Log tab and the Follow-ups page,
/// which book through their own <c>Try</c> (<paramref name="book"/>).
/// </summary>
public static class RetestOffer
{
    public static void Show(DialogManager dialog, Units unit, Action book)
    {
        var warnings = GlobalConfig.currentUser is { } me ? Warnings(unit, me) : string.Empty;
        dialog.CreateDialog("Book the retest?",
                $"The service call is closed. Add a retest of the {Services.ExportService.UnitLabel(unit)} to the calendar today? " +
                "The unit then shows Scheduled until the retest is done." + (warnings.Length == 0 ? "" : "\n\n" + warnings))
            .WithPrimaryButton("Book Retest", () =>
            {
                dialog.Close(true);
                book();
            })
            .WithCancelButton("Not Now", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>What to know before the retest is booked today (Q14, Q35): a holiday, your time off, the site's hours; empty for none.</summary>
    private static string Warnings(Units unit, User me) =>
        Olympus_2.Models.Planning.BookingWarnings.Text(Planning.BookingGuard.Read(new[] { TodayBooking(unit, me) }));

    public static Olympus_2.Models.Planning.Booking TodayBooking(Units unit, User me) =>
        Olympus_2.Models.Planning.Booking.Visit(me, unit.SiteID, unit.id is { } id ? new[] { id } : Array.Empty<int>(), DateTime.Today);

    /// <summary>Books the retest today as the signed-in user: the task's ID, or null when the unit's test is already on the calendar.</summary>
    public static int? BookToday(Units unit, ServiceCall? call) =>
        RetestBooking.Book(unit, call, DateTime.Today,
            GlobalConfig.currentUser ?? throw new UnauthorizedAccessException("Sign in to book the retest."));

    /// <summary>The toast after a booking that worked.</summary>
    public static string Booked(int? taskId) => taskId is null ? "The unit's test is already on the calendar" : "Retest booked for today";

    public const string Failure = "Could not book the retest.";
}
