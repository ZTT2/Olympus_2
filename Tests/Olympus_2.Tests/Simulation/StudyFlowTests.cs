using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Phase 6A review findings 6, 7 and 14 and checkpoint B 14: New Study → Acquire → Ground truth measures every ACR metric because a new
/// study has one slice per module centre; Preview says it makes one slice; the ribbon's Set-up and Ground Truth buttons leave Focus
/// Image; Duplicate saves what was just typed; Delete stops the set-up's autosave.
/// </summary>
public class StudyFlowTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>A volume at <paramref name="zs"/> with a little deterministic noise (so CNR and noise have a value).</summary>
    private static CtImageVolume Volume(IReadOnlyList<double> zs)
    {
        const int n = 128;
        const double fov = 250, spacing = fov / n, first = -fov / 2 + spacing / 2;
        var random = new Random(3);
        return new CtImageVolume
        {
            Columns = n, Rows = n, PixelSpacingMm = spacing, SliceThicknessMm = 5, FirstPixelCentreMm = (first, first), SliceCentresZMm = zs.ToArray(),
            Hu = Enumerable.Range(0, zs.Count * n * n).Select(_ => (float)(random.NextDouble() - 0.5)).ToArray(), Method = "FBP", Kernel = "Standard",
        };
    }

    [AvaloniaFact]
    public async Task New_Study_then_Acquire_gives_slices_on_which_every_ACR_metric_is_measured()
    {
        using var db = TestDatabase.Create();
        var dialog = As(() => new NewStudyViewModel(null));
        As(() => { dialog.CreateCommand.Execute(null); return 0; });
        var id = dialog.CreatedStudyId!.Value;
        using var study = new StudyScreenViewModel(id) { OpenInViewer = _ => Task.CompletedTask };
        await PumpUntil(() => study.HasSetup, "the new study did not load");
        Assert.Equal("4 slices from z 0 to 120 mm", study.Setup.SliceRangeText);

        CtAcquisitionRequest? queued = null;
        study.EnqueueAcquisition = (_, request, _) =>
        {
            queued = request;
            return 1;
        };
        As(() => { study.AcquireCommand.Execute(null); return 0; });
        Assert.NotNull(queued);
        Assert.Equal([0.0, 40.0, 80.0, 120.0], queued!.ReconstructedSlicesZMm);

        // the Ground truth of a reconstruction at those slices: no metric says what it needs
        var image = Volume(queued.ReconstructedSlicesZMm);
        var metrics = AcrCtMetrics.Compute(new AcrMetricInputs(queued.Phantom, queued.Placement, image, image, 5));
        // (the image is its own reference here, so low-contrast d′ has no noise alone to measure: that is not a missing slice)
        Assert.All(metrics, m => Assert.True(m.Missing is null or AcrCtMetrics.NotMeasurableNoNoise, $"{m.Test}: {m.Missing}"));
        Assert.Contains(metrics, m => m.Test == "resolution");
        Assert.Contains(metrics, m => m.Test == "slice-width");
    }

    [AvaloniaFact]
    public async Task Preview_quality_says_it_makes_one_slice()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        await PumpUntil(() => study.HasSetup, "the study did not load");
        study.Setup.IsPreviewQuality = true;
        Assert.StartsWith("Preview makes one slice, at z ", study.Setup.SliceRangeText, StringComparison.Ordinal);
        study.Setup.IsRealisticQuality = true;
        Assert.DoesNotContain("Preview", study.Setup.SliceRangeText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Set_up_and_side_tab_buttons_leave_Focus_Image_and_ask_for_the_section()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete));
        await PumpUntil(() => study.StudyUid is not null, "the study did not load");
        study.ToggleFocusImageCommand.Execute(null);
        Assert.True(study.IsFocusImage);
        study.OpenSetupSectionCommand.Execute(StudyStates.PhysicsSection);
        Assert.False(study.IsFocusImage);
        Assert.Equal(0, study.SelectedSidePanelTab);
        Assert.Equal(StudyStates.PhysicsSection, study.RequestedSetupSection);
        Assert.Equal("PhysicsSection", StudyScreenViewModel.SetupSectionControlName(StudyStates.PhysicsSection));
        Assert.Equal("PlacementSection", StudyScreenViewModel.SetupSectionControlName(StudyStates.PhantomSection));

        study.ToggleFocusImageCommand.Execute(null);
        study.ShowSidePanelTabCommand.Execute("2");
        Assert.False(study.IsFocusImage);
        Assert.Equal(StudyScreenViewModel.GroundTruthTab, study.SelectedSidePanelTab);
    }

    [AvaloniaFact]
    public void Every_built_workspace_has_one_ribbon_and_hosts_the_viewer_tools_in_its_own_layout()
    {
        using var db = TestDatabase.Create();
        // Complete: the viewer and its tools show (until a reconstruction exists the preview is the image and they don't, review finding 3 of 6B)
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Ribbon, AutoPreview = false });
        var view = new Olympus_2.Views.Simulation.StudyScreenView { DataContext = study };
        var window = new Avalonia.Controls.Window { Width = 1920, Height = 1080, Content = view };
        window.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.False(study.Viewer.ShowsSidePanel);     // the viewer's side panel starts closed
            study.Viewer.IsSidePanelOpen = true;            // the workspace's Measurements
            Assert.True(study.Viewer.ShowsSidePanel);
            foreach (var layout in LayoutParityTests.BuiltLayouts)
            {
                study.SwitchWorkspaceCommand.Execute(layout);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.False(study.Viewer.ShowsRibbon);    // no second ribbon under the workspace's
                Assert.Equal(study.Workspace.StartsViewerRibbonMinimised, study.Viewer.IsRibbonMinimised);
                // the workspace hosts the viewer's own ribbon tabs (the Ribbon's View tab; a toolbar over the image elsewhere)
                if (layout == SimulationLayout.Ribbon)
                    Assert.Same(study.Viewer, view.WorkspaceView!.FindControl<Olympus_2.Views.ViewerRibbonTabs>("ViewerTools")!.DataContext);
                else
                {
                    var bar = view.WorkspaceView!.FindControl<Olympus_2.Views.Simulation.Panels.HostedViewerToolbar>("ViewerToolsBar")!;
                    Assert.True(bar.IsEffectivelyVisible, $"{layout}: the viewer's tools are not shown");
                    Assert.Same(study.Viewer, bar.Tools.DataContext);
                }
                // the viewer's own ribbon is hidden
                Assert.False(view.ViewerView!.FindControl<Olympus_2.Views.ViewerRibbonTabs>("RibbonTabs")!.IsEffectivelyVisible);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_Studies_preview_pane_has_the_plan_menu_and_runs_the_study_screen_commands()
    {
        using var db = TestDatabase.Create();
        var complete = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        using var page = As(() => new SimulationViewModel());
        var tab = page.Studies;
        await PumpUntil(() => tab.Studies.Any(r => r.Id == complete), "the Studies tab did not list the study");
        Assert.Equal(["Reconstruct…", "Export DICOM…", "Open in DICOM Viewer", "Compare with…", "Duplicate", "Delete"], tab.MoreEntries.Select(e => e.Header));
        Assert.True(tab.MoreEntries[^1].IsDestructive);

        tab.Select(complete);
        Assert.True(tab.MoreEntries[0].Command.CanExecute(null));   // Complete with its raw data: Reconstruct…
        IReadOnlyList<string>? opened = null;
        tab.OpenInViewer = paths =>
        {
            opened = paths;
            return Task.CompletedTask;
        };
        await ((IAsyncRelayCommand)tab.MoreEntries[2].Command).ExecuteAsync(null);
        Assert.Equal(tab.SelectedStudy!.ReconstructionFolder, Assert.Single(opened!));

        // Export DICOM… opens the study and runs its own Export DICOM… (its folder picker; none chosen here)
        tab.MoreEntries[1].Command.Execute(null);
        Assert.NotNull(page.OpenStudy);
        Assert.Equal(complete, page.OpenStudy!.StudyId);
        page.OpenStudy.ChooseExportFolder = () => Task.FromResult<string?>(null);
        await page.RunTask;
    }

    [AvaloniaFact]
    public async Task Compare_with_keeps_one_study_and_compares_the_next_one_selected_SRD_18()
    {
        using var db = TestDatabase.Create();
        var first = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        var second = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        using var page = As(() => new SimulationViewModel());
        var tab = page.Studies;
        await PumpUntil(() => tab.Studies.Any(r => r.Id == first) && tab.Studies.Any(r => r.Id == second), "the Studies tab did not list the studies");
        (IReadOnlyList<string> Current, IReadOnlyList<string> Reference)? compared = null;
        tab.CompareInViewer = (current, reference, _, _) =>
        {
            compared = (current, reference);
            return Task.CompletedTask;
        };

        tab.Select(first);
        Assert.True(tab.CompareWithCommand.CanExecute(null));
        tab.CompareWithCommand.Execute(null);
        Assert.True(tab.IsChoosingCompare);
        Assert.False(tab.CompareCommand.CanExecute(null));   // the same study is not compared with itself
        var reference = tab.SelectedStudy!.ReconstructionFolder;

        tab.Select(second);
        Assert.True(tab.CompareCommand.CanExecute(null));
        await tab.CompareCommand.ExecuteAsync(null);
        Assert.Equal(tab.SelectedStudy!.ReconstructionFolder, Assert.Single(compared!.Value.Current));
        Assert.Equal(reference, Assert.Single(compared.Value.Reference));
        Assert.False(tab.IsChoosingCompare);

        tab.CompareWithCommand.Execute(null);
        tab.CancelCompareCommand.Execute(null);
        Assert.False(tab.IsChoosingCompare);
    }

    [AvaloniaFact]
    public async Task Duplicate_saves_the_set_up_just_typed_and_Delete_stops_its_autosave()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = new StudyScreenViewModel(id);
        await PumpUntil(() => study.HasSetup, "the study did not load");
        int? copy = null;
        study.OpenStudyRequested += (_, newId) => copy = newId;
        study.Setup.Kv.Text = "100";   // typed, not saved yet (the autosave waits a second)
        As(() => { study.DuplicateCommand.Execute(null); return 0; });
        Assert.NotNull(copy);
        Assert.Equal(100, SimulationRequestMapper.Settings(SimulationManager.Get(copy!.Value)!).Kv);

        study.Setup.MAs.Text = "123";  // typed, then the study is deleted before its autosave
        study.DeleteCommand.Execute(null);   // nobody signed in may delete (the manager's rule)
        Assert.Null(SimulationManager.Get(id));
        Assert.True(study.FlushSetup());     // nothing waits to be saved any more
        study.Dispose();                     // and leaving the screen writes nothing back
        Assert.Null(SimulationManager.Get(id));
    }
}
