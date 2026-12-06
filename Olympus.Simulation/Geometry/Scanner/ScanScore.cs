using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>
/// What a scan is scored on (D270), as the console had it when the scan started: the centring error and whether the patient position on
/// the console matches the patient; the anatomy the study needs and the planned range, both as distances from the vertex (mm); the
/// phase the study wants and the phase the timing gave; and whether the plan's DLP reached a CT notification level.
/// </summary>
public sealed record ScanScoreInput(
    double CentringErrorMm,
    bool PositionMismatch,
    double TargetHeadMm,
    double TargetFootMm,
    double RangeHeadMm,
    double RangeFootMm,
    ContrastPhase WantedPhase,
    ContrastPhase ScannedPhase,
    bool ContrastGiven,
    bool AboveDoseLevel)
{
    /// <summary>The topogram's head and foot ends as distances from the vertex, mm (D277; null: not scored).</summary>
    public double? TopogramHeadMm { get; init; }
    public double? TopogramFootMm { get; init; }

    /// <summary>Where the head ends (the chin), from the vertex, mm: a body study's topogram should not go above it (D277).</summary>
    public double? HeadEndMm { get; init; }
}

/// <summary>One scored part of a scan: its name, the points it got of its maximum, and why.</summary>
public sealed record ScanScorePart(string Name, int Points, int Max, string Why);

/// <summary>A scan's score (D270): four parts of 25 points.</summary>
public sealed record ScanScore(IReadOnlyList<ScanScorePart> Parts)
{
    public int Total => Parts.Sum(p => p.Points);
    public int Max => Parts.Sum(p => p.Max);

    /// <summary>One line: the total and each part ("82/100 · Positioning 25/25 · Range 17/25 · …").</summary>
    public string Summary => $"{Total}/{Max} · " + string.Join(" · ", Parts.Select(p => $"{p.Name} {p.Points}/{p.Max}"));
}

/// <summary>
/// Scores a scan the way a CT technologist's practical is marked (D270): positioning (centring in the isocentre, the right patient position),
/// the range (the study's anatomy covered, little beyond it), the contrast timing (the phase the study wants) and the dose (below the
/// practice's notification level). Pure; each part 0-25.
/// </summary>
public static class ScanScoring
{
    public const int PartMax = 25;

    /// <summary>A centring error at or under this is full marks; each mm more costs <see cref="PointsPerCentringMm"/>.</summary>
    public const double FreeCentringMm = 10, PointsPerCentringMm = 0.5;

    /// <summary>Range beyond the anatomy, each end, that costs nothing (the overscan already adds some), mm; each 10 mm more costs a point.</summary>
    public const double FreeMarginMm = 30;

    public static ScanScore Score(ScanScoreInput s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new ScanScore([Positioning(s), Range(s), Timing(s), Dose(s)]);
    }

    private static ScanScorePart Positioning(ScanScoreInput s)
    {
        const string name = "Positioning";
        if (s.PositionMismatch)
            return new(name, 0, PartMax, "The patient position on the console did not match the patient: the images are labelled the wrong way round.");
        double err = Math.Abs(s.CentringErrorMm);
        int points = (int)Math.Round(Math.Clamp(PartMax - Math.Max(0, err - FreeCentringMm) * PointsPerCentringMm, 0, PartMax), MidpointRounding.AwayFromZero);
        string why = err <= FreeCentringMm
            ? $"Centred within {err:0} mm of the isocentre."
            : $"Off the isocentre by {err:0} mm: a CT's bow-tie filter and dose modulation assume a centred patient (noise and dose go up).";
        return new(name, points, PartMax, why);
    }

