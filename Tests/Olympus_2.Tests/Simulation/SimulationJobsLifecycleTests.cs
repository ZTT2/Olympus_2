using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models.Simulation;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>How simulation jobs end with the app (plan step 4.5): start-up recovery, restore, and the sign-out and Exit question.</summary>
public class SimulationJobsLifecycleTests
{
    [Fact]
    public void At_start_up_a_study_left_Running_becomes_Interrupted_and_can_be_acquired_again()
    {
        using var db = TestDatabase.Create();
        var running = NewStudy("Was running");
        var draft = NewStudy("Still a draft");
        SimulationManager.Acquire(running.Id);

        Assert.Equal(1, SimulationJobs.RecoverAtStartup());

        var stored = SimulationManager.Get(running.Id)!;
        Assert.Equal(SimulatedStudyState.Interrupted, stored.State);
        Assert.Equal("Olympus closed while this study was running", stored.Error);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(draft.Id)!.State);
        Assert.Equal(0, SimulationJobs.RecoverAtStartup());

        SimulationManager.Acquire(running.Id);
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(running.Id)!.State);
        Assert.Null(SimulationManager.Get(running.Id)!.Error);
    }

    [Theory]
    [InlineData(AppLeaveKind.SignOut, 0, AppLeavePrompt.None)]
    [InlineData(AppLeaveKind.Exit, 0, AppLeavePrompt.ConfirmExit)]
    [InlineData(AppLeaveKind.SignOut, 1, AppLeavePrompt.CancelSimulation)]
    [InlineData(AppLeaveKind.Exit, 2, AppLeavePrompt.CancelSimulation)]
    public void Sign_out_and_Exit_ask_about_a_queued_or_running_acquisition_and_Exit_always_asks(AppLeaveKind kind, int acquisitions, AppLeavePrompt expected) =>
        Assert.Equal(expected, SimulationJobs.PromptBeforeLeaving(kind, acquisitions));

    [Fact]
    public async Task Only_acquisitions_that_are_not_cancelling_count_and_a_preview_never_asks()
    {
        using var db = TestDatabase.Create();
        var acquisitions = new GatedRunner();
        var previews = new GatedRunner();
        using var jobs = new JobsScope(acquisitions, previews);
        var preview = SimulationJobs.RequestPreview(NewStudy("Previewed"), Request());
        Assert.True(await previews.StartedWithin());
        Assert.Equal(AppLeavePrompt.None, SimulationJobs.PromptBeforeLeaving(AppLeaveKind.SignOut));

        var id = SimulationJobs.EnqueueAcquisition(NewStudy("Acquired"), Request());
        Assert.Equal(AppLeavePrompt.CancelSimulation, SimulationJobs.PromptBeforeLeaving(AppLeaveKind.SignOut));
        Assert.True(SimulationJobs.Cancel(id));
        Assert.Equal(AppLeavePrompt.ConfirmExit, SimulationJobs.PromptBeforeLeaving(AppLeaveKind.Exit));
        Assert.True(SimulationJobs.CancelAllAndWait());
        Assert.Null(await preview.WaitAsync(Patience, TestContext.Current.CancellationToken));
    }

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void A_restore_cancels_the_jobs_before_it_replaces_the_database()
    {
        using var db = TestDatabase.Create();
        ClearBackups();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        try
        {
            var study = NewStudy("Before the backup");
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            SimulationJobs.EnqueueAcquisition(study, Request());
            Assert.True(runner.Started.Wait(Patience, TestContext.Current.CancellationToken));

            BackupService.Restore(backup.Path, DateTime.Now);

            Assert.Empty(SimulationJobs.Jobs);   // stopped before the restore returned, without asking
            Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(study.Id)!.State);
            Assert.Empty(SimulationManager.Reconstructions(study.Id));
        }
        finally
        {
            ClearBackups();
        }
    }

    [AvaloniaFact]
    public void Exit_with_a_running_simulation_asks_one_question_and_Yes_cancels_it_and_closes()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Running at exit");
        var main = NewMain();
        var closed = 0;
        main.CloseApplication = () => closed++;
        var (window, host) = DialogProbe.Show(main.Dialog);
        SimulationJobs.EnqueueAcquisition(study, Request());

        main.ExitCommand.Execute(null);
        Assert.True(Shows(host, SimulationJobs.CancelQuestionTitle));
        Assert.False(Shows(host, "Exit Olympus?"));   // the cancel question replaces the Exit question
        Press(host, SimulationJobs.CancelNo);
        Assert.Equal(0, closed);
        Assert.Equal(1, SimulationJobs.ActiveAcquisitions);

        main.ExitCommand.Execute(null);
        Press(host, SimulationJobs.CancelYes);
        Assert.Equal(1, closed);
        Assert.Empty(SimulationJobs.Jobs);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(study.Id)!.State);
        window.Close();
    }

    [AvaloniaFact]
    public void Sign_out_with_a_running_simulation_asks_and_No_stays_signed_in()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var main = NewMain();
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        var (window, host) = DialogProbe.Show(main.Dialog);
        var study = NewStudy("Running at sign-out");
        SimulationJobs.EnqueueAcquisition(study, Request());

        main.LogoutCommand.Execute(null);
        Assert.True(Shows(host, SimulationJobs.CancelQuestionTitle));
        Press(host, SimulationJobs.CancelNo);
        Assert.True(main.IsSignedIn);

        main.LogoutCommand.Execute(null);
        Press(host, SimulationJobs.CancelYes);
        Assert.False(main.IsSignedIn);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(study.Id)!.State);
        window.Close();
    }

    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        return new MainViewModel(factory);
    }

    private static bool Shows(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DialogContent").IsHitTestVisible
               && host.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);
    }

    private static void Press(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = host.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string)?.Trim() == text && b.IsEffectivelyVisible);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static void ClearBackups()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
    }
}
