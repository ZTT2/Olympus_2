using System.Text.Json;
using FellowOakDicom;
using Olympus.Simulation.Io;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 4.4 end to end with the real pipeline on the CPU: a small water phantom through a Preview-sized Realistic recipe ends as a
/// Complete study with raw data, a reconstruction row and DICOM files carrying every SIMULATED marker.
/// </summary>
public class SimulationJobsEndToEndTests
{
    /// <summary>
    /// The Realistic recipe at Preview size: a 64² matrix, 90 views, one sub-ray each way and spectral quadrature, so the run takes seconds;
    /// scatter off (the Monte Carlo and the unit's scatter kernel tables take minutes; the library's physics tests cover them).
    /// </summary>
    private static readonly SimulationRecipe SmallRealistic = SimulationRecipe.Realistic with
    {
        Matrix = 64, Views = 90, DetectorSubRays = 1, FocalSpotSubRays = 1, UseSpectralQuadrature = true,
        Scatter = Olympus.Simulation.Compute.ScatterModel.Off,
    };

    [Fact]
    public void A_real_acquisition_ends_Complete_with_raw_data_a_reconstruction_and_marked_DICOM_files()
    {
        using var db = TestDatabase.Create();
        using var jobs = new JobsScope();   // the app's runners: the pipeline over the disk stage cache
        var study = NewStudy("Water end to end");
        var request = Request() with { Recipe = SmallRealistic, Seed = 5 };

        SimulationJobs.EnqueueAcquisition(study, request);
        Assert.True(SimulationJobs.WaitForIdle(TimeSpan.FromMinutes(5)), "the acquisition did not finish");

        var stored = SimulationManager.Get(study.Id)!;
        Assert.True(stored.State == SimulatedStudyState.Complete, $"state {stored.State}: {stored.Error}");
        Assert.True(stored.DurationSeconds > 0);
        using (var fingerprint = JsonDocument.Parse(stored.FingerprintJson!))
            Assert.Equal("Realistic", fingerprint.RootElement.GetProperty("recipe").GetString());

        var store = SimulationStore.Default;
        var rawFile = Path.Combine(store.RawDataFolder(study.Uid), SimulationJobs.RawDataFileName);
        Assert.Equal(new FileInfo(rawFile).Length, stored.RawBytes);
        using (var stream = File.OpenRead(rawFile))
        {
            var raw = OsimReader.Read(stream);
            Assert.Equal(SmallRealistic.Views, raw.Views);
            using var meta = JsonDocument.Parse(raw.MetadataJson);
            Assert.Equal("raw-data", meta.RootElement.GetProperty("kind").GetString());
            Assert.Equal(5UL, meta.RootElement.GetProperty("seed").GetUInt64());
        }

        var reconstruction = Assert.Single(SimulationManager.Reconstructions(study.Id));
        Assert.True(reconstruction.IsDefault);
        Assert.Equal(SimulationStore.StoredReconstructionPath(reconstruction.Uid), reconstruction.Path);
        var folder = store.ReconstructionFolder(reconstruction.Uid);
        Assert.Equal(Path.Combine(GlobalConfig.assetsRoot, "Simulation", "Studies", reconstruction.Uid), folder);
        var files = Directory.GetFiles(folder, "*.dcm");
        Assert.Equal(reconstruction.FileCount, files.Length);
        Assert.Equal(files.Sum(f => new FileInfo(f).Length), reconstruction.SizeBytes);
        foreach (var file in files)
        {
            var ds = DicomFile.Open(file, FileReadOption.ReadAll).Dataset;
            SimulationDicomFixture.AssertEveryMarker(ds, request.Unit.Name, stored.FingerprintJson!);
            Assert.Equal(SmallRealistic.Matrix, ds.GetSingleValue<ushort>(DicomTag.Columns));
            // plan 5.4b: the dose fields of the technique (CTDIvol,32 of the body bowtie from the unit's CTDI table, 100 mAs over 1 s)
            Assert.InRange(ds.GetSingleValue<double>(DicomTag.CTDIvol), 0.06 * request.MAs, 0.12 * request.MAs);
            Assert.Equal("113691", ds.GetSequence(DicomTag.CTDIPhantomTypeCodeSequence).Items[0].GetSingleValue<string>(DicomTag.CodeValue));
            Assert.Equal(100, ds.GetSingleValue<int>(DicomTag.XRayTubeCurrent));
            Assert.Equal(40.0, ds.GetSingleValue<double>(DicomTag.TotalCollimationWidth));
        }

        Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, study.Uid)));
        // The stage results went to the disk cache (sinograms, the volume and the calibration; the detector stage as a stage file), and
        // the CTDI table to its folder.
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(store.CacheRoot, DiskStageCache.FolderName), "*.osim"));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(store.CacheRoot, DiskStageCache.FolderName), "*.ostage"));
        Assert.NotEmpty(Directory.GetFiles(store.CtdiRoot, "*.ctdi.json"));
    }

    [Fact]
    public async Task A_real_Preview_Image_keeps_its_stages_in_memory_and_writes_nothing_to_the_disk_cache()
    {
        using var db = TestDatabase.Create();
        using var jobs = new JobsScope();   // the app's runners
        var stages = SimulationStore.Default.StagesRoot;
        string[] Files() => Directory.Exists(stages) ? Directory.GetFiles(stages) : [];
        var before = Files();

        var result = await SimulationJobs.RequestPreview(NewStudy("Previewed for real"), Request() with { Seed = 7 })
            .WaitAsync(TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(before, Files());
    }
}
