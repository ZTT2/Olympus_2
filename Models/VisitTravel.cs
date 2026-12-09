using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// The travel of one site visit (glossary: visit travel): odometer at the start and end, miles driven, travel time and a note
/// (flight, ferry, lodging). Miles are what the physicist drove for the visit; with both odometer readings they are worked out.
/// </summary>
public sealed record VisitTravelEntry(
    int Id,
    int SiteId,
    DateTime VisitDate,
    double? StartOdometer,
    double? EndOdometer,
    double? Miles,
    int? TravelMinutes,
    string? Notes,
    string? RecordedBy,
    DateTime? ModifiedDate)
{
    /// <summary>The site's name, filled by <see cref="VisitTravel.Between"/> (the export); null otherwise.</summary>
    public string? SiteName { get; init; }

    /// <summary>"1 h 30 min", "45 min", or empty.</summary>
    public string TravelTimeText => VisitTravel.DurationText(TravelMinutes);
}

/// <summary>What the site visit plan's Travel section saves: the typed values, already read as numbers.</summary>
public sealed record VisitTravelInput(double? StartOdometer, double? EndOdometer, double? Miles, int? TravelMinutes, string? Notes)
{
    public bool IsEmpty => StartOdometer is null && EndOdometer is null && Miles is null && TravelMinutes is null && string.IsNullOrWhiteSpace(Notes);
}

