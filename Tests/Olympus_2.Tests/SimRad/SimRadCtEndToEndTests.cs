using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Sim Med CT orders made for real (explicit: about a minute): every series must be ready within 90 s (Sim Med waits 5 minutes for CT), as a
/// full set of DICOM files. The series and a timing report (olympus-simrad-ct.txt) go to the user's own temp folder (the test
/// environment redirects TEMP to a folder it deletes), so they can be looked at afterwards.
/// </summary>
public sealed class SimRadCtEndToEndTests
{
    /// <summary>Our budget per CT study: well inside Sim Med's CT wait, so a run never stalls on it.</summary>
    private static readonly TimeSpan TargetPerStudy = TimeSpan.FromSeconds(90);

    [Fact(Explicit = true)]
    public async Task Every_ct_study_is_ready_inside_sim_meds_wait()
    {
        string userTemp = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
            : Path.GetTempPath();
        string root = Path.Combine(userTemp, "olympus-simrad-ct");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var provider = new SimRadImaging(root, [new SimRadCt(() => ComputeOptions.Default)]);
        var lines = new List<string>();
        var slow = new List<string>();
        foreach (ImagingStudy study in ImagingStudies.All.Where(s => s.Modality == "CT"))
        {
            var sw = Stopwatch.StartNew();
            SimImagingResult? result = await provider.MakeImagesAsync(SimRadImagingTests.Request(study.Key), TestContext.Current.CancellationToken);
            sw.Stop();
            Assert.NotNull(result);
            int files = Directory.GetFiles(result.SeriesReference, "*.dcm", SearchOption.AllDirectories).Length; // a trauma study on the real body has two series (D208)
            string line = $"{study.Key}: {files} slices in {sw.Elapsed.TotalSeconds:F1} s -> {result.SeriesReference}";
            lines.Add(line);
            if (sw.Elapsed >= TargetPerStudy) slow.Add(line);
            Assert.True(files > 20, line);
        }
        File.WriteAllLines(Path.Combine(userTemp, "olympus-simrad-ct.txt"), lines);
        Assert.True(slow.Count == 0, "Over the 90 s budget per study: " + string.Join("; ", slow));
    }

    /// <summary>
    /// A CT head order on the real head (D178; explicit: needs the downloaded phantom, OLYMPUS_OVOX or the data drive): within the same
    /// 90 s budget. The series goes to olympus-simrad-ct-head and the timing to olympus-simrad-ct-head.txt in the user's temp folder.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task A_ct_head_on_the_real_head_is_ready_inside_sim_meds_wait()
    {
        string path = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\cq500-ct-98-head-6.ovox";
        Assert.True(File.Exists(path), $"no phantom at {path}");
        var load = Stopwatch.StartNew();
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(path)) head = OvoxFormat.Read(f).Volume;
        load.Stop();
        string userTemp = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
            : Path.GetTempPath();
        string root = Path.Combine(userTemp, "olympus-simrad-ct-head");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var provider = new SimRadImaging(root, [new SimRadCt(() => ComputeOptions.Default, () => head)]);

        var sw = Stopwatch.StartNew();
        SimImagingResult? result = await provider.MakeImagesAsync(SimRadImagingTests.Request("ct-head"), TestContext.Current.CancellationToken);
        sw.Stop();

