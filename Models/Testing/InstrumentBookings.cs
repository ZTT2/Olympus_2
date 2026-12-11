using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Who has an instrument or has reserved it: a checkout ("Checked out to Ann Lee since 2026-12-01", open until returned) or a
/// booking (a date range with a note). One table, <c>InstrumentBookings</c>, synced like <c>TestInstruments</c>.
/// </summary>
public sealed record InstrumentBooking
{
    public const string CheckoutKind = "Checkout";
    public const string BookingKind = "Booking";

    public int? Id { get; init; }
    public int InstrumentId { get; init; }

    /// <summary><see cref="CheckoutKind"/> or <see cref="BookingKind"/>.</summary>
    public string Kind { get; init; } = BookingKind;

    /// <summary>The first day (a checkout: the day it was taken).</summary>
    public DateTime StartDate { get; init; }

    /// <summary>The last day (a checkout: the day it was returned; null while it is out).</summary>
    public DateTime? EndDate { get; init; }

    /// <summary>The account that holds it (<c>Users.ID</c>); null when not known.</summary>
    public int? UserId { get; init; }

    /// <summary>The holder's name as shown.</summary>
    public string HolderName { get; init; } = string.Empty;

    public string? Note { get; init; }
    public DateTime? CreatedDate { get; init; }

    public bool IsCheckout => Kind == CheckoutKind;
    public bool IsOpenCheckout => IsCheckout && EndDate is null;

    /// <summary>True when the booking or open checkout covers <paramref name="day"/>.</summary>
    public bool Covers(DateTime day) =>
        StartDate.Date <= day.Date && (EndDate is not { } end ? IsCheckout : day.Date <= end.Date);

    /// <summary>Held by someone other than <paramref name="currentUserId"/> (anyone, when no one is signed in).</summary>
    public bool IsSomeoneElse(int? currentUserId) => currentUserId is null || UserId != currentUserId;

    /// <summary>"is checked out to Ann Lee since 2026-12-01" / "is booked by Ann Lee from 2026-12-10 to 2026-12-12".</summary>
    public string Describe() => IsCheckout
        ? $"is checked out to {HolderName} since {StartDate.ToIsoDay()}"
        : $"is booked by {HolderName} from {StartDate.ToIsoDay()} to {(EndDate ?? StartDate).ToIsoDay()}";

    /// <summary>"Checked out to Ann Lee since 2026-12-01" (the detail pane's With line).</summary>
    public string CheckoutText => $"Checked out to {HolderName} since {StartDate.ToIsoDay()}";

