using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>A column of a DR reject log the repeat and reject analysis reads (shared block #17).</summary>
public sealed record RejectLogField(string Label, IReadOnlyList<string> Headers, bool IsIgnore = false) : ICsvField
{
    public static readonly RejectLogField Ignore = new("(don't import)", [], true);
    public static readonly RejectLogField Date = new("Date", ["date", "studydate", "acquisitiondate", "datetime", "time", "examdate"]);
    public static readonly RejectLogField Status = new("Accepted or rejected", ["status", "imagestatus", "result", "state", "rejected", "accepted", "action"]);
    public static readonly RejectLogField Reason = new("Reject reason", ["reason", "rejectreason", "rejectionreason", "repeatreason", "rejectcomment"]);
    public static readonly RejectLogField BodyPart = new("Body part", ["bodypart", "anatomy", "examined", "bodypartexamined", "protocol", "view", "exam"]);
    public static readonly RejectLogField Technologist = new("Technologist", ["technologist", "operator", "operatorname", "tech", "user", "radiographer"]);
    public static readonly RejectLogField Room = new("Room or station", ["room", "station", "stationname", "device", "detector", "system", "modality"]);

    public static IReadOnlyList<RejectLogField> All { get; } = [Ignore, Date, Status, Reason, BodyPart, Technologist, Room];

    public override string ToString() => Label;
}

/// <summary>One image of a reject log: accepted or rejected, with its reason and where it was taken.</summary>
public sealed record RejectLogImage(DateTime? Date, bool Rejected, string? Reason, string? BodyPart, string? Technologist, string? Room);

/// <summary>One line of a breakdown: rejected of taken, the rate, and whether it is above the investigation level.</summary>
public sealed record RejectGroup(string Name, int Rejected, int Taken, bool Flagged)
{
    public double? RatePercent => Taken > 0 ? 100.0 * Rejected / Taken : null;
    public string RateText => RatePercent is { } r ? r.ToString("0.0", CultureInfo.CurrentCulture) + " %" : "—";
    public string CountText => Taken > 0 ? $"{Rejected} of {Taken}" : Rejected.ToString(CultureInfo.CurrentCulture);
}

/// <summary>The analysis: the overall reject rate against the targets, and the breakdowns.</summary>
public sealed record RejectSummary(int Rejected, int Taken, DateTime? From, DateTime? To, IReadOnlyList<RejectGroup> ByReason,
    IReadOnlyList<RejectGroup> ByBodyPart, IReadOnlyList<RejectGroup> ByTechnologist, IReadOnlyList<RejectGroup> ByRoom, bool TakenTyped)
{
    public double RatePercent => Taken > 0 ? 100.0 * Rejected / Taken : 0;
    public string RateText => RatePercent.ToString("0.0", CultureInfo.CurrentCulture) + " %";
    public string PeriodText => From is { } a && To is { } b ? $"{a:yyyy-MM-dd} to {b:yyyy-MM-dd}" : "Dates not given";

    /// <summary>Above, within or below the TG-151 range, in a sentence.</summary>
    public string Verdict => RatePercent > RejectAnalysis.UpperPercent
        ? $"{RateText} is above the {RejectAnalysis.UpperPercent:0} % investigation level for adult radiography: look at the leading reasons and body parts."
        : RatePercent < RejectAnalysis.LowerPercent
            ? $"{RateText} is below {RejectAnalysis.LowerPercent:0} %: check that rejected images are being recorded (and not deleted at the console)."
            : $"{RateText} is within the {RejectAnalysis.LowerPercent:0}–{RejectAnalysis.UpperPercent:0} % range (target {RejectAnalysis.TargetPercent:0} %).";

    public bool HasBodyParts => ByBodyPart.Count > 0;
    public bool HasTechnologists => ByTechnologist.Count > 0;
    public bool HasRooms => ByRoom.Count > 0;

    public bool IsOutOfRange => RatePercent > RejectAnalysis.UpperPercent || RatePercent < RejectAnalysis.LowerPercent;
}

/// <summary>
/// The repeat and reject analysis of a DR reject log (B3.23, b2 #14). Targets from AAPM Task Group 151 (Jones AK et al., "Ongoing quality
/// control in digital radiography: Report of AAPM Imaging Physics Committee Task Group 151", Med Phys 42(11):6658–6670, 2015): a target
/// overall reject rate of 8 % for DR; investigate above 10 %, and below 5 % (too few rejects usually means rejects are not recorded).
/// The targets are for adult radiography; paediatric imaging is not covered by them. A breakdown line is flagged when it is above 10 % on at
/// least <see cref="MinGroupImages"/> images (fewer is too noisy to act on).
/// </summary>
public static class RejectAnalysis
{
    public const double TargetPercent = 8;
    public const double UpperPercent = 10;
    public const double LowerPercent = 5;
    public const int MinGroupImages = 20;

    private static readonly string[] RejectWords = ["reject", "repeat", "retake", "delete", "discard", "fail", "trash"];
    private static readonly string[] AcceptWords = ["accept", "approve", "ok", "sent", "stored", "complete", "pass", "keep"];

    /// <summary>The images of the log. Without a status column, a row with a reason is a reject and one without is accepted.</summary>
    public static (List<RejectLogImage> Images, List<string> Warnings) Read(CsvTable table, IReadOnlyList<RejectLogField> mapping)
    {
        var images = new List<RejectLogImage>();
        var warnings = new List<string>();
        var hasStatus = mapping.Contains(RejectLogField.Status);
        // a yes/no column means "rejected?" unless its header says it is the accepted flag
        var statusColumn = mapping.ToList().IndexOf(RejectLogField.Status);
        var yesMeansAccepted = statusColumn >= 0 && CsvMapping.Key(CsvTable.Cell(table.Headers, statusColumn)).Contains("accept", StringComparison.Ordinal);
        for (var i = 0; i < table.Rows.Count; i++)
        {
            var row = table.Rows[i];
            string? Cell(RejectLogField f) => CsvMapping.Cell(row, mapping, f);
            var reason = Cell(RejectLogField.Reason);
            bool rejected;
            if (hasStatus)
            {
                if (StatusOf(Cell(RejectLogField.Status), yesMeansAccepted) is not { } s)
                {
                    if (warnings.Count < 5) warnings.Add($"Row {i + 2} skipped: the status \"{Cell(RejectLogField.Status)}\" is neither accepted nor rejected.");
                    continue;
                }
                rejected = s;
            }
            else rejected = !string.IsNullOrWhiteSpace(reason);
            images.Add(new RejectLogImage(DateOf(Cell(RejectLogField.Date)), rejected, reason, Cell(RejectLogField.BodyPart),
                Cell(RejectLogField.Technologist), Cell(RejectLogField.Room)));
        }
        return (images, warnings);
    }

    /// <summary>True for a reject, false for an accepted image, null when the text says neither.</summary>
    internal static bool? StatusOf(string? text, bool yesMeansAccepted = false)
    {
        var key = CsvMapping.Key(text ?? string.Empty);
        if (key.Length == 0) return null;
        if (key is "1" or "true" or "y" or "yes") return !yesMeansAccepted;
        if (key is "0" or "false" or "n" or "no") return yesMeansAccepted;
        if (AcceptWords.Any(w => key.StartsWith(w, StringComparison.Ordinal))) return false;
        if (RejectWords.Any(w => key.StartsWith(w, StringComparison.Ordinal))) return true;
        return null;
    }

    private static DateTime? DateOf(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d) ? d
        : DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d
        : DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out d) ? d : null;

    /// <summary>
    /// The analysis of <paramref name="images"/>. <paramref name="takenTyped"/> is the number of images taken in the period, for a log that
    /// lists only the rejects: the overall rate uses it, and the breakdowns then give counts without rates.
    /// </summary>
    public static RejectSummary Analyse(IReadOnlyList<RejectLogImage> images, int? takenTyped = null)
    {
        var rejects = images.Where(i => i.Rejected).ToList();
        var taken = takenTyped is > 0 ? takenTyped.Value : images.Count;
        var withRates = takenTyped is not > 0;
        var dates = images.Where(i => i.Date is not null).Select(i => i.Date!.Value).ToList();
        var byReason = rejects.GroupBy(i => Group(i.Reason, "No reason given"), StringComparer.OrdinalIgnoreCase)
            .Select(g => new RejectGroup(g.First().Reason?.Trim() ?? g.Key, g.Count(), rejects.Count, false))
            .OrderByDescending(g => g.Rejected).ThenBy(g => g.Name, StringComparer.CurrentCulture).ToList();
        return new RejectSummary(rejects.Count, taken, dates.Count > 0 ? dates.Min() : null, dates.Count > 0 ? dates.Max() : null, byReason,
            Breakdown(images, i => i.BodyPart, withRates), Breakdown(images, i => i.Technologist, withRates), Breakdown(images, i => i.Room, withRates),
            !withRates);
    }

    private static List<RejectGroup> Breakdown(IReadOnlyList<RejectLogImage> images, Func<RejectLogImage, string?> key, bool withRates)
    {
        if (images.All(i => string.IsNullOrWhiteSpace(key(i)))) return [];
        return images.GroupBy(i => Group(key(i), "Not given"), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int rejected = g.Count(i => i.Rejected), taken = withRates ? g.Count() : 0;
                var flagged = withRates && taken >= MinGroupImages && 100.0 * rejected / taken > UpperPercent;
                return new RejectGroup(g.Key, rejected, taken, flagged);
            })
            .Where(g => g.Rejected > 0 || withRates)
            .OrderByDescending(g => g.RatePercent ?? g.Rejected).ThenByDescending(g => g.Rejected).ToList();
    }

    private static string Group(string? text, string none) => string.IsNullOrWhiteSpace(text) ? none : text.Trim();
}
