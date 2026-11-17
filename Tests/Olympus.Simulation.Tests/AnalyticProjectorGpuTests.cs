using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Gpu;
using Olympus.Simulation.Gpu.Operators;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 7.2 (GPU tier, explicit): the GPU analytic projector against its CPU twin with the generic unit's 120 kV bowtie spectra and the
/// default 5 × 5 sub-rays over 1000 views — the 200 mm water cylinder, the ACR phantom (one row in each module) and a CSG phantom
/// (difference, intersection, union, a tilted ellipsoid, a rotated and offset placement): every value within 1e-4 of the largest line
/// integral. Then the speed of both on one rotation's worth of rows of the reference job (ACR module 1), third run, compile and
/// transfer included.
/// </summary>
public class AnalyticProjectorGpuTests
{
    private const double RelativeTolerance = 1e-4;
    private const int Views = 1000;
    private const int TimedRuns = 3;
    private const int TimedRows = 8; // eight 0.625 mm rows: the timing scales by rows (a reference job's rotation has 64)

    [Fact(Explicit = true)]
    public void Gpu_projection_matches_the_CPU_within_1e_4_of_the_largest_line_integral()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        var failures = new List<string>();
        foreach ((string name, PhantomDefinition phantom, PhantomPlacement placement, double[] rows) in new[]
        {
            ("water-200", BuiltInDefinitions.Phantoms.Get("water-200@1"), PhantomPlacement.Default, new[] { 0.0 }),
            ("acr-ct-464", BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default, new[] { 0.0, 40.0, 80.0, 120.0 }),
            ("csg-test", CsgPhantom(), new PhantomPlacement(5, -8, 0, 10, PatientOrientation.HeadFirst), new[] { 0.0, 4.0 }),
        })
        {
            var compiled = CompiledPhantom.Compile(phantom, placement);
            ForwardProjectionRequest request = Request(compiled, rows);
            Sinogram onCpu = new CpuForwardProjector(0).Project(request, null, ct);
            var twin = new AnalyticProjectorGpu(gpu, new CpuForwardProjector(0), GpuScenes.For(compiled, GpuScenes.Of(phantom, placement.ToTransform())));
            Sinogram onGpu = twin.Project(request, null, ct);
            Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
            double maxP = onCpu.Values.Max(), maxErr = 0.0;
            long worst = 0;
            for (long i = 0; i < onCpu.Values.Length; i++)
            {
                double e = Math.Abs(onGpu.Values[i] - onCpu.Values[i]);
                if (e > maxErr) (maxErr, worst) = (e, i);
            }
            string line = F($"projector parity {name} ({rows.Length} rows x {Views} views x {onCpu.Channels} ch): max |p_gpu - p_cpu| {maxErr:E2} = {maxErr / maxP:E2} of max p {maxP:F3} (limit {RelativeTolerance:E0}); worst at row {worst / ((long)Views * onCpu.Channels)}, view {worst / onCpu.Channels % Views}, channel {worst % onCpu.Channels}; {twin.LastCpuRecomputedRays} rays recomputed on the CPU; longest submit {twin.LastLongestSubmitMs:F1} ms");
            GpuTestDevice.Report(gpu, line);
            if (maxErr > RelativeTolerance * maxP) failures.Add(line);
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// Deferred from 2.6.0: the projector as the app resolves it (its scene from <see cref="RayCastScene.Of"/>, not the tests' own scene
    /// builder), over three ACR rows in three slabs (slab rows r0 = 0, 1 and 2), against the CPU within 1e-4 of the largest line integral.
    /// </summary>
    [Fact(Explicit = true)]
    public void Production_scene_over_several_slabs_matches_the_CPU_within_1e_4()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        var compiled = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        Assert.NotNull(RayCastScene.Of(compiled));
        ForwardProjectionRequest request = Request(compiled, [0.0, 40.0, 80.0]);
        Sinogram onCpu = new CpuForwardProjector(0).Project(request, null, ct);
        var twin = new AnalyticProjectorGpu(gpu, new CpuForwardProjector(0), RayCastScene.Of) { SlabRowLimit = 1 };

        Sinogram onGpu = twin.Project(request, null, ct);

        Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
        Assert.Equal(ComputeBackend.Gpu, twin.LastCallBackend);
        double maxP = onCpu.Values.Max(), maxErr = 0.0;
        for (long i = 0; i < onCpu.Values.Length; i++) maxErr = Math.Max(maxErr, Math.Abs(onGpu.Values[i] - onCpu.Values[i]));
        string line = F($"projector parity acr-ct-464 via RayCastScene.Of, 3 rows in 3 slabs: max |d| {maxErr:E2} = {maxErr / maxP:E2} of max p {maxP:F3} (limit {RelativeTolerance:E0})");
        GpuTestDevice.Report(gpu, line);
        Assert.True(maxErr <= RelativeTolerance * maxP, line);
    }

