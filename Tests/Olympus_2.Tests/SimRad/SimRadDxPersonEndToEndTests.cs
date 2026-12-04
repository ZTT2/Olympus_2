using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// A woman's Sim Med radiographs on the female whole-body phantom, sized to her (D232; explicit: needs the phantom and its labels,
/// OLYMPUS_PERSON_DIR or the data drive, and takes a few minutes). Each film's time and findings go to OLYMPUS_DX_OUT (default
/// <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\dx-person</c>), with the DICOM files.
/// </summary>
public sealed class SimRadDxPersonEndToEndTests
{
    /// <summary>The 2 min DX compute target (Sim Rad DX/MR plan).</summary>
    private static readonly TimeSpan Target = TimeSpan.FromMinutes(2);

    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_DX_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\dx-person";

    [Fact(Explicit = true)]
    public async Task A_womans_films_on_the_whole_body_phantom_at_three_sizes()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtVoxelVolume person;
        using (FileStream f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Person.FileName))) person = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.PersonOrganLabels.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0);
        var modality = new SimRadDx(() => compute, () => person, () => labels);
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        Directory.CreateDirectory(Dir);
        var lines = new List<string> { $"GPU {gpu?.Device.Adapter.DisplayName ?? "none"}" };
        var slow = new List<string>();
        foreach (string key in (Environment.GetEnvironmentVariable("OLYMPUS_DX_STUDIES") ?? "cxr,cxr-pa-lat,pelvis-xr").Split(','))
            foreach (double kg in new[] { 55.0, 80.0, 120.0 })
            {
                SimImagingRequest order = SimRadImagingTests.Request(key, orderId: 5) with
                {
                    Patient = SimPatient.Default with { Sex = PatientSex.Female, WeightKg = kg, HeightCm = 165 },
                };
                string name = string.Create(CultureInfo.InvariantCulture, $"{key}_{kg:0}kg");
                var sw = Stopwatch.StartNew();
                SimImagingResult? result = await modality.MakeAsync(
                    new SimRadJob(order, Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale, Path.Combine(Dir, name)), ct);
                sw.Stop();
                Assert.NotNull(result);
                string line = string.Create(CultureInfo.InvariantCulture, $"{name}: {sw.Elapsed.TotalSeconds:F1} s");
                lines.Add(line);
                lines.Add("  " + result.Findings);
                File.WriteAllLines(Path.Combine(Dir, "timings.txt"), lines);
                if (sw.Elapsed > Target) slow.Add(line);
                Assert.StartsWith("Simulated radiograph of a real adult woman's CT", result.Findings, StringComparison.Ordinal);
            }
        Assert.True(slow.Count == 0, "Over the 2 min target: " + string.Join("; ", slow));
    }
}