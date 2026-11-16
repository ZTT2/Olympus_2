using Olympus.Simulation.Io;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// 5B review findings 4, 8, 9 and 1 (default tier): the water check's bracket grows up to the κ bound before it gives up, and says so
/// accurately; the note an automatic water check leaves in the result; the check's result survives the stage file; the count median is
/// taken per output slice.
/// </summary>
public class IrWaterCheckTests
{
    /// <summary>A stand-in probe whose noise ratio is 1/(1 + κ/κ0): the S3 target 0.67 is met at κ = κ0·(1/0.67 − 1).</summary>
    private sealed class StandInProbe(double kappa0, double maxKappa = SiemensStyleIrSettings.MaxKappa) : IIrNoiseProbe
    {
        public double Ratio(double kappa, CancellationToken cancellationToken = default)
        {
            Assert.InRange(kappa, 0.0, MaxKappa);
            Trials++;
            return 1.0 / (1.0 + kappa / kappa0);
        }

        public int Trials { get; private set; }

        public double MaxKappa { get; } = maxKappa;

        public int ImageLoops => SiemensStyleIr.BaseImageLoops;

        public double LargestLoopTransfer => 1.0;

        public IKernelWindow EngineKernel => throw new NotSupportedException();
    }

    private const double Target = 0.67;

    [Fact]
    public void The_water_check_grows_its_bracket_until_it_holds_the_target_and_solves_twice_the_tables_kappa()
    {
        const double tableKappa = 0.2;
        double needed = 2.0 * tableKappa, kappa0 = needed / (1.0 / Target - 1.0); // the unit needs 2× the table's κ
        var probe = new StandInProbe(kappa0);
        IrWaterCheckResult r = IrStrengthCalibration.WaterCheck(probe, tableKappa, Target, IrCalibrationSettings.DefaultBisections, TestContext.Current.CancellationToken);
        Assert.Equal(2.0, r.Scale, 2); // one 1.3× step (the former rule) would have thrown here
        Assert.Equal(needed, r.SolvedKappa, 2);
        Assert.InRange(r.RatioAtSolved, Target - 0.002, Target + 0.002);
        Assert.True(r.RatioAtTable > Target);
        Assert.Equal(probe.Trials, r.Trials);
    }

    [Fact]
    public void The_water_check_fails_only_at_the_kappa_bound_and_names_the_ratio_it_reached()
    {
        var probe = new StandInProbe(0.05); // ratio 0.3 at κ 0.117: about ten 1.3× steps from the table's 0.01, all inside the bound
        var capped = new StandInProbe(0.05, maxKappa: 0.02); // the same unit with the bound at 0.02: ratio 0.714 there
        var e = Assert.Throws<InvalidOperationException>(() => IrStrengthCalibration.WaterCheck(capped, 0.01, 0.3, 4, TestContext.Current.CancellationToken));
        Assert.Contains("at the κ bound 0.02 the ratio is still", e.Message, StringComparison.Ordinal);
        Assert.Contains("S3's noise ratio 0.30", e.Message, StringComparison.Ordinal);
        Assert.InRange(IrStrengthCalibration.WaterCheck(probe, 0.01, 0.3, 4, TestContext.Current.CancellationToken).RatioAtSolved, 0.29, 0.31);
    }

    [Fact]
    public void An_automatic_water_check_on_the_calibrated_unit_leaves_a_note_for_details()
    {
        Assert.Null(IrStrengthCalibration.CheckNote(IrStrengthCheck.None));
        Assert.Null(IrStrengthCalibration.CheckNote(IrStrengthCheck.Unit)); // TableCalibratedForUnit says that
        Assert.Equal("Strength set by a water check for this kernel and pixel size", IrStrengthCalibration.CheckNote(IrStrengthCheck.KernelAndPixel));
        Assert.Equal("Strength set by a water check for this kernel and pixel size", IrStrengthCalibration.CheckNote(IrStrengthCheck.KernelAndPixel | IrStrengthCheck.PixelSize));
        Assert.Equal("Strength set by a water check for this pixel size", IrStrengthCalibration.CheckNote(IrStrengthCheck.PixelSize | IrStrengthCheck.Unit));
        Assert.Equal("Strength set by a water check for this slice thickness", IrStrengthCalibration.CheckNote(IrStrengthCheck.SubSlices));
    }

    [Fact]
    public void The_water_checks_result_round_trips_through_the_stage_file_bit_exactly()
    {
        var result = new IrWaterCheckResult(1.0812345678901234, 0.1912345, 0.2067891, 0.70123, 0.66999, 11);
        Assert.True(StageResultFormat.Supports(result));
        using var stream = new MemoryStream();
        StageResultFormat.Write(stream, result);
        stream.Position = 0;
        Assert.Equal(result, StageResultFormat.Read(stream));
    }

    [Fact]
    public void The_count_median_is_taken_per_output_slice()
    {
        // Two slices of one sub-slice each, one view, three bins: slice 0's object rays have variance 1, slice 1's variance 4.
        var data = new ParallelSinogram([0.0, 5.0], 1, 3, 1.0, 0.0);
        var variance = new ParallelSinogram([0.0, 5.0], 1, 3, 1.0, 0.0);
        float[] p = [1f, 1f, 1f, 1f, 1f, 1f], v = [1f, 1f, 4f, 4f, 4f, 16f];
        p.CopyTo(data.Values, 0);
        v.CopyTo(variance.Values, 0);
        float[] perSlice = SiemensStyleIr.AdmireRayWeights(data, variance, 1), whole = SiemensStyleIr.AdmireRayWeights(data, variance);
        Assert.Equal([1f, 1f, 0.5f, 1f, 1f, 0.5f], perSlice); // each slice against its own median (1, then 4)
        Assert.Equal(SiemensStyleIr.AdmireRayWeights(data.Rows(1, 1), variance.Rows(1, 1)), perSlice[3..]);
        Assert.Equal(1f, whole[2]); // against the stack's median (4) slice 0's noisiest ray kept full weight: the coupling finding 1 removed
        Assert.Throws<ArgumentOutOfRangeException>(() => SiemensStyleIr.AdmireRayWeights(data, variance, 4));
    }
}
