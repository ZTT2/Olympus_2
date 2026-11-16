using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// <see cref="PipelineIterativePhysicsTests"/> runs alone: xUnit runs this collection after the parallel ones, so the 40-slice memory test's
/// reading of the process's managed heap sees no other class's arrays.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PipelineIterativeMemoryCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Pipeline iterative memory";
}

/// <summary>
/// The 5B review's explicit checks through the pipeline (same cylinder, technique, seeds and ROI as the rest of the class): ADMIRE-style at
/// 2.5 and 10 mm (finding 2) and SAFIRE-style at 0.25 mm pixels (finding 3) and Br64 at 0.4 mm (finding 8) reach S3 through the automatic
/// water check; the Realistic recipe's scatter correction is in the noise map (finding 5); the water check survives a restart (finding 9);
/// a 40 × 5 mm ADMIRE-style series reconstructs one slice at a time in bounded memory (findings 1 and 7). The class runs alone (its
/// collection is not parallel): the memory test reads the whole process's managed heap, and failed when other physics classes ran beside it.
/// </summary>
[Collection(PipelineIterativeMemoryCollection.Name)]
public partial class PipelineIterativePhysicsTests
{
    /// <summary>The ADMIRE-style series' peak live managed memory, inputs included, bytes (lead's target 1.5 GB).</summary>
    private const long SeriesPeakBytes = 1536L * 1024 * 1024;

    /// <summary>How often the memory sampler takes a full collection and reads the live heap, ms.</summary>
    private const int MemorySampleMs = 250;

    private static void AssertS3(string what, IrProfile profile, double ratio, IterativeFingerprint plan)
    {
        double target = IrStrengthTable.BuiltIn.Profile(profile).Targets[2];
        Report($"5B review {what}: S3 noise ratio {F(ratio)} (target {F(target, "0.00")}); kappa {F(plan.Kappa, "0.0000")}, scale {F(plan.KappaScale, "0.0000")}, "
            + $"Ni {plan.ImageLoops}, sub-slices {plan.SubSlicesPerSlice}, note '{plan.StrengthNote}', {plan.NoiseRatioBasis}");
        Assert.InRange(ratio, target - Tolerance, target + Tolerance);
    }

    [Theory(Explicit = true)]
    [InlineData(2.5, 2)]
    [InlineData(10.0, 8)]
    public void Admire_style_at_another_slice_thickness_meets_s3_through_the_water_check(double sliceMm, int subSlices)
    {
        (double ratio, IterativeFingerprint? plan) = Ratio(Unit, ReconstructionMethod.AdmireStyle, new Variant(SliceMm: sliceMm));
        AssertS3($"ADMIRE-style {sliceMm} mm Br40 0.7 mm", IrProfile.AdmireStyle, ratio, plan!);
        Assert.Equal(subSlices, plan!.SubSlicesPerSlice);
        Assert.True(plan.TableCalibratedForUnit);
        Assert.Equal("Strength set by a water check for this slice thickness", plan.StrengthNote);
    }

    [Theory(Explicit = true)]
    [InlineData("Br40", 64.0, "Strength set by a water check for this pixel size")] // 0.25 mm pixels (256²)
    [InlineData("Br64", 64.0, "Strength set by a water check for this kernel and pixel size")]
    [InlineData("Br64", 102.4, "Strength set by a water check for this kernel and pixel size")] // 0.4 mm: the documented deviation
    public void Safire_style_outside_the_tables_pixels_or_on_a_known_deviation_meets_s3_through_the_water_check(string kernel, double fieldMm, string note)
    {
        (double ratio, IterativeFingerprint? plan) = Ratio(Unit, ReconstructionMethod.SafireStyle, new Variant(kernel, FieldMm: fieldMm));
        AssertS3($"SAFIRE-style {kernel} {F(fieldMm / Recipe.Matrix, "0.00")} mm", IrProfile.SafireStyle, ratio, plan!);
        Assert.Equal(note, plan!.StrengthNote);
        Assert.NotEqual(1.0, plan.KappaScale);
    }

    [Fact(Explicit = true)]
    public void With_monte_carlo_scatter_and_its_correction_safire_style_meets_s3()
    {
        var realistic = new Variant(FieldMm: 250.0, Recipe: SimulationRecipe.Realistic with { CentralSliceOnly = true });
        (double ratio, IterativeFingerprint? plan) = Ratio(Unit, ReconstructionMethod.SafireStyle, realistic);
        AssertS3("SAFIRE-style Br40, Realistic (Monte Carlo scatter, correction on), 250 mm field", IrProfile.SafireStyle, ratio, plan!);
    }