    [Fact(Explicit = true)]
    public void Gpu_and_CPU_projection_speed_on_a_rotation_slab_of_the_reference_job()
    {
        GpuDeviceFactory gpu = GpuTestDevice.Require();
        CancellationToken ct = TestContext.Current.CancellationToken;
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        var compiled = CompiledPhantom.Compile(acr, PhantomPlacement.Default);
        RayCastScene scene = GpuScenes.Of(acr, PhantomPlacement.Default.ToTransform());
        double[] rows = Enumerable.Range(0, TimedRows).Select(i => (i - (TimedRows - 1) / 2.0) * 0.625).ToArray();
        ForwardProjectionRequest request = Request(compiled, rows);

        var sw = Stopwatch.StartNew();
        new CpuForwardProjector(0).Project(request, null, ct);
        double cpuS = sw.Elapsed.TotalSeconds, gpuS = 0.0;
        for (int run = 0; run < TimedRuns; run++)
        {
            sw.Restart();
            new AnalyticProjectorGpu(gpu, new CpuForwardProjector(0), GpuScenes.For(compiled, scene)).Project(request, null, ct); // compile, tables and transfer included
            gpuS = sw.Elapsed.TotalSeconds;
        }
        Assert.True(gpu.IsAvailable, "the GPU fell back to the CPU: " + gpu.OffReason);
        GpuTestDevice.Report(gpu, F($"projector speed, ACR module 1, {TimedRows} rows x {Views} views x 896 ch, 5x5 sub-rays, 120 kV (GPU run {TimedRuns}): CPU {cpuS:F1} s ({Environment.ProcessorCount} threads), GPU {gpuS:F2} s, {cpuS / gpuS:F1}x"));
    }

    private static ForwardProjectionRequest Request(CompiledPhantom compiled, double[] rows)
    {
        FanBeamGeometry g = UnitGeometry(Views);
        ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        return new ForwardProjectionRequest(compiled, PhantomMaterialLibrary.BuiltIn, g, spectrum, new ProjectorOptions(), rows);
    }

    /// <summary>Every CSG operation, overlapping priorities, a rotated box pair and a tilted ellipsoid inside a water cylinder.</summary>
    internal static PhantomDefinition CsgPhantom() => new(1, "gpu-csg-test", 1, "GPU CSG test", "", [new PhantomModule("m",
    [
        new PhantomRegion("m/water", CylinderSpec.Circular(200, 100), "water", 0),
        new PhantomRegion("m/ring", new DifferenceSpec(CylinderSpec.Circular(80, 50), CylinderSpec.Circular(50, 60)) { Transform = TransformSpec.At(-40, 20, 0) }, "pmma", 1),
        new PhantomRegion("m/lens", new IntersectionSpec(new SphereSpec(30) { Transform = TransformSpec.At(10, 0, 0) }, new SphereSpec(30) { Transform = TransformSpec.At(-10, 0, 0) })
            { Transform = TransformSpec.At(40, -30, 0) }, "acr-bone-mimic", 2),
        new PhantomRegion("m/cross", new UnionSpec(new BoxSpec(new Vec3(40, 10, 20)), new BoxSpec(new Vec3(10, 40, 20))) { Transform = TransformSpec.RotZ(30, 20, 50, 0) }, "ldpe", 1),
        new PhantomRegion("m/tilted", new EllipsoidSpec(new Vec3(20, 10, 15)) { Transform = new TransformSpec(new Vec3(-30, -40, 2), new Vec3(1, 1, 0), 40) }, "acr-bone-mimic", 3),
        new PhantomRegion("m/overlap", CylinderSpec.Circular(30, 40) with { Transform = TransformSpec.At(-20, 0, 0) }, "ldpe", 2),
    ])]);

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
