using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// A Siemens-style kernel calibrated to one simulated unit (<see cref="KernelCalibrator"/>, plan §2.4): the filter window
/// A(f) = T_k(f) / M_sys(f) up to the stop frequency f_s, then T_k(f) / M_sys(f_s) with a Hann taper from f_s to 0 at
/// min(f_N, 1.5·f_s), where T_k(f) = T(f / k) is the kernel's target image MTF stretched by the frequency scale k (1 for an unlimited
/// kernel before the wire check). Frequencies in lp/cm at the isocentre unless named otherwise.
/// </summary>
public sealed class KernelCalibration : IKernelWindow
{
    private readonly SiemensStyleTarget _target;

    internal KernelCalibration(SiemensStyleKernel kernel, SiemensStyleTarget target, SystemMtf system, double scale, double stopLpPerCm,
        double peakGain, bool limited, double aimRho50, string key)
    {
        Kernel = kernel;
        _target = target;
        System = system;
        FrequencyScale = scale;
        StopLpPerCm = stopLpPerCm;
        PeakGain = peakGain;
        Limited = limited;
        AimRho50LpPerCm = aimRho50;
        Key = key;
        AnalyticRho50LpPerCm = KernelCalibrator.FirstBelow(ReachedMtf, SiemensStyleTarget.HalfLevel, system.NyquistLpPerCm);
        AnalyticRho10LpPerCm = KernelCalibrator.FirstBelow(ReachedMtf, SiemensStyleTarget.TenthLevel, system.NyquistLpPerCm);
    }

    /// <summary>The kernel.</summary>
    public SiemensStyleKernel Kernel { get; }

    /// <summary>The unit's modelled blur the filter divides by.</summary>
    public SystemMtf System { get; }

    /// <summary>The frequency scale k of the target (1 = the kernel's own target; below 1 for a limited kernel, then the wire check's correction).</summary>
    public double FrequencyScale { get; }

    /// <summary>The Butterworth cut-off c of the scaled target, k × the target's own (k × ρ50 for the Gaussian quantitative shape), lp/cm.</summary>
    public double CutoffLpPerCm => FrequencyScale * _target.CutoffLpPerCm;

    /// <summary>f_s: the first frequency where the scaled target falls below 0.10 or the gain reaches <see cref="KernelCalibrator.MaxGain"/>, lp/cm.</summary>
    public double StopLpPerCm { get; }

    /// <summary>The largest gain of A over frequency (the filter's peak gain over the ramp).</summary>
    public double PeakGain { get; }

    /// <summary>True when the unit cannot make the kernel's target and the kernel runs at a lower one (plan §2.4 step 3).</summary>
    public bool Limited { get; }

    /// <summary>Siemens' table ρ50 for the index (nominal), lp/cm.</summary>
    public double NominalRho50LpPerCm => _target.NominalRho50LpPerCm;

    /// <summary>The kernel's own target ρ50 (η × table, × the vascular factor for sub-type v), lp/cm.</summary>
    public double TargetRho50LpPerCm => _target.Rho50LpPerCm;

    /// <summary>The kernel's own target ρ10, lp/cm.</summary>
    public double TargetRho10LpPerCm => _target.Rho10LpPerCm;

    /// <summary>The ρ50 the calibration aims at: the target's, or for a limited kernel the largest the unit reaches, lp/cm.</summary>
    public double AimRho50LpPerCm { get; }

    /// <summary>The analytic reached MTF, A(f)·M_sys(f), at <paramref name="lpPerCm"/>.</summary>
    public double ReachedMtf(double lpPerCm) => WindowGainLpPerCm(lpPerCm, System.NyquistLpPerCm) * System.At(lpPerCm);

    /// <summary>The analytic reached ρ50, of A(f)·M_sys(f) (lp/cm).</summary>
    public double AnalyticRho50LpPerCm { get; }

    /// <summary>The analytic reached ρ10, of A(f)·M_sys(f) (lp/cm).</summary>
    public double AnalyticRho10LpPerCm { get; }

    /// <summary>
    /// The reached ρ50 (lp/cm), the one value every readout, the fingerprint, the limited note and DICOM show: measured on the wire once the
    /// wire check has run (<see cref="KernelCalibrator.Calibrate"/>), else the analytic one (<see cref="KernelCalibrator.Analytic"/>, "≈").
    /// </summary>
    public double ReachedRho50LpPerCm => double.IsFinite(WireRho50LpPerCm) ? WireRho50LpPerCm : AnalyticRho50LpPerCm;

    /// <summary>The reached ρ10 (lp/cm): measured on the wire once the wire check has run, else the analytic one.</summary>
    public double ReachedRho10LpPerCm => double.IsFinite(WireRho10LpPerCm) ? WireRho10LpPerCm : AnalyticRho10LpPerCm;

