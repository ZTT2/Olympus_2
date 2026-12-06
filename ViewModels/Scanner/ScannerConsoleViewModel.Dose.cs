using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels.Scanner;

// The dose panel (D263): SSDE for the patient's size, and the planned DLP against the practice's CT dose notification levels (D240, D242).
public sealed partial class ScannerConsoleViewModel
{
    /// <summary>The practice's CT notification levels (DLP, mGy·cm, lowest first), read when a plan is shown; null or empty: none set.</summary>
    public Func<IReadOnlyList<double>>? CtNotificationLevels { get; set; }

    [ObservableProperty] private string _ssdeText = string.Empty;
    [ObservableProperty] private string _effectiveDiameterText = string.Empty;
    [ObservableProperty] private string _doseLevelText = string.Empty;
    [ObservableProperty] private bool _isAboveDoseLevel;

    /// <summary>
    /// The AAPM Report 204 (2011) size conversion factor for the 32 cm CTDI phantom at effective diameter <paramref name="diameterCm"/>:
    /// f = 3.704369 · e^(−0.03671937 · D), the report's fit to its combined data (table 1B).
    /// </summary>
    public static double SsdeFactor32(double diameterCm) => 3.704369 * Math.Exp(-0.03671937 * diameterCm);

    /// <summary>The patient's effective diameter at the middle of the range, cm: √(AP × lateral) of the body outline (AAPM 204).</summary>
    public double EffectiveDiameterCm
    {
        get
        {
            var (w, t) = Profile.At((RangeHeadMm + RangeFootMm) / 2);
            return Math.Sqrt(2 * w * 2 * t) / 10;
        }
    }

    private void RefreshDose()
    {
        var c = CultureInfo.CurrentCulture;
        var p = Plan;
        var d = EffectiveDiameterCm;
        EffectiveDiameterText = d > 0 ? d.ToString("0.0", c) + " cm" : string.Empty;
        SsdeText = Technique.HeadPhantom ? "Body scans only (AAPM 204)" : d > 0 ? (p.CtdiVolMGy * SsdeFactor32(d)).ToString("0.0", c) + " mGy" : string.Empty;
        if (!HasTopogram) { DoseLevelText = string.Empty; IsAboveDoseLevel = false; return; }
        var levels = CtNotificationLevels?.Invoke() ?? Array.Empty<double>();
        if (levels.Count == 0)
        {
            DoseLevelText = "No CT notification level set (Administration › Practice).";
            IsAboveDoseLevel = false;
            return;
        }
        var examDlp = ExamDlpMGyCm;
        var reached = levels.Where(l => examDlp >= l).DefaultIfEmpty(double.NaN).Max();
        IsAboveDoseLevel = !double.IsNaN(reached);
        DoseLevelText = IsAboveDoseLevel
            ? $"The exam DLP is above the CT notification level of {reached.ToString("G6", c)} mGy·cm: check the range and technique before you scan."
            : $"Below the CT notification level of {levels[0].ToString("G6", c)} mGy·cm.";
    }
}
