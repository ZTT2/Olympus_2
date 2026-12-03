using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The first "look twice" check (sim-rad-real-anatomy-plan, phase 2): CQ500-CT-98's thin 0.625 mm head scan as a voxel phantom, simulated
/// at the scanner's own 5 mm head protocol (120 kV, 5 mm, 247 mm field, standard kernel; noise and scatter off), so the result can be set
/// beside the scanner's real 5 mm images of the same person. Explicit: it needs the downloaded phantom (OLYMPUS_OVOX, or the data drive).
/// Writes each slice as float32 HU (row-major, display rows top = anterior) plus a JSON index to %LOCALAPPDATA%\Temp\olympus-voxel-ll.
/// Diagnostics (D170): OLYMPUS_LL_NOBONE=1 turns the bone correction off (…-nobone), OLYMPUS_LL_THIN=1 simulates 0.625 mm slices (…-thin); OLYMPUS_LL_KERNEL=<name> another kernel (default HeadStandard, D171).
/// </summary>
public class VoxelHeadLikeForLikeTests
{
    private const string DefaultOvox = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\cq500-ct-98-head.ovox";
    private static readonly double[] SliceZMm = [-19.0, 21.0, 51.0, 81.0]; // the real 5 mm series' positions: posterior fossa, orbits, ventricles, upper brain

