using Avalonia.Headless.XUnit;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Simulation;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using ShadUI;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// WP-20 baselines for the pages of Phase 2: QC and Follow-ups (WP-23), Studies and the study screen (WP-23, WP-26), a Set-up edit and a job
/// progress tick (WP-26), site-card photos (WP-24) and the floorplan (WP-25). Explicit: the default `dotnet test` skips them. Run (after
/// `dotnet build -c Release`), one class at a time (the facts share the process-wide test database setting):
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.BaselinePagesTests" -diagnostics
/// </summary>
public sealed class BaselinePagesTests : IDisposable
{
    private readonly TestDatabase _db;

    public BaselinePagesTests()
    {
        _db = TestDatabase.Create(includeSuites: false);
        TestUsers.SignInAsAdmin(_db);
        TestEnvironment.UseInvariantNumbers();
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    // ------------------------------------------------------------------ WP-23

    [AvaloniaFact(Explicit = true)]
    public void Qc_and_follow_ups_on_a_large_database()
    {
        var fill = System.Diagnostics.Stopwatch.StartNew();
        StressData.Fill(_db);
        var records = StressData.AddQc(_db);
        var series = StressData.AddFollowUpImageSeries(_db);
        TestContext.Current.SendDiagnosticMessage($"filled in {fill.Elapsed.TotalSeconds:F1} s; {records} QC records, {series} follow-up image series");

        Baseline.Measure("WP-23", "QC page: load (first site: 10 units, 5 checks each, 8 weeks of records)", () => _ = new QualityControlViewModel());

        var page = new QualityControlViewModel();
        QcCheckRow? row = null;
        Baseline.Measure("WP-23", "QC page: record a value (check, reload the site)", () =>
        {
            row!.Value = "50";
            page.RecordCheck(row);
        }, before: () => row = page.Checks.First());
        Baseline.Measure("WP-23", "QC page: select another unit of the site", () => page.SelectedUnit = page.Units[1], before: () => page.SelectedUnit = page.Units[0]);

        Baseline.Measure("WP-23", "Follow-ups page: load (400 open follow-ups, 800 image series)", () => _ = new FollowUpsViewModel());
        var followUps = new FollowUpsViewModel();
        Baseline.Measure("WP-23", "Follow-ups page: select a follow-up (loads its images)", () => followUps.Selected = followUps.Items[1], before: () => followUps.Selected = followUps.Items[0]);
    }

    [AvaloniaFact(Explicit = true)]
    public async Task Studies_list_and_study_screen()
    {
        var ids = StressData.AddStudies(50);

        Baseline.Measure("WP-23", "Studies list: load (50 Complete studies on the ACR phantom, one reconstruction each)", () =>
        {
            using var tab = new StudiesTabViewModel(_ => { }, () => { });
        });

        StudyScreenViewModel? screen = null;
        await Baseline.MeasureAsync("WP-23/WP-26", "study screen: open a Complete study (the 50 studies in the database)", async () =>
        {
            screen = new StudyScreenViewModel(ids[10]) { OpenInViewer = _ => Task.CompletedTask };
            await screen.LoadTask;
        }, after: () => screen?.Dispose());

        var draft = StressData.AddDraftStudy();
        await Baseline.MeasureAsync("WP-23/WP-26", "study screen: open a Draft study", async () =>
        {
            screen = new StudyScreenViewModel(draft) { OpenInViewer = _ => Task.CompletedTask };
            await screen.LoadTask;
        }, after: () => screen?.Dispose());
    }

    // ------------------------------------------------------------------ WP-26

    [AvaloniaFact(Explicit = true)]
    public async Task Study_set_up_edit_and_job_progress_tick()
    {
        StressData.AddStudies(50);
        var id = StressData.AddDraftStudy();
        var runner = new GatedRunner();
        IProgress<PipelineProgress>? progress = null;
        runner.DuringRun = p => progress = p;
        using var jobs = new JobsScope(acquisitions: runner);
        using var study = new StudyScreenViewModel(id) { OpenInViewer = _ => Task.CompletedTask };
        await study.LoadTask;

        // A Set-up edit: one keystroke into the mAs box (a Draft study: estimate, copy of the study, recipe line, autosave, preview timer).
        var flip = false;
        Baseline.Measure("WP-26", "Set-up edit: one change of the mAs box (Draft study)", () =>
        {
            flip = !flip;
            study.Setup.MAs.Text = flip ? "101" : "100";
        });
        study.FlushSetup();

        // A job progress tick: the screen refreshes its job strip (the change event posts exactly this call).
        study.AcquireCommand.Execute(null);
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => study.Job is not null && progress is not null, "the job strip did not show the job");
        var fraction = 0.0;
        try
        {
            Baseline.Measure("WP-26", "job progress tick: RefreshJob after a progress report (running acquisition)", () => study.RefreshJob(), before: () =>
            {
                fraction = Math.Min(0.95, fraction + 0.01);
                progress!.Report(new PipelineProgress("scatter", 2, CtAcquisitionPipeline.StageNames.Count, fraction));
            });
        }
        finally
        {
            study.CancelJobCommand.Execute(null);
            await PumpUntil(() => study.Job is null, "the job did not stop");
        }
    }

