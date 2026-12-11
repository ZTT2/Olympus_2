using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One line of a patient's dose history: an earlier report, or the report being written.</summary>
public sealed record DoseHistoryRow(DateTime ExamDate, string ExamType, string ValueText, bool IsCurrent)
{
    /// <summary>"2026-09-02 · Fluoroscopy · 1.10 Gy", or "This report · Fluoroscopy · 1.40 Gy".</summary>
    public string Text => $"{(IsCurrent ? "This report" : ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))} · {ExamType} · {ValueText}";
}

/// <summary>A patient's earlier reports and the running total of the current exam type's dose (DOS.02).</summary>
public sealed record DoseHistorySummary(IReadOnlyList<DoseHistoryRow> Rows, string? TotalText, bool TotalReachesLevel)
{
    public static readonly DoseHistorySummary None = new(Array.Empty<DoseHistoryRow>(), null, false);

    /// <summary>There are earlier reports to show.</summary>
    public bool HasEarlier => Rows.Any(r => !r.IsCurrent);
}

/// <summary>
/// The dose history of one patient (the same MRN at the same site) for the dose report editor (DOS.02): the earlier reports, and a
/// running total over the last 12 months of the current exam type's dose (estimated skin dose for fluoroscopy, effective dose for
/// CT, the level quantity otherwise), with the report being written included. Pure.
/// </summary>
public static class DosePatientHistory
{
    /// <summary>The total covers the reports of this many months up to the current exam date.</summary>
    public const int TotalMonths = 12;

    /// <summary>The quantity totalled for an exam type: CT's effective dose (mSv), else the level quantity.</summary>
    public static DoseLevelQuantity TotalQuantity(string examType) => examType == DoseReport.Ct
        ? new DoseLevelQuantity(DoseReport.Ct, "Effective dose", "mSv", 1, new[] { DoseWorksheet.EffectiveDose })
        : DoseNotificationLevels.QuantityFor(examType);

    /// <param name="earlier">The patient's reports (the current one, by <paramref name="currentId"/>, is left out).</param>
    /// <param name="currentResults">The report being written: its results so far (may be empty).</param>
    /// <param name="levels">The current exam type's notification levels (the total is compared with the lowest).</param>
    public static DoseHistorySummary Build(IEnumerable<DoseReport> earlier, int? currentId, string examType, DateTime examDate,
        IReadOnlyDictionary<string, double?> currentResults, IReadOnlyList<double> levels)
    {
        var others = earlier.Where(r => currentId is null || r.Id != currentId).OrderByDescending(r => r.ExamDate).ThenByDescending(r => r.Id).ToList();
        if (others.Count == 0) return DoseHistorySummary.None;

        var quantity = TotalQuantity(examType);
        string ValueOf(DoseReport r)
        {
            var q = TotalQuantity(r.ExamType);
            return q.ValueOf(r) is { } v ? q.Format(v) : "no result";
        }

        var current = new DoseReport { ExamType = examType, ExamDate = examDate, Results = new Dictionary<string, double?>(currentResults, StringComparer.OrdinalIgnoreCase) };
        var rows = others.Select(r => new DoseHistoryRow(r.ExamDate, r.ExamType, ValueOf(r), false)).ToList();
        rows.Insert(0, new DoseHistoryRow(examDate, examType, ValueOf(current), true));

        var from = examDate.Date.AddMonths(-TotalMonths);
        var counted = others.Where(r => r.ExamType == examType && r.ExamDate.Date >= from && r.ExamDate.Date <= examDate.Date)
            .Select(r => (r.ExamDate, Value: quantity.ValueOf(r))).Where(x => x.Value is not null).ToList();
        if (counted.Count == 0) return new DoseHistorySummary(rows, null, false);
        if (quantity.ValueOf(current) is { } now) counted.Add((examDate, now));
        var total = counted.Sum(x => x.Value!.Value);
        var days = (int)(counted.Max(x => x.ExamDate.Date) - counted.Min(x => x.ExamDate.Date)).TotalDays;
        var reaches = examType != DoseReport.Ct && levels.Count > 0 && total >= levels.Min();
        var text = $"{examType}: {quantity.Format(total)} {quantity.Name.ToLowerInvariant()} over {counted.Count.Plural("report")}" +
                   (days > 0 ? $" in {days.Plural("day")}" : " on one day") +
                   (quantity.ValueOf(current) is null ? " (this report has no result yet)" : string.Empty) +
                   (reaches ? $", at or above the {quantity.FormatLevel(levels.Min())} notification level" : string.Empty) + ".";
        return new DoseHistorySummary(rows, text, reaches);
    }
}
