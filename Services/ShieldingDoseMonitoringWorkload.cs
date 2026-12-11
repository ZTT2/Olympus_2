using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services;

/// <summary>A CT workload measured from dose monitoring studies (SHD.04): procedures per week and mean DLP, head and body.</summary>
public sealed record MeasuredCtWorkload(
    int Studies, DateTime From, DateTime To, double Weeks,
    double HeadPerWeek, double BodyPerWeek, double? HeadDlp, double? BodyDlp)
{
    /// <summary>"Based on 412 studies, 6/1/2026 to 11/30/2026 (26 weeks)."</summary>
    public string BasisText =>
        $"Based on {Studies.Plural("study", "studies")}, {From.ToString("d", CultureInfo.CurrentCulture)} to " +
        $"{To.ToString("d", CultureInfo.CurrentCulture)} ({Weeks.ToString("0.#", CultureInfo.CurrentCulture)} weeks).";
}

/// <summary>
/// The CT workload of a unit from its imported dose monitoring studies (SHD.04). A study is head when its protocol or region names
/// the head (the DRL rule of <see cref="DoseReferenceLevels.For"/>), else body. Per week = count ÷ weeks between the first and last
/// study (at least one week). Reads only; pure.
/// </summary>
public static class ShieldingDoseMonitoringWorkload
{
    /// <summary>The studies looked at: the last 26 weeks before the newest study.</summary>
    public const int WindowWeeks = 26;

    public static MeasuredCtWorkload? From(IEnumerable<DoseMonitoringStudy> studies)
    {
        var ct = studies.Where(s => s.Kind == DoseMonitoringStats.KindCt && s.StudyDate is not null).ToList();
        if (ct.Count == 0) return null;
        var newest = ct.Max(s => s.StudyDate!.Value).Date;
        var start = newest.AddDays(-7 * WindowWeeks);
        ct = ct.Where(s => s.StudyDate!.Value.Date > start).ToList();
        var from = ct.Min(s => s.StudyDate!.Value).Date;
        var weeks = Math.Max(1, ((newest - from).TotalDays + 1) / 7.0);
        var head = ct.Where(IsHead).ToList();
        var body = ct.Where(s => !IsHead(s)).ToList();
        static double? Mean(List<DoseMonitoringStudy> list)
        {
            var dlp = list.Select(s => s.DlpMgyCm).OfType<double>().ToList();
            return dlp.Count == 0 ? null : Math.Round(dlp.Average());
        }

        return new MeasuredCtWorkload(ct.Count, from, newest, Math.Round(weeks, 1),
            Math.Round(head.Count / weeks, 1), Math.Round(body.Count / weeks, 1), Mean(head), Mean(body));
    }

    private static bool IsHead(DoseMonitoringStudy s) => DoseReferenceLevels.For(s.Protocol, s.TargetRegion) == DoseReferenceLevels.Head;
}
