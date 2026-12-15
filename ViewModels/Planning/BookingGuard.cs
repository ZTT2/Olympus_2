using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Planning;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>
/// The warnings of a booking form (Q14, Q35): shown while the person picks the day, and confirmed by a second press of the form's
/// button. It never refuses: <see cref="Stops"/> is true once for a set of warnings, then the same booking goes through.
/// </summary>
public sealed partial class BookingCheck : ObservableObject
{
    public const string SaveAgain = "Read the booking warnings. Press the button again to book anyway.";

    private string? _accepted;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWarnings), nameof(Text))]
    private IReadOnlyList<BookingWarning> _warnings = Array.Empty<BookingWarning>();

    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>One warning to a line.</summary>
    public string Text => BookingWarnings.Text(Warnings);

    /// <summary>Checks the bookings now; none clears the warnings. A read that fails is a warning of its own.</summary>
    public void Show(IReadOnlyList<Booking> bookings) => Warnings = BookingGuard.Read(bookings);

    /// <summary>Warnings that were there when the form opened need no second press: the booking is not new.</summary>
    public void AcceptShown() => _accepted = Text;

    /// <summary>True when the person has not yet confirmed the warnings shown; a second call for the same warnings is false.</summary>
    public bool Stops()
    {
        if (!HasWarnings || _accepted == Text) return false;
        _accepted = Text;
        return true;
    }
}

/// <summary>Asks before a drop or a one-click booking that has warnings (Q14, Q35): Book Anyway or Cancel. With no warnings it books at once.</summary>
public static class BookingGuard
{
    public static IReadOnlyList<BookingWarning> Read(IReadOnlyList<Booking> bookings)
    {
        try
        {
            return BookingWarnings.For(bookings).SelectMany(w => w).DistinctBy(w => w.Text).ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            return NotChecked(bookings, e);
        }
        catch (InvalidOperationException e)
        {
            return NotChecked(bookings, e);
        }
    }

    /// <summary>A check that failed is a warning of its own: the person must not take silence for "nothing is in the way".</summary>
    private static IReadOnlyList<BookingWarning> NotChecked(IReadOnlyList<Booking> bookings, Exception e)
    {
        LogService.Warn("Could not check a booking", e);
        return bookings.Count == 0 ? Array.Empty<BookingWarning>()
            : new[] { new BookingWarning(BookingWarningKind.NotChecked, bookings[0].Start.Date, "The holidays, time off and site hours of this day could not be checked.") };
    }

    /// <summary>
    /// Runs <paramref name="book"/> at once and returns its answer when the booking has no warnings. Else asks, and returns
    /// <paramref name="whileAsking"/>; <paramref name="cancelled"/> runs when the person does not book.
    /// </summary>
    public static bool Run(DialogManager dialog, Booking booking, Func<bool> book, Action? cancelled = null, bool whileAsking = true)
    {
        var warnings = Read(new[] { booking });
        if (warnings.Count == 0) return book();
        var booked = false;
        dialog.CreateDialog("Book this anyway?", BookingWarnings.Text(warnings))
            .WithPrimaryButton("Book Anyway", () =>
            {
                booked = true;
                dialog.Close(true);
                book();
            })
            .WithCancelButton("Cancel", () =>
            {
                dialog.Close(false);
                if (!booked) cancelled?.Invoke();
            })
            .Show();
        return whileAsking;
    }
}
