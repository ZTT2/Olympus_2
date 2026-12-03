using System.Diagnostics;
using Olympus.Simulation.Compute;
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
            int files = Directory.GetFiles(result.SeriesReference, "*.dcm").Length;
            string line = $"{study.Key}: {files} slices in {sw.Elapsed.TotalSeconds:F1} s -> {result.SeriesReference}";
            lines.Add(line);
            if (sw.Elapsed >= TargetPerStudy) slow.Add(line);
            Assert.True(files > 20, line);
        }
        File.WriteAllLines(Path.Combine(userTemp, "olympus-simrad-ct.txt"), lines);
        Assert.True(slow.Count == 0, "Over the 90 s budget per study: " + string.Join("; ", slow));
    }
}
