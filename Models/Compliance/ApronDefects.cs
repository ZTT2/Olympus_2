using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus.PhantomQa.Xray;
using Olympus_2.Data;

namespace Olympus_2.Models.Compliance;

/// <summary>
/// One row of the rejection criteria table (B5.30): the largest total defect area (the published limits are on the summed area of all
/// defects in a region), and optionally the largest single defect and the longest defect allowed in a region of the item. A blank limit is not checked. <see cref="Verify"/> stays on until a physicist has checked the
/// number against the source (the shipped defaults carry it).
/// </summary>
public sealed record ApronCriterion(string Region, double? MaxDefectAreaCm2, double? MaxTotalAreaCm2, double? MaxLengthCm, bool Verify);

/// <summary>What the criteria say about the measured defects: Pass or Reject, with one line per limit that was broken.</summary>
public sealed record ApronAssessment(bool Reject, IReadOnlyList<string> Reasons, int Defects, double TotalAreaCm2)
{
    public string Verdict => Reject ? LeadApron.Reject : LeadApron.Pass;
}

/// <summary>
/// The rejection criteria for lead aprons by defect size (B5.30) and the verdict they give. The shipped defaults follow the values usually
/// quoted from Lambert and McKeon, "Inspection of lead aprons: criteria for rejection", Health Physics 2001;80(Suppl 1):S67 as read here:
/// the SUMMED area of the defects in the thyroid region over 11 mm² (0.11 cm²), in other critical organ regions (gonads, breast) over
/// 15 mm² (0.15 cm²), and elsewhere over 670 mm² (6.7 cm²). They go in the total-area column; the per-defect column is empty by default. They are NOT checked against the paper in this build: each row is marked "verify" and the whole
/// table is editable (Administration is not needed; a physicist edits it in the Lead aprons tab). Your state or facility may set its own
/// limits; use those. The criteria table is kept in the app settings of this database.
/// </summary>
public static class ApronCriteria
{
    public const string ThyroidRegion = "Thyroid", CriticalRegion = "Critical organs", ElsewhereRegion = ApronDefectAnalyzer.Elsewhere;
    public const string SettingKey = "Apron.RejectionCriteria";

    /// <summary>Slack for floating point sums (0.1 + 0.1 + 0.1 is not 0.3): a total exactly at its limit passes.</summary>
    private const double Epsilon = 1e-9;

    public static readonly IReadOnlyList<string> Regions = [ThyroidRegion, CriticalRegion, ElsewhereRegion];

    public static IReadOnlyList<ApronCriterion> Defaults { get; } =
    [
        new(ThyroidRegion, null, 0.11, null, true),
        new(CriticalRegion, null, 0.15, null, true),
        new(ElsewhereRegion, null, 6.7, null, true)
    ];

    /// <summary>The saved criteria; the defaults when none is saved or the saved text can't be read. A missing region falls back to its default.</summary>
    public static IReadOnlyList<ApronCriterion> Load()
    {
        List<ApronCriterion>? saved = null;
        try
        {
            if (AppSettings.Get(SettingKey) is { Length: > 0 } json) saved = JsonSerializer.Deserialize<List<ApronCriterion>>(json);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            saved = null;
        }

        return Complete(saved);
    }

    internal static IReadOnlyList<ApronCriterion> Complete(IEnumerable<ApronCriterion>? rows)
    {
        var list = (rows ?? []).Where(r => !string.IsNullOrWhiteSpace(r.Region)).ToList();
        return Regions.Select(region => list.FirstOrDefault(r => string.Equals(r.Region, region, StringComparison.OrdinalIgnoreCase)) is { } row
            ? row with { Region = region }
            : Defaults.First(d => d.Region == region)).ToList();
    }

    public static void Save(IEnumerable<ApronCriterion> rows)
    {
        ClientAccess.EnsureCanEdit();
        var cleaned = Complete(rows.Select(r => r with
        {
            MaxDefectAreaCm2 = r.MaxDefectAreaCm2 is > 0 ? r.MaxDefectAreaCm2 : null,
            MaxTotalAreaCm2 = r.MaxTotalAreaCm2 is > 0 ? r.MaxTotalAreaCm2 : null,
            MaxLengthCm = r.MaxLengthCm is > 0 ? r.MaxLengthCm : null
        }));
        using var connection = Db.Open();
        AppSettings.Set(connection, SettingKey, JsonSerializer.Serialize(cleaned));
    }

