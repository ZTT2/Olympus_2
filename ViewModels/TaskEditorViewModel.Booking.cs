using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels;

/// <summary>
/// The booking warnings in the task editor (Q14, Q35): a public holiday, the person's time off, the site's hours and closed days. Shown as
/// the day, person, site or units change; Save stops once for new warnings, and a second press books anyway.
/// </summary>
public partial class TaskEditorViewModel
{
    private static readonly HashSet<string> BookingFields = new(StringComparer.Ordinal)
    {
        nameof(IsAllDay), nameof(HasDate), nameof(SelectedSite), nameof(SelectedUnit), nameof(StartDate), nameof(StartTime), nameof(EndDate), nameof(EndTime),
        nameof(AssignedUser), nameof(SelectedKind),
    };

    public BookingCheck Booking { get; } = new();

    /// <summary>The fields as a booking; none without a date, for Away, or while the dates are not complete.</summary>
    private Booking? CurrentBooking()
    {
        if (!HasDate || Kind == TaskKind.Away || StartDate is not { } first || EndDate is not { } last) return null;
        if (!IsAllDay && (StartTime is null || EndTime is null)) return null;
        var start = IsAllDay ? first.Date : first.Date + StartTime!.Value;
        var end = IsAllDay ? last.Date.AddDays(1) : last.Date + EndTime!.Value;
        if (end <= start) return null;
        IReadOnlyList<int> units = Kind == TaskKind.Visit ? VisitUnits.Where(v => v.IsChecked).Select(v => v.UnitId).ToList()
            : SelectedUnit?.Id is { } unit ? new[] { unit } : Array.Empty<int>();
        return new Booking(AssignedUser?.UserId, AssignedUser?.DisplayName, SelectedSite?.Id, units, start, end, IsAllDay,
            Models.Planning.Booking.IsSiteWorkTask(Kind, Name));
    }

    private void ShowBookingWarnings() => Booking.Show(CurrentBooking() is { } booking ? new[] { booking } : Array.Empty<Booking>());

    /// <summary>Called once from the constructor, after the fields are filled: a saved task's own warnings need no second press.</summary>
    private void InitBooking()
    {
        ShowBookingWarnings();
        if (!IsNew) Booking.AcceptShown();
    }
}
