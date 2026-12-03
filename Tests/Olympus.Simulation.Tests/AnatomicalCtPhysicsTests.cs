using System.Globalization;
using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// A Preview CT of the anatomical phantom's lower chest (D161): the run must fit Sim Med's two-minute budget for "no images yet", and
/// liver, fat and muscle must read close to their reference-spectrum CT numbers. The slice (float32 HU, row-major) and a report go
/// to %TEMP%/olympus-anatomy-ct.raw and olympus-anatomy-ct.txt.
/// </summary>
public class AnatomicalCtPhysicsTests
{
    private const double Kv = 120.0;
    private const double ToleranceHu = 30.0;   // anatomy: beam hardening and scatter through a real torso, not a 20 cm cylinder
    private const double RoiMm = 4.0;
    private const double FovMm = 400.0;   // an adult torso is about 330 mm wide; 250 mm truncates it

    [Fact(Explicit = true)]
    public void Preview_of_the_lower_chest_is_fast_and_reads_tissue_ct_numbers()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        PhantomDefinition chest = AnatomicalPhantoms.ToPhantomDefinition(AnatomicalPhantom.AdultMale, 1090, 1210);
        var compile = Stopwatch.StartNew();
        CompiledPhantom compiled = CompiledPhantom.Compile(chest, PhantomPlacement.Default);
        compile.Stop();

        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        var request = new CtAcquisitionRequest
        {
            Phantom = chest, Unit = Unit, Kv = Kv, MAs = 200, Recipe = SimulationRecipe.Preview, FieldOfViewMm = FovMm, Kernel = FbpKernel.Standard, Seed = 1,
        };
        var run = Stopwatch.StartNew();
        CtAcquisitionResult result = pipeline.Run(request, null, ct);
        run.Stop();

        CtImageVolume v = result.Volume;
        var grid = ReconstructionGrid.ForFieldOfView(v.Columns, FovMm);
        var lines = new List<string>
        {
            FormattableString.Invariant($"Lower chest (z 1090-1210 mm, {chest.AllRegions.Count()} structures), Preview, {Kv} kV, {Environment.ProcessorCount} cores: compile {compile.Elapsed.TotalSeconds:F1} s, run {run.Elapsed.TotalSeconds:F1} s"),
            FormattableString.Invariant($"Image {v.Columns} x {v.Rows}, FOV {FovMm} mm"),
        };
        var failures = new List<string>();
        int slice = v.SliceCount / 2;
        double z = v.SliceCentresZMm[slice];
        // What the scan plane is made of (2 mm grid inside the FOV), largest first: shows which structures win the overlaps.
        var areas = new Dictionary<string, int>();
        for (double y = -FovMm / 2; y < FovMm / 2; y += 2)
            for (double x = -FovMm / 2; x < FovMm / 2; x += 2)
            {
                string key = compiled.Labels[compiled.LabelAt(new Vec3(x, y, z))].MaterialKey;
                areas[key] = areas.GetValueOrDefault(key) + 1;
            }
        lines.Add("Plane z " + z.ToString("F1", CultureInfo.InvariantCulture) + " mm (cm2): " + string.Join(", ",
            areas.OrderByDescending(kv => kv.Value).Take(14).Select(kv => FormattableString.Invariant($"{kv.Key} {kv.Value * 0.04:F0}"))));
        foreach (string tissue in new[] { "liver", "adipose", "muscle-skeletal" })
        {
            (double X, double Y)? at = FindSolid(compiled, "tissue-" + tissue, RoiMm + 2, z);
            if (at is not { } p) { lines.Add($"{tissue}: no {RoiMm + 2} mm patch found in the scan plane"); continue; }
            double hu = RoiMean(v.Hu, grid, p.X, p.Y, RoiMm, slice);
            double reference = CtNumberReference.Hu(PhantomMaterialLibrary.BuiltIn.Resolve("tissue-" + tissue), Kv);
            string line = FormattableString.Invariant($"{tissue} at ({p.X:F0}, {p.Y:F0}): {hu:F1} HU, reference {reference:F1} HU, diff {hu - reference:F1}");
            lines.Add(line);
            if (Math.Abs(hu - reference) > ToleranceHu) failures.Add(line);
        }
        string dir = Path.GetTempPath();
        File.WriteAllLines(Path.Combine(dir, "olympus-anatomy-ct.txt"), lines);
        using (var w = new BinaryWriter(File.Create(Path.Combine(dir, "olympus-anatomy-ct.raw"))))
        {
            w.Write(v.Columns);
            w.Write(v.Rows);
            for (int i = 0; i < v.Columns * v.Rows; i++) w.Write(v.Hu[slice * v.Columns * v.Rows + i]);
        }
        Assert.True(run.Elapsed < TimeSpan.FromMinutes(2), $"Run took {run.Elapsed.TotalSeconds:F0} s (Sim Med waits 2 min).");
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>A point in the plane <paramref name="z"/> where a square of half-side <paramref name="radiusMm"/> is all <paramref name="material"/>.</summary>
    private static (double X, double Y)? FindSolid(CompiledPhantom phantom, string material, double radiusMm, double z)
    {
        for (double r = 0; r < FovMm / 2 - 10; r += 6)
            for (double a = 0; a < 2 * Math.PI; a += Math.PI / 12)
            {
                double x = r * Math.Cos(a), y = r * Math.Sin(a);
                bool all = true;
                for (double dx = -radiusMm; dx <= radiusMm && all; dx += radiusMm)
                    for (double dy = -radiusMm; dy <= radiusMm && all; dy += radiusMm)
                        all = phantom.Labels[phantom.LabelAt(new Vec3(x + dx, y + dy, z))].MaterialKey == material;
                if (all) return (x, y);
            }
        return null;
    }
}
