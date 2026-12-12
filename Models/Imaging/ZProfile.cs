using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Imaging;

/// <summary>The ROI's mean and SD on one slice of the series (DCM.06).</summary>
public sealed record ZProfilePoint(int Slice, double Mean, double StandardDeviation, bool IsOutlier);

/// <summary>
/// The z-profile of an ROI (DCM.06): its mean and SD on every slice of the series, the spread of the means, and the slices whose
/// mean is an outlier (more than <see cref="OutlierK"/> robust SDs from the median, and at least <see cref="MinOutlierStep"/>
/// units away). Shows z-uniformity, cone-beam drift and slice-to-slice noise on a water or uniform phantom.
/// </summary>
public sealed record ZProfile(string RoiName, string Units, IReadOnlyList<ZProfilePoint> Points)
{
    public const double OutlierK = 3;

    /// <summary>A mean this close to the median is never an outlier (image units), so a near-perfect phantom flags nothing.</summary>
    public const double MinOutlierStep = 1;

    public IReadOnlyList<double> Means => Points.Select(p => p.Mean).ToList();
    public IReadOnlyList<double> Sds => Points.Select(p => p.StandardDeviation).ToList();
    public IReadOnlyList<ZProfilePoint> Outliers => Points.Where(p => p.IsOutlier).ToList();

    /// <summary>"Mean 0.4 to 3.1 HU (range 2.7) · SD 5.9 to 6.6 · 1 outlier: image 44".</summary>
    public string Summary(CultureInfo culture)
    {
        if (Points.Count == 0) return "No slice could be measured.";
        var u = Units.Length > 0 ? " " + Units : string.Empty;
        string F(double v) => v.ToString("0.0", culture);
        var text = $"{Points.Count} images · mean {F(Means.Min())} to {F(Means.Max())}{u} (range {F(Means.Max() - Means.Min())})" +
                   $" · SD {F(Sds.Min())} to {F(Sds.Max())}";
        var outliers = Outliers;
        return outliers.Count == 0
            ? text + " · no outliers"
            : text + $" · {outliers.Count.Plural("outlier")}: image {string.Join(", ", outliers.Select(o => o.Slice + 1))}";
    }

    /// <summary>Tab-separated, with a header: image, mean, SD, outlier; pastes into a spreadsheet.</summary>
    public string PasteText(CultureInfo culture)
    {
        var sb = new StringBuilder($"Image\tMean\tSD\tOutlier{Environment.NewLine}");
        foreach (var p in Points)
            sb.Append(p.Slice + 1).Append('\t').Append(p.Mean.ToString("0.00", culture)).Append('\t')
              .Append(p.StandardDeviation.ToString("0.00", culture)).Append('\t').Append(p.IsOutlier ? "yes" : "").Append(Environment.NewLine);
        return sb.ToString();
    }

    /// <summary>Builds the profile from per-slice statistics (slices that could not be measured are left out).</summary>
    public static ZProfile From(string roiName, string units, IEnumerable<(int Slice, RoiStats Stats)> slices)
    {
        var list = slices.OrderBy(s => s.Slice).ToList();
        var means = list.Select(s => s.Stats.Mean).ToArray();
        var median = Median(means);
        var mad = Median(means.Select(m => Math.Abs(m - median)).ToArray()) * 1.4826;   // a robust SD
        var points = list.Select(s =>
        {
            var off = Math.Abs(s.Stats.Mean - median);
            return new ZProfilePoint(s.Slice, s.Stats.Mean, s.Stats.StandardDeviation, off >= MinOutlierStep && off > OutlierK * mad);
        }).ToList();
        return new ZProfile(roiName, units, points);
    }

    private static double Median(double[] values)
    {
        if (values.Length == 0) return 0;
        var s = values.OrderBy(v => v).ToArray();
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
    }
}
