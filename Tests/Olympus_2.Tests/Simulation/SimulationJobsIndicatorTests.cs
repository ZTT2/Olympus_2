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
        Assert.Equal("Cancel the simulation of Indicator study", row.CancelName);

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
