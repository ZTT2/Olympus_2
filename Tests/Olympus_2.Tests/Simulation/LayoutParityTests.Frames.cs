using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Review finding 4 of 6B: frames drawn only at the start (each workspace drawn once), then 20 switches with no frame, then one frame,
/// with a Complete study whose viewer shows its series (and a Draft): no workspace view outlives it, collected after that one frame and
/// one full collection.
/// </summary>
public partial class LayoutParityTests
{
    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Complete)]
    [InlineData(SimulatedStudyState.Draft)]
    public async Task Workspaces_drawn_once_then_switched_20_times_undrawn_leave_no_view_alive(SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(state == SimulatedStudyState.Complete ? await CompleteStudyWithSeries() : SimulationPageTests.StudyIn(state),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Ribbon });
        study.GroundTruth.ReadVolume = (_, token) =>
        {
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            if (state == SimulatedStudyState.Complete)
                await StudyPreviewTests.PumpUntil(() => study.Viewer.ActivePane.HasSeries, "the viewer did not load the default reconstruction");
            // The drawing and the switches run in helpers that keep no reference (NoInlining, no locals here): a workspace view held in a
            // local of this async test (its state machine, a root no reference walk from the window finds) outlives the switches in a
            // Debug build. That was the review's survivor (the last drawn NotebookWorkspaceView, "no path"): reproduced here with the
            // loop written inline (Pipeline and Notebook views survived, held by nothing the walk could find) and gone with the helpers.
            var gone = DrawEachWorkspaceOnce(view, study, window);
            gone.AddRange(Switch20Times(view, study, view.ViewerView!));
            window.CaptureRenderedFrame();
            // one frame and one full collection: no view waits for a later frame or a finaliser
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (gone.Any(w => w.TryGetTarget(out _)))
                Assert.Fail("still alive: " + string.Join(", ", Survivors(gone)) + "; held by: " + ReferencePathTo(gone, window));
        }
        finally { window.Close(); }
    }

    /// <summary>A Complete study whose default reconstruction is a real (tiny) simulated DICOM series, so the viewer shows it.</summary>
    internal static async Task<int> CompleteStudyWithSeries()
    {
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
        var reconstruction = new SimulationReconstruction { StudyId = id, Name = "Standard" };
        GlobalConfig.currentUser = new User { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try { SimulationManager.AddReconstruction(reconstruction, by: GlobalConfig.currentUser); }
        finally { GlobalConfig.currentUser = null; }
        await Olympus_2.Services.Dicom.DicomSimulationWriter.WriteAsync(
            SimulationDicomFixture.Request(SimulationStore.Default.ReconstructionFolder(reconstruction.Uid)), null, TestContext.Current.CancellationToken);
        return id;
    }

    /// <summary>Ribbon → Instrument → Pipeline → Notebook, each drawn once; weak references to each view left.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference<Control>> DrawEachWorkspaceOnce(StudyScreenView view, StudyScreenViewModel study, Window window)
    {
        var gone = new List<WeakReference<Control>>();
        foreach (var layout in new[] { SimulationLayout.Ribbon, SimulationLayout.Instrument, SimulationLayout.Pipeline, SimulationLayout.Notebook })
        {
            if (study.Layout != layout)
            {
                gone.Add(new WeakReference<Control>(view.WorkspaceView!));
                study.SwitchWorkspaceCommand.Execute(layout);
                Dispatcher.UIThread.RunJobs();
            }
            window.CaptureRenderedFrame();
        }
        return gone;
    }

    /// <summary>
    /// Review finding 5 of 6B: the viewer's chrome follows each workspace (its own ribbon hidden, the hosted tool row minimised where the
    /// workspace starts it so, shown in the Ribbon console) on every switch between any pair of workspaces, each step drawn, and no
    /// workspace view outlives the switches. The study screen sets the chrome once per switch (StudyScreenViewModel.OnWorkspaceChanged);
    /// its view no longer sets it again between two views: every workspace hosts the ribbon from the start, so the viewer's own ribbon is
    /// hidden before it is ever drawn and a later minimise has no drawn visual to leave behind in the view the viewer leaves.
    /// </summary>
    [AvaloniaFact]
    public void The_viewer_chrome_follows_every_switch_drawn_and_no_view_outlives_it()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Ribbon, LayoutHintSeen = true });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            window.CaptureRenderedFrame();
            var gone = SwitchEveryPairDrawn(view, study, window);
            window.CaptureRenderedFrame();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (gone.Any(w => w.TryGetTarget(out _)))
                Assert.Fail("still alive: " + string.Join(", ", Survivors(gone)) + "; held by: " + ReferencePathTo(gone, window));
        }
        finally { window.Close(); }
    }

    /// <summary>Every ordered pair of built workspaces, each step drawn: the chrome checked in each; weak references to each view left.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference<Control>> SwitchEveryPairDrawn(StudyScreenView view, StudyScreenViewModel study, Window window)
    {
        var gone = new List<WeakReference<Control>>();
        void To(SimulationLayout layout)
        {
            gone.Add(new WeakReference<Control>(view.WorkspaceView!));
            study.SwitchWorkspaceCommand.Execute(layout);
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
            var workspace = (Olympus_2.ViewModels.Simulation.Workspaces.WorkspaceViewModel)view.WorkspaceView!.DataContext!;
            Assert.Equal(layout, workspace.Layout);
            Assert.False(study.Viewer.ShowsRibbon, $"{layout}: the viewer shows its own ribbon");
            Assert.Equal(workspace.StartsViewerRibbonMinimised, study.Viewer.IsRibbonMinimised);
        }
        foreach (var from in BuiltLayouts)
            foreach (var to in BuiltLayouts.Where(l => l != from))
            {
                if (study.Layout != from) To(from);
                study.Viewer.IsRibbonMinimised = !study.Viewer.IsRibbonMinimised;   // the user's toggle, drawn, before the switch
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame();
                To(to);
            }
        return gone;
    }
}
