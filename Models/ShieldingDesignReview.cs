using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>One finding of the completeness review of a shielding design (B5.28).</summary>
/// <param name="Severity">Missing: an NCRP 147 input is absent (the design can't be checked); Check: present but unusual or contradictory; Note: for the reviewer to read.</param>
/// <param name="Subject">What it is about: "Design", "Workload" or the barrier's name.</param>
public sealed record DesignReviewFinding(DesignReviewSeverity Severity, string Subject, string Text)
{
    public string Line => $"{Subject}: {Text}";
}

public enum DesignReviewSeverity { Missing, Check, Note }

/// <summary>
/// The rules-based completeness review of a shielding design (B5.28), always available without any key. It asks whether every NCRP
/// Report 147 input is there: the design goal P, occupancy T, use factor U (primary barriers), workload W with its source, the
/// distance d to the point of interest, the material and the specified thickness, and that every adjacent area is named with its
/// own occupancy. It never calculates a thickness (the maths stays in <see cref="ShieldingManager"/>'s calculators); it only reads
/// what the designer entered. Typical goals (0.1 mGy/wk controlled, 0.02 mGy/wk uncontrolled, NCRP 147 §2.1 and Table 4.1)
/// are a Check when a value differs, never a failure. Pure.
/// </summary>
public static class ShieldingDesignReview
{
    /// <summary>NCRP 147 design goals P per week in mGy: controlled and uncontrolled areas.</summary>
    public static readonly double[] TypicalGoalsMilligray = [0.1, 0.02];

    /// <summary>The findings for <paramref name="design"/>, most serious first; empty when every input is there.</summary>
    public static IReadOnlyList<DesignReviewFinding> Check(ShieldingDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        var list = new List<DesignReviewFinding>();
        void Add(DesignReviewSeverity s, string subject, string text) => list.Add(new DesignReviewFinding(s, subject, text));

        var method = design.EffectiveCalculationMethod;
        var outside = method == ShieldingOptions.MethodOutside;

        if (outside)
        {
            if (string.IsNullOrWhiteSpace(design.OutsideDesigner) && string.IsNullOrWhiteSpace(design.OutsideCompany))
                Add(DesignReviewSeverity.Missing, "Design", "who made the outside design is not recorded");
            if (string.IsNullOrWhiteSpace(design.OutsideReportReference))
                Add(DesignReviewSeverity.Missing, "Design", "the outside report reference is not recorded");
        }
        else
        {
            WorkloadFindings(design, method, Add);
        }

        if (design.Barriers.Count == 0)
            Add(DesignReviewSeverity.Missing, "Design", "no barrier is listed, so no adjacent area has been considered");

        foreach (var b in design.Barriers)
            BarrierFindings(b, outside, Add);

        // The same adjacent area with different occupancy values: one of them is probably a slip.
        foreach (var group in design.Barriers
                     .Where(b => !string.IsNullOrWhiteSpace(b.AdjacentArea) && b.OccupancyFactor is not null)
                     .GroupBy(b => b.AdjacentArea!.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var values = group.Select(b => b.OccupancyFactor!.Value).Distinct().ToList();
            if (values.Count > 1)
                Add(DesignReviewSeverity.Check, group.Key, "the same area has different occupancy factors on different barriers (" +
                    string.Join(", ", values.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture))) + ")");
        }