    // ------------------------------------------------------------------ WP-24

    [AvaloniaFact(Explicit = true)]
    public async Task Site_card_photos()
    {
        StressData.Fill(_db, sites: 130, unitsPerSite: 3, sessionsPerUnit: 2);
        var fill = System.Diagnostics.Stopwatch.StartNew();
        var folder = StressData.AddSitePhotos(_db, count: 30, megapixels: 12);
        TestContext.Current.SendDiagnosticMessage($"30 photos of 12 MP written in {fill.Elapsed.TotalSeconds:F1} s ({new FileInfo(Directory.GetFiles(folder)[0]).Length / 1024} KB each)");
        // Decoding now runs in the background: the photo lines time what the UI thread does, and wait (untimed) for the background work between runs.
        static async Task Idle() { while (PhotoLoader.InFlight > 0) await Task.Delay(20); }
        try
        {
            var paths = Directory.GetFiles(folder).OrderBy(p => p, StringComparer.Ordinal).ToList();
            await Baseline.MeasureAsync("WP-24", "site-card photos: PhotoLoader.LoadAsync x30 at 640 px, cache empty (UI thread: asking for all 30; decoding runs in the background)", () =>
            {
                foreach (var path in paths) _ = PhotoLoader.LoadAsync(path, 640);
                return Task.CompletedTask;
            }, before: async () => { await Idle(); PhotoLoader.Clear(); });
            await Idle();
            await Baseline.MeasureAsync("WP-24", "site-card photos: PhotoLoader.LoadAsync x30 at 640 px, cache empty (wall time until all 30 bitmaps have arrived)", () =>
                Task.WhenAll(paths.Select(path => PhotoLoader.LoadAsync(path, 640))), before: async () => { await Idle(); PhotoLoader.Clear(); });

            await Baseline.MeasureAsync("WP-24", "Equipment page: open with 30 site photos (cache empty, UI thread)", () => { _ = new EquipmentManagerViewModel(); return Task.CompletedTask; },
                before: async () => { await Idle(); PhotoLoader.Clear(); });
            await Baseline.MeasureAsync("WP-24", "Equipment page: open with 30 site photos (cache warm, UI thread)", () => { _ = new EquipmentManagerViewModel(); return Task.CompletedTask; },
                before: Idle);
            await Baseline.MeasureAsync("WP-24", "Equipment page: open, no photo loaded (reference, UI thread)", () => { _ = new EquipmentManagerViewModel(); return Task.CompletedTask; }, before: async () =>
            {
                await Idle();
                PhotoLoader.Clear();
                using var connection = _db.Open();
                using var clear = connection.CreateCommand();
                clear.CommandText = "UPDATE Sites SET PhotoPath = NULL";
                clear.ExecuteNonQuery();
            });
            await Idle();
        }
        finally
        {
            PhotoLoader.Clear();
            Directory.Delete(folder, recursive: true);
        }
    }

    // ------------------------------------------------------------------ WP-25

    [AvaloniaFact(Explicit = true)]
    public void Floorplan_drag_and_property_edit()
    {
        var (site, unit) = _db.AddSiteAndUnit();
        var id = StressData.AddFloorplanDesign(unit);
        ShieldingDesignEditorViewModel Open() => new(ShieldingEditorMode.Edit, site, unit, ShieldingManager.GetDesign(id), new DialogManager());

        Baseline.Measure("WP-25", "floorplan: open the design (100 barriers)", () => _ = Open());
        var editor = Open();
        Assert.Equal(100, editor.Floorplan.Walls.Count);
        Assert.False(editor.IsReadOnly);

        // The canvas moves a dragged symbol or wall end by setting its coordinates on every pointer move; each set reaches
        // OnFloorplanChanged through the change tracker (a symbol linked to a source moves the source as well). The pointer events and the
        // redraw are not simulated: this is the view-model work one drag step triggers.
        var gantry = editor.Floorplan.Items.First(i => editor.Floorplan.LinkedSourceFor(i) is not null);
        var step = 0;
        Baseline.Measure("WP-25", "floorplan drag step: move a symbol linked to a source (X and Y set)", () =>
        {
            step++;
            gantry.X += 0.05;
            gantry.Y += 0.05;
        });
        var wall = editor.Floorplan.Walls[0];
        Baseline.Measure("WP-25", "floorplan drag step: move one end of a barrier (X2 and Y2 set)", () =>
        {
            wall.X2 += 0.05;
            wall.Y2 += 0.05;
        });
        var thick = false;
        Baseline.Measure("WP-25", "floorplan property edit: a barrier's thickness", () =>
        {
            thick = !thick;
            wall.Thickness = thick ? "1.5" : "1.0";
        });
        Baseline.Measure("WP-25", "floorplan property edit: a barrier's material", () =>
        {
            thick = !thick;
            wall.Material = thick ? "Concrete" : "Lead";
        });
    }
}