        Assert.NotNull(result);
        int files = Directory.GetFiles(result.SeriesReference, "*.dcm").Length;
        string line = $"ct-head on {head.KeyAtVersion}: {files} slices in {sw.Elapsed.TotalSeconds:F1} s (load {load.Elapsed.TotalSeconds:F1} s) -> {result.SeriesReference}";
        File.WriteAllText(Path.Combine(userTemp, "olympus-simrad-ct-head.txt"), line);
        Assert.StartsWith(SimRadCt.VoxelHeadNoteStart, result.Findings, StringComparison.Ordinal);
        Assert.True(files > 20, line);
        Assert.True(sw.Elapsed < TargetPerStudy, line);
    }

    /// <summary>
    /// The contrast abdomen and pelvis and the trauma CT on the real body (D208; explicit: needs the phantom, OLYMPUS_BODY_OVOX or the data
    /// drive): timings to olympus-simrad-ct-body.txt and the series to olympus-simrad-ct-body in the user's temp folder.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Ct_body_orders_on_the_real_body_are_ready_inside_sim_meds_wait()
    {
        string path = Environment.GetEnvironmentVariable("OLYMPUS_BODY_OVOX") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\ratic-12358-body-2.ovox";
        Assert.True(File.Exists(path), $"no phantom at {path}");
        var load = Stopwatch.StartNew();
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(path)) body = OvoxFormat.Read(f).Volume;
        load.Stop();
        string userTemp = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
            : Path.GetTempPath();
        // OLYMPUS_SIMRAD_OUT: another folder for the series and the timings (e.g. on a data drive)
        string outDir = Environment.GetEnvironmentVariable("OLYMPUS_SIMRAD_OUT") ?? userTemp;
        string root = Path.Combine(outDir, "olympus-simrad-ct-body");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        // D219: every body order takes the body to its phase with the organ labels that sit beside it
        BodyLabels labels = BodyLabels.Load(Path.Combine(Path.GetDirectoryName(path)!, SimRadVoxelPhantoms.BodyOrganLabels.FileName));
        // as the app runs it (D221): this computer's GPU when it has one (the tests' module initializer turns the app's probe off, so it is
        // opened here; OLYMPUS_GPU=0 keeps the CPU) and the scatter kernel tables kept on disk between runs (OLYMPUS_SCATTER_KERNELS, or
        // the user's temp folder), so only the first run ever builds them
        using Olympus.Simulation.Gpu.GpuDeviceFactory? gpu = Environment.GetEnvironmentVariable("OLYMPUS_GPU") != "0"
            && Olympus.Simulation.Gpu.DawnGpuDevice.Create() is { } device ? new Olympus.Simulation.Gpu.GpuDeviceFactory(device) : null;
        var kernels = new Olympus.Simulation.Physics.Ct.DirectoryScatterKernelCache(Environment.GetEnvironmentVariable("OLYMPUS_SCATTER_KERNELS")
            ?? Path.Combine(userTemp, "olympus-simrad-ct-kernels"));
        var compute = new ComputeOptions(gpu is null ? ComputePolicy.CpuOnly : ComputePolicy.Auto, gpu, 0) { ScatterKernels = kernels };
        var provider = new SimRadImaging(root, [new SimRadCt(() => compute, () => null, () => body, () => labels)]);
        var lines = new List<string> { $"load {body.KeyAtVersion}: {load.Elapsed.TotalSeconds:F1} s; GPU {gpu?.Device.Adapter.DisplayName ?? "none"}" };
        var slow = new List<string>();
        foreach (string key in (Environment.GetEnvironmentVariable("OLYMPUS_BODY_STUDIES") ?? "ct-abdomen,ct-trauma,ct-abdomen-nc").Split(','))
        {
            var sw = Stopwatch.StartNew();
            SimImagingResult? result = await provider.MakeImagesAsync(SimRadImagingTests.Request(key), TestContext.Current.CancellationToken);
            sw.Stop();
            Assert.NotNull(result);
            int files = Directory.GetFiles(result.SeriesReference, "*.dcm", SearchOption.AllDirectories).Length;
            string line = $"{key}: {files} slices in {sw.Elapsed.TotalSeconds:F1} s -> {result.SeriesReference}";
            lines.Add(line);
            if (sw.Elapsed >= TargetPerStudy) slow.Add(line);
            // D219: the findings name the phase (the labels come from the data folder, as in the app)
            Assert.StartsWith(key == "ct-abdomen-nc" ? "Simulated non-contrast CT" : SimRadCt.VoxelBodyNoteStart, result.Findings, StringComparison.Ordinal);
            Assert.True(files > 100, line);
        }
        File.WriteAllLines(Path.Combine(outDir, "olympus-simrad-ct-body.txt"), lines);
        Assert.True(slow.Count == 0, "Over the 90 s budget per study: " + string.Join("; ", slow));
    }
}
