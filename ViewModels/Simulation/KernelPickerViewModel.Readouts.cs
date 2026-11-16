using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using SiemensName = Olympus.Simulation.Physics.Ct.ReconKernels.KernelName;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A kernel calibration's wire-measured ρ50 and ρ10 (lp/cm, at the isocentre), read from a reconstruction's fingerprint.</summary>
public sealed record MeasuredKernel(double Rho50LpPerCm, double Rho10LpPerCm);

/// <summary>The KernelPicker's readouts and MTF curve (step 6.7a): analytic ("≈") until a calibration of the kernel on this unit is known.</summary>
public sealed partial class KernelPickerViewModel
{
    /// <summary>The curve's size (addendum §3: at least 272 × 160), device-independent pixels.</summary>
    public const double CurveWidth = 272, CurveHeight = 160;

    /// <summary>The curve's frequency range, lp/cm (beyond every offered kernel's 10 % MTF on the built-in unit).</summary>
    public const double CurveMaxLpPerCm = 16;

    /// <summary>Frequency step of the curve's samples, lp/cm.</summary>
    private const double CurveStepLpPerCm = 0.1;

    /// <summary>Headroom above the highest curve value (an edge-enhancing target rises above 1).</summary>
    private const double CurveHeadroom = 1.08;

    /// <summary>Where the 50 % and 10 % labels sit left of the curve's right edge, px.</summary>
    private const double LabelInset = 34;

    private readonly Dictionary<string, KernelCalibration> _analytic = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int?> _limits = new(StringComparer.Ordinal);

    /// <summary>"≈ 50 % MTF 3.6 lp/cm · 10 % MTF 6.1 lp/cm" (no "≈" once measured on the wire).</summary>
    [ObservableProperty] private string _readoutText = string.Empty;

    /// <summary>"Target 3.6 · Siemens table 4.0" for a Siemens-style kernel; empty for a generic one.</summary>
    [ObservableProperty] private string _targetText = string.Empty;

    /// <summary>True while the readouts come from the analytic step (shown as "≈").</summary>
    [ObservableProperty] private bool _isApproximate = true;

    /// <summary>For a limited kernel: "Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)"; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLimitedSentence))]
    private string? _limitedSentence;

    public bool HasLimitedSentence => LimitedSentence is not null;

    /// <summary>The target MTF's line (dashed; path markup in curve pixels); empty for a generic kernel, which has no target.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTarget))]
    private string _targetCurve = string.Empty;

    public bool HasTarget => TargetCurve.Length > 0;

    /// <summary>The reached MTF's line (solid; path markup).</summary>
    [ObservableProperty] private string _reachedCurve = string.Empty;

    /// <summary>The 50 % and 10 % drop lines (horizontal at the level, then down to the axis at the reached frequency; path markup).</summary>
    [ObservableProperty] private string _dropLines = string.Empty;

    /// <summary>Canvas top of the 50 % and 10 % labels.</summary>
    [ObservableProperty] private double _halfLabelTop;

    [ObservableProperty] private double _tenthLabelTop;

    /// <summary>Canvas left of the labels.</summary>
    public double LabelLeft => CurveWidth - LabelInset;

    /// <summary>"50 % at 3.6, 10 % at 6.1 lp/cm": the curve's accessible name.</summary>
    [ObservableProperty] private string _curveAccessibleName = string.Empty;

    /// <summary>The legend's reached label: "Reached (≈)" before calibration, "Reached" after.</summary>
    [ObservableProperty] private string _reachedLegend = "Reached";

    /// <summary>The axis's end label, e.g. "16 lp/cm".</summary>
    public string AxisEndText => string.Create(CultureInfo.CurrentCulture, $"{CurveMaxLpPerCm:0} lp/cm");

    /// <summary>The hatching of the unreachable part of the index track: diagonal lines, clipped to its box (path markup).</summary>
    public static string Hatch { get; } = BuildHatch();

    /// <summary>The unit's blur at the recipe's views and sub-rays (what a Siemens-style kernel is calibrated against), as the pipeline builds it.</summary>
    public static SystemMtf SystemOf(SimulatedUnitDefinition unit, SimulationRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(recipe);
        var u = FanBeamGeometry.FromUnit(unit);
        return SystemMtf.For(u.With(u.Channels, recipe.Views), recipe.DetectorSubRays, recipe.FocalSpotSubRays);
    }

