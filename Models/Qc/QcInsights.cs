using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Qc;

/// <summary>An early drift warning on a check (QC.01): which way the values move and the sentence that says why.</summary>
public sealed record QcDriftWarning(bool Up, string Title, string Text, int LastRecordId);

/// <summary>
/// Early drift warning (QC.01, pure): a check is flagged before it fails when its last <see cref="Run"/> values all sit on one
/// side of the mean of the values before them, or move the same way <see cref="Run"/> times in a row toward a limit. A check
/// whose latest value already failed is not flagged (it is out of limit, not drifting).
/// </summary>
public static class QcDrift
{
    /// <summary>The values in a row that make a drift.</summary>
    public const int Run = 5;

    /// <summary>The values before the run that the mean needs (fewer: only a trend toward a limit is looked for).</summary>
    public const int MinBaseline = 5;

    public static QcDriftWarning? Detect(QcCheck check, IEnumerable<QcRecord> records)
    {
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        if (values.Count < Run) return null;
        var last = values[^1];
        if (last.Status == QualityControl.Fail) return null;
        var run = values.Skip(values.Count - Run).Select(r => r.Value!.Value).ToList();
        var before = values.Take(values.Count - Run).Select(r => r.Value!.Value).ToList();
        var units = check.Units is { Length: > 0 } u ? " " + u : string.Empty;
        var lastText = $"last {Num(run[^1])}{units}";

        bool rising = true, falling = true;
        for (var i = 1; i < run.Count; i++)
        {
            rising &= run[i] > run[i - 1];
            falling &= run[i] < run[i - 1];
        }

        if (before.Count >= MinBaseline)
        {
            var mean = before.Average();
            var above = run.All(v => v > mean);
            var below = run.All(v => v < mean);
            if (above || below)
            {
                var limit = above ? check.HighLimit : check.LowLimit;
                var moving = above && rising ? $"{Run} values rising, all above the mean"
                    : below && falling ? $"{Run} values falling, all below the mean"
                    : $"{Run} values in a row {(above ? "above" : "below")} the mean";
                var limitText = limit is { } l ? $" Limit {Num(l)}{units}, {lastText}." : $" Mean {Num(mean)}{units}, {lastText}.";
                return new QcDriftWarning(above, above ? "Drifting up" : "Drifting down", moving + "." + limitText, last.Id);
            }
        }

        // A steady climb toward the upper limit (or fall toward the lower one) with no baseline to compare against.
        if (rising && check.HighLimit is { } high)
            return new QcDriftWarning(true, "Drifting up", $"{Run} values rising toward the upper limit. Limit {Num(high)}{units}, {lastText}.", last.Id);
        if (falling && check.LowLimit is { } low)
            return new QcDriftWarning(false, "Drifting down", $"{Run} values falling toward the lower limit. Limit {Num(low)}{units}, {lastText}.", last.Id);
        return null;
    }

    internal static string Num(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.CurrentCulture);
}

/// <summary>Limits suggested from a check's baseline values (QC.02): their mean and SD, and mean ± 2 SD.</summary>
public sealed record QcBaselineSuggestion(int Count, double Mean, double Sd, double Low, double High);

/// <summary>
/// Suggest limits from baseline values (QC.02, pure): a check with no limits and at least <see cref="MinRecords"/> values gets
/// mean ± 2 SD of its last <see cref="MinRecords"/> values, for the physicist to accept.
/// </summary>
public static class QcBaseline
{
    public const int MinRecords = 20;

    public static QcBaselineSuggestion? Suggest(QcCheck check, IEnumerable<QcRecord> records)
    {
        if (check.HasLimits) return null;
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id)
            .Select(r => r.Value!.Value).ToList();
        if (values.Count < MinRecords) return null;
        var last = values.Skip(values.Count - MinRecords).ToList();
        var mean = last.Average();
        var sd = Math.Sqrt(last.Sum(v => (v - mean) * (v - mean)) / (last.Count - 1));
        return new QcBaselineSuggestion(last.Count, Round(mean), Round(sd), Round(mean - 2 * sd), Round(mean + 2 * sd));
    }

    private static double Round(double v) => Math.Round(v, 2);
}

/// <summary>One stretch of time in which a check had the same limits (QC.09): from <see cref="From"/> (null: since the check was added) to <see cref="Until"/> (null: still in force).</summary>
public sealed record QcLimitPeriod(DateTime? From, DateTime? Until, double? Low, double? High);

/// <summary>
/// The limit history of a check (QC.09, pure), rebuilt from the audit trail's LowLimit and HighLimit changes: the current limits,
/// then, walking back through each change, the limits that applied before it.
/// </summary>
public static class QcLimitHistory
{
    /// <summary>The check's limit periods, oldest first; one period when its limits never changed.</summary>
    public static IReadOnlyList<QcLimitPeriod> Periods(QcCheck check, IEnumerable<AuditEntry> entries)
    {
        var changes = entries.Where(e => e.Field is "LowLimit" or "HighLimit")
            .OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
            .GroupBy(e => e.At)
            .ToList();
        var periods = new List<QcLimitPeriod>();
        double? low = check.LowLimit, high = check.HighLimit;
        DateTime? until = null;
        foreach (var change in changes)
        {
            periods.Add(new QcLimitPeriod(change.Key, until, low, high));
            foreach (var e in change)
            {
                if (e.Field == "LowLimit") low = Parse(e.OldValue);
                else high = Parse(e.OldValue);
            }

            until = change.Key;
        }

        periods.Add(new QcLimitPeriod(null, until, low, high));
        periods.Reverse();
        return periods;
    }

    /// <summary>The limits that applied on a day.</summary>
    public static QcLimitPeriod At(IReadOnlyList<QcLimitPeriod> periods, DateTime day) =>
        periods.LastOrDefault(p => p.From is not { } from || from.Date <= day.Date) ?? periods[^1];

    /// <summary>"Limits changed 2026-11-02: -7 to 7 → -5 to 5" for each change, newest first.</summary>
    public static IEnumerable<string> ChangeTexts(IReadOnlyList<QcLimitPeriod> periods)
    {
        for (var i = periods.Count - 1; i > 0; i--)
            yield return $"Limits changed {periods[i].From?.ToIsoDay()}: {Range(periods[i - 1])} → {Range(periods[i])}";
    }

    public static string Range(QcLimitPeriod p) => new QcCheck { LowLimit = p.Low, HighLimit = p.High }.LimitText;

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
