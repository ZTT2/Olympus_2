using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Charts;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One size bin of a protocol's dose-against-size curve: its range (cm), number of studies and median CTDIvol (mGy).</summary>
public sealed record DoseSizeBin(double FromCm, double ToCm, int Count, double CtdivolMedian)
{
    public double CentreCm => (FromCm + ToCm) / 2;
}

/// <summary>How many of a scanner's CT studies carry a patient size, by where it came from (B4.03: older dose reports carry none).</summary>
public sealed record DoseSizeCoverage(int UnitId, int Studies, int WithSize, IReadOnlyDictionary<string, int> BySource)
{
    public double Percent => Studies == 0 ? 0 : 100.0 * WithSize / Studies;

    /// <summary>"64 % of 220 studies have a size (WED 120, From SSDE 21)".</summary>
    public string Text => Studies == 0 ? "No CT studies"
        : $"{Percent.ToString("0", CultureInfo.CurrentCulture)} % of {Studies.Plural("study", "studies")} have a size"
          + (BySource.Count > 0 ? " (" + string.Join(", ", BySource.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")) + ")" : string.Empty);
}

/// <summary>
/// The unit's CT AEC curve from its newest tapered-phantom analysis (B4.02) to lay over the patients' curve: the fit y = exp(LnA + b·D)
/// (D in cm) over the phantom's sizes. <see cref="IsCtdivol"/>: the fit is of the images' CTDIvol (mGy, drawn as it is); otherwise of
/// the tube current, drawn as a shape scaled to the patients' median.
/// </summary>
public sealed record AecOverlay(double LnA, double BPerCm, bool IsCtdivol, double MinCm, double MaxCm, DateTime Date)
{
    public double At(double cm) => Math.Exp(LnA + BPerCm * cm);
}

/// <summary>
/// The dose-against-size curve of a protocol (B4.03, pure): each CT study's CTDIvol against the patient size its dose report gives
/// (<see cref="PatientSize"/>), binned with the median per bin, the protocol's DRL and the unit's phantom AEC curve laid over it. A
/// study without a size is left out and counted in the coverage.
/// </summary>
public static class DoseSizeCurves
{
    /// <summary>The bin width, cm.</summary>
    public const double BinCm = 2;

    /// <summary>A bin is drawn with at least this many studies.</summary>
    public const int MinBinCount = 3;

    /// <summary>The studies of <paramref name="protocol"/> (names compared as the table groups them) with a size and a CTDIvol, as (size cm, CTDIvol).</summary>
    public static IReadOnlyList<(double SizeCm, double Ctdivol)> Points(IEnumerable<DoseMonitoringStudy> studies, string protocol)
    {
        ArgumentNullException.ThrowIfNull(studies);
        var key = protocol.Norm();
        return studies.Where(s => s.Kind == DoseMonitoringStats.KindCt && (s.Protocol ?? string.Empty).Norm() == key
                                  && s.PatientSizeMm is > 0 && s.CtdivolMgy is > 0)
            .Select(s => (s.PatientSizeMm!.Value / 10, s.CtdivolMgy!.Value)).ToList();
    }

    /// <summary>The points in <see cref="BinCm"/> bins (from a multiple of the width), with at least <see cref="MinBinCount"/> studies each.</summary>
    public static IReadOnlyList<DoseSizeBin> Bins(IReadOnlyList<(double SizeCm, double Ctdivol)> points, double binCm = BinCm)
    {
        ArgumentNullException.ThrowIfNull(points);
        return points.GroupBy(p => Math.Floor(p.SizeCm / binCm))
            .Where(g => g.Count() >= MinBinCount)
            .OrderBy(g => g.Key)
            .Select(g => new DoseSizeBin(g.Key * binCm, (g.Key + 1) * binCm, g.Count(),
                DoseMonitoringStats.Percentile(g.Select(p => p.Ctdivol).ToList(), 50)!.Value))
            .ToList();
    }

    /// <summary>Each unit's CT studies with and without a size, by source.</summary>
    public static IReadOnlyList<DoseSizeCoverage> Coverage(IEnumerable<DoseMonitoringStudy> studies)
    {
        ArgumentNullException.ThrowIfNull(studies);
        return studies.Where(s => s.Kind == DoseMonitoringStats.KindCt).GroupBy(s => s.UnitId).OrderBy(g => g.Key)
            .Select(g => new DoseSizeCoverage(g.Key, g.Count(), g.Count(s => s.PatientSizeMm is > 0),
                g.Where(s => s.PatientSizeMm is > 0).GroupBy(s => s.PatientSizeSource ?? "Unknown").ToDictionary(x => x.Key, x => x.Count())))
            .ToList();
    }

