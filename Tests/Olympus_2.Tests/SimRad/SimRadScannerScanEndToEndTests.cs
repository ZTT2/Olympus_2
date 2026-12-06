using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Explicit: a scanner-console scan of a short chest range on the real whole-body phantom (D262), planned from its own topogram; writes the
/// series under OLYMPUS_SCANNER_OUT (default the agent scratch folder) and reports the files and the time.
/// </summary>
public class SimRadScannerScanEndToEndTests
{
    private static string Folder => Environment.GetEnvironmentVariable("OLYMPUS_PERSON_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
    private static string Out => Environment.GetEnvironmentVariable("OLYMPUS_SCANNER_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\scanner-scan";

    [Fact(Explicit = true)]
    public async Task A_planned_chest_range_scans_on_the_whole_body_phantom()
    {
        var ct = TestContext.Current.CancellationToken;
        CtVoxelVolume person;
        using (var f = File.OpenRead(Path.Combine(Folder, SimRadVoxelPhantoms.Person.FileName))) person = OvoxFormat.Read(f).Volume;
        var labels = BodyLabels.Load(Path.Combine(Folder, SimRadVoxelPhantoms.PersonOrganLabels.FileName));
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        var kernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "olympus-simrad-ct-kernels"));
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0) { ScatterKernels = kernels };
        var engine = new SimRadCt(() => compute, () => null, () => null, () => null, () => person, () => labels);

        // A 40 mm range over the mid chest: 30 % of the way down the topogram's body, as the console's box would give it.
        var topogram = Topogram.Project(person, TopogramView.AnteriorPosterior, 2, ct);
        var zMid = topogram.ZOfRow(topogram.Height * 0.28);
        var request = new SimRadScannerScanRequest("SCANNER^TEST", 40, true, 63, 165, "ctpa", zMid - 20, zMid + 20);
        if (Directory.Exists(Out)) Directory.Delete(Out, true);
        var sw = Stopwatch.StartNew();
        var folder = await SimRadScannerScan.RunAsync(request, ct, engine, Out);
        sw.Stop();

        Assert.NotNull(folder);
        var files = Directory.GetFiles(folder!, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        Assert.True(File.Exists(SimRadTruth.PathFor(folder!)));
        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture,
            $"{files.Length} files in {folder} in {sw.Elapsed.TotalSeconds:F0} s; GPU {gpu?.Device.Adapter.DisplayName ?? "none"}"));
    }
}