    /// <summary>ρ50 measured on the noise-free wire image with this filter, lp/cm (NaN before the wire check).</summary>
    public double WireRho50LpPerCm { get; internal init; } = double.NaN;

    /// <summary>ρ10 measured on the noise-free wire image with this filter, lp/cm (NaN before the wire check).</summary>
    public double WireRho10LpPerCm { get; internal init; } = double.NaN;

    /// <summary>Wire images reconstructed (1 when the first was within the tolerance; each further one is a secant correction of k).</summary>
    public int WireMeasurements { get; internal init; }

    /// <summary>The calibration's stage-cache key (<see cref="KernelCalibrator.Key"/>).</summary>
    public string Key { get; }

    /// <summary>The Siemens-style table's identity, e.g. "siemens-style@1".</summary>
    public string TableKeyAtVersion => Kernel.Table.KeyAtVersion;

    /// <summary>The numbers that rebuild this calibration for the same kernel and unit (<see cref="Restore"/>); what the stage cache keeps.</summary>
    public KernelCalibrationState State => new(Key, FrequencyScale, StopLpPerCm, PeakGain, Limited, AimRho50LpPerCm, WireRho50LpPerCm, WireRho10LpPerCm, WireMeasurements);

    /// <summary>
    /// The calibration <paramref name="state"/> describes, for <paramref name="kernel"/> on <paramref name="system"/> (the kernel and unit its
    /// key was made from; the scan-mode letter may differ). The analytic readouts are recomputed; the wire's are the stored ones.
    /// </summary>
    public static KernelCalibration Restore(SiemensStyleKernel kernel, SystemMtf system, KernelCalibrationState state)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(state);
        return new KernelCalibration(kernel, SiemensStyleKernels.Target(kernel.Kernel, kernel.Table), system, state.FrequencyScale, state.StopLpPerCm,
            state.PeakGain, state.Limited, state.AimRho50LpPerCm, state.Key)
        {
            WireRho50LpPerCm = state.WireRho50LpPerCm, WireRho10LpPerCm = state.WireRho10LpPerCm, WireMeasurements = state.WireMeasurements,
        };
    }

    /// <summary>
    /// For a limited kernel, the ASCII note for the image and DICOM Image Comments (0020,4000), e.g. "Br69 limited to MTF50 7.5 of 8.7 lp/cm"
    /// (reached and target ρ50, one decimal); null otherwise.
    /// </summary>
    public string? LimitedNote => Limited
        ? string.Create(CultureInfo.InvariantCulture, $"{Kernel.Kernel.ShortName} limited to MTF50 {ReachedRho50LpPerCm:0.0} of {TargetRho50LpPerCm:0.0} lp/cm")
        : null;

    /// <summary>
    /// For a limited kernel, the sentence for the recipe line and Details, e.g. "Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at
    /// 8.7)"; null otherwise.
    /// </summary>
    public string? LimitedSentence => Limited
        ? string.Create(CultureInfo.InvariantCulture,
            $"{Kernel.Kernel.ShortName}: this unit reaches 50 % MTF at {ReachedRho50LpPerCm:0.0} lp/cm ({Kernel.Kernel.ShortName} aims at {TargetRho50LpPerCm:0.0})")
        : null;

    /// <inheritdoc />
    public double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm) =>
        WindowGainLpPerCm(Math.Abs(cyclesPerMm) * FbpKernel.MmPerCm, nyquistCyclesPerMm * FbpKernel.MmPerCm);

    /// <summary>The scaled target T_k at <paramref name="lpPerCm"/>.</summary>
    public double ScaledTarget(double lpPerCm) => _target.Mtf(lpPerCm / FrequencyScale);

    private double WindowGainLpPerCm(double lpPerCm, double nyquistLpPerCm)
    {
        double f = Math.Abs(lpPerCm);
        if (f <= StopLpPerCm) return ScaledTarget(f) / System.At(f);
        double end = Math.Min(nyquistLpPerCm, KernelCalibrator.TaperEndOverStop * StopLpPerCm);
        if (f >= end) return 0.0;
        double taper = 0.5 * (1.0 + Math.Cos(Math.PI * (f - StopLpPerCm) / (end - StopLpPerCm)));
        return ScaledTarget(f) / System.At(StopLpPerCm) * taper;
    }
}

/// <summary>
/// The stored numbers of a finished <see cref="KernelCalibration"/> (the stage cache keeps these, in memory and in the disk cache's stage
/// files, so a restart reuses the wire check): key, frequency scale k, f_s (lp/cm), peak gain, limited, aim ρ50 and the wire's ρ50 and ρ10
/// (lp/cm), wire images.
/// </summary>
public sealed record KernelCalibrationState(string Key, double FrequencyScale, double StopLpPerCm, double PeakGain, bool Limited, double AimRho50LpPerCm,
    double WireRho50LpPerCm, double WireRho10LpPerCm, int WireMeasurements);
