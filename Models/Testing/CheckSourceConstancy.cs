using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A constancy reading of a check source: the activity measured on a day (with the instrument used, e.g. a dose calibrator),
/// compared with the certificate activity decay-corrected to that day. Table <c>CheckSourceReadings</c>, synced like
/// <c>TestInstruments</c>.
/// </summary>
public sealed record ConstancyReading
{
    public int? Id { get; init; }

    /// <summary>The check source (<c>TestInstruments.ID</c>).</summary>
    public int SourceId { get; init; }

    public DateTime ReadingDate { get; init; }
    public double MeasuredActivity { get; init; }

    /// <summary>See <see cref="ActivityUnits"/>.</summary>
    public string ActivityUnit { get; init; } = ActivityUnits.MicroCurie;

    /// <summary>The instrument the reading was taken with; null when not recorded.</summary>
    public int? MeterId { get; init; }

    /// <summary>The instrument's name as it was when the reading was recorded.</summary>
    public string? MeterName { get; init; }

    public string? Notes { get; init; }
    public string? RecordedBy { get; init; }
    public DateTime? CreatedDate { get; init; }
}

/// <summary>Where a constancy reading falls against the limits.</summary>
public enum ConstancyState
{
    /// <summary>No expected activity (no activity, reference date or half-life recorded for the source).</summary>
    NoExpected,

    /// <summary>Within ± <see cref="CheckSourceConstancy.WarningPercent"/>.</summary>
    Within,

    /// <summary>Beyond the warning limit but within ± <see cref="CheckSourceConstancy.ActionPercent"/>.</summary>
    Warning,

    /// <summary>Beyond ± <see cref="CheckSourceConstancy.ActionPercent"/>.</summary>
    Action
}

/// <summary>One point of the Constancy chart: a reading with its decay-corrected expected activity (both in the reading's unit).</summary>
public sealed record ConstancyPoint(ConstancyReading Reading, double? Expected, double? PercentDifference, ConstancyState State)
{
    public string DateText => Reading.ReadingDate.ToIsoDay();
    public string MeasuredText => TestInstrument.FormatActivity(Reading.MeasuredActivity, Reading.ActivityUnit);
    public string ExpectedText => Expected is { } e ? TestInstrument.FormatActivity(e, Reading.ActivityUnit) : "—";

    /// <summary>"+2.4 %" / "−6.0 %" / "—".</summary>
    public string DifferenceText => PercentDifference is { } d ? CheckSourceConstancy.FormatPercent(d) : "—";

    /// <summary>"2026-12-08 · 9.80 µCi measured, 9.62 µCi expected (+1.9 %) · Capintec CRC-55t".</summary>
    public string Summary =>
        string.Join(" · ", new[]
        {
            DateText, $"{MeasuredText} measured, {ExpectedText} expected ({DifferenceText})", Reading.MeterName
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
}

public static class CheckSourceConstancy
{
    /// <summary>The warning limit, ± percent from the expected activity.</summary>
    public const double WarningPercent = 5;

    /// <summary>The action limit, ± percent from the expected activity.</summary>
    public const double ActionPercent = 10;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CheckSourceReadings (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   InstrumentID  INTEGER NOT NULL,
                                   ReadingDate  TEXT NOT NULL,
                                   MeasuredActivity  REAL NOT NULL,
                                   ActivityUnit  TEXT NOT NULL,
                                   MeterInstrumentID  INTEGER,
                                   MeterName  TEXT,
                                   Notes  TEXT,
                                   RecordedBy  TEXT,
                                   CreatedDate  TEXT);
                               """);
    }

    private static ConstancyReading Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), SourceId = r.Int(1) ?? 0, ReadingDate = r.Date(2) ?? DateTime.MinValue, MeasuredActivity = r.Real(3) ?? 0,
        ActivityUnit = r.Str(4) ?? ActivityUnits.MicroCurie, MeterId = r.Int(5), MeterName = r.Str(6), Notes = r.Str(7), RecordedBy = r.Str(8),
        CreatedDate = r.Date(9)
    };

    /// <summary>A check source's constancy readings, oldest first.</summary>
    public static List<ConstancyReading> ReadingsOf(int sourceId) =>
        Db.Query("""
                 SELECT ID, InstrumentID, ReadingDate, MeasuredActivity, ActivityUnit, MeterInstrumentID, MeterName, Notes, RecordedBy, CreatedDate
                 FROM CheckSourceReadings WHERE InstrumentID = $id
                 """, Read, ("$id", sourceId))
            .OrderBy(r => r.ReadingDate).ThenBy(r => r.Id).ToList();

    /// <summary>Why the reading can't be recorded, or null.</summary>
    public static string? Problem(ConstancyReading reading)
    {
        if (reading.MeasuredActivity is not > 0) return "Enter the measured activity as a number greater than zero.";
        if (!ActivityUnits.All.Contains(reading.ActivityUnit)) return $"Unknown activity unit '{reading.ActivityUnit}'.";
        if (reading.ReadingDate == default) return "Enter the date of the reading.";
        return null;
    }

    /// <summary>Records a constancy reading (returned with its id).</summary>
    public static ConstancyReading Record(ConstancyReading reading)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(reading) is { } problem) throw new ArgumentException(problem);
        var saved = reading with { CreatedDate = reading.CreatedDate ?? DateTime.UtcNow };
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO CheckSourceReadings (InstrumentID, ReadingDate, MeasuredActivity, ActivityUnit,
                                                 MeterInstrumentID, MeterName, Notes, RecordedBy, CreatedDate)
                                             VALUES ($source, $date, $activity, $unit, $meter, $meterName, $notes, $by, $created)
                                             """,
            ("$source", saved.SourceId), ("$date", saved.ReadingDate.Date), ("$activity", saved.MeasuredActivity), ("$unit", saved.ActivityUnit),
            ("$meter", saved.MeterId), ("$meterName", saved.MeterName.NullIfBlank()), ("$notes", saved.Notes.NullIfBlank()),
            ("$by", saved.RecordedBy.NullIfBlank()), ("$created", saved.CreatedDate));
        transaction.Commit();
        return saved with { Id = id };
    }