/// <summary>
/// The travel log of site visits (table <c>VisitTravel</c>, synced with the site, staff only): at most one row per site and visit
/// day, written from the site visit plan's Travel section and read by the Mileage Export. A visit is a site and a day; it has no
/// record of its own, so the row is keyed by both. Clearing every field removes the row. Rows go when their site is deleted.
/// </summary>
public static class VisitTravel
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS VisitTravel (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   VisitDate  TEXT NOT NULL,
                                   StartOdometer  REAL,
                                   EndOdometer  REAL,
                                   Miles  REAL,
                                   TravelMinutes  INTEGER,
                                   Notes  TEXT,
                                   RecordedBy  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   ModifiedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_VisitTravel_SiteDate ON VisitTravel(SiteID, VisitDate);
                               """);
    }

    private const string Select =
        "SELECT t.ID, t.SiteID, t.VisitDate, t.StartOdometer, t.EndOdometer, t.Miles, t.TravelMinutes, t.Notes, t.RecordedBy, t.ModifiedDate, s.SiteName " +
        "FROM VisitTravel t LEFT JOIN Sites s ON s.ID = t.SiteID";

    private static VisitTravelEntry Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, IsoDate.ParseIsoDay(r.Str(2)) ?? DateTime.MinValue, r.Real(3), r.Real(4), r.Real(5), r.Int(6), r.Str(7), r.Str(8),
            r.Date(9)) { SiteName = r.Str(10) };

    /// <summary>
    /// The travel of the visit to <paramref name="siteId"/> on <paramref name="day"/>, or null. Two installations that both
    /// recorded it before syncing leave two rows: the one changed last counts.
    /// </summary>
    public static VisitTravelEntry? ForVisit(int siteId, DateTime day) =>
        Db.Query($"{Select} WHERE t.SiteID = $s AND t.VisitDate = $d ORDER BY t.ModifiedDate DESC, t.ID DESC", Read,
            ("$s", siteId), ("$d", day.ToIsoDay())).FirstOrDefault();

    /// <summary>The visits' travel from <paramref name="first"/> to <paramref name="last"/> (both days included), by day then site name.</summary>
    public static List<VisitTravelEntry> Between(DateTime first, DateTime last) =>
        Db.Query($"{Select} WHERE t.VisitDate >= $a AND t.VisitDate <= $b", Read, ("$a", first.ToIsoDay()), ("$b", last.ToIsoDay()))
            .GroupBy(e => (e.SiteId, e.VisitDate))
            .Select(g => g.OrderByDescending(e => e.ModifiedDate).ThenByDescending(e => e.Id).First())
            .OrderBy(e => e.VisitDate)
            .ThenBy(e => e.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Why the travel can't be saved, or null.</summary>
    public static string? Problem(VisitTravelInput input)
    {
        if (input.StartOdometer < 0 || input.EndOdometer < 0) return "An odometer reading can't be negative.";
        if (input.StartOdometer is { } start && input.EndOdometer is { } end && end < start)
            return "The end odometer reading must not be below the start reading.";
        if (input.Miles < 0) return "Miles driven can't be negative.";
        if (input.TravelMinutes < 0) return "Travel time can't be negative.";
        return null;
    }

    /// <summary>The miles to store: the odometer difference when both readings are given and no miles were typed, else the miles typed.</summary>
    public static double? MilesOf(VisitTravelInput input) =>
        input.Miles ?? (input.StartOdometer is { } start && input.EndOdometer is { } end && end >= start ? Math.Round(end - start, 1) : null);

    /// <summary>
    /// Saves the travel of the visit to <paramref name="siteId"/> on <paramref name="day"/>: changes its row, adds one, or (every field
    /// empty) removes it. Returns the saved entry, or null when removed.
    /// </summary>
    public static VisitTravelEntry? Save(int siteId, DateTime day, VisitTravelInput input)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(input) is { } problem) throw new ArgumentException(problem);
        var visitDay = day.ToIsoDay();
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            if (!Db.Query(transaction, "SELECT 1 FROM Sites WHERE ID = $s", _ => true, ("$s", siteId)).Any())
                throw new InvalidOperationException("That site no longer exists.");
            var ids = Db.Query(transaction, "SELECT ID FROM VisitTravel WHERE SiteID = $s AND VisitDate = $d ORDER BY ModifiedDate DESC, ID DESC",
                r => r.GetInt32(0), ("$s", siteId), ("$d", visitDay));
            var now = DateTime.UtcNow;
            if (input.IsEmpty)
            {
                Db.Execute(transaction, "DELETE FROM VisitTravel WHERE SiteID = $s AND VisitDate = $d", ("$s", siteId), ("$d", visitDay));
                transaction.Commit();
                return null;
            }

            (string, object?)[] values =
            [
                ("$s", siteId), ("$d", visitDay), ("$start", input.StartOdometer), ("$end", input.EndOdometer), ("$miles", MilesOf(input)),
                ("$minutes", input.TravelMinutes), ("$notes", input.Notes.NullIfBlank()), ("$by", AuditTrail.CurrentUserName), ("$now", now)
            ];
            if (ids.Count > 0)
            {
                Db.Execute(transaction, """
                                        UPDATE VisitTravel SET StartOdometer = $start, EndOdometer = $end, Miles = $miles, TravelMinutes = $minutes,
                                            Notes = $notes, RecordedBy = $by, ModifiedDate = $now
                                        WHERE ID = $id
                                        """, [.. values, ("$id", ids[0])]);
                // A second row of the same visit (recorded on two installations before they synced) goes: this one now counts.
                foreach (var extra in ids.Skip(1))
                    Db.Execute(transaction, "DELETE FROM VisitTravel WHERE ID = $id", ("$id", extra));
            }
            else
            {
                Db.Insert(transaction, """
                                       INSERT INTO VisitTravel (SiteID, VisitDate, StartOdometer, EndOdometer, Miles, TravelMinutes, Notes, RecordedBy, CreatedDate, ModifiedDate)
                                       VALUES ($s, $d, $start, $end, $miles, $minutes, $notes, $by, $now, $now)
                                       """, values);
            }

            transaction.Commit();
        }

        return ForVisit(siteId, day);
    }

    /// <summary>Removes a site's travel log inside the site's own deletion.</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId) =>
        Db.Execute(transaction, "DELETE FROM VisitTravel WHERE SiteID = $s", ("$s", siteId));

    // ------------------------------------------------------------------ typed values

    /// <summary>Reads a typed number (current culture, then invariant); blank is null; false when it isn't a number.</summary>
    public static bool TryParseNumber(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var trimmed = text.Trim();
        const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
        if (double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out var v)
            || double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out v))
        {
            value = v;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads a travel time: minutes ("90"), hours and minutes ("1:30"), or hours with "h" ("1.5 h", "2h"). Blank is null; false
    /// when it can't be read.
    /// </summary>
    public static bool TryParseDuration(string? text, out int? minutes)
    {
        minutes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var t = text.Trim().ToLowerInvariant();
        if (t.Split(':') is [var h, var m] && int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
                                           && int.TryParse(m, NumberStyles.None, CultureInfo.InvariantCulture, out var mins) && mins < 60)
        {
            minutes = hours * 60 + mins;
            return true;
        }

        if (t.EndsWith('h') && TryParseNumber(t.TrimEnd('h').Trim(), out var h2) && h2 is { } hoursValue && hoursValue >= 0)
        {
            minutes = (int)Math.Round(hoursValue * 60);
            return true;
        }

        if (t.EndsWith("min", StringComparison.Ordinal)) t = t[..^3].Trim();
        if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var whole))
        {
            minutes = whole;
            return true;
        }

        return false;
    }

    /// <summary>"1 h 30 min", "2 h", "45 min"; empty for null.</summary>
    public static string DurationText(int? minutes) => minutes switch
    {
        null => string.Empty,
        < 60 and var m => $"{m} min",
        var m when m % 60 == 0 => $"{m / 60} h",
        var m => $"{m / 60} h {m % 60} min"
    };

    /// <summary>A travel time as typed back into its box: "1:30"; empty for null.</summary>
    public static string DurationBoxText(int? minutes) => minutes is { } m ? $"{m / 60}:{m % 60:00}" : string.Empty;

    /// <summary>A number as typed back into a box: at most one decimal, no group separators ("12345.6").</summary>
    public static string NumberText(double? value) => value?.ToString("0.#", CultureInfo.CurrentCulture) ?? string.Empty;
}
