using System.Diagnostics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Timing probe for the AP portable chest (Sim Rad DX, phase 0): traces every pixel of a 35 × 43 cm panel at 0.15 mm through the
/// anatomy and writes the timings to %TEMP%/olympus-dx-probe.txt.
/// </summary>
public class AnatomicalDxProbeTests
{
    [Fact(Explicit = true)]
    public void Full_resolution_chest_trace_timing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var lines = new List<string>();
        var sw = Stopwatch.StartNew();
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(AnatomicalPhantom.AdultMale, 1040, 1580);
        CompiledPhantom compiled = CompiledPhantom.Compile(chest, PhantomPlacement.Default);
        lines.Add(FormattableString.Invariant($"Crop z 1040-1580: {chest.AllRegions.Count()} structures, compile {sw.Elapsed.TotalSeconds:F1} s"));

        double backY = compiled.ByPriority.Where(r => !r.Bounds.IsEmpty).Max(r => r.Bounds.Max.Y);
        var tracer = new RadiographTracer(compiled);
        foreach (double pitch in new[] { 0.6, 0.3, 0.15 })
        {
            int cols = (int)Math.Round(350 / pitch), rows = (int)Math.Round(430 / pitch);
            var g = ProjectionGeometry.AnteriorPosterior(new Vec3(0, 0, 0), backY + 15, 1100, pitch, cols, rows);
            var sum = new double[g.PixelCount];
            sw.Restart();
            long tests = tracer.TraceAll(g, (p, _, covered, _, _) => sum[p] = covered, cancellationToken: ct);
            sw.Stop();
            lines.Add(FormattableString.Invariant(
                $"pitch {pitch} mm: {cols} x {rows} = {g.PixelCount / 1e6:F2} M rays, {sw.Elapsed.TotalSeconds:F1} s, {tests / (double)g.PixelCount:F0} region tests per ray, {Environment.ProcessorCount} cores, max covered {sum.Max():F0} mm"));
        }
        // 1 mm voxelisation of the crop, then CPU Monte Carlo scatter onto 4 mm bins.
        Box3 bounds = Box3.Empty;
        foreach (var r in compiled.ByPriority) bounds = bounds.Union(r.Bounds);
        var vg = VoxelGridGeometry.Covering(bounds, 1.0);
        sw.Restart();
        VoxelGrid voxels = new AnatomyVoxeliser(compiled, vg).Build(cancellationToken: ct);
        lines.Add(FormattableString.Invariant($"voxelise 1 mm: {vg.Nx} x {vg.Ny} x {vg.Nz} = {vg.VoxelCount / 1e6:F0} M voxels, {voxels.MixedVoxels.Length / 1e6:F1} M mixed, {sw.Elapsed.TotalSeconds:F1} s"));
        sw.Restart();
        TransportGrid tg = TransportGrid.FromVoxels(voxels, PhantomMaterialLibrary.BuiltIn);
        lines.Add(FormattableString.Invariant($"transport grid: {tg.Materials.Count} materials, {sw.Elapsed.TotalSeconds:F1} s"));
        var geom = ProjectionGeometry.AnteriorPosterior(new Vec3(0, 0, 0), backY + 15, 1100, 4.0, 88, 108);
        var detector = new PlanarScatterDetector(geom.PanelCentre, new Vec3(0, -1, 0), geom.U, geom.V, 4.0, 4.0, 88, 108);
        XraySpectrum spectrum = TungstenSpectra.Unfiltered(90, 12).Filter(13, 2.5);
        var source = new ScatterSource(geom.Source, new Vec3(0, 1, 0), geom.U, geom.V, 1100, 176, 216, ScatterSpectrum.Uniform(spectrum));
        var mc = new MonteCarloScatter(tg, source, detector, ScatterResponses.EnergyIntegrating);
        foreach (int batches in new[] { 16, 128 })
        {
            sw.Restart();
            ScatterTally tally = mc.Run(1, 0, batches, ct);
            sw.Stop();
            double histories = batches * (double)mc.Options.HistoriesPerBatch;
            lines.Add(FormattableString.Invariant($"CPU MC: {histories / 1e3:F0} k histories in {sw.Elapsed.TotalSeconds:F1} s = {histories / sw.Elapsed.TotalSeconds / 1e3:F0} k/s"));
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-dx-probe.txt"), lines);
    }
    [Fact(Explicit = true)]
    public void Chords_through_the_lungs_on_a_pa_ray()
    {
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(AnatomicalPhantom.AdultMale, 1040, 1580);
        CompiledPhantom compiled = CompiledPhantom.Compile(chest, PhantomPlacement.Default);
        Box3 right = Box3.Empty;
        foreach (var r in compiled.ByPriority)
            if (compiled.Labels[r.Label].MaterialKey == "tissue-lung" && r.Bounds.Min.X + r.Bounds.Max.X < 0) right = right.Union(r.Bounds);
        var lines = new List<string> { FormattableString.Invariant($"right lung box {right.Min} - {right.Max}") };
        var tracer = new RadiographTracer(compiled);
        foreach (double fz in new[] { 0.3, 0.5, 0.7 })
        {
            double x = (right.Min.X + right.Max.X) / 2, z = right.Min.Z + fz * (right.Max.Z - right.Min.Z);
            var g = new ProjectionGeometry(new Vec3(x, 1000, z), new Vec3(x, -1000, z), new Vec3(-1, 0, 0), new Vec3(0, 0, -1), 1, 1, 1);
            tracer.TraceAll(g, (_, path, covered, len, w) =>
            {
                var parts = new List<string>();
                for (int m = 0; m < len.Length; m++) if (len[m] > 0.5) parts.Add(FormattableString.Invariant($"{tracer.MaterialKeys[m]} {len[m]:F0}"));
                lines.Add(FormattableString.Invariant($"z frac {fz}: covered {covered:F0} mm: ") + string.Join(", ", parts));
            }, cancellationToken: TestContext.Current.CancellationToken);
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-dx-lung-chords.txt"), lines);
    }
}
