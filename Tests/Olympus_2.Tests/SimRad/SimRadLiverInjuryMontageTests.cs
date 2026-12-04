using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Liver injuries and free blood painted into the voxel body (<see cref="BodyLesions"/>, D209) and scanned with Sim Med's body recipe
/// (explicit: needs the phantom and its labels, OLYMPUS_OVOX and OLYMPUS_BODY_LABELS). Writes the simulated slices (float32 HU, raw,
/// columns x rows) at OLYMPUS_BODY_Z (table mm) for each OLYMPUS_BODY_INJURIES entry ("tag|L&lt;grade&gt;,H&lt;mL&gt;;…") to
/// OLYMPUS_MONTAGE_DIR.
/// </summary>
public sealed class SimRadLiverInjuryMontageTests
{
    private const string DefaultOvox = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\ratic-12358-body-2.ovox";

    [Fact(Explicit = true)]
    public void Painted_liver_injuries_through_the_ct_body_recipe()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        string labelsPath = Environment.GetEnvironmentVariable("OLYMPUS_BODY_LABELS") ?? Path.Combine(Path.GetDirectoryName(ovox)!, "ratic-12358-body-1.labels15.nii.gz");
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? Path.Combine(Path.GetTempPath(), "olympus-liver-sim");
        string spec = Environment.GetEnvironmentVariable("OLYMPUS_BODY_INJURIES") ?? "plain|;g3|L3;g5|L5;hp1000|H1000";
        double[] zs = [.. (Environment.GetEnvironmentVariable("OLYMPUS_BODY_Z") ?? "1632,1675,1361").Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture))];
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(labelsPath);
        Directory.CreateDirectory(dir);
        var lines = new List<string>();
        foreach (string entry in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split('|');
            var injuries = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s[0] == 'L' ? (BodyInjury)new LiverLaceration(int.Parse(s[1..], CultureInfo.InvariantCulture))
                    : new Haemoperitoneum(double.Parse(s[1..], CultureInfo.InvariantCulture))).ToList();
            PaintedBody painted = BodyLesions.Paint(body, labels, injuries);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            CtAcquisitionRequest request = SimRadCt.VoxelBodyAcquisition(painted.Volume, 1) with { SliceZMm = zs };
            CtImageVolume v = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, ct).Volume;
            int n = v.Columns * v.Rows;
            for (int s = 0; s < v.SliceCount; s++)
            {
                var bytes = new byte[n * sizeof(float)];
                Buffer.BlockCopy(v.Hu, s * n * sizeof(float), bytes, 0, bytes.Length);
                File.WriteAllBytes(Path.Combine(dir, string.Create(CultureInfo.InvariantCulture, $"{parts[0]}_z{v.SliceCentresZMm[s]:F0}.f32")), bytes);
            }
            string measures = string.Join("; ", painted.Measures.Select(m => m.VolumeMl.ToString("F0", CultureInfo.InvariantCulture) + " mL"));
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{parts[0]}: {v.Columns}x{v.Rows}, simulated in {clock.Elapsed.TotalSeconds:F0} s; {measures}"));
            Assert.Equal(zs.Length, v.SliceCount);
        }
        File.WriteAllLines(Path.Combine(dir, "sim.txt"), lines);
    }
}
