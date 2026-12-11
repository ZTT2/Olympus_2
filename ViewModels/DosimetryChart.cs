using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One report on the Dosimetry chart: its exam date and level-quantity value (null when it has none).</summary>
public sealed record DoseChartPoint(DoseReportDisplay Report, DateTime Date, double? Value, bool IsAbove, bool IsDimmed)
{
    /// <summary>"1.8 Gy", or "No result".</summary>
    public string ValueText => Value is { } v ? Report.Level?.Quantity.Format(v) ?? DoseWorksheet.F(v) : "No result";

    /// <summary>The tooltip and accessible text: "Demo Patient B · 1.8 Gy · 2026-10-17 · Above 1 Gy".</summary>
    public string Description => string.Join(" · ", new[]
    {
        string.IsNullOrWhiteSpace(Report.Report.PatientName) ? $"MRN {Report.Report.PatientMrn}" : Report.Report.PatientName,
        ValueText, Report.ExamDateText, Report.Level?.ChipText
    }.Where(s => !string.IsNullOrEmpty(s)));
}

/// <summary>One exam type on the Dosimetry chart: its points, its notification levels and the value scale.</summary>
public sealed record DoseChartSeries(DoseLevelQuantity Quantity, IReadOnlyList<double> Levels, IReadOnlyList<DoseChartPoint> Points, DoseChartScale Scale)
{
    public string ExamType => Quantity.ExamType;
    public bool HasLevels => Levels.Count > 0;

    /// <summary>Typical-value lines drawn dotted beside the levels (radiography projections, DOS.14); never notification levels.</summary>
    public IReadOnlyList<RadiographyReferenceLevel> References { get; init; } = Array.Empty<RadiographyReferenceLevel>();
}

/// <summary>A value axis from 0 to <see cref="Max"/> with evenly spaced <see cref="Ticks"/> (0 included).</summary>
public sealed record DoseChartScale(double Max, IReadOnlyList<double> Ticks)
{
    /// <summary>
    /// The axis for these values and levels: the highest of them with a little room above, rounded up to three steps of
    /// 1, 2, 2.5, 3, 4 or 5 × 10ⁿ, so every level line and point is inside it.
    /// </summary>
    public static DoseChartScale For(IEnumerable<double> values, IEnumerable<double> levels)
    {
        var top = Math.Max(values.Where(double.IsFinite).DefaultIfEmpty(0).Max() * 1.1, levels.Where(double.IsFinite).DefaultIfEmpty(0).Max() * 1.2);
        if (top <= 0) top = 1;
        var raw = top / 3;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 2.5, 3, 4, 5, 10 }.Select(f => f * magnitude).First(s => s >= raw * (1 - 1e-9));
        return new DoseChartScale(Math.Round(3 * step, 10), Enumerable.Range(0, 4).Select(i => Math.Round(i * step, 10)).ToList());
    }

    /// <summary>A tick's label ("0", "2.5", "1200").</summary>
    public static string Label(double tick) => tick.ToString("0.###", CultureInfo.CurrentCulture);

    /// <summary>Where a value sits from the bottom (0) to the top (1), clamped.</summary>
    public double Fraction(double value) => Max <= 0 ? 0 : Math.Clamp(value / Max, 0, 1);
}

/// <summary>The date range the Dosimetry chart spans and its month ticks.</summary>
public sealed record DoseChartWindow(DateTime Start, DateTime End, DateTime Today)
{
    /// <summary>Months shown at most: older reports are left off the chart (the list still has them).</summary>
    public const int MaxMonths = 12;

    /// <summary>
    /// From the first day of the month of the oldest report (at most <see cref="MaxMonths"/> months back, at least three
    /// months, so a single report has room) to the first day of the month after <paramref name="today"/>.
    /// </summary>
    public static DoseChartWindow For(IEnumerable<DateTime> dates, DateTime today)
    {
        var end = new DateTime(today.Year, today.Month, 1).AddMonths(1);
        var earliestAllowed = end.AddMonths(-MaxMonths);
        var latestStart = end.AddMonths(-3);
        var oldest = dates.Select(d => d.Date).DefaultIfEmpty(latestStart).Min();
        var start = new DateTime(oldest.Year, oldest.Month, 1);
        if (start < earliestAllowed) start = earliestAllowed;
        if (start > latestStart) start = latestStart;
        return new DoseChartWindow(start, end, today.Date);
    }

    /// <summary>The first day of each month in the window.</summary>
    public IEnumerable<DateTime> Months()
    {
        for (var m = Start; m < End; m = m.AddMonths(1)) yield return m;
    }

    public bool Contains(DateTime date) => date.Date >= Start && date.Date < End;

    /// <summary>Where a date sits from the left (0) to the right (1).</summary>
    public double Fraction(DateTime date) => Math.Clamp((date.Date - Start).TotalDays / Math.Max(1, (End - Start).TotalDays), 0, 1);

    /// <summary>"Aug 2026 to Dec 2026".</summary>
    public string RangeText => $"{Start.ToString("MMM yyyy", CultureInfo.CurrentCulture)} to {End.AddMonths(-1).ToString("MMM yyyy", CultureInfo.CurrentCulture)}";
}
