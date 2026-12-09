using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Qc;

/// <summary>A technologist's record that waits for a physicist's review, with its check's name and limits (the QC page's Awaiting review tab).</summary>
public sealed record QcReviewItem(QcRecord Record, string CheckName, string LimitText);

/// <summary>One unit's QC today as the QC page's cross-site list shows it (QC-01): its checks due, missed and out of limit, awaiting review, last record.</summary>
public sealed record QcLensUnit(Units Unit, int SiteId, string SiteName, int Checks, int Due, int Missed, int OutOfLimit, int AwaitingReview,
    DateTime? LastRecorded);

/// <summary>What the QC page's cross-site list reads in one go: every unit's tally and the records waiting for review.</summary>
public sealed record QcLensRead(IReadOnlyList<QcLensUnit> Units, IReadOnlyList<QcReviewItem> AwaitingReview);

/// <summary>
/// The cross-site reads of the QC page (QC-01, QC-03, QC-09): the units and sites once (<see cref="SitesAndUnits"/>), the
/// standing of every unit's checks in three queries (<see cref="QualityControl.StandingFor"/>), and the records awaiting review in one.
/// </summary>
public static class QcLensData
{
    /// <summary>Every unit at the given sites (every site when null) with its QC on <paramref name="today"/>, retired units left out.</summary>
    public static QcLensRead Read(DateTime today, IReadOnlySet<int>? visibleSites = null)
    {
        var day = today.Date;
        var data = SitesAndUnits.Read();
        var units = data.Units.Where(u => u.id is not null && u.SiteID is { } s && (visibleSites is null || visibleSites.Contains(s)) && !u.IsRetired).ToList();
        var standing = QualityControl.StandingFor(units.Select(u => u.id!.Value).ToList(), day, day, withUnitRecords: false);
        var byCheck = standing.Records.ToLookup(r => r.CheckId);
        var shown = units.Select(u => u.id!.Value).ToHashSet();
        var review = AwaitingReview().Where(i => shown.Contains(i.Record.UnitId)).ToList();
        var reviewByUnit = review.GroupBy(i => i.Record.UnitId).ToDictionary(g => g.Key, g => g.Count());
        var rows = units.Select(u =>
        {
            var items = standing.Items.TryGetValue(u.id!.Value, out var found) ? found : [];
            return new QcLensUnit(u, u.SiteID!.Value, data.SiteName(u.SiteID), items.Count,
                items.Count(i => i.State == QcDueState.Due), items.Count(i => i.State == QcDueState.Missed),
                items.Count(i => QcStanding.IsOutOfLimit(i, byCheck[i.Check.Id ?? 0], day)),
                reviewByUnit.GetValueOrDefault(u.id!.Value), items.Max(i => i.LastPerformed));
        }).ToList();
        return new QcLensRead(rows, review);
    }

    /// <summary>Every technologist's record that has no review yet, newest first, with its check's name and limits.</summary>
    public static List<QcReviewItem> AwaitingReview()
    {
        using var connection = Db.Open();
        if (!Db.HasColumn(connection, "QcRecords", "ReviewState")) return [];
        return Db.Query(connection, """
                                    SELECT q.ID, q.CheckID, q.UnitID, q.PerformedDate, q.PerformedBy, q.ResultValue, q.Status, q.Notes,
                                           c.Name, c.LowLimit, c.HighLimit, c.Units
                                    FROM QcRecords q JOIN QcChecks c ON c.ID = q.CheckID
                                    WHERE q.ReviewState = $a AND NOT EXISTS (SELECT 1 FROM QcRecordReviews x WHERE x.RecordID = q.ID)
                                    ORDER BY q.PerformedDate DESC, q.ID DESC
                                    """,
            r => new QcReviewItem(
                new QcRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Real(5),
                    r.Str(6) ?? QualityControl.Recorded, r.Str(7), ClientWrites.AwaitingReview),
                r.Str(8) ?? string.Empty,
                new QcCheck { LowLimit = r.Real(9), HighLimit = r.Real(10), Units = r.Str(11) }.LimitText),
            ("$a", ClientWrites.AwaitingReview));
    }
}
