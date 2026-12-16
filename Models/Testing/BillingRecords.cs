using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing;

/// <summary>One completed test session as the billing export lists it.</summary>
public sealed record BillingRow(string Site, string Unit, string Modality, string? TestType, string? Suite, DateTime TestDate,
    DateTime? SignedDate, string? Physicist, bool IsRetest)
{
    /// <summary>The unit's site; null when the unit is in none or no longer exists.</summary>
    public int? SiteId { get; init; }

    /// <summary>The first day of the test date's month.</summary>
    public DateTime Month => new(TestDate.Year, TestDate.Month, 1);
}

/// <summary>
/// Billing export: the Complete test sessions (or only the signed ones) tested in a range of months, for invoicing. Read only;
/// nothing is stored.
/// </summary>
public static class BillingRecords
{
    /// <summary>
    /// The sessions tested from the first day of <paramref name="firstMonth"/> to the last day of <paramref name="lastMonth"/>,
    /// by site, then test date. A unit or site that no longer exists is listed as "(deleted unit)" / "(no site)".
    /// </summary>
    public static List<BillingRow> Read(DateTime firstMonth, DateTime lastMonth, bool signedOnly)
    {
        var from = new DateTime(firstMonth.Year, firstMonth.Month, 1);
        var to = new DateTime(lastMonth.Year, lastMonth.Month, 1).AddMonths(1);
        if (to <= from) return new List<BillingRow>();

        using var connection = Db.Open();
        if (!Db.TableExists(connection, "TestSessions")) return new List<BillingRow>();
        // The suite stamp columns come with the suite upgrade: a retest assigned there is a retest too.
        var source = Db.HasColumn(connection, "TestSessions", "AssignmentSource") ? "s.AssignmentSource" : "NULL";
        return Db.Query(connection, $"""
                                     SELECT st.SiteName, u.Make, u.Model, u.SerialNumber, COALESCE(u.Modality, s.UnitType), s.TestType,
                                            s.ProtocolName, s.TestDate, s.SignedDate, s.Physicist, s.RetestOfSessionID, {source}, u.ID, st.ID
                                     FROM TestSessions s
                                     LEFT JOIN Units u ON u.ID = s.UnitID
                                     LEFT JOIN Sites st ON st.ID = CAST(u.SiteID AS INTEGER)
                                     WHERE s.Status = $complete AND ($signedOnly = 0 OR s.SignedDate IS NOT NULL)
                                       AND s.TestDate >= $from AND s.TestDate < $to
                                     ORDER BY st.SiteName COLLATE NOCASE, s.TestDate, s.ID
                                     """,
            r => new BillingRow(
                r.Str(0) ?? "(no site)",
                r.Int(12) is null ? "(deleted unit)" : UnitLabel(r.Str(1), r.Str(2), r.Str(3), r.Str(4)),
                r.Str(4) ?? string.Empty,
                r.Str(5),
                r.Str(6),
                r.Date(7) ?? from,
                r.Date(8),
                r.Str(9),
                r.Int(10) is not null || string.Equals(r.Str(11), AssignmentSources.Retest, StringComparison.Ordinal)) { SiteId = r.Int(13) },
            ("$complete", TestSession.Complete), ("$signedOnly", signedOnly ? 1 : 0),
            ("$from", Day(from)), ("$to", Day(to)));
    }

    /// <summary>"Siemens Ysio (S/N 123)", the modality when there is no make or model.</summary>
    private static string UnitLabel(string? make, string? model, string? serial, string? modality)
    {
        var name = string.Join(" ", new[] { make, model }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (name.Length == 0) name = modality ?? "Unit";
        return string.IsNullOrWhiteSpace(serial) ? name : $"{name} (S/N {serial})";
    }

    private static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
