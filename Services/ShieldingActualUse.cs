using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services;

/// <summary>
/// A design's assumed workload against the unit's actual use (glossary: Actual use, SHD.05). <see cref="Actual"/> is the unit's imported
/// dose monitoring studies per week over the last <see cref="ShieldingDoseMonitoringWorkload.WindowWeeks"/> weeks before its newest
/// study: each study counts as one CT procedure (CT designs, head and body together) or one patient (radiographic designs).
/// </summary>
public sealed record ActualUseCheck(double Designed, double Actual, int Studies, DateTime From, DateTime To, double Weeks, string PerWeek)
{
    /// <summary>How much more the unit is used than designed, percent (negative when less).</summary>
    public double ChangePercent => Designed > 0 ? (Actual / Designed - 1) * 100 : 0;

    /// <summary>The actual use is more than <see cref="ShieldingActualUse.Margin"/> above the design's assumption.</summary>
    public bool Exceeds => Designed > 0 && Actual > Designed * (1 + ShieldingActualUse.Margin);

    private static string N(double v) => v.ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>"Designed for 80 patients/wk. Last 26 weeks: 126 patients/wk (+58 %), from 3,276 dose monitoring studies (…)."</summary>
    public string Text =>
        $"Designed for {N(Designed)} {PerWeek}. Last {N(Weeks)} weeks: {N(Actual)} {PerWeek} " +
        $"({(ChangePercent >= 0 ? "+" : "")}{ChangePercent.ToString("0", CultureInfo.CurrentCulture)} %), from " +
        $"{Studies.ToString("N0", CultureInfo.CurrentCulture)} dose monitoring studies, {From.ToString("d", CultureInfo.CurrentCulture)} to " +
        $"{To.ToString("d", CultureInfo.CurrentCulture)}.";
}

/// <summary>
/// Design assumptions versus actual use (SHD.05): warns when an approved design's unit is used more than the design assumed, so the
/// shielding is re-checked when patient volume grows. Reads only; nothing stored. Pure.
/// </summary>
public static class ShieldingActualUse
{
    /// <summary>The share above the assumed workload that triggers the warning (10 %).</summary>
    public const double Margin = 0.10;

    /// <summary>
    /// The comparison for <paramref name="design"/> from its unit's <paramref name="studies"/>; null when the design assumed no
    /// workload (nuclear medicine and outside designs, or none entered) or the unit has no dose monitoring studies.
    /// </summary>
    public static ActualUseCheck? Check(ShieldingDesign design, IEnumerable<DoseMonitoringStudy> studies)
    {
        if (design.IsNm || design.IsOutside) return null;
        var list = studies.Where(s => s.StudyDate is not null).ToList();
        if (design.IsCt)
        {
            var designed = (design.HeadProceduresPerWeek ?? 0) + (design.BodyProceduresPerWeek ?? 0);
            if (designed <= 0 || ShieldingDoseMonitoringWorkload.From(list) is not { } ct) return null;
            return new ActualUseCheck(designed, Math.Round(ct.HeadPerWeek + ct.BodyPerWeek, 1), ct.Studies, ct.From, ct.To, ct.Weeks,
                "procedures/wk");
        }

        if (design.PatientsPerWeek is not > 0 || list.Count == 0) return null;
        var newest = list.Max(s => s.StudyDate!.Value).Date;
        var window = list.Where(s => s.StudyDate!.Value.Date > newest.AddDays(-7 * ShieldingDoseMonitoringWorkload.WindowWeeks)).ToList();
        var from = window.Min(s => s.StudyDate!.Value).Date;
        var weeks = Math.Max(1, ((newest - from).TotalDays + 1) / 7.0);
        return new ActualUseCheck(design.PatientsPerWeek.Value, Math.Round(window.Count / weeks, 1), window.Count, from, newest,
            Math.Round(weeks, 1), "patients/wk");
    }

    /// <summary>The warning for an Approved design whose unit is used more than designed; null otherwise.</summary>
    public static string? Notice(ShieldingDesign design, IEnumerable<DoseMonitoringStudy> studies) =>
        design.Status == "Approved" && Check(design, studies) is { Exceeds: true } c
            ? "Used more than designed: " + c.Text + " Re-check the shielding with a new revision."
            : null;
}