    private static ScanScorePart Range(ScanScoreInput s)
    {
        const string name = "Range";
        double tLo = Math.Min(s.TargetHeadMm, s.TargetFootMm), tHi = Math.Max(s.TargetHeadMm, s.TargetFootMm);
        double rLo = Math.Min(s.RangeHeadMm, s.RangeFootMm), rHi = Math.Max(s.RangeHeadMm, s.RangeFootMm);
        double target = Math.Max(1, tHi - tLo);
        double covered = Math.Max(0, Math.Min(tHi, rHi) - Math.Max(tLo, rLo)) / target;
        double over = Math.Max(0, tLo - FreeMarginMm - rLo) + Math.Max(0, rHi - (tHi + FreeMarginMm));
        int points = (int)Math.Round(Math.Clamp(PartMax * covered - Math.Floor(over / 10), 0, PartMax), MidpointRounding.AwayFromZero);
        var why = new List<string>();
        if (covered < 0.999) why.Add($"{(1 - covered) * 100:0} % of the anatomy the study needs was not scanned.");
        if (over > 0) why.Add($"{over:0} mm scanned beyond the anatomy and its margin: extra dose for nothing.");
        if (why.Count == 0) why.Add("Covered the study's anatomy with a tight margin.");
        return new(name, points, PartMax, string.Join(" ", why));
    }

    private static ScanScorePart Timing(ScanScoreInput s)
    {
        const string name = "Contrast";
        bool wanted = s.WantedPhase != ContrastPhase.NonContrast;
        if (!wanted)
            return s.ContrastGiven
                ? new(name, 15, PartMax, "Contrast given for a study that is done without it.")
                : new(name, PartMax, PartMax, "No contrast, as the study asks.");
        if (!s.ContrastGiven) return new(name, 0, PartMax, "The study needs contrast and none was given.");
        if (s.ScannedPhase == ContrastPhase.NonContrast) return new(name, 0, PartMax, "The scan ran before the contrast arrived.");
        return s.ScannedPhase == s.WantedPhase
            ? new(name, PartMax, PartMax, "Scanned in the phase the study wants.")
            : new(name, 10, PartMax, "Contrast given, but the timing missed the phase the study wants.");
    }

    /// <summary>The safety-check part of a scan with a planted error (D271): full marks when the trainee caught it, none when not.</summary>
    public static ScanScorePart Safety(bool caught, string why) => new("Safety check", caught ? PartMax : 0, PartMax, why);

    /// <summary>Topogram beyond the study's anatomy, each end, that costs nothing, mm; each 20 mm more costs a point (D277).</summary>
    public const double TopogramFreeMarginMm = 50;

    /// <summary>What a body study's topogram over the head costs (D277): the eye lenses and the thyroid got dose for nothing.</summary>
    public const int TopogramOverHeadPoints = 5;

    private static ScanScorePart Dose(ScanScoreInput s)
    {
        int points = s.AboveDoseLevel ? 10 : PartMax;
        var why = new List<string>
        {
            s.AboveDoseLevel ? "The planned DLP reached the practice's CT notification level." : "The planned DLP stayed under the practice's CT notification level.",
        };
        if (s.TopogramHeadMm is { } th && s.TopogramFootMm is { } tf)
        {
            double tLo = Math.Min(s.TargetHeadMm, s.TargetFootMm), tHi = Math.Max(s.TargetHeadMm, s.TargetFootMm);
            double over = Math.Max(0, tLo - TopogramFreeMarginMm - Math.Min(th, tf)) + Math.Max(0, Math.Max(th, tf) - (tHi + TopogramFreeMarginMm));
            int lost = (int)Math.Floor(over / 20);
            if (lost > 0)
            {
                points -= lost;
                why.Add($"The topogram ran {over:0} mm beyond the anatomy and its margin: set its start and length to the range you expect to scan (ALARA).");
            }
            if (s.HeadEndMm is { } chin && tLo > chin && Math.Min(th, tf) < chin - 20)
            {
                points -= TopogramOverHeadPoints;
                why.Add("The topogram covered the head on a body study: the eye lenses got dose for nothing.");
            }
        }
        return new("Dose", Math.Clamp(points, 0, PartMax), PartMax, string.Join(" ", why));
    }
}