    [Fact(Explicit = true)]
    public void The_water_check_survives_the_stage_files_so_a_restart_does_not_repeat_it()
    {
        CtUnitParameters ct = Unit.Ct!;
        SimulatedUnitDefinition edited = Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = EditedApertureMm } } };
        var fast = new Variant(Recipe: new SimulationRecipe("Test", 256, 120, true, 1, 1, false, false, ScatterModel.Off, true));
        var stages = new List<string>();
        var progress = new SyncProgress<PipelineProgress>(p => stages.Add(p.Stage));
        var cache = new StageFileCache();
        CtAcquisitionPipeline Pipeline(IStageCache c) => new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), c);
        var clock = Stopwatch.StartNew();
        IterativeFingerprint first = Pipeline(cache).Run(Request(edited, ReconstructionMethod.SafireStyle, 31, variant: fast), progress, Ct).Fingerprint.Iterative!;
        double firstSeconds = clock.Elapsed.TotalSeconds;
        Assert.Contains(CtAcquisitionPipeline.StrengthCheckStage, stages);
        stages.Clear();
        clock.Restart();
        // a new pipeline over only what the disk cache keeps as stage files, and another seed: the reconstruction itself is not cached
        IterativeFingerprint second = Pipeline(cache.StageFilesOnly()).Run(Request(edited, ReconstructionMethod.SafireStyle, 32, variant: fast), progress, Ct).Fingerprint.Iterative!;
        Report($"5B review finding 9: first run with the water check {F(firstSeconds, "0.0")} s (scale {F(first.KappaScale, "0.0000")}), after the restart "
            + $"{F(clock.Elapsed.TotalSeconds, "0.0")} s (scale {F(second.KappaScale, "0.0000")})");
        Assert.DoesNotContain(CtAcquisitionPipeline.StrengthCheckStage, stages);
        Assert.Equal(first.KappaScale, second.KappaScale);
        Assert.Equal(first.Kappa, second.Kappa);
    }

    [Fact(Explicit = true)]
    public async Task A_40_slice_5_mm_admire_style_series_reconstructs_one_slice_at_a_time_in_bounded_memory()
    {
        const int slices = 40, perSlice = 4;
        IrCalibrationSettings settings = IrCalibrationSettings.Default with { SliceMm = SiemensStyleIr.AdmireSubSliceMm, Seeds = 1 };
        IrWaterPhantom water = IrWaterPhantom.Build(Unit, settings, 0, Ct);
        KernelCalibration br40 = KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br40"), water.System);
        Sinogram fan = Repeat(water.Mean, slices * perSlice), variance = Repeat(water.FanVariance, slices * perSlice);
        var field = ReconstructionGrid.ForFieldOfView(512, 250.0);
        var admire = new SiemensStyleIrSettings(Profile: IrProfile.AdmireStyle);
        long inputs = (fan.Values.LongLength + variance.Values.LongLength) * sizeof(float);
        long baseline = GC.GetTotalMemory(forceFullCollection: true), peak = baseline;
        using var done = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!done.IsCancellationRequested)
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                try { await Task.Delay(MemorySampleMs, done.Token); } catch (OperationCanceledException) { return; }
            }
        }, Ct);
        var clock = Stopwatch.StartNew();
        float[] image = SupportGrid.ReconstructAdmireMu(fan, water.Geometry, variance, field, br40, admire, perSlice, maxThreads: 0, cancellationToken: Ct);
        double seconds = clock.Elapsed.TotalSeconds;
        await done.CancelAsync();
        await sampler;
        peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: false));
        Report($"5B review finding 1/7: {slices} x 5 mm ADMIRE-style ({slices * perSlice} sub-slices, {water.Geometry.ViewsPerRotation} views, 512 matrix) in {F(seconds, "0")} s; "
            + $"inputs {F(inputs / 1048576.0, "0")} MB, live managed peak {F(peak / 1048576.0, "0")} MB ({F((peak - baseline) / 1048576.0, "0")} MB above the inputs), "
            + $"process peak working set {F(Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0, "0")} MB");
        Assert.Equal((long)slices * field.Matrix * field.Matrix, image.LongLength);
        Assert.InRange(peak, 0, SeriesPeakBytes);
        GC.KeepAlive(fan);
        GC.KeepAlive(variance);
    }

    /// <summary><paramref name="rows"/> copies of the one-row <paramref name="row"/>, 1.25 mm apart.</summary>
    private static Sinogram Repeat(Sinogram row, int rows)
    {
        var s = new Sinogram(Enumerable.Range(0, rows).Select(i => i * SiemensStyleIr.AdmireSubSliceMm).ToArray(), row.Views, row.Channels);
        for (int i = 0; i < rows; i++) Array.Copy(row.Values, 0, s.Values, (long)i * row.Values.Length, row.Values.Length);
        return s;
    }
}