    public static void Delete(int readingId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM CheckSourceReadings WHERE ID = $id", ("$id", readingId));
        transaction.Commit();
    }

    /// <summary>
    /// A deleted instrument: its own readings go, and readings taken with it keep the meter's name only (inside the instrument's
    /// delete transaction).
    /// </summary>
    internal static void ForgetInstrument(SqliteTransaction transaction, int instrumentId)
    {
        Db.Execute(transaction, "DELETE FROM CheckSourceReadings WHERE InstrumentID = $id", ("$id", instrumentId));
        Db.Execute(transaction, "UPDATE CheckSourceReadings SET MeterInstrumentID = NULL WHERE MeterInstrumentID = $id", ("$id", instrumentId));
    }

    /// <summary>
    /// The source's certificate activity decay-corrected to <paramref name="day"/>, in <paramref name="unit"/>; null without an
    /// activity, reference date or half-life.
    /// </summary>
    public static double? ExpectedActivity(TestInstrument source, DateTime day, string unit)
    {
        if (source.ActivityReferenceDate is null) return null;
        if (source.ActivityMBqOn(day.Date) is not { } mbq) return null;
        var perUnit = ActivityUnits.ToMegaBecquerel(1, unit);
        return perUnit is > 0 ? mbq / perUnit.Value : null;
    }

    /// <summary>(measured ÷ expected − 1) × 100; null when there is no expected activity.</summary>
    public static double? PercentDifference(double measured, double? expected) =>
        expected is > 0 ? (measured / expected.Value - 1) * 100 : null;

    /// <summary>The state of a difference; it is judged at 0.001 % so that a reading exactly on a limit is within it.</summary>
    public static ConstancyState StateOf(double? percentDifference) => percentDifference switch
    {
        null => ConstancyState.NoExpected,
        var d when Math.Round(Math.Abs(d.Value), 3) <= WarningPercent => ConstancyState.Within,
        var d when Math.Round(Math.Abs(d.Value), 3) <= ActionPercent => ConstancyState.Warning,
        _ => ConstancyState.Action
    };

    /// <summary>The chart's points: each reading with its expected activity and difference, oldest first.</summary>
    public static List<ConstancyPoint> Points(TestInstrument source, IEnumerable<ConstancyReading> readings) =>
        readings.OrderBy(r => r.ReadingDate).ThenBy(r => r.Id).Select(r =>
        {
            var expected = ExpectedActivity(source, r.ReadingDate, r.ActivityUnit);
            var difference = PercentDifference(r.MeasuredActivity, expected);
            return new ConstancyPoint(r, expected, difference, StateOf(difference));
        }).ToList();

    /// <summary>"+2.4 %", "−6.0 %", "0.0 %".</summary>
    public static string FormatPercent(double percent)
    {
        var rounded = Math.Round(percent, 1);
        var text = Math.Abs(rounded).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " %";
        return rounded > 0 ? "+" + text : rounded < 0 ? "−" + text : text;
    }
}