        return list.OrderBy(f => f.Severity).ToList();
    }

    private static void WorkloadFindings(ShieldingDesign d, string method, Action<DesignReviewSeverity, string, string> add)
    {
        if (method == ShieldingOptions.MethodCt)
        {
            if (!(d.HeadProceduresPerWeek > 0) && !(d.BodyProceduresPerWeek > 0))
                add(DesignReviewSeverity.Missing, "Workload", "no head or body procedures per week (the workload source for CT)");
            if (d.HeadProceduresPerWeek > 0 && !(d.HeadDlp > 0)) add(DesignReviewSeverity.Missing, "Workload", "head procedures are given but not the head DLP");
            if (d.BodyProceduresPerWeek > 0 && !(d.BodyDlp > 0)) add(DesignReviewSeverity.Missing, "Workload", "body procedures are given but not the body DLP");
            if (d.CtKvp is null) add(DesignReviewSeverity.Missing, "Workload", "the CT tube voltage (kVp) is not set");
            return;
        }

        if (method == ShieldingOptions.MethodNuclearMedicine)
        {
            // The activities and nuclides come from the floorplan sources; the design record holds no workload to check here.
            if (string.IsNullOrWhiteSpace(d.FloorplanData))
                add(DesignReviewSeverity.Missing, "Workload", "no floorplan with source locations, so no administered activity or nuclide is recorded");
            return;
        }

        if (!(d.PatientsPerWeek > 0)) add(DesignReviewSeverity.Missing, "Workload", "patients per week is not set (workload W has no source)");
        if (!(d.WorkloadPerPatient > 0)) add(DesignReviewSeverity.Missing, "Workload", "workload per patient (mA·min) is not set");
        if (string.IsNullOrWhiteSpace(d.WorkloadDistribution)) add(DesignReviewSeverity.Missing, "Workload", "the workload distribution (kVp spectrum) is not chosen");
        // An NCRP 147 workload distribution carries its own kVp spectrum and output: a beam kVp or a measured output is only needed without one.
        if (d.BeamKvp is null && d.TubeOutput is null && !IsNcrpDistribution(d.WorkloadDistribution))
            add(DesignReviewSeverity.Missing, "Workload", "neither a beam kVp nor a measured tube output is given");
    }

    /// <summary>True when the workload distribution is one of NCRP 147's named distributions (not "Other" and not free text).</summary>
    private static bool IsNcrpDistribution(string? name) =>
        !string.IsNullOrWhiteSpace(name) && ShieldingOptions.WorkloadDistributions.Any(n => n != "Other" && string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private static void BarrierFindings(ShieldingBarrier b, bool outside, Action<DesignReviewSeverity, string, string> add)
    {
        var name = !string.IsNullOrWhiteSpace(b.Name) ? b.Name!.Trim()
            : !string.IsNullOrWhiteSpace(b.AdjacentArea) ? b.AdjacentArea!.Trim() : "Barrier";

        if (string.IsNullOrWhiteSpace(b.AdjacentArea)) add(DesignReviewSeverity.Missing, name, "the adjacent area is not named");
        if (string.IsNullOrWhiteSpace(b.Material)) add(DesignReviewSeverity.Missing, name, "no shielding material");
        if (string.IsNullOrWhiteSpace(b.Thickness) && string.IsNullOrWhiteSpace(b.SpecifiedThickness))
            add(DesignReviewSeverity.Missing, name, "no specified (existing or proposed) thickness");

        if (outside) return;

        if (b.OccupancyFactor is not { } t) add(DesignReviewSeverity.Missing, name, "occupancy factor T is not set");
        else if (t <= 0 || t > 1) add(DesignReviewSeverity.Check, name, $"occupancy factor T = {t.ToString("0.###", CultureInfo.InvariantCulture)} is outside 0 to 1");

        if (b.DesignGoal is not { } p) add(DesignReviewSeverity.Missing, name, "design goal P is not set");
        else if (p <= 0) add(DesignReviewSeverity.Check, name, "design goal P must be above 0");
        else if (!TypicalGoalsMilligray.Any(g => Math.Abs(g - p) < 1e-9))
            add(DesignReviewSeverity.Note, name, $"design goal P = {p.ToString("0.###", CultureInfo.InvariantCulture)} is not one of the usual NCRP 147 goals (0.1 controlled, 0.02 uncontrolled): say why");

        if (b.Distance is not { } d) add(DesignReviewSeverity.Missing, name, "distance to the point of interest is not set");
        else if (d <= 0) add(DesignReviewSeverity.Check, name, "distance must be above 0");

        if (string.Equals(b.BarrierType, "Primary", StringComparison.OrdinalIgnoreCase))
        {
            if (b.UseFactor is not { } u) add(DesignReviewSeverity.Missing, name, "use factor U is not set for this primary barrier");
            else if (u <= 0 || u > 1) add(DesignReviewSeverity.Check, name, $"use factor U = {u.ToString("0.###", CultureInfo.InvariantCulture)} is outside 0 to 1");
        }
        else if (string.IsNullOrWhiteSpace(b.BarrierType))
        {
            add(DesignReviewSeverity.Missing, name, "the barrier is neither primary nor secondary");
        }

        if (b.RequiredThickness is null) add(DesignReviewSeverity.Check, name, "no required thickness has been calculated yet");
        else if (b.NeedsMoreShielding) add(DesignReviewSeverity.Check, name, "the specified thickness is below the calculated requirement: " + b.AdditionalText);
    }

    /// <summary>
    /// The design's inputs as the plain text sent to Claude (B5.28): numbers and fixed vocabularies only. Nothing typed by a person goes
    /// out: an adjacent area becomes an occupancy category (<see cref="AreaCategory"/>, else "other area"), a material, design type or
    /// workload distribution must be one of the listed names (else "other"), a thickness is a parsed number and unit, and no name, note
    /// or person is read. The dialog shows this exact text before it is sent.
    /// </summary>
    public static string InputsText(ShieldingDesign d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>
        {
            "Method: " + Listed(d.EffectiveCalculationMethod, ShieldingOptions.CalculationMethods),
            "Design type: " + (string.IsNullOrWhiteSpace(d.DesignType) ? "not set" : Listed(d.DesignType, ShieldingOptions.DesignTypes))
        };
        void Value(string label, double? v) { if (v is { } x) lines.Add($"{label}: {x.ToString("0.##", inv)}"); }
        Value("Patients per week", d.PatientsPerWeek);
        Value("Workload per patient (mA·min)", d.WorkloadPerPatient);
        if (!string.IsNullOrWhiteSpace(d.WorkloadDistribution)) lines.Add("Workload distribution: " + Listed(d.WorkloadDistribution, ShieldingOptions.WorkloadDistributions));
        Value("Beam kVp", d.BeamKvp);
        Value("Tube output", d.TubeOutput);
        Value("Head CT procedures per week", d.HeadProceduresPerWeek);
        Value("Body CT procedures per week", d.BodyProceduresPerWeek);
        Value("Head DLP", d.HeadDlp);
        Value("Body DLP", d.BodyDlp);
        Value("CT kVp", d.CtKvp);
        lines.Add("Barriers:");
        foreach (var b in d.Barriers)
        {
            var type = b.BarrierType is { } bt && ShieldingOptions.BarrierTypes.Contains(bt, StringComparer.OrdinalIgnoreCase) ? bt : "type not set";
            var material = string.IsNullOrWhiteSpace(b.Material) ? "not set" : ShieldingMaterials.IsListed(b.Material) ? b.Material! : "other";
            lines.Add($"- {type}; adjacent area: {(string.IsNullOrWhiteSpace(b.AdjacentArea) ? "not named" : AreaCategory(b.AdjacentArea))}; material: {material}; " +
                      $"distance m: {b.Distance?.ToString("0.##", inv) ?? "not set"}; T: {b.OccupancyFactor?.ToString("0.###", inv) ?? "not set"}; " +
                      $"U: {b.UseFactor?.ToString("0.###", inv) ?? "n/a"}; P mGy/wk: {b.DesignGoal?.ToString("0.###", inv) ?? "not set"}; " +
                      $"specified: {ThicknessText(b.Thickness)}; required: {RequiredText(b)}");
        }

        return string.Join("\n", lines);
    }

    private static string Listed(string? value, IEnumerable<string> known) =>
        value is not null && known.FirstOrDefault(k => string.Equals(k, value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } k ? k : "other";

    /// <summary>The fixed occupancy vocabulary of <see cref="AreaCategory"/>, in the order the words are tried.</summary>
    private static readonly (string Pattern, string Category)[] AreaWords =
    [
        (@"\boffice", "office"), (@"\bcorridor|\bhallway|\bhall\b", "corridor"), (@"\btoilet|\brestroom|\bbathroom|\blavator|\bwc\b", "toilet"),
        (@"\bwaiting", "waiting room"), (@"\bcontrol", "control room"), (@"\bstair", "stairwell"),
        (@"\boutdoor|\boutside|\bexterior|\bgarden|\byard\b", "outdoors"), (@"\bparking|\bcar park", "parking"),
        (@"\bstorage|\bstore\b|\bstoreroom|\bcloset|\bsupply", "storage"), (@"\bexam|\btreatment|\bconsult", "exam room"),
        (@"\bx-?ray|\bradiograph|\bimaging|\bscanner", "x-ray room")
    ];

    /// <summary>
    /// The occupancy category of an adjacent-area name (office, corridor, toilet, waiting room, control room, stairwell, outdoors,
    /// parking, storage, exam room, x-ray room), else "other area". The words are matched, never passed on, so a name in the text
    /// ("Dr Patel's office") never leaves the computer.
    /// </summary>
    public static string AreaCategory(string? area)
    {
        if (string.IsNullOrWhiteSpace(area)) return "other area";
        var text = area.ToLowerInvariant();
        foreach (var (pattern, category) in AreaWords)
            if (System.Text.RegularExpressions.Regex.IsMatch(text, pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant)) return category;
        return "other area";
    }

    /// <summary>A thickness as a number and unit only ("1.5 mm", "0.8 mm Pb"); "not set" or "not readable" otherwise.</summary>
    private static string ThicknessText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "not set";
        return ThicknessParser.TryParse(text, out var mm, out var lead)
            ? mm.ToString("0.##", CultureInfo.InvariantCulture) + " mm" + (lead ? " Pb" : "")
            : "not readable";
    }

    private static string RequiredText(ShieldingBarrier b)
    {
        if (b.RequiredThickness is not { } req) return "not calculated";
        var inv = CultureInfo.InvariantCulture;
        return req <= 0 ? "none needed" : req.ToString("0.##", inv) + " mm" + (b.RequiredLeadEquivalent is { } pb && !ShieldingMaterials.IsLead(b.Material) ? $" ({pb.ToString("0.##", inv)} mm Pb)" : "");
    }
}
