using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.6b with fake jobs: the shell's jobs indicator on every page while an acquisition exists (not for the study on screen), its
/// flyout with Cancel and Open, and Open (also the completion toast's) going to the Simulation page with the study on screen.
/// </summary>
public class SimulationJobsIndicatorTests
{
    private static readonly User Admin = new() { UserId = 1, Username = "Admin", FirstName = "Ada", AccessLevel = AccessLevels.Administrator };

    private static HomeViewModel Home()
    {
        var factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Simulation => new SimulationViewModel(),
            _ => new DashboardViewModel(),
        });
        return new HomeViewModel(factory);
    }

    [Fact]
    public void The_pill_says_the_running_job_percent_or_how_many_wait()
    {
        SimulationJobInfo Job(SimulationJobState state, double progress) =>
            new(1, "uid", "Study", SimulationJobKind.Acquisition, state, "primary", progress, DateTime.UtcNow, null);

        Assert.Equal(string.Empty, JobsIndicatorViewModel.TextFor([]));
        Assert.Equal("Simulation 42 %", JobsIndicatorViewModel.TextFor([Job(SimulationJobState.Running, 0.42)]));
        Assert.Equal("Simulation queued", JobsIndicatorViewModel.TextFor([Job(SimulationJobState.Queued, 0)]));
        Assert.Equal("2 simulations · 10 %", JobsIndicatorViewModel.TextFor([Job(SimulationJobState.Running, 0.1), Job(SimulationJobState.Queued, 0)]));
        var dose = new SimulationJobInfo(2, string.Empty, "Generic 64-slice CT", SimulationJobKind.DoseTable, SimulationJobState.Running, null, 0, DateTime.UtcNow, null);
        Assert.Equal("Dose table working", JobsIndicatorViewModel.TextFor([dose]));   // F2: not "Simulation 0 %"
        Assert.Equal("2 simulations · 10 %", JobsIndicatorViewModel.TextFor([dose, Job(SimulationJobState.Running, 0.1)]));
    }

    [AvaloniaFact]
    public async Task The_indicator_shows_an_acquisition_on_every_page_except_its_own_study_and_Cancel_stops_it()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        string? onScreen = null;
        using var indicator = new JobsIndicatorViewModel(() => onScreen);
        Assert.False(indicator.HasJobs);

        var study = JobFixtures.NewStudy("Indicator study");
        SimulationJobs.EnqueueAcquisition(study, JobFixtures.Request());
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => indicator.HasJobs, "the indicator did not show the job");
        var row = Assert.Single(indicator.Jobs);
        Assert.Equal("Indicator study", row.StudyName);
        Assert.StartsWith("Simulation", indicator.IndicatorText);
        Assert.Contains("Open the list of jobs", indicator.IndicatorTip);
        Assert.Equal("Cancel the acquisition of Indicator study", row.CancelName);
        Assert.Equal("Acquisition", row.KindLabel);

        onScreen = study.Uid;
        indicator.Refresh();
        Assert.False(indicator.HasJobs);   // its own study shows the job strip instead
        onScreen = null;
        indicator.Refresh();

        indicator.CancelCommand.Execute(indicator.Jobs.Single());
        await PumpUntil(() => !indicator.HasJobs, "the indicator did not clear after Cancel");
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(study.Id)!.State);
    }

    [AvaloniaFact]
    public async Task The_indicator_lists_every_kind_of_job_labelled_and_background_work_waits_for_a_CPU_acquisition()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        using var indicator = new JobsIndicatorViewModel(() => null);
        var study = JobFixtures.NewStudy("Kinds study");
        SimulationJobs.EnqueueAcquisition(study, JobFixtures.Request());
        Assert.True(await runner.StartedWithin());

        // A reference image and a dose table queued while a CPU acquisition runs: they wait (paused), listed with their kind
        using var stop = new CancellationTokenSource();
        var ran = 0;
        var reference = SimulationJobs.RunBackground<string>(SimulationJobKind.ReferenceImage, study.Uid, study.Name, (_, _) =>
        {
            Interlocked.Increment(ref ran);
            return "reference";
        }, stop.Token);
        var table = SimulationJobs.RunBackground<string>(SimulationJobKind.DoseTable, string.Empty, "Generic 64-slice CT", (_, _) => "table");
        await PumpUntil(() => indicator.Jobs.Count == 3, "the indicator did not list the three jobs");
        Assert.Equal(["Acquisition", "Reference image", "Dose table"], indicator.Jobs.Select(r => r.KindLabel));
        Assert.All(indicator.Jobs.Skip(1), r => Assert.Equal(SimulationJobState.Paused, r.Info.State));
        Assert.Equal(0, ran);
        Assert.False(indicator.Jobs[2].CanOpen);   // a unit's dose table has no study to open
        Assert.True(indicator.Jobs[0].ShowsStepper);
        Assert.All(indicator.Jobs.Skip(1), r => Assert.False(r.ShowsStepper));   // background work: its own row (checkpoint B, F1)
        Assert.True(indicator.Jobs[1].CanOpen);

        // Clear Cache is refused while background work waits
        Assert.Throws<SimulationStorageException>(() => SimulationStore.Default.ClearCache());

        // The acquisition ends: the background work runs, one at a time, and delivers
        runner.Release.Release();
        Assert.Equal("reference", await reference.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.Equal("table", await table.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        await PumpUntil(() => !indicator.HasJobs, "the indicator did not clear");

        // Cancel through the caller's token: the job delivers nothing
        using var gate = new SemaphoreSlim(0);
        var cancelled = SimulationJobs.RunBackground<string>(SimulationJobKind.ReferenceImage, study.Uid, study.Name, (_, token) =>
        {
            gate.Wait(token);
            return "late";
        }, stop.Token);
        await PumpUntil(() => indicator.HasJobs, "the reference image did not show");
        await stop.CancelAsync();
        Assert.Null(await cancelled.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    [AvaloniaFact]
    public async Task A_running_dose_table_reads_working_and_the_queued_reference_image_of_the_study_on_screen_is_listed_in_line()
    {
        using var db = TestDatabase.Create();
        using var jobs = new JobsScope(acquisitions: new GatedRunner());
        var study = JobFixtures.NewStudy("On-screen study");
        using var indicator = new JobsIndicatorViewModel(() => study.Uid);
        using var gate = new SemaphoreSlim(0);
        var table = SimulationJobs.RunBackground<string>(SimulationJobKind.DoseTable, string.Empty, "Generic 64-slice CT · 120 kV · body bowtie", (_, token) =>
        {
            gate.Wait(token);
            return "table";
        });
        var reference = SimulationJobs.RunBackground<string>(SimulationJobKind.ReferenceImage, study.Uid, study.Name, (_, _) => "reference");
        await PumpUntil(() => indicator.Jobs.Count == 2 && indicator.Jobs[0].Info.State == SimulationJobState.Running, "the two jobs were not listed");

        var dose = indicator.Jobs[0];
        Assert.True(dose.ShowsWorking);          // F2: no "0 %" for work that can't report progress
        Assert.False(dose.ShowsProgressBar);
        Assert.False(dose.ShowsStepper);
        Assert.Equal("2 simulations · Dose table working", indicator.IndicatorText);
        var queued = indicator.Jobs[1];           // F3: the study on screen's background work is listed while it waits
        Assert.Equal(SimulationJobState.Queued, queued.Info.State);
        Assert.Equal("Queued: next in line", queued.StageText);
        Assert.Equal("Reference image", queued.KindLabel);

        gate.Release();
        Assert.Equal("table", await table.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.Equal("reference", await reference.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    [AvaloniaFact]
    public void Open_goes_to_the_Simulation_page_with_the_study_on_screen()
    {
        using var db = TestDatabase.Create();
        var study = JobFixtures.NewStudy("Opened from the flyout");
        GlobalConfig.currentUser = Admin;
        try
        {
            var home = Home();
            Assert.IsNotType<SimulationViewModel>(home.CurrentView);

            SimulationNavigator.Open(study.Uid);   // the flyout's Open and the completion toast's Open both call this
            Dispatcher.UIThread.RunJobs();

            var page = Assert.IsType<SimulationViewModel>(home.CurrentView);
            Assert.Equal(study.Id, page.OpenStudy?.StudyId);
            home.Jobs.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_top_bar_shows_the_pill_with_an_accessible_name_while_a_job_exists()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Admin;
        try
        {
            var home = Home();
            var view = new HomeView { DataContext = home };
            var window = new Window { Width = 1600, Height = 1000, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var pill = view.FindControl<Button>("JobsIndicator")!;
                Assert.False(pill.IsEffectivelyVisible);

                SimulationJobs.EnqueueAcquisition(JobFixtures.NewStudy("Top bar"), JobFixtures.Request());
                Assert.True(await runner.StartedWithin());
                await PumpUntil(() => pill.IsEffectivelyVisible, "the pill did not show");
                Assert.False(string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(pill)));
            }
            finally { window.Close(); }
            home.Jobs.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
