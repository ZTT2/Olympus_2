using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b3: the iterative methods in the pipeline on the real CPU operators (the 200 mm water cylinder, a small fast recipe): the
/// volume and fingerprint name the method, profile, strength, kernel and plan; ADMIRE-style projects 1.25 mm sub-slices and returns the
/// requested slices; a generic kernel and a slice that is not whole sub-slices are refused with a reason; progress runs per loop through
/// the reconstruct stage and Cancel stops the loops; the iterative image keeps FBP's water HU and has less noise.
/// </summary>
public class PipelineIterativeTests
{
    private static readonly SimulationRecipe Fast = new("Test", 256, 120, true, 1, 1, false, false, ScatterModel.Off, true);

    private static CtAcquisitionRequest Request(ReconstructionMethod method, string kernel = "Br40", double sliceMm = 5.0, SimulationRecipe? recipe = null) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = Unit,
        Kv = 120,
        MAs = 200,
        Recipe = (recipe ?? Fast) with { Method = method },
        Kernel = KernelCatalogue.For(Unit).Resolve(kernel),
        SliceThicknessMm = sliceMm,
        Seed = 11,
    };

    private static CtAcquisitionPipeline Pipeline() => new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Mean and SD (HU) of the central 60 mm disc of slice 0.</summary>
    private static (double Mean, double Sd) Centre(CtImageVolume v)
    {
        double sum = 0, sumSquares = 0;
        int n = 0;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double x = v.FirstPixelCentreMm.X + col * v.PixelSpacingMm, y = v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm;
                if (x * x + y * y >= 30.0 * 30.0) continue;
                double hu = v.Hu[row * v.Columns + col];
                sum += hu;
                sumSquares += hu * hu;
                n++;
            }
        double mean = sum / n;
        return (mean, Math.Sqrt(sumSquares / n - mean * mean));
    }

    [Fact]
    public void Safire_style_names_its_method_kernel_and_plan_keeps_water_hu_and_lowers_the_noise()
    {
        CtAcquisitionPipeline pipeline = Pipeline();
        CtAcquisitionResult fbp = pipeline.Run(Request(ReconstructionMethod.Fbp), null, Ct);
        CtAcquisitionResult ir = pipeline.Run(Request(ReconstructionMethod.SafireStyle), null, Ct);
        Assert.Equal("SAFIRE-style", ir.Volume.Method);
        Assert.Equal("Br40-style", ir.Volume.Kernel);
        IterativeFingerprint it = Assert.IsType<IterativeFingerprint>(ir.Fingerprint.Iterative);
        Assert.Equal((SiemensStyleIrNames.MethodFamily, "SAFIRE-style", 3, "Br40 S3 SAFIRE-style"), (it.Method, it.Profile, it.Strength, it.SeriesDescription));
        Assert.Equal(IrStrengthTable.BuiltIn.KeyAtVersion, it.StrengthTable);
        Assert.True(it.TableCalibratedForUnit);
        Assert.Equal(1.0, it.KappaScale);
        Assert.True(it.Kappa > 0 && it.PriorWeight > 0 && it.ImageLoops >= SiemensStyleIr.BaseImageLoops && it.RawLoops == 2);
        Assert.Equal(64, it.IKernelKey.Length);
        Assert.Equal(ir.Volume.PixelSpacingMm, it.PixelMm, 12);
        Assert.StartsWith("FBP with Br40", it.NoiseRatioBasis, StringComparison.Ordinal);
        Assert.NotNull(ir.Fingerprint.ReconKernel); // the kernel's calibration is in the fingerprint too
        Assert.Null(fbp.Fingerprint.Iterative);
        (double fbpMean, double fbpSd) = Centre(fbp.Volume);
        (double irMean, double irSd) = Centre(ir.Volume);
        Assert.InRange(irMean - fbpMean, -1.0, 1.0);
        Assert.InRange(irSd / fbpSd, 0.4, 0.95); // less noise; the calibrated ratio is 5.9c's (this recipe has 120 views and one sub-ray: 0.85)
    }

    [Fact]
    public void Admire_style_projects_sub_slices_and_returns_the_requested_slices()
    {
        CtAcquisitionResult ir = Pipeline().Run(Request(ReconstructionMethod.AdmireStyle), null, Ct);
        Assert.Equal("ADMIRE-style", ir.Volume.Method);
        Assert.Equal(1, ir.Volume.SliceCount);
        Assert.Equal(5.0, ir.Volume.SliceThicknessMm);
        IterativeFingerprint it = ir.Fingerprint.Iterative!;
        Assert.Equal(("ADMIRE-style", 4, false), (it.Profile, it.SubSlicesPerSlice, it.Preview2D));
        Assert.Equal(4, ir.NoiseFreeProjections!.RowZMm.Count);
        Assert.Single(ir.Fingerprint.SlicesZMm);
        Assert.InRange(Centre(ir.Volume).Mean, -5.0, 5.0);
    }

    [Fact]
    public void Admire_style_reconstructs_a_slice_beyond_the_phantom_as_air_instead_of_failing_the_run()
    {
        // A13-01: the 200 mm water cylinder ends at z = 100 mm; the slice at 150 mm has no object ray and is passed through (weights 1)
        CtAcquisitionRequest request = Request(ReconstructionMethod.AdmireStyle, recipe: Fast with { CentralSliceOnly = false }) with { SliceZMm = [0.0, 150.0] };
        CtAcquisitionResult ir = Pipeline().Run(request, null, Ct);
        Assert.Equal(2, ir.Volume.SliceCount);
        Assert.InRange(Centre(ir.Volume).Mean, -5.0, 5.0);
        int pixels = ir.Volume.Rows * ir.Volume.Columns;
        double air = ir.Volume.Hu.Skip(pixels).Take(pixels).Average(h => (double)h);
        Assert.InRange(air, -1010.0, -990.0);
    }

    [Fact]
    public void A_2d_recipe_runs_admire_style_on_the_safire_style_path_and_says_so()
    {
        CtAcquisitionResult ir = Pipeline().Run(Request(ReconstructionMethod.AdmireStyle, recipe: Fast with { IterativeIn2D = true }), null, Ct);
        IterativeFingerprint it = ir.Fingerprint.Iterative!;
        Assert.Equal(("ADMIRE-style", 1, true), (it.Profile, it.SubSlicesPerSlice, it.Preview2D));
        Assert.Single(ir.NoiseFreeProjections!.RowZMm);
    }

    [Fact]
    public void A_generic_kernel_or_a_slice_that_is_not_whole_sub_slices_is_refused_with_the_reason()
    {
        var generic = Assert.Throws<ArgumentException>(() => Pipeline().Run(Request(ReconstructionMethod.SafireStyle, "Standard"), null, Ct));
        Assert.Contains("Siemens-style kernel", generic.Message, StringComparison.Ordinal);
        var slice = Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline().Run(Request(ReconstructionMethod.AdmireStyle, sliceMm: 3.0), null, Ct));
        Assert.Contains("1.25 mm sub-slices", slice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Progress_runs_per_loop_through_the_reconstruct_stage_and_cancel_stops_the_loops()
    {
        var fractions = new List<double>();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var progress = new SyncProgress<PipelineProgress>(p =>
        {
            if (p.Stage != "reconstruct") return;
            fractions.Add(p.Fraction);
            if (p.Fraction > 0.9 && p.Fraction < 1.0) cts.Cancel();
        });
        Assert.ThrowsAny<OperationCanceledException>(() => Pipeline().Run(Request(ReconstructionMethod.SafireStyle), progress, cts.Token));
        // the seed, 2 raw-data loops and Ni ≥ 8 image loops each report inside the iterative image's half of the stage (the HU
        // calibration's FBP has the first half); Cancel at 90 % stops the loops before the stage ends
        Assert.True(fractions.Count(f => f > 0.5 && f < 1.0) >= SiemensStyleIr.BaseImageLoops, $"{fractions.Count(f => f > 0.5 && f < 1.0)} loop reports of {fractions.Count}");
        Assert.DoesNotContain(1.0, fractions);
    }

    [Theory]
    [InlineData(ReconstructionMethod.SafireStyle)]
    [InlineData(ReconstructionMethod.AdmireStyle)]
    public void The_reconstruct_stage_says_which_loop_of_n_runs(ReconstructionMethod method)
    {
        // plan step 8.7 "loop 3 of 10": N = raw-data + image loops of the plan, the loop rising from 1 to N; FBP reports none
        var loops = new List<(int Loop, int Loops)>();
        var progress = new SyncProgress<PipelineProgress>(p =>
        {
            if (p.Stage == "reconstruct" && p.Loops > 0) loops.Add((p.Loop, p.Loops));
        });
        CtAcquisitionResult ir = Pipeline().Run(Request(method), progress, Ct);
        IterativeFingerprint it = ir.Fingerprint.Iterative!;
        int n = it.RawLoops + it.ImageLoops;
        Assert.NotEmpty(loops);
        Assert.All(loops, l => Assert.Equal(n, l.Loops));
        Assert.All(loops, l => Assert.InRange(l.Loop, 1, n));
        Assert.Equal(n, loops[^1].Loop);
        Assert.Equal(Enumerable.Range(1, n), loops.Select(l => l.Loop).Distinct().Order());
        Assert.True(loops.Zip(loops.Skip(1)).All(p => p.Second.Loop >= p.First.Loop), "the loop never goes back within one slice");

        var fbpLoops = 0;
        Pipeline().Run(Request(ReconstructionMethod.Fbp), new SyncProgress<PipelineProgress>(p => fbpLoops += p.Loops), Ct);
        Assert.Equal(0, fbpLoops);
    }
}
