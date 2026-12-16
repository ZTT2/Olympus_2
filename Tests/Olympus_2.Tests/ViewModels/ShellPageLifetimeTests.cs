using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Simulation;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-10a, A17-01: the shell disposes the page it leaves, once; every visit gets a new page; a page the leave guard keeps (Stay)
/// stays alive and undisposed; and the app's disposable pages are not kept by the service container after they are disposed.
/// </summary>
public class ShellPageLifetimeTests
{
    private static readonly User Admin = new() { UserId = 1, Username = "Admin", FirstName = "Ada", AccessLevel = AccessLevels.Administrator };

    /// <summary>A page that holds resources and counts how often it was disposed.</summary>
    private sealed class DisposablePage : PageViewModel, IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    /// <summary>A page with resources and unsaved work: it keeps what it was asked to do until the user settles the work.</summary>
    private sealed class GuardedDisposablePage : PageViewModel, IPageLeaveGuard, IDisposable
    {
        private Action? _afterwards;
        public bool HasUnsavedWork { get; set; } = true;
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;

        public bool TryLeave(Action leave)
        {
            if (!HasUnsavedWork) return true;
            _afterwards = leave;
            return false;
        }

        public void Settle()
        {
            HasUnsavedWork = false;
            _afterwards?.Invoke();
        }
    }

    private static HomeViewModel Home(Func<ApplicationPageNames, PageViewModel> pages) => new(new PageFactory(pages));

