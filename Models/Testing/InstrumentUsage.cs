using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A test or shielding verification that used an instrument (the Used in list, TEQ-08): what to list for a calibration recall.
/// </summary>
public sealed record InstrumentUse
{
    public const string TestKind = "Test", VerificationKind = "Shielding verification";

    /// <summary><see cref="TestKind"/> or <see cref="VerificationKind"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>The test session's or the verification's ID.</summary>
    public int Id { get; init; }

    public DateTime? Date { get; init; }
    public int SiteId { get; init; }
    public string SiteName { get; init; } = string.Empty;
    public int UnitId { get; init; }
    public string UnitText { get; init; } = string.Empty;

    /// <summary>The protocol (a test) or "Shielding verification".</summary>
    public string What { get; init; } = string.Empty;

    /// <summary>"Signed", "Complete" or "Draft" (a test); the verification's status.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>The verification's shielding design (the hand-off opens it); null for a test.</summary>
    public int? DesignId { get; init; }

    public string DateText => Date?.ToIsoDay() ?? "—";

    public bool IsSigned => State == "Signed";

    /// <summary>The state pill's tone: Ok once signed, Neutral otherwise.</summary>
    public string StateTone => IsSigned ? "Ok" : "Neutral";
}

/// <summary>Reads where an instrument was used (test sessions and shielding verifications), newest first.</summary>
public static class InstrumentUsage
{
    public static List<InstrumentUse> Of(int instrumentId)
    {
        using var connection = Db.Open();
        var uses = Db.Query("""
                            SELECT s.ID, s.TestDate, u.SiteID, si.SiteName, u.ID, u.Modality, u.Make, u.Model, s.ProtocolName, s.Status, s.SignedDate
                            FROM TestSessionInstruments ti
                            JOIN TestSessions s ON s.ID = ti.SessionID
                            JOIN Units u ON u.ID = s.UnitID
                            JOIN Sites si ON si.ID = u.SiteID
                            WHERE ti.InstrumentID = $id
                            """, r => new InstrumentUse
        {
            Kind = InstrumentUse.TestKind, Id = r.Int(0) ?? 0, Date = r.Date(1), SiteId = r.Int(2) ?? 0, SiteName = r.Str(3) ?? string.Empty,
            UnitId = r.Int(4) ?? 0, UnitText = UnitText(r.Str(5), r.Str(6), r.Str(7)), What = r.Str(8) ?? "Test",
            State = r.Str(10) is not null ? "Signed" : r.Str(9) ?? TestSession.Draft
        }, ("$id", instrumentId));

        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ShieldingVerifications'") > 0)
            uses.AddRange(Db.Query("""
                                   SELECT v.ID, v.Date, u.SiteID, si.SiteName, u.ID, u.Modality, u.Make, u.Model, v.Status, v.DesignID
                                   FROM ShieldingVerifications v
                                   JOIN Units u ON u.ID = v.UnitID
                                   JOIN Sites si ON si.ID = u.SiteID
                                   WHERE v.SourceInstrumentID = $id OR v.MeterInstrumentID = $id
                                   """, r => new InstrumentUse
            {
                Kind = InstrumentUse.VerificationKind, Id = r.Int(0) ?? 0, Date = r.Date(1), SiteId = r.Int(2) ?? 0,
                SiteName = r.Str(3) ?? string.Empty, UnitId = r.Int(4) ?? 0, UnitText = UnitText(r.Str(5), r.Str(6), r.Str(7)),
                What = InstrumentUse.VerificationKind, State = r.Str(8) ?? string.Empty, DesignId = r.Int(9)
            }, ("$id", instrumentId)));

        return uses.OrderByDescending(u => u.Date ?? DateTime.MinValue).ThenByDescending(u => u.Id).ToList();
    }

    /// <summary>The uses on or after <paramref name="since"/> (the instrument's last good calibration): all of them when it is null.</summary>
    public static IEnumerable<InstrumentUse> Since(IEnumerable<InstrumentUse> uses, DateTime? since) =>
        since is { } day ? uses.Where(u => u.Date is { } d && d.Date >= day.Date) : uses;

    private static string UnitText(string? modality, string? make, string? model) =>
        string.Join(" ", new[] { modality, make, model }.Where(p => !string.IsNullOrWhiteSpace(p)));
}