    /// <summary>"2026-12-10 – 2026-12-12 · Ann Lee · CT survey" (the detail pane's bookings list).</summary>
    public string BookingText =>
        string.Join(" · ", new[] { $"{StartDate.ToIsoDay()} – {(EndDate ?? StartDate).ToIsoDay()}", HolderName, Note }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
}

public static class InstrumentBookings
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS InstrumentBookings (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   InstrumentID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   StartDate  TEXT NOT NULL,
                                   EndDate  TEXT,
                                   UserID  INTEGER,
                                   HolderName  TEXT NOT NULL,
                                   Note  TEXT,
                                   CreatedDate  TEXT);
                               """);
    }

    private const string Columns = "ID, InstrumentID, Kind, StartDate, EndDate, UserID, HolderName, Note, CreatedDate";

    private static InstrumentBooking Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), InstrumentId = r.Int(1) ?? 0, Kind = r.Str(2) ?? InstrumentBooking.BookingKind, StartDate = r.Date(3) ?? DateTime.MinValue,
        EndDate = r.Date(4), UserId = r.Int(5), HolderName = r.Str(6) ?? string.Empty, Note = r.Str(7), CreatedDate = r.Date(8)
    };

    /// <summary>The open checkouts and the bookings that end on or after <paramref name="today"/>, earliest first.</summary>
    public static List<InstrumentBooking> GetActive(DateTime today)
    {
        using var connection = Db.Open();
        return Active(Db.Query(connection, $"SELECT {Columns} FROM InstrumentBookings", Read), today);
    }

    private static List<InstrumentBooking> Active(IEnumerable<InstrumentBooking> all, DateTime today) =>
        all.Where(b => b.IsOpenCheckout || (!b.IsCheckout && (b.EndDate ?? b.StartDate).Date >= today.Date))
            .OrderBy(b => b.StartDate).ThenBy(b => b.Id).ToList();

    /// <summary>The open checkout of an instrument in <paramref name="active"/>, or null.</summary>
    public static InstrumentBooking? CheckoutOf(IEnumerable<InstrumentBooking> active, int instrumentId) =>
        active.FirstOrDefault(b => b.InstrumentId == instrumentId && b.IsOpenCheckout);

    /// <summary>
    /// The checkout or booking of the instrument by someone other than <paramref name="currentUserId"/> that covers
    /// <paramref name="day"/> (a checkout first), or null.
    /// </summary>
    public static InstrumentBooking? HeldOn(IEnumerable<InstrumentBooking> bookings, int instrumentId, DateTime day, int? currentUserId) =>
        bookings.Where(b => b.InstrumentId == instrumentId && b.IsSomeoneElse(currentUserId) && b.Covers(day))
            .OrderBy(b => b.IsCheckout ? 0 : 1).ThenBy(b => b.StartDate).FirstOrDefault();

    /// <summary>
    /// Why the instrument can't be booked from <paramref name="from"/> to <paramref name="to"/> (both days included), or null:
    /// the dates are the wrong way round, or another booking of the instrument overlaps them (named with its holder).
    /// </summary>
    public static string? BookingProblem(IEnumerable<InstrumentBooking> existing, int instrumentId, DateTime from, DateTime to)
    {
        if (to.Date < from.Date) return "The booking ends before it starts.";
        var clash = existing.Where(b => b.InstrumentId == instrumentId && !b.IsCheckout && b.EndDate is { } end
                                        && b.StartDate.Date <= to.Date && from.Date <= end.Date)
            .OrderBy(b => b.StartDate).FirstOrDefault();
        return clash is null
            ? null
            : $"Already booked by {clash.HolderName} from {clash.StartDate.ToIsoDay()} to {clash.EndDate!.Value.ToIsoDay()}. Choose other dates.";
    }

    /// <summary>Books the instrument for the days given (refused when another booking overlaps them).</summary>
    public static InstrumentBooking Book(int instrumentId, DateTime from, DateTime to, int? userId, string holderName, string? note)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, $"SELECT {Columns} FROM InstrumentBookings WHERE InstrumentID = $id", Read, ("$id", instrumentId));
        if (BookingProblem(existing, instrumentId, from, to) is { } problem) throw new InvalidOperationException(problem);
        if (LabProblem(transaction, instrumentId, from, to) is { } atLab) throw new InvalidOperationException(atLab);
        var booking = new InstrumentBooking
        {
            InstrumentId = instrumentId, Kind = InstrumentBooking.BookingKind, StartDate = from.Date, EndDate = to.Date, UserId = userId,
            HolderName = holderName.Trim(), Note = note.NullIfBlank(), CreatedDate = DateTime.UtcNow
        };
        booking = booking with { Id = Insert(transaction, booking) };
        transaction.Commit();
        return booking;
    }

    /// <summary>Checks the instrument out to the account on <paramref name="day"/> (refused while it is checked out).</summary>
    public static InstrumentBooking CheckOut(int instrumentId, DateTime day, int? userId, string holderName)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, $"SELECT {Columns} FROM InstrumentBookings WHERE InstrumentID = $id", Read, ("$id", instrumentId));
        if (CheckoutOf(existing, instrumentId) is { } open)
            throw new InvalidOperationException($"Already checked out to {open.HolderName} since {open.StartDate.ToIsoDay()}. Return it first.");
        if (LabProblem(transaction, instrumentId, day, day) is { } atLab) throw new InvalidOperationException(atLab);
        var checkout = new InstrumentBooking
        {
            InstrumentId = instrumentId, Kind = InstrumentBooking.CheckoutKind, StartDate = day.Date, UserId = userId,
            HolderName = holderName.Trim(), CreatedDate = DateTime.UtcNow
        };
        checkout = checkout with { Id = Insert(transaction, checkout) };
        transaction.Commit();
        return checkout;
    }

    /// <summary>Returns a checked-out instrument on <paramref name="day"/> (the checkout row is kept, with its end date).</summary>
    public static void Return(int instrumentId, DateTime day)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var returned = Db.Execute(transaction,
            "UPDATE InstrumentBookings SET EndDate = $day WHERE InstrumentID = $id AND Kind = $kind AND EndDate IS NULL",
            ("$day", day.Date), ("$id", instrumentId), ("$kind", InstrumentBooking.CheckoutKind));
        if (returned == 0) throw new InvalidOperationException("This instrument is not checked out.");
        transaction.Commit();
    }

    /// <summary>Cancels a booking.</summary>
    public static void Cancel(int bookingId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM InstrumentBookings WHERE ID = $id", ("$id", bookingId));
        transaction.Commit();
    }

    /// <summary>
    /// Why the instrument can't be booked or checked out from <paramref name="from"/> to <paramref name="to"/> because it is at the
    /// calibration lab then (TEQ.02), or null.
    /// </summary>
    private static string? LabProblem(SqliteTransaction transaction, int instrumentId, DateTime from, DateTime to)
    {
        if (InstrumentManager.GetInstrument(transaction, instrumentId) is not { IsAtLab: true } instrument) return null;
        var today = DateTime.Today;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            if (instrument.IsAtLabOn(day, today))
                return $"{instrument.Name} is at the calibration lab" +
                       (instrument.LabReturnDue is { } back ? $" until {back.ToIsoDay()}" : string.Empty) + ". Choose other dates or mark it returned.";
        return null;
    }

    /// <summary>Removes a deleted instrument's checkouts and bookings (inside the instrument's delete transaction).</summary>
    internal static void ForgetInstrument(SqliteTransaction transaction, int instrumentId) =>
        Db.Execute(transaction, "DELETE FROM InstrumentBookings WHERE InstrumentID = $id", ("$id", instrumentId));

    private static int Insert(SqliteTransaction transaction, InstrumentBooking b) =>
        (int)Db.Insert(transaction, """
                                    INSERT INTO InstrumentBookings (InstrumentID, Kind, StartDate, EndDate, UserID, HolderName, Note, CreatedDate)
                                    VALUES ($i, $kind, $start, $end, $user, $holder, $note, $created)
                                    """,
            ("$i", b.InstrumentId), ("$kind", b.Kind), ("$start", b.StartDate.Date), ("$end", b.EndDate?.Date), ("$user", b.UserId),
            ("$holder", b.HolderName), ("$note", b.Note), ("$created", b.CreatedDate));
}
