using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Sim Med radiograph and MR orders made for real through the provider (explicit, a few minutes): every DX study inside Sim Med's DX wait
/// (5 minutes, D243), the stroke MR on BrainWeb subject 04 (OLYMPUS_BRAINWEB_DIR, default the data folder's RealAnatomy\brain) inside its MR
/// wait (10 minutes), as full sets of DICOM files. The images and a timing report (olympus-simrad-dx-mr.txt) go to the user's own temp
/// folder (the test environment redirects TEMP to a folder it deletes), so they can be looked at afterwards.
/// </summary>
public sealed class SimRadDxMrEndToEndTests(ITestOutputHelper output)
{
    private static string UserTemp => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
        : Path.GetTempPath();

    private void Report(string line)
    {
        output.WriteLine(line);
        File.AppendAllLines(Path.Combine(UserTemp, "olympus-simrad-dx-mr.txt"), [line]);
    }

    [Fact(Explicit = true)]
    public async Task Every_dx_study_is_ready_inside_sim_meds_wait()
    {
        string root = Path.Combine(UserTemp, "olympus-simrad-dx");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var provider = new SimRadImaging(root, [new SimRadDx(() => ComputeOptions.Default)]);
        foreach (ImagingStudy study in ImagingStudies.All.Where(s => s.Modality == "DX"))
        {
            var sw = Stopwatch.StartNew();
            SimImagingResult? result = await provider.MakeImagesAsync(SimRadImagingTests.Request(study.Key), TestContext.Current.CancellationToken);
            sw.Stop();
            Assert.NotNull(result);
            string[] views = Directory.GetDirectories(result.SeriesReference);
            Report($"{study.Key}: {views.Length} views in {sw.Elapsed.TotalSeconds:F1} s -> {result.SeriesReference}");
            Assert.Equal(SimRadDx.ViewsFor(study).Count, views.Length);
            Assert.All(views, v => Assert.Equal(3, Directory.GetFiles(v, "*.dcm", SearchOption.AllDirectories).Length));
            Assert.True(sw.Elapsed < SimImagingContract.TimeoutFor("DX"), $"{study.Key} took {sw.Elapsed.TotalSeconds:F0} s");
        }
    }

    [Fact(Explicit = true)]
    public async Task The_stroke_mr_is_ready_inside_sim_meds_wait()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        var brain = new SimRadBrainWeb(folder);
        Assert.Empty(brain.Missing());
        string root = Path.Combine(UserTemp, "olympus-simrad-mr");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var provider = new SimRadImaging(root, [new SimRadMr(brain.LoadOrStartDownload)]);

        var sw = Stopwatch.StartNew();
        SimImagingRequest order = SimRadImagingTests.Request("mri-stroke") with { Complications = [ComplicationKind.IschaemicStroke, ComplicationKind.IntracranialHaemorrhage] }; // the stroke scenario after lytics
        SimImagingResult? result = await provider.MakeImagesAsync(order, TestContext.Current.CancellationToken);
        sw.Stop();

        Assert.NotNull(result);
        string[] series = Directory.GetDirectories(result.SeriesReference);
        Report($"mri-stroke: {series.Length} series, {series.Sum(s => Directory.GetFiles(s, "*.dcm").Length)} images in {sw.Elapsed.TotalSeconds:F1} s -> {result.SeriesReference}");
        Assert.True(series.Length >= 5);
        Assert.True(sw.Elapsed < SimImagingContract.TimeoutFor("MR"), $"took {sw.Elapsed.TotalSeconds:F0} s");
    }
}