    /// <summary>The calibration's stage-cache key of <paramref name="kernel"/> on <paramref name="system"/> (the key a fingerprint's <c>calibrationKey</c> holds).</summary>
    public static string CalibrationKeyOf(SiemensStyleKernel kernel, SystemMtf system) =>
        new StageKey("kernel-calibration").Add("calibration", KernelCalibrator.KeyText(kernel, system)).Hash();

    /// <summary>
    /// The wire-measured ρ50 and ρ10 by calibration key in the fingerprints of a study's reconstructions (<c>reconKernel</c>); a fingerprint
    /// that can't be read, or one without a wire measurement, adds nothing.
    /// </summary>
    public static IReadOnlyDictionary<string, MeasuredKernel> MeasuredFrom(IEnumerable<string?> fingerprintJsons)
    {
        var measured = new Dictionary<string, MeasuredKernel>(StringComparer.Ordinal);
        foreach (var json in fingerprintJsons)
        {
            if (string.IsNullOrWhiteSpace(json)) continue;
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("reconKernel", out var k)
                    || k.ValueKind != JsonValueKind.Object) continue;
                if (k.TryGetProperty("calibrationKey", out var key) && key.ValueKind == JsonValueKind.String
                    && k.TryGetProperty("wireRho50LpPerCm", out var r50) && r50.ValueKind == JsonValueKind.Number
                    && k.TryGetProperty("wireRho10LpPerCm", out var r10) && r10.ValueKind == JsonValueKind.Number)
                    measured[key.GetString()!] = new MeasuredKernel(r50.GetDouble(), r10.GetDouble());
            }
            catch (JsonException)
            {
                // an unreadable fingerprint adds nothing
            }
        }
        return measured;
    }

    /// <summary>The analytic step's calibration of <paramref name="kernel"/> (cached per name).</summary>
    private KernelCalibration AnalyticOf(SiemensStyleKernel kernel)
    {
        var name = kernel.Kernel.ShortName;
        if (!_analytic.TryGetValue(name, out var c)) _analytic[name] = c = KernelCalibrator.Analytic(kernel, _system);
        return c;
    }

    /// <summary>The highest index of the family in [<paramref name="min"/>, <paramref name="max"/>] that is not limited on this unit; null when none is.</summary>
    private int? LimitOf(SiemensKernelType type, char subType, int min, int max)
    {
        var family = string.Concat(SiemensName.LetterOf(type), subType);
        var cacheKey = string.Create(CultureInfo.InvariantCulture, $"{family}{min}-{max}");
        if (_limits.TryGetValue(cacheKey, out var known)) return known;
        // limited is monotonic in the index (a sharper target only gets harder to reach): scan down from the top
        int? limit = min;
        for (var index = max; index >= min; index--)
        {
            if (AnalyticOf(new SiemensStyleKernel(new SiemensName(type, subType, index), _catalogue.Table)).Limited) continue;
            limit = index == max ? null : index;
            break;
        }
        _limits[cacheKey] = limit;
        return limit;
    }

    /// <summary>The readouts, the limited sentence and the curve of the kernel shown.</summary>
    private void UpdateReadouts()
    {
        var c = CultureInfo.CurrentCulture;
        Func<double, double> reached;
        Func<double, double>? target = null;
        double rho50, rho10;
        if (Kernel is SiemensStyleKernel s)
        {
            var analytic = AnalyticOf(s);
            var measured = _measured.TryGetValue(CalibrationKeyOf(s, _system), out var m) ? m : null;
            IsApproximate = measured is null;
            rho50 = measured?.Rho50LpPerCm ?? analytic.ReachedRho50LpPerCm;
            rho10 = measured?.Rho10LpPerCm ?? analytic.ReachedRho10LpPerCm;
            reached = analytic.ReachedMtf;
            var own = SiemensStyleKernels.Target(s.Kernel, s.Table);
            target = own.Mtf;
            TargetText = string.Create(c, $"Target {analytic.TargetRho50LpPerCm:0.0} lp/cm · Siemens table {analytic.NominalRho50LpPerCm:0.0} · peak gain {analytic.PeakGain:0.00}");
            LimitedSentence = analytic.Limited
                ? string.Create(c, $"{s.Kernel.ShortName}: this unit reaches 50 % MTF at {rho50:0.0} lp/cm ({s.Kernel.ShortName} aims at {analytic.TargetRho50LpPerCm:0.0})")
                : null;
        }
        else if (Kernel is IKernelWindow w)
        {
            IsApproximate = true;
            reached = f => w.WindowGain(f / FbpKernel.MmPerCm, _system.NyquistLpPerCm / FbpKernel.MmPerCm) * _system.At(f);
            rho50 = KernelCalibrator.FirstBelow(reached, SiemensStyleTarget.HalfLevel, _system.NyquistLpPerCm);
            rho10 = KernelCalibrator.FirstBelow(reached, SiemensStyleTarget.TenthLevel, _system.NyquistLpPerCm);
            TargetText = string.Empty;
            LimitedSentence = null;
        }
        else return;

        var approx = IsApproximate ? "≈ " : string.Empty;
        ReadoutText = Kernel is SiemensStyleKernel
            ? string.Create(c, $"{approx}50 % MTF {rho50:0.0} lp/cm · 10 % MTF {rho10:0.0} lp/cm")
            : string.Create(c, $"{KernelName} {approx}{rho50:0.0} lp/cm (50 % MTF) · 10 % MTF {rho10:0.0} lp/cm");
        CurveAccessibleName = string.Create(c, $"50 % at {rho50:0.0}, 10 % at {rho10:0.0} lp/cm");
        ReachedLegend = IsApproximate ? "Reached (≈)" : "Reached";
        DrawCurves(target, reached, rho50, rho10);
    }

    private void DrawCurves(Func<double, double>? target, Func<double, double> reached, double rho50, double rho10)
    {
        var n = (int)Math.Round(CurveMaxLpPerCm / CurveStepLpPerCm);
        var f = Enumerable.Range(0, n + 1).Select(i => i * CurveStepLpPerCm).ToArray();
        var reachedValues = f.Select(reached).ToArray();
        var targetValues = target is null ? null : f.Select(target).ToArray();
        var top = Math.Max(1.0, Math.Max(reachedValues.Max(), targetValues?.Max() ?? 0)) * CurveHeadroom;
        double X(double lpPerCm) => Math.Clamp(lpPerCm / CurveMaxLpPerCm, 0, 1) * CurveWidth;
        double Y(double v) => CurveHeight - Math.Clamp(v / top, 0, 1) * CurveHeight;
        string Line(double[] values) => "M " + string.Join(" L ", f.Select((x, i) => Point(X(x), Y(values[i]))));
        ReachedCurve = Line(reachedValues);
        TargetCurve = targetValues is null ? string.Empty : Line(targetValues);
        var drops = new StringBuilder();
        foreach (var (level, at) in new[] { (SiemensStyleTarget.HalfLevel, rho50), (SiemensStyleTarget.TenthLevel, rho10) })
        {
            var x = double.IsFinite(at) ? X(at) : CurveWidth;
            drops.Append("M ").Append(Point(0, Y(level))).Append(" L ").Append(Point(x, Y(level))).Append(" L ").Append(Point(x, CurveHeight)).Append(' ');
        }
        DropLines = drops.ToString().Trim();
        HalfLabelTop = Y(SiemensStyleTarget.HalfLevel) - LabelOffset;
        TenthLabelTop = Y(SiemensStyleTarget.TenthLevel) - LabelOffset;
    }

    /// <summary>How far above its drop line a level label sits, px (its line height).</summary>
    private const double LabelOffset = 22;

    private static string Point(double x, double y) => string.Create(CultureInfo.InvariantCulture, $"{x:0.##},{y:0.##}");

    /// <summary>Diagonal lines every 6 px over a 600 × 24 px box (wider than any track; the box clips them).</summary>
    private static string BuildHatch()
    {
        const double step = 6, height = 24, width = 600;
        var text = new StringBuilder();
        for (var x = -height; x < width; x += step)
            text.Append("M ").Append(Point(x, height)).Append(" L ").Append(Point(x + height, 0)).Append(' ');
        return text.ToString().Trim();
    }
}