    [Fact(Explicit = true)]
    public void Cq500_98_simulated_at_its_own_5_mm_protocol()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string path = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        Assert.True(File.Exists(path), $"no phantom at {path}");
        var clock = Stopwatch.StartNew();
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(path)) head = OvoxFormat.Read(f).Volume;
        TimeSpan load = clock.Elapsed;

        var request = new CtAcquisitionRequest
        {
            Phantom = new PhantomDefinition(1, head.Key, head.Version, "CQ500-CT-98 head", "", [new PhantomModule("patient", [])]),
            VoxelBase = head,
            Unit = Unit,
            Kv = 120,
            MAs = 127,
            SliceZMm = SliceZMm,
            SliceThicknessMm = Environment.GetEnvironmentVariable("OLYMPUS_LL_THIN") == "1" ? 0.625 : 5.0,
            FieldOfViewMm = 247.0,
            Kernel = Environment.GetEnvironmentVariable("OLYMPUS_LL_KERNEL") is { Length: > 0 } kn ? FbpKernel.ByName(kn) : FbpKernel.HeadStandard,
            Recipe = SimulationRecipe.Realistic with { Scatter = ScatterModel.Off, QuantumNoise = false, CentralSliceOnly = false, SliceProfile = SliceProfileShape.Gaussian,
                BoneBeamHardeningCorrection = Environment.GetEnvironmentVariable("OLYMPUS_LL_NOBONE") != "1" },
        };
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        clock.Restart();
        CtImageVolume v = pipeline.Run(request, null, ct).Volume;
        TimeSpan run = clock.Elapsed;

        string dir = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "Temp", Environment.GetEnvironmentVariable("OLYMPUS_LL_NOBONE") == "1" ? "olympus-voxel-ll-nobone" : Environment.GetEnvironmentVariable("OLYMPUS_LL_THIN") == "1" ? "olympus-voxel-ll-thin" : "olympus-voxel-ll");
        Directory.CreateDirectory(dir);
        int n = v.Columns * v.Rows;
        for (int s = 0; s < v.SliceCount; s++)
        {
            var bytes = new byte[n * sizeof(float)];
            Buffer.BlockCopy(v.Hu, s * n * sizeof(float), bytes, 0, bytes.Length);
            File.WriteAllBytes(Path.Combine(dir, string.Create(CultureInfo.InvariantCulture, $"slice_{v.SliceCentresZMm[s]:+0.0;-0.0}.f32")), bytes);
        }
        File.WriteAllText(Path.Combine(dir, "index.json"), JsonSerializer.Serialize(new
        {
            v.Columns, v.Rows, v.FieldOfViewMm, SliceZMm = v.SliceCentresZMm, v.PixelSpacingMm, FirstX = v.FirstPixelCentreMm.X, FirstY = v.FirstPixelCentreMm.Y, v.SliceThicknessMm, LoadSeconds = load.TotalSeconds, RunSeconds = run.TotalSeconds,
            Phantom = head.KeyAtVersion, head.ContentHash,
        }));
        TestContext.Current.SendDiagnosticMessage($"load {load.TotalSeconds:F1} s, run {run.TotalSeconds:F1} s, written to {dir}");
        Assert.Equal(SliceZMm.Length, v.SliceCount);
    }

    /// <summary>
    /// D173: the slice profile weighted on the basis images (one projection per slice) against every row projected and combined after
    /// the log, on the same four 5 mm slices (Realistic, noise and scatter off). Reports brain mean, head RMS, max and bone mass
    /// differences per slice to olympus-voxel-profile-basis.txt in the user's temp folder.
    /// </summary>
    [Fact(Explicit = true)]
    public void Profile_on_the_basis_images_matches_every_row()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string path = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        Assert.True(File.Exists(path), $"no phantom at {path}");
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(path)) head = OvoxFormat.Read(f).Volume;
        CtAcquisitionRequest Request(bool basis) => new()
        {
            Phantom = new PhantomDefinition(1, head.Key, head.Version, "CQ500-CT-98 head", "", [new PhantomModule("patient", [])]),
            VoxelBase = head, Unit = Unit, Kv = 120, MAs = 127, SliceZMm = SliceZMm, SliceThicknessMm = 5.0, FieldOfViewMm = 247.0,
            Kernel = FbpKernel.HeadStandard,
            Recipe = SimulationRecipe.Realistic with { Scatter = ScatterModel.Off, QuantumNoise = false, CentralSliceOnly = false,
                SliceProfile = SliceProfileShape.Gaussian, SliceProfileInBasis = basis },
        };
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        var clock = Stopwatch.StartNew();
        CtImageVolume exact = pipeline.Run(Request(false), null, ct).Volume;
        TimeSpan exactTime = clock.Elapsed;
        clock.Restart();
        CtImageVolume basis = pipeline.Run(Request(true), null, ct).Volume;
        TimeSpan basisTime = clock.Elapsed;

        var lines = new List<string> { $"every row {exactTime.TotalSeconds:F1} s, basis {basisTime.TotalSeconds:F1} s" };
        int n = exact.Columns * exact.Rows;
        double worstBrain = 0, worstBone = 0;
        for (int s = 0; s < exact.SliceCount; s++)
        {
            double brainSum = 0, headSq = 0, max = 0, boneE = 0, boneB = 0;
            int brainN = 0, headN = 0;
            for (int i = 0; i < n; i++)
            {
                double e = exact.Hu[s * n + i], b = basis.Hu[s * n + i], d = b - e;
                if (e > -500) { headSq += d * d; headN++; max = Math.Max(max, Math.Abs(d)); }
                if (e is > 15 and < 60) { brainSum += d; brainN++; }
                if (e > 300) { boneE += e; boneB += b; }
            }
            double brain = brainN > 0 ? brainSum / brainN : 0, bone = boneE > 0 ? 100.0 * (boneB - boneE) / boneE : 0;
            worstBrain = Math.Max(worstBrain, Math.Abs(brain));
            worstBone = Math.Max(worstBone, Math.Abs(bone));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"z {exact.SliceCentresZMm[s]:+0;-0}: brain mean {brain:+0.00;-0.00} HU, head RMS {Math.Sqrt(headSq / Math.Max(1, headN)):F2} HU, max {max:F1} HU, bone mass {bone:+0.00;-0.00} %"));
        }
        string userTemp = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "Temp");
        File.WriteAllLines(Path.Combine(userTemp, "olympus-voxel-profile-basis.txt"), lines);
        TestContext.Current.SendDiagnosticMessage(string.Join(" | ", lines));
        Assert.True(worstBrain < 1.0 && worstBone < 1.0, string.Join(" | ", lines));
    }
}
