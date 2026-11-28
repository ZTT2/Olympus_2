using System.Diagnostics;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// The reconstruction kernel of the pipeline (plan steps 3.4b, 5.7c2): a generic kernel filters as it is; a Siemens-style kernel is
/// calibrated to the unit first (<see cref="KernelCalibrator"/>), on first use, and the calibration is kept in the stage cache under the
/// hash of its M_sys parameters, kernel, table and calibrator version (never mAs or seed). The calibration runs just before the
/// reconstruct stage; it shows as its own stage, <see cref="KernelCalibrationStage"/>, only once it has taken longer than
/// <see cref="KernelCalibrationVisibleAfter"/> (a cached or fast one never appears).
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>The progress name of a Siemens-style kernel's calibration (on-screen "Calibrate kernel"), reported only when it is slow.</summary>
    public const string KernelCalibrationStage = "calibrate kernel";

    /// <summary>A kernel calibration is shown as a stage only once it has run this long (plan §2.4 step 5: 0.5 s).</summary>
    public static readonly TimeSpan KernelCalibrationVisibleAfter = TimeSpan.FromSeconds(0.5);

    /// <summary>The threshold in use (tests set it to zero to see the stage).</summary>
    internal TimeSpan KernelCalibrationThreshold { get; set; } = KernelCalibrationVisibleAfter;

    /// <summary>The Siemens-style kernel calibration's cache key for <paramref name="request"/> (null for a generic kernel or OS-SART; for tests).</summary>
    internal string? ReconKernelCalibrationKey(CtAcquisitionRequest request)
    {
        var run = new RunContext(request, this, null, CancellationToken.None);
        return UsesSiemensStyleKernel(run, out SiemensStyleKernel? s) ? ReconKernelCalibrationKey(run, s) : null;
    }

    /// <summary>Kernel text of the reconstruct and HU-calibration keys: the kernel's own, plus the calibration key of a Siemens-style kernel.</summary>
    private static string ReconKernelKey(RunContext run) =>
        UsesSiemensStyleKernel(run, out SiemensStyleKernel? s) ? s.KeyText() + "|calibration=" + ReconKernelCalibrationKey(run, s)
        : run.Request.Recipe.Method == ReconstructionMethod.OsSart ? "none" : run.Request.Kernel.KeyText(); // OS-SART applies no kernel

    private static bool UsesSiemensStyleKernel(RunContext run, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SiemensStyleKernel? kernel)
    {
        kernel = run.Request.Recipe.Method != ReconstructionMethod.OsSart ? run.Request.Kernel as SiemensStyleKernel : null; // FBP and the iterative methods
        return kernel is not null;
    }

    private static string ReconKernelCalibrationKey(RunContext run, SiemensStyleKernel s) =>
        new StageKey("kernel-calibration").Add("calibration", KernelCalibrator.KeyText(s, run.ReconKernelSystem)).Hash();

    /// <summary>The window FBP filters with: the generic kernel itself, or the Siemens-style kernel's calibration for this unit.</summary>
    private IKernelWindow KernelWindow(RunContext run) => run.Request.Kernel switch
    {
        IKernelWindow w => w,
        SiemensStyleKernel s => CalibrateReconKernel(run, s),
        var k => throw new NotSupportedException($"The reconstruction kernel '{k.Name}' has no filter window."),
    };

    /// <summary>
    /// The cached calibration, or a new one (reported as <see cref="KernelCalibrationStage"/> once it is slow). The cache keeps its
    /// <see cref="KernelCalibrationState"/>, which the disk cache stores as a stage file, so after a restart a reconstruct-stage hit does not
    /// redo the wire check just to fill the fingerprint.
    /// </summary>
    private KernelCalibration CalibrateReconKernel(RunContext run, SiemensStyleKernel s)
    {
        if (run.ReconKernelCalibration is { } done) return done;
        string key = ReconKernelCalibrationKey(run, s);
        if (_cache.TryGet(key, out object? hit) && hit is KernelCalibrationState cached && cached.Key == key)
            return run.ReconKernelCalibration = KernelCalibration.Restore(s, run.ReconKernelSystem, cached);
        var clock = Stopwatch.StartNew();
        var progress = new SlowStageProgress(run, clock, KernelCalibrationThreshold);
        KernelCalibration made = KernelCalibrator.Calibrate(s, run.ReconKernelSystem, key, _maxThreads, progress, run.CancellationToken);
        progress.Report(1.0);
        _cache.Set(key, made.State);
        return run.ReconKernelCalibration = made;
    }

    private sealed partial class RunContext
    {
        private SystemMtf? _reconKernelSystem;

        /// <summary>The unit's modelled blur at the recipe's views and sub-rays (what a Siemens-style kernel is calibrated against).</summary>
        public SystemMtf ReconKernelSystem => _reconKernelSystem ??= SystemMtf.For(Geometry, Request.Recipe.DetectorSubRays, Request.Recipe.FocalSpotSubRays);

        /// <summary>The Siemens-style kernel's calibration, once resolved.</summary>
        public KernelCalibration? ReconKernelCalibration { get; set; }

        /// <summary>Reports a stage outside <see cref="StageNames"/> at the position of stage <paramref name="index"/>.</summary>
        public void ReportNamed(string stage, int index, double fraction) =>
            _progress?.Report(new PipelineProgress(stage, index, StageNames.Count, Math.Clamp(fraction, 0.0, 1.0)));

        /// <summary>The kernel part of the fingerprint (null for OS-SART, which uses no kernel).</summary>
        public ReconKernelFingerprint? KernelFingerprint()
        {
            if (Request.Recipe.Method == ReconstructionMethod.OsSart) return null;
            // the calibration may be a cached one made for the same kernel in another scan mode (its key ignores the mode letter): the
            // name and key text are the request's
            if (ReconKernelCalibration is { } c && Request.Kernel is SiemensStyleKernel requested)
                return new ReconKernelFingerprint
                {
                    Name = requested.Name, Family = ReconKernelFingerprint.SiemensStyleFamily, KeyText = requested.KeyText(), CalibrationKey = c.Key,
                    TableVersion = c.TableKeyAtVersion, CalibratorVersion = KernelCalibrator.Version, NominalRho50LpPerCm = c.NominalRho50LpPerCm,
                    TargetRho50LpPerCm = c.TargetRho50LpPerCm, CutoffLpPerCm = c.CutoffLpPerCm, FrequencyScale = c.FrequencyScale, PeakGain = c.PeakGain,
                    StopLpPerCm = c.StopLpPerCm, ReachedRho50LpPerCm = c.ReachedRho50LpPerCm, ReachedRho10LpPerCm = c.ReachedRho10LpPerCm,
                    WireRho50LpPerCm = c.WireRho50LpPerCm, WireRho10LpPerCm = c.WireRho10LpPerCm, Limited = c.Limited, ImageComments = c.LimitedNote,
                };
            if (Request.Kernel is not IKernelWindow w) return null;
            SystemMtf system = ReconKernelSystem;
            double Reached(double lpPerCm) => w.WindowGain(lpPerCm / FbpKernel.MmPerCm, system.NyquistLpPerCm / FbpKernel.MmPerCm) * system.At(lpPerCm);
            return new ReconKernelFingerprint
            {
                Name = Request.Kernel.Name, Family = ReconKernelFingerprint.GenericFamily, KeyText = Request.Kernel.KeyText(),
                ReachedRho50LpPerCm = KernelCalibrator.FirstBelow(Reached, SiemensStyleTarget.HalfLevel, system.NyquistLpPerCm),
                ReachedRho10LpPerCm = KernelCalibrator.FirstBelow(Reached, SiemensStyleTarget.TenthLevel, system.NyquistLpPerCm),
            };
        }
    }

    /// <summary>Reports a slow kernel calibration as <see cref="KernelCalibrationStage"/>, at the reconstruct stage's position and fraction 0 (the job's bar holds still).</summary>
    private sealed class SlowStageProgress(RunContext run, Stopwatch clock, TimeSpan threshold) : IProgress<double>
    {
        private static readonly int ReconstructIndex = StageNames.Count - 1;

        public void Report(double value)
        {
            if (clock.Elapsed >= threshold) run.ReportNamed(KernelCalibrationStage, ReconstructIndex, 0.0);
        }
    }
}
