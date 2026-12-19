using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Qc;

/// <summary>An early drift warning on a check (QC.01): which way the values move and the sentence that says why.</summary>
public sealed record QcDriftWarning(bool Up, string Title, string Text, int LastRecordId)
{
    /// <summary>B3.21: when the check is expected to reach its limit at this rate, or null (no limit on that side, or too uneven to say).</summary>
    public TrendCrossing? Crossing { get; init; }

    /// <summary>B3.21: the crossing in words ("At this rate it reaches the limit 10 HU about 2027-03-12 (95 % band …)."); empty without one.</summary>
    public string CrossingText { get; init; } = string.Empty;

    public bool HasCrossing => Crossing is not null;
}

/// <summary>
/// Early drift warning on a QC check (QC.01): the shared rule <see cref="TrendStatistics.Drift"/> on the check's values and
/// limits, put into words. A check whose latest value already failed is not flagged (it is out of limit, not drifting).
/// </summary>
public static class QcDrift
{
    public static QcDriftWarning? Detect(QcCheck check, IEnumerable<QcRecord> records)
    {
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        if (values.Count == 0) return null;
        var numbers = values.Select(r => r.Value!.Value).ToList();
        var drift = TrendStatistics.Drift(numbers, check.LowLimit, check.HighLimit, values[^1].Status == QualityControl.Fail);
        if (drift is null) return null;
        var units = check.Units is { Length: > 0 } u ? " " + u : string.Empty;
        var lastText = $"last {Num(drift.Last)}{units}";
        var side = drift.Up ? "above" : "below";
        var said = drift.Kind switch
        {
            TrendDriftKind.RunMoving => $"{drift.Run} values {(drift.Up ? "rising" : "falling")}, all {side} the mean",
            TrendDriftKind.RunOneSide => $"{drift.Run} values in a row {side} the mean",
            _ => $"{drift.Run} values {(drift.Up ? "rising toward the upper" : "falling toward the lower")} limit"
        };
        var tail = drift.Limit is { } l ? $"Limit {Num(l)}{units}, {lastText}." : $"Mean {Num(drift.Mean ?? 0)}{units}, {lastText}.";
        // B3.21: the date the drift reaches its limit at this rate, with its 95 % band.
        var crossing = TrendCrossings.ForDrift(drift, values.Select(r => r.Performed).ToList(), numbers, check.LowLimit, check.HighLimit);
        return new QcDriftWarning(drift.Up, drift.Up ? "Drifting up" : "Drifting down", $"{said}. {tail}", values[^1].Id)
        {
            Crossing = crossing,
            CrossingText = crossing is null ? string.Empty : TrendCrossings.Text(crossing, Num(crossing.Limit) + units)
        };
    }

    internal static string Num(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.CurrentCulture);
}

/// <summary>Limits suggested from a check's baseline values (QC.02): their mean and SD, and mean ± 2 SD.</summary>
public sealed record QcBaselineSuggestion(int Count, double Mean, double Sd, double Low, double High);

/// <summary>
/// Suggest limits from baseline values (QC.02): a check with no limits and at least <see cref="MinRecords"/> values gets mean ± 2
/// SD (<see cref="TrendStatistics.Spread"/>) of its last <see cref="MinRecords"/> values, for the physicist to accept.
/// </summary>
public static class QcBaseline
{
    public const int MinRecords = 20;

    public static QcBaselineSuggestion? Suggest(QcCheck check, IEnumerable<QcRecord> records)
    {
        if (check.HasLimits) return null;
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id)
            .Select(r => r.Value!.Value).ToList();
        if (values.Count < MinRecords || TrendStatistics.Spread(values.Skip(values.Count - MinRecords).ToList()) is not { } s) return null;
        return new QcBaselineSuggestion(s.Count, Round(s.Mean), Round(s.Sd), Round(s.Low()), Round(s.High()));
    }

    private static double Round(double v) => Math.Round(v, 2);
}

/// <summary>
/// The limit history of a check (QC.09): the audit trail's LowLimit and HighLimit changes turned into
/// <see cref="TrendStatistics.LimitPeriods"/>.
/// </summary>
public static class QcLimitHistory
{
    /// <summary>The check's limit periods, oldest first; one period when its limits never changed.</summary>
    public static IReadOnlyList<LimitPeriod> Periods(QcCheck check, IEnumerable<AuditEntry> entries) =>
        TrendStatistics.LimitPeriods(check.LowLimit, check.HighLimit,
            entries.Where(e => e.Field is "LowLimit" or "HighLimit").Select(e => new LimitChange(e.At, e.Field == "LowLimit", Parse(e.OldValue))));

    /// <summary>The limits that applied on a day.</summary>
    public static LimitPeriod At(IReadOnlyList<LimitPeriod> periods, DateTime day) => TrendStatistics.At(periods, day);

    /// <summary>"Limits changed 2026-11-02: -7 to 7 → -5 to 5" for each change, newest first.</summary>
    public static IEnumerable<string> ChangeTexts(IReadOnlyList<LimitPeriod> periods)
    {
        for (var i = periods.Count - 1; i > 0; i--)
            yield return $"Limits changed {periods[i].From?.ToIsoDay()}: {Range(periods[i - 1])} → {Range(periods[i])}";
    }

    public static string Range(LimitPeriod p) => new QcCheck { LowLimit = p.Low, HighLimit = p.High }.LimitText;

    private static double? Parse(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>How a record stands as a repeat measurement (QC.07).</summary>
public enum QcRepeatKind
{
    None,

    /// <summary>A failed value that was measured again later the same day.</summary>
    Repeated,

    /// <summary>A passing repeat of a failed value the same day: a recovered failure, not a second fail.</summary>
    Recovered,

    /// <summary>A repeat that failed again.</summary>
    FailedAgain
}

/// <summary>
/// Repeat measurements (QC.07, pure): a record of a check made after a failed record of the same check on the same day is that
/// fail's repeat. A passing repeat makes the fail a recovered failure.
/// </summary>
public static class QcRepeats
{
    /// <summary>The note a repeat is recorded with: "Repeat: phantom repositioned".</summary>
    public static string Note(string? reason) => string.IsNullOrWhiteSpace(reason) ? "Repeat" : $"Repeat: {reason.Trim()}";

    public static IReadOnlyDictionary<int, QcRepeatKind> Classify(IEnumerable<QcRecord> records)
    {
        var result = new Dictionary<int, QcRepeatKind>();
        foreach (var day in records.GroupBy(r => (r.CheckId, r.Performed.Date)))
        {
            var ordered = day.OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
            var failSeen = false;
            for (var i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                var isFail = r.Status == QualityControl.Fail;
                if (failSeen) result[r.Id] = isFail ? QcRepeatKind.FailedAgain : QcRepeatKind.Recovered;
                if (isFail && i < ordered.Count - 1 && !result.ContainsKey(r.Id)) result[r.Id] = QcRepeatKind.Repeated;
                failSeen |= isFail;
            }
        }

        return result;
    }

    public static string? Text(QcRepeatKind kind) => kind switch
    {
        QcRepeatKind.Repeated => "Repeated",
        QcRepeatKind.Recovered => "Recovered failure",
        QcRepeatKind.FailedAgain => "Repeat failed",
        _ => null
    };
}
