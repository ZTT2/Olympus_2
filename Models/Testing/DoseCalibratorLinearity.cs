using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>One timed reading of a decaying source: hours since the first reading, the reading, and the background to take off.</summary>
public sealed record LinearityReading(double ElapsedHours, double Reading, double Background = 0);

/// <summary>One point of the decay worksheet: its net reading, the activity expected from the reference reading, and the deviation.</summary>
public sealed record LinearityPoint(int Number, double ElapsedHours, double Net, double Expected, double DeviationPercent, bool Within);

/// <summary>The worksheet's result: every point, the reference used, the largest deviation, the limit, and notes.</summary>
public sealed record LinearityResult(IReadOnlyList<LinearityPoint> Points, int ReferenceNumber, double HalfLifeHours, double TolerancePercent, IReadOnlyList<string> Notes)
{
    /// <summary>The largest absolute deviation of a point from the decay line, %.</summary>
    public double MaxDeviationPercent => Points.Count == 0 ? 0 : Points.Max(p => Math.Abs(p.DeviationPercent));

    /// <summary>True when every point is within the limit.</summary>
    public bool Pass => Points.All(p => p.Within);
}

/// <summary>
/// The dose calibrator linearity worksheet by decay (glossary: Linearity by decay): a source of a short-lived nuclide (Tc-99m) read at
/// intervals over days, each net reading (reading less background) compared with the activity the decay law predicts from a reference
/// reading taken in the middle of the range: expected = reference × 2^(−(t − t_ref) ÷ T½), deviation = (net − expected) ÷ expected, judged
/// against ±10 % (the usual limit of the regulatory and AAPM dose calibrator guidance; editable). Tc-99m from a Mo-99 generator needs the
/// Mo-99 breakthrough measured separately: Mo-99 decays far slower and lifts the late readings of an eluate that has not been checked.
/// </summary>
public static class DoseCalibratorLinearity
{
    /// <summary>The Tc-99m half-life, hours (6.0067), the default; editable per nuclide.</summary>
    public const double Tc99mHalfLifeHours = 6.0067;

    /// <summary>The default limit, % either side of the decay line.</summary>
    public const double DefaultTolerancePercent = 10;

    /// <summary>The Mo-99 note shown with a Tc-99m worksheet.</summary>
    public const string Mo99Note = "Tc-99m from a generator: measure the Mo-99 breakthrough of the eluate separately; Mo-99 (66 h) decays slower and makes the late readings read high.";

    /// <summary>The half-life to start from for a nuclide: 6.0067 h for Tc-99m, else the radionuclide table's; null when unknown.</summary>
    public static double? DefaultHalfLifeHours(string? nuclide) =>
        string.Equals(nuclide?.Trim(), "Tc-99m", StringComparison.OrdinalIgnoreCase) ? Tc99mHalfLifeHours
        : Services.RadionuclideDataService.Get(nuclide)?.HalfLifeHours;

    /// <summary>
    /// Evaluates the readings. <paramref name="referenceNumber"/> is the 1-based reading taken as the reference; null takes the mid-range one
    /// (the reading whose net is nearest the median net). Readings with no positive net are left out with a note.
    /// </summary>
    public static LinearityResult Evaluate(IReadOnlyList<LinearityReading> readings, double halfLifeHours, double tolerancePercent = DefaultTolerancePercent,
        int? referenceNumber = null, bool tc99m = false)
    {
        ArgumentNullException.ThrowIfNull(readings);
        if (!(halfLifeHours > 0)) throw new ArgumentOutOfRangeException(nameof(halfLifeHours), "The half-life must be greater than zero.");
        var notes = new List<string>();
        var usable = new List<(int Number, LinearityReading Reading, double Net)>();
        for (int i = 0; i < readings.Count; i++)
        {
            double net = readings[i].Reading - readings[i].Background;
            if (net > 0) usable.Add((i + 1, readings[i], net));
            else notes.Add($"Reading {i + 1} has no net signal above its background and is left out.");
        }
        if (tc99m) notes.Add(Mo99Note);
        if (usable.Count < 3) return new LinearityResult([], 0, halfLifeHours, tolerancePercent, [.. notes, "At least three readings above the background are needed."]);
        var sortedNet = usable.Select(u => u.Net).Order().ToList();
        double median = sortedNet.Count % 2 == 1 ? sortedNet[sortedNet.Count / 2] : (sortedNet[sortedNet.Count / 2 - 1] + sortedNet[sortedNet.Count / 2]) / 2;
        var reference = referenceNumber is { } n && usable.FirstOrDefault(u => u.Number == n) is { Number: > 0 } chosen ? chosen : usable.MinBy(u => Math.Abs(u.Net - median));
        if (referenceNumber is { } asked && reference.Number != asked) notes.Add($"Reading {asked} cannot be the reference; reading {reference.Number} is used.");
        var points = usable.Select(u =>
        {
            double expected = reference.Net * Math.Pow(2, -(u.Reading.ElapsedHours - reference.Reading.ElapsedHours) / halfLifeHours);
            double deviation = (u.Net - expected) / expected * 100;
            return new LinearityPoint(u.Number, u.Reading.ElapsedHours, u.Net, expected, deviation, Math.Abs(deviation) <= tolerancePercent);
        }).ToList();
        return new LinearityResult(points, reference.Number, halfLifeHours, tolerancePercent, notes);
    }
}
