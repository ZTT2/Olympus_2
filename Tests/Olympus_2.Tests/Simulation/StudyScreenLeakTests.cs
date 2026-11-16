using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Phase 6A review finding 11: the simulation jobs are app-scoped (static events), so a study screen that stayed subscribed after the
/// page is left would live for the rest of the session with its hosted viewer. Leaving the page lets both be collected. (Checked to fail
/// with <c>UnsubscribeJobs()</c> left out of the study screen's Dispose.)
/// </summary>
public class StudyScreenLeakTests
{
    [AvaloniaFact]
    public void Leaving_the_page_lets_the_study_screen_and_its_hosted_viewer_be_collected()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
        var window = new Window { Width = 1920, Height = 1080 };
        window.Show();
        try
        {
            var (study, viewer) = OpenAndLeave(window, id);
            for (var i = 0; i < 10 && (IsAlive(study) || IsAlive(viewer)); i++)
            {
                Flush();
                window.UpdateLayout();   // a layout pass lets go of controls queued for layout before they left
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            Assert.False(IsAlive(study), "the study screen outlived the page (still subscribed to the simulation jobs?)");
            Assert.False(IsAlive(viewer), "the hosted viewer outlived the page");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_disposed_study_screen_is_not_kept_by_the_simulation_jobs()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
        var study = OpenAndDispose(id);
        for (var i = 0; i < 10 && IsAlive(study); i++)
        {
            Flush();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        Assert.False(IsAlive(study), "a disposed study screen is still referenced (subscribed to the simulation jobs?)");
    }

    /// <summary>
    /// True while the target lives. A method of its own: in a Debug build <c>TryGetTarget(out _)</c> in the test keeps the target in a
    /// hidden local for the rest of the test, which would keep it alive.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsAlive<T>(WeakReference<T> reference) where T : class => reference.TryGetTarget(out _);

    /// <summary>Runs the dispatcher's jobs, then a few empty ones, so no finished job's closure is still held by the dispatcher.</summary>
    private static void Flush()
    {
        Dispatcher.UIThread.RunJobs();
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.Post(static () => { });
            Dispatcher.UIThread.RunJobs();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<StudyScreenViewModel> OpenAndDispose(int id)
    {
        var study = new StudyScreenViewModel(id);
        Dispatcher.UIThread.RunJobs();
        study.Dispose();
        return new WeakReference<StudyScreenViewModel>(study);
    }

    /// <summary>Opens the page and the study in the window, then leaves the page; returns weak references to the study screen and its viewer.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<StudyScreenViewModel> Study, WeakReference<DicomViewerViewModel> Viewer) OpenAndLeave(Window window, int id)
    {
        var page = new SimulationViewModel();
        window.Content = new SimulationView { DataContext = page };
        Dispatcher.UIThread.RunJobs();
        page.Open(id);
        Dispatcher.UIThread.RunJobs();
        var study = page.OpenStudy!;
        var refs = (new WeakReference<StudyScreenViewModel>(study), new WeakReference<DicomViewerViewModel>(study.Viewer));
        // Leaving the page: the shell removes its view and disposes the page view model.
        window.Content = null;
        window.Focus();   // the keyboard's focused element would otherwise hold a control of the study screen
        page.Dispose();
        Dispatcher.UIThread.RunJobs();
        return refs;
    }
}