    [Fact]
    public void Leaving_a_page_disposes_it_once_and_coming_back_gets_a_new_page()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        try
        {
            var created = new List<DisposablePage>();
            var home = Home(name =>
            {
                if (name != ApplicationPageNames.Settings) return new PageViewModel { PageName = name };
                var page = new DisposablePage { PageName = name };
                created.Add(page);
                return page;
            });

            home.GoToSettingsCommand.Execute(null);
            var first = Assert.Single(created);
            Assert.Same(first, home.CurrentView);
            Assert.Equal(0, first.Disposals);

            home.GoToDashboardCommand.Execute(null);
            Assert.Equal(1, first.Disposals);

            home.GoToSettingsCommand.Execute(null);       // back again: a new page, the old one is not touched again
            Assert.Equal(2, created.Count);
            Assert.NotSame(first, home.CurrentView);
            Assert.Equal(0, created[1].Disposals);

            home.GoToSettingsCommand.Execute(null);       // the same page chosen again: the page on screen is replaced and disposed once
            Assert.Equal(3, created.Count);
            Assert.Equal(1, created[1].Disposals);

            home.GoToDashboardCommand.Execute(null);
            Assert.Equal([1, 1, 1], created.Select(p => p.Disposals));
            home.Jobs.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Stay_keeps_the_page_on_screen_and_undisposed_and_leaving_it_later_disposes_it_once()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        try
        {
            var guarded = new GuardedDisposablePage { PageName = ApplicationPageNames.Shielding };
            var home = Home(name => name == ApplicationPageNames.Shielding ? guarded : new PageViewModel { PageName = name });
            home.GoToShieldingCommand.Execute(null);

            home.GoToSettingsCommand.Execute(null);       // asked, and the user chooses Stay (the retry is never run)
            home.GoToDashboardCommand.Execute(null);
            Assert.Same(guarded, home.CurrentView);
            Assert.Equal(ApplicationPageNames.Shielding, home.CurrentPageName);
            Assert.Equal(0, guarded.Disposals);

            guarded.Settle();                             // Save or Discard: the last page asked for opens
            Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);
            Assert.Equal(1, guarded.Disposals);
            home.GoToSettingsCommand.Execute(null);
            Assert.Equal(1, guarded.Disposals);
            home.Jobs.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Leaving_the_Simulation_page_while_its_acquisition_runs_leaves_the_job_running_to_the_end()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Admin;
        try
        {
            var study = JobFixtures.NewStudy("Left while acquiring");
            var home = Home(name => name == ApplicationPageNames.Simulation ? new SimulationViewModel() : new PageViewModel { PageName = name });
            home.OpenSimulationStudy(study.Uid);
            var page = Assert.IsType<SimulationViewModel>(home.CurrentView);
            Assert.Equal(study.Id, page.OpenStudy?.StudyId);
            SimulationJobs.EnqueueAcquisition(study, JobFixtures.Request());
            Assert.True(await runner.StartedWithin());

            home.GoToDashboardCommand.Execute(null);      // the page is disposed: its study screen goes, the job does not
            Dispatcher.UIThread.RunJobs();
            Assert.Null(page.OpenStudy);
            Assert.Contains(SimulationJobs.Jobs, j => j.StudyUid == study.Uid && j.State == SimulationJobState.Running);

            runner.Release.Release();
            await StudyPreviewTests.PumpUntil(() => SimulationManager.Get(study.Id)!.State == SimulatedStudyState.Complete,
                "the acquisition did not finish after its page was left");
            home.Jobs.Dispose();
        }
        finally
        {
            runner.Release.Release();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_app_s_disposable_pages_are_let_go_once_the_shell_has_disposed_them()
    {
        using var db = TestDatabase.Create();
        using var services = App.BuildServices();
        var factory = services.GetRequiredService<PageFactory>();
        ApplicationPageNames[] disposable =
        [
            ApplicationPageNames.Admin, ApplicationPageNames.TestSuites, ApplicationPageNames.ReportTemplates,
            ApplicationPageNames.Settings, ApplicationPageNames.DicomViewer, ApplicationPageNames.Simulation, ApplicationPageNames.SimMed,
            ApplicationPageNames.Cbt,
        ];
        var left = disposable.Select(name => (name, page: VisitAndLeave(factory, name))).ToList();
        // A page can be held for a moment by its own drawing on the thread pool (the Simulation page's phantom thumbnails); never
        // for good. Before the fix the container kept every one of them until the process ended.
        for (var i = 0; i < 200 && left.Any(p => IsAlive(p.page)); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Flush();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        Assert.Empty(left.Where(p => IsAlive(p.page)).Select(p => p.name));
    }

    [AvaloniaFact]
    public void Every_other_page_of_the_app_holds_nothing_to_dispose()
    {
        using var db = TestDatabase.Create();
        using var services = App.BuildServices();
        var factory = services.GetRequiredService<PageFactory>();
        ApplicationPageNames[] plain =
        [
            ApplicationPageNames.Login, ApplicationPageNames.Dashboard, ApplicationPageNames.EquipmentManager, ApplicationPageNames.Resource,
            ApplicationPageNames.Shielding, ApplicationPageNames.ClientReportViewer, ApplicationPageNames.TestEquipment,
            ApplicationPageNames.QualityControl, ApplicationPageNames.Dosimetry, ApplicationPageNames.FollowUps, ApplicationPageNames.Boards,
            ApplicationPageNames.SimPhysics, ApplicationPageNames.UnlockDatabase, ApplicationPageNames.SiteWorkspace,
            ApplicationPageNames.ClientDashboard, ApplicationPageNames.DailyQc, ApplicationPageNames.Messages,
            ApplicationPageNames.HealthSystems, ApplicationPageNames.ServiceAgreements, ApplicationPageNames.Compliance, ApplicationPageNames.Logbook,
        ];
        // Home and these: a page that becomes IDisposable must be created outside the container (App.BuildServices) and join the list above.
        Assert.DoesNotContain(plain, name => factory.GetPageViewModel(name) is IDisposable);
        Assert.Equal(Enum.GetValues<ApplicationPageNames>().Length, plain.Length + 8 + 1);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opens a page from the app's factory and disposes it as the shell does on leaving; only a weak reference is kept.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<PageViewModel> VisitAndLeave(PageFactory factory, ApplicationPageNames name)
    {
        var page = factory.GetPageViewModel(name);
        Assert.IsAssignableFrom<IDisposable>(page).Dispose();
        return new WeakReference<PageViewModel>(page);
    }

    /// <summary>A method of its own, so a Debug build keeps no hidden local of the target (see StudyScreenLeakTests).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsAlive(WeakReference<PageViewModel> reference) => reference.TryGetTarget(out _);

    private static void Flush()
    {
        Dispatcher.UIThread.RunJobs();
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.Post(static () => { });
            Dispatcher.UIThread.RunJobs();
        }
    }
}