    /// <summary>
    /// The chart of <paramref name="protocol"/>: the studies as dots, the bin medians as a line, the DRL as the reference and the AEC
    /// overlay as a dashed line over the phantom's sizes (a tube-current fit scaled so it meets the bin median nearest its middle).
    /// Null when no study of the protocol has a size.
    /// </summary>
    public static XyChart? Chart(IEnumerable<DoseMonitoringStudy> studies, string protocol, DoseReferenceLevel? drl, AecOverlay? aec)
    {
        var points = Points(studies, protocol);
        if (points.Count == 0) return null;
        var bins = Bins(points);
        var series = new List<XySeries> { new("Studies", points.Select(p => (p.SizeCm, p.Ctdivol)).ToList(), XyStyle.Dots) };
        if (bins.Count >= 2) series.Add(new XySeries("Median per 2 cm", bins.Select(b => (b.CentreCm, b.CtdivolMedian)).ToList(), XyStyle.Line));
        var notes = new List<string> { "CTDIvol against the patient size in each dose report (WED, else effective diameter, else the size its SSDE implies)." };
        if (aec is not null)
        {
            double scale = 1;
            if (!aec.IsCtdivol)
            {
                double mid = (aec.MinCm + aec.MaxCm) / 2;
                var anchor = bins.Count > 0 ? bins.MinBy(b => Math.Abs(b.CentreCm - mid))! : null;
                double target = anchor?.CtdivolMedian ?? DoseMonitoringStats.Percentile(points.Select(p => p.Ctdivol).ToList(), 50)!.Value;
                double at = anchor?.CentreCm ?? DoseMonitoringStats.Percentile(points.Select(p => p.SizeCm).ToList(), 50)!.Value;
                scale = target / aec.At(at);
            }
            var line = Enumerable.Range(0, 21).Select(i => aec.MinCm + i * (aec.MaxCm - aec.MinCm) / 20).Select(d => (d, aec.At(d) * scale)).ToList();
            series.Add(new XySeries(aec.IsCtdivol ? "Phantom AEC curve" : "Phantom AEC shape", line, XyStyle.DashedLine));
            notes.Add(aec.IsCtdivol
                ? $"Dashed: the tapered-phantom CTDIvol curve of {aec.Date:yyyy-MM-dd}."
                : $"Dashed: the shape of the tapered-phantom tube-current curve of {aec.Date:yyyy-MM-dd}, scaled to the patients' median (the images had no CTDIvol).");
        }
        return new XyChart($"{protocol}: CTDIvol against patient size", "Patient size (cm)", "CTDIvol (mGy)", series,
            drl?.CtdivolMgy, drl is { } d ? $"DRL {DoseWorksheet.F(d.CtdivolMgy)}" : string.Empty, string.Join(" ", notes));
    }

    /// <summary>
    /// The overlay from a kept AEC analysis's readings (<see cref="Olympus.PhantomQa.Ct.AecCurveAnalyzer"/>): its CTDIvol fit when the
    /// images had CTDIvol, else its tube-current fit; the phantom's sizes from its points. Null when the readings hold no fit.
    /// </summary>
    public static AecOverlay? OverlayFrom(IReadOnlyDictionary<string, double> readings, DateTime date)
    {
        ArgumentNullException.ThrowIfNull(readings);
        if (!readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.CountReading, out var n) || n < 2) return null;
        var sizes = Enumerable.Range(0, (int)n).Select(i => readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.WedReading(i), out var w) ? w / 10 : double.NaN)
            .Where(double.IsFinite).ToList();
        if (sizes.Count < 2) return null;
        if (readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.CtdivolFitLnAReading, out var ca) && readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.CtdivolFitBReading, out var cb))
            return new AecOverlay(ca, cb, true, sizes.Min(), sizes.Max(), date);
        if (readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.FitLnAReading, out var a) && readings.TryGetValue(Olympus.PhantomQa.Ct.AecCurveAnalyzer.FitBReading, out var b))
            return new AecOverlay(a, b, false, sizes.Min(), sizes.Max(), date);
        return null;
    }
}
