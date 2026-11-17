using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using LibraryScatterModel = Olympus.Simulation.Compute.ScatterModel;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.5b: Preview Image (the shared preview pane, never stored; again 600 ms after a change with Auto Preview; paused while an
/// acquisition uses the CPU) and the set-up estimate (time, raw data, compute, instant CTDIvol from the unit's cached table).
/// </summary>
[Collection(ComputeSetupCollection.Name)]
public class StudyPreviewTests
{
    /// <summary>Pumps the UI thread (with real time passing, for the timers) until <paramref name="done"/> holds.</summary>
    internal static async Task PumpUntil(Func<bool> done, string what)
    {
        for (var i = 0; i < 400 && !done(); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done(), what);
    }

    /// <summary>A fake Preview run: counts the requests and returns the jobs fixture's tiny result.</summary>
    private sealed class FakePreview
    {
        public List<CtAcquisitionRequest> Requests { get; } = [];

        public Task<CtAcquisitionResult?> Run(SimulatedStudy study, CtAcquisitionRequest request)
        {
            Requests.Add(request);
            return Task.FromResult<CtAcquisitionResult?>(JobFixtures.Result(request));
        }
    }

    [AvaloniaFact]
    public async Task Preview_Image_shows_the_Preview_recipe_in_the_preview_pane_and_stores_nothing()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = new StudyScreenViewModel(id);
        var fake = new FakePreview();
        study.RequestPreview = fake.Run;
        Assert.Equal(StudyScreenViewModel.PreviewEmptyText, study.PreviewStatus);
        Assert.True(study.ShowsPreviewPane);

        await study.PreviewImageCommand.ExecuteAsync(null);

        var request = Assert.Single(fake.Requests);
        Assert.Equal("Preview", request.Recipe.Name);
        Assert.NotNull(study.PreviewBitmap);
        Assert.False(study.HasPreviewStatus);
        Assert.Equal("Preview — not stored", StudyScreenViewModel.PreviewLabel);
        Assert.Empty(SimulationManager.Reconstructions(id));
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(id)!.State);
    }

    [AvaloniaFact]
    public async Task With_Auto_Preview_a_change_runs_Preview_Image_once_after_600_ms_and_without_it_never()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { AutoPreview = true });
        var fake = new FakePreview();
        study.RequestPreview = fake.Run;
        Assert.True(study.IsAutoPreview);
        StudyScreenViewModel.AutoPreviewAllowed = true;   // off in the tests by default (T2); this test's previews go to its fake
        try
        {
            study.Setup.MAs.Text = "120";
            study.Setup.MAs.Text = "130";
            Assert.Empty(fake.Requests);   // debounced: nothing at once
            await StudyPreviewTests.PumpUntil(() => fake.Requests.Count > 0, "Auto Preview did not run");
            await Task.Delay(StudyScreenViewModel.AutoPreviewDelay * 2, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(130, Assert.Single(fake.Requests).MAs);

            study.IsAutoPreview = false;
            study.Setup.MAs.Text = "140";
            await Task.Delay(StudyScreenViewModel.AutoPreviewDelay * 2, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(fake.Requests);
        }
        finally { StudyScreenViewModel.AutoPreviewAllowed = false; }
    }

    [AvaloniaFact]
    public async Task Preview_Image_waits_with_Paused_while_an_acquisition_runs_on_the_CPU()
    {
        using var db = TestDatabase.Create();
        var acquisitions = new GatedRunner();
        var previews = new GatedRunner();
        using var jobs = new JobsScope(acquisitions, previews);
        var other = JobFixtures.NewStudy("Other");
        SimulationJobs.EnqueueAcquisition(other, JobFixtures.Request());
        Assert.True(await acquisitions.StartedWithin());
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));

        var run = study.PreviewImageCommand.ExecuteAsync(null);
        await PumpUntil(() => study.PreviewStatus == StudyScreenViewModel.PreviewPausedText, "the preview did not say it was paused");

        acquisitions.Release.Release();
        Assert.True(await previews.StartedWithin());
        previews.Release.Release();
        await PumpUntil(() => run.IsCompleted, "the preview did not finish");
        Assert.NotNull(study.PreviewBitmap);
    }

    [AvaloniaFact]
    public void The_estimate_gives_time_raw_data_and_compute_and_says_when_the_dose_table_is_missing()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));

        Assert.StartsWith("about", study.EstimateTimeText.Replace("under 5 s", "about"));
        // Realistic: 1000 views × 4 slices (one per ACR module, the default) × 896 channels × 4 bytes.
        Assert.Equal(SimulationEstimates.SizeText(1000L * 4 * 896 * 4), study.EstimateRawText);
        Assert.Equal(SimulationEstimates.ComputeText(), study.EstimateComputeText);
        Assert.Equal(StudyScreenViewModel.CtdiUnavailableText, study.CtdiText);
    }

    [AvaloniaFact]
    public void CTDIvol_comes_at_once_from_the_unit_cached_table_labelled_by_the_bowtie_phantom()
    {
        using var db = TestDatabase.Create();
        var unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        // Made-up entries of the one CTDI cache (checkpoint B, F4): body 0.09 mGy/mAs at 120 kV, head twice that.
        // (in this test's own cache folder: TestDatabase gives every test one, T1)
        var cache = new DirectoryNormalisedCtdiCache(SimulationStore.Default.CtdiRoot);
        cache.Put(new NormalisedCtdiTable(SimulationDoseTables.EntryKey(unit, 120, "body"), unit.KeyAtVersion, 40, [new(120, "body", CtdiPhantomSize.Body32, 0.09, 0, 0, 0)]));
        cache.Put(new NormalisedCtdiTable(SimulationDoseTables.EntryKey(unit, 120, "head"), unit.KeyAtVersion, 40, [new(120, "head", CtdiPhantomSize.Head16, 0.18, 0, 0, 0)]));
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));

        // 120 kV is on the grid: 0.09 mGy/mAs × 200 mAs / pitch 1.
        Assert.Equal("CTDIvol,32 18.0 mGy", study.CtdiText);
        study.Setup.Bowtie = "head";
        Assert.Equal("CTDIvol,16 36.0 mGy", study.CtdiText);
        study.Setup.MAs.Text = "100";
        Assert.Equal("CTDIvol,16 18.0 mGy", study.CtdiText);
    }

    [Fact]
    public void The_estimate_scales_with_views_slices_matrix_and_the_scatter_model()
    {
        var unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        CtAcquisitionRequest Request(SimulationRecipe recipe, int slices = 1) => new()
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("water-200@1"), Unit = unit, Kv = 120, MAs = 100, Recipe = recipe,
            SliceZMm = Enumerable.Range(0, slices).Select(i => i * 5.0).ToList(),
        };
        var off = SimulationRecipe.Realistic with { Scatter = LibraryScatterModel.Off };
        var one = SimulationEstimates.Estimate(Request(off), 1e-9);

        Assert.Equal(2 * one.Seconds, SimulationEstimates.Estimate(Request(off, slices: 2), 1e-9).Seconds, 6);
        Assert.Equal(2 * one.Seconds, SimulationEstimates.Estimate(Request(off with { Views = 2000 }), 1e-9).Seconds, 6);
        Assert.Equal(SimulationEstimates.MonteCarloScatterFactor * one.Seconds, SimulationEstimates.Estimate(Request(SimulationRecipe.Realistic), 1e-9).Seconds, 6);
        Assert.True(SimulationEstimates.Estimate(Request(off with { Matrix = 1024 }), 1e-9).Seconds > one.Seconds);
        Assert.Equal(2 * one.RawBytes, SimulationEstimates.Estimate(Request(off, slices: 2), 1e-9).RawBytes);
        Assert.Equal("about 3 min", SimulationEstimates.DurationText(170));
        Assert.Equal("under 5 s", SimulationEstimates.DurationText(2));
    }
}