    public static void Reset()
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        AppSettings.Remove(connection, SettingKey);
    }

    /// <summary>Applies <paramref name="criteria"/> to the defects (the ones the user kept). A region with no criterion row is not checked.</summary>
    public static ApronAssessment Assess(IEnumerable<ApronDefect> defects, IReadOnlyList<ApronCriterion> criteria)
    {
        var list = defects.ToList();
        var reasons = new List<string>();
        var c = CultureInfo.CurrentCulture;
        foreach (var criterion in criteria)
        {
            var inRegion = list.Where(d => string.Equals(d.Region, criterion.Region, StringComparison.OrdinalIgnoreCase)).ToList();
            if (criterion.MaxDefectAreaCm2 is { } maxArea)
                foreach (var d in inRegion.Where(d => d.AreaCm2 > maxArea + Epsilon))
                    reasons.Add($"{criterion.Region}: defect {d.Index} is {d.AreaCm2.ToString("0.###", c)} cm², over the {maxArea.ToString("0.###", c)} cm² limit");
            if (criterion.MaxTotalAreaCm2 is { } maxTotal && inRegion.Sum(d => d.AreaCm2) is var total && total > maxTotal + Epsilon)
                reasons.Add($"{criterion.Region}: defects total {total.ToString("0.###", c)} cm², over the {maxTotal.ToString("0.###", c)} cm² limit");
            if (criterion.MaxLengthCm is { } maxLength)
                foreach (var d in inRegion.Where(d => d.LengthCm > maxLength + Epsilon))
                    reasons.Add($"{criterion.Region}: defect {d.Index} is {d.LengthCm.ToString("0.##", c)} cm long, over the {maxLength.ToString("0.##", c)} cm limit");
        }

        return new ApronAssessment(reasons.Count > 0, reasons, list.Count, list.Sum(d => d.AreaCm2));
    }

    /// <summary>One line per region: the summed defect area against its limit, e.g. "Thyroid: total 0.05 cm², limit 0.11 cm² (verify)". A region with no total limit shows its total only.</summary>
    public static IReadOnlyList<string> RegionTotals(IEnumerable<ApronDefect> defects, IReadOnlyList<ApronCriterion> criteria)
    {
        var list = defects.ToList();
        var c = CultureInfo.CurrentCulture;
        return criteria.Select(r =>
        {
            var total = list.Where(d => string.Equals(d.Region, r.Region, StringComparison.OrdinalIgnoreCase)).Sum(d => d.AreaCm2);
            var text = total.ToString("0.###", c);
            return r.MaxTotalAreaCm2 is { } m
                ? $"{r.Region}: total {text} cm², limit {m.ToString("0.###", c)} cm²{(r.Verify ? " (verify)" : "")}"
                : $"{r.Region}: total {text} cm², no total limit";
        }).ToList();
    }

    /// <summary>The line stored as the check's findings: what was measured and what the criteria said. <paramref name="extra"/> (polarity, default regions) goes in as given.</summary>
    public static string Findings(ApronAssessment assessment, IEnumerable<ApronDefect> defects, string imageName, IReadOnlyList<ApronCriterion> criteria, IEnumerable<string>? extra = null)
    {
        var c = CultureInfo.CurrentCulture;
        var list = defects.ToList();
        var head = $"Defect measurement of {imageName}: {(list.Count == 0 ? "no defects found" : $"{list.Count} defect{(list.Count == 1 ? "" : "s")}, total {assessment.TotalAreaCm2.ToString("0.###", c)} cm²")}.";
        var each = list.Take(6).Select(d => $"#{d.Index} {d.Region} {d.AreaCm2.ToString("0.###", c)} cm², {d.LengthCm.ToString("0.##", c)} cm long");
        var limits = "Summed area per region against the limit (cm²): " + string.Join("; ", RegionTotals(list, criteria)) + "."
                     + (criteria.Any(r => r.MaxDefectAreaCm2 is not null) ? " Largest single defect: " + string.Join(", ", criteria.Where(r => r.MaxDefectAreaCm2 is not null)
                         .Select(r => $"{r.Region} {r.MaxDefectAreaCm2!.Value.ToString("0.###", c)}")) + "." : "");
        var verdict = assessment.Reject ? "Rejected: " + string.Join("; ", assessment.Reasons) + "." : "Within the limits.";
        return string.Join(" ", new[] { head, string.Join("; ", each) + (list.Count > 6 ? $"; and {list.Count - 6} more" : ""), limits, verdict }.Concat(extra ?? []).Where(s => s.Length > 1));
    }
}
