using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Workspaces;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Workspace parity and the viewer's re-parenting (step 6.12a2, plan §3.0): every workspace built so far reaches exactly
/// the study screen's commands (<see cref="SimulationCommands"/>) through visible controls, the ⋯ menu and the Workspace
/// menu in every state; the one viewer moves between workspaces without a workspace view staying alive.
/// </summary>
public partial class LayoutParityTests
{
    /// <summary>
    /// The workspaces whose arrangement is built (6A: the Ribbon console; 6B: the Instrument console, step 6.12d, the Pipeline canvas,
    /// step 6.12c, and the Teaching notebook, step 6.12e): the one list every parity, layout and leak test runs over.
    /// </summary>
    public static IReadOnlyList<SimulationLayout> BuiltLayouts { get; } = [SimulationLayout.Ribbon, SimulationLayout.Instrument, SimulationLayout.Pipeline, SimulationLayout.Notebook];

    /// <summary>The view the study screen must show for each built workspace.</summary>
    public static Type ViewOf(SimulationLayout layout) => layout switch
    {
        SimulationLayout.Instrument => typeof(InstrumentWorkspaceView),
        SimulationLayout.Pipeline => typeof(PipelineWorkspaceView),
        SimulationLayout.Notebook => typeof(NotebookWorkspaceView),
        _ => typeof(RibbonWorkspaceView),
    };

    /// <summary>
    /// The workspaces whose arrangement is built (<see cref="BuiltLayouts"/>) in every state, Complete
    /// also with its files on this computer, without its raw data ("Raw data not on this computer") and without its reconstruction's
    /// folder ("Reconstruction files missing").
    /// </summary>
    public static TheoryData<SimulationLayout, SimulatedStudyState, string> Cases()
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState, string>();
        foreach (var layout in BuiltLayouts)
        {
            foreach (var state in Enum.GetValues<SimulatedStudyState>()) data.Add(layout, state, string.Empty);
            foreach (var condition in new[] { ReconstructionsTests.FilesHere, ReconstructionsTests.NoRawData, ReconstructionsTests.FilesMissing, ReconstructionJob })
                data.Add(layout, SimulatedStudyState.Complete, condition);
            data.Add(layout, SimulatedStudyState.Running, Queued);
        }
        return data;
    }

    /// <summary>Conditions with a job: a Running study whose acquisition waits its turn; a Complete study with a reconstruction running.</summary>
    public const string Queued = "queued", ReconstructionJob = "with a reconstruction job";

    /// <summary>The study's job for a condition with one (set on the screen as the jobs would report it).</summary>
    private static SimulationJobInfo? JobFor(string condition, string uid) => condition switch
    {
        Queued => new SimulationJobInfo(1, uid, "Study", SimulationJobKind.Acquisition, SimulationJobState.Queued, null, 0, null, 2),
        ReconstructionJob => new SimulationJobInfo(2, uid, "Study", SimulationJobKind.Reconstruction, SimulationJobState.Running, "reconstruct", 0.5,
            DateTime.UtcNow, null, "FBP Bone"),
        _ => null,
    };

    /// <summary>The ⋯ menu's entries as the view binds them: the flyout is opened and its list's ItemsSource read (not the view model's list).</summary>
    private static IReadOnlyList<ICommand> MoreMenuCommands(StudyScreenView view)
    {
        var button = view.FindControl<Button>("MoreButton")!;
        var flyout = (Flyout)button.Flyout!;
        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        try
        {
            var list = ((flyout.Content as Border)?.Child as ItemsControl) ?? throw new InvalidOperationException("The ⋯ menu has no list.");
            Assert.Equal("MoreEntriesList", list.Name);
            var items = Assert.IsAssignableFrom<IEnumerable<StudyMenuEntry>>(list.ItemsSource);
            return items.Select(e => (ICommand)e.Command).ToList();
        }
        finally
        {
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>The study's last side-panel tab (0 Set-up, 1 Reconstructions, 2 Ground truth, 3 Details).</summary>
    private const int LastSidePanelTab = 3;

    private static Window Show(Control content)
    {
        var window = new Window { Width = 1920, Height = 1080, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>
    /// The commands of the visible buttons outside the hosted viewer (its own ribbon is the viewer's, not the study
    /// screen's) in every tab of the workspace's ribbon and side panel (a tab is one click away, as the ⋯ menu is) and with each
    /// of the study's side-panel tabs shown (the Instrument console's drawer opens on Ground Truth or Details: one named click),
    /// plus the item view models of the two menus, whose flyouts are not in the headless visual tree.
    /// </summary>
    private static HashSet<ICommand> Reached(StudyScreenView view, StudyScreenViewModel study)
    {
        var reached = new HashSet<ICommand>(ReferenceEqualityComparer.Instance);
        void Collect()
        {
            foreach (var button in view.GetVisualDescendants().OfType<Button>())
            {
                if (button.Command is not { } command || !button.IsEffectivelyVisible) continue;
                // The viewer's own tools (in the viewer, or its ribbon tabs hosted in the View tab) are the viewer's, not the study screen's.
                if (button.FindAncestorOfType<DicomViewerView>() is not null || button.FindAncestorOfType<ViewerRibbonTabs>() is not null) continue;
                reached.Add(command);
            }
        }
        Collect();
        var tabs = view.WorkspaceView!.GetVisualDescendants().OfType<TabControl>()
            .Where(t => t.FindAncestorOfType<DicomViewerView>() is null && t.FindAncestorOfType<ViewerRibbonTabs>(includeSelf: true) is null).ToList();
        foreach (var tabControl in tabs)
        {
            var before = tabControl.SelectedIndex;
            for (var i = 0; i < tabControl.ItemCount; i++)
            {
                tabControl.SelectedIndex = i;
                Dispatcher.UIThread.RunJobs();
                Collect();
            }
            tabControl.SelectedIndex = before;
            Dispatcher.UIThread.RunJobs();
        }
        var shownTab = study.SelectedSidePanelTab;
        for (var tab = 0; tab <= LastSidePanelTab; tab++)
        {
            study.SelectedSidePanelTab = tab;
            Dispatcher.UIThread.RunJobs();
            Collect();
        }
        study.SelectedSidePanelTab = shownTab;
        Dispatcher.UIThread.RunJobs();
        // The Pipeline canvas: each node's inspector is one click away (selecting the node), as a tab is.
        foreach (var graph in view.WorkspaceView!.GetVisualDescendants().OfType<Olympus_2.Controls.StageGraph>().Where(g => g.IsEffectivelyVisible).ToList())
        {
            var before = graph.SelectedIndex;
            for (var i = 0; i < graph.ItemCount; i++)
            {
                graph.SelectedIndex = i;
                Dispatcher.UIThread.RunJobs();
                Collect();
            }
            graph.SelectedIndex = before;
            Dispatcher.UIThread.RunJobs();
        }
        if (view.FindControl<Button>("MoreButton")!.IsEffectivelyVisible)
            foreach (var command in MoreMenuCommands(view)) reached.Add(command);
        if (view.FindControl<Button>("WorkspaceButton")!.IsEffectivelyVisible)
            foreach (var choice in study.WorkspaceChoices) reached.Add(choice.Command);
        return reached;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task Every_command_of_the_study_screen_has_a_visible_control_in_every_state(SimulationLayout layout, SimulatedStudyState state, string condition)
    {
        using var db = TestDatabase.Create();
        var id = condition is "" or Queued ? SimulationPageTests.StudyIn(state)
            : ReconstructionsTests.CompleteStudy(condition == ReconstructionJob ? ReconstructionsTests.FilesHere : condition);
        using var study = new StudyScreenViewModel(id, settings: UserSimulationSettings.Default with { Layout = layout });
        // The ground truth's read never ends here (until the screen closes): its transient Cancel and Retry stay hidden.
        study.GroundTruth.ReadVolume = (_, token) =>
        {
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        if (JobFor(condition, "pending") is not null)
        {
            await StudyPreviewTests.PumpUntil(() => study.StudyUid is not null, "the study did not load");
            study.Job = JobFor(condition, study.StudyUid!);
        }
        // The study browser open and the first-run hint showing, so their commands have their controls.
        study.IsStudyBrowserExpanded = true;
        Assert.True(study.ShowLayoutHint);
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            Assert.IsType(ViewOf(layout), view.WorkspaceView);
            Assert.Equal(layout, Assert.IsAssignableFrom<WorkspaceViewModel>(view.WorkspaceView!.DataContext).Layout);
            var expected = study.Commands.ShownIn(state).ToHashSet(ReferenceEqualityComparer.Instance);
            var reached = Reached(view, study);

            var missing = study.Commands.All.Where(c => expected.Contains(c.Command) && !reached.Contains(c.Command)).Select(c => c.Name).ToList();
            var extra = reached.Where(c => !expected.Contains(c)).ToList();
            Assert.True(missing.Count == 0, $"{layout} in {state} {condition}: no visible control for " + string.Join(", ", missing));
            Assert.True(extra.Count == 0, $"{layout} in {state} {condition}: {extra.Count} visible command(s) not listed in SimulationCommands");
        }
        finally { window.Close(); }
    }

    /// <summary>The Set-up kernel fields (6.12a2 amended: family, type, sub-type, index, name; method and strength join in Phase 7) by control name.</summary>
    public static IReadOnlyList<string> KernelFields { get; } = ["GenericSegment", "SiemensSegment", "TypeBox", "SubTypeList", "IndexSlider", "KernelNameBox"];

    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Draft)]
    [InlineData(SimulatedStudyState.Complete)]
    public void Every_kernel_field_is_visible_in_Set_up_or_one_named_click_away_in_the_ribbon(SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Ribbon });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            study.SelectedSidePanelTab = 0;   // Set-up
            Dispatcher.UIThread.RunJobs();
            var section = view.GetVisualDescendants().OfType<Olympus_2.Views.Simulation.Panels.ReconstructionSection>().Single(s => s.IsEffectivelyVisible);
            var picker = section.GetVisualDescendants().OfType<Olympus_2.Views.Simulation.Panels.KernelPicker>().Single();
            Assert.All(KernelFields, name => Assert.True(picker.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible),
                $"{state}: Set-up's {name} is not visible"));
            // the ribbon's Reconstruct tab names the same picker one click away (its flyout)
            Button? kernelButton = null;
            foreach (var tabs in view.WorkspaceView!.GetVisualDescendants().OfType<TabControl>().ToList())
                for (var i = 0; i < tabs.ItemCount && kernelButton is null; i++)
                {
                    tabs.SelectedIndex = i;
                    Dispatcher.UIThread.RunJobs();
                    kernelButton = view.WorkspaceView!.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "RibbonKernel" && b.IsEffectivelyVisible);
                }
            Assert.NotNull(kernelButton);
            Assert.StartsWith("Default reconstruction kernel ", Avalonia.Automation.AutomationProperties.GetName(kernelButton));
            var flyout = (Flyout)kernelButton!.Flyout!;
            flyout.ShowAt(kernelButton);
            Dispatcher.UIThread.RunJobs();
            try
            {
                var content = Assert.IsType<Olympus_2.Views.Simulation.Panels.KernelPicker>(((flyout.Content as Border)?.Child as ScrollViewer)?.Content);
                Assert.Same(study.Setup.KernelPicker, content.DataContext);
            }
            finally
            {
                flyout.Hide();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// The Notebook (6.12c–e amended): the kernel's name is visible in the Acquisition cell's kernel token, and the token's named button
    /// opens the cell's edit tray with the whole KernelPicker (family, type, sub-type, index, name): one named click, in every state.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Draft)]
    [InlineData(SimulatedStudyState.Running)]
    [InlineData(SimulatedStudyState.Complete)]
    [InlineData(SimulatedStudyState.Failed)]
    [InlineData(SimulatedStudyState.Interrupted)]
    public void Every_kernel_field_is_visible_or_one_named_click_away_in_the_Notebook(SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            Control Named(string name) => notebook.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            var nameBox = Assert.IsType<TextBox>(Named("KernelTokenBox"));
            Assert.True(nameBox.IsEffectivelyVisible, $"{state}: the kernel token is not visible");
            Assert.Equal(study.Setup.Kernel, nameBox.Text);
            Assert.False(Named("KernelTray").IsEffectivelyVisible);

            var trayButton = Assert.IsType<ToggleButton>(Named("KernelTrayButton"));
            Assert.True(trayButton.IsEffectivelyVisible);
            Assert.StartsWith("Default reconstruction kernel ", Avalonia.Automation.AutomationProperties.GetName(trayButton));
            Toggle(trayButton);   // the one named click (as a screen reader or a click does it)
            Dispatcher.UIThread.RunJobs();

            var picker = Assert.IsType<Olympus_2.Views.Simulation.Panels.KernelPicker>(Named("TrayKernelPicker"));
            Assert.True(picker.IsEffectivelyVisible, $"{state}: the edit tray did not open");
            Assert.Same(study.Setup.KernelPicker, picker.DataContext);
            Assert.All(KernelFields, name => Assert.True(picker.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible),
                $"{state}: the tray's {name} is not visible"));
            Toggle(trayButton);
            Dispatcher.UIThread.RunJobs();
            Assert.False(picker.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    /// <summary>Toggles a toggle button through its automation peer: what a click or a screen reader's "toggle" does.</summary>
    private static void Toggle(ToggleButton button)
    {
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button);
        Assert.IsAssignableFrom<Avalonia.Automation.Provider.IToggleProvider>(peer).Toggle();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Every_listed_command_is_shown_in_some_state()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var states = Enum.GetValues<SimulatedStudyState>();
        Assert.All(study.Commands.All, c => Assert.Contains(states, s => c.ShownIn(s)));
        Assert.Equal(study.Commands.All.Count, study.Commands.All.Select(c => c.Command).Distinct().Count());
    }

    [AvaloniaFact]
    public void The_one_viewer_moves_into_each_workspace_and_no_workspace_view_outlives_20_switches()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var viewer = view.ViewerView!;
            Assert.Same(study.Viewer, viewer.DataContext);
            var gone = Switch20Times(view, study, viewer);

            Assert.Same(viewer, view.ViewerView);
            Assert.Same(study.Viewer, viewer.DataContext);
            Assert.Single(view.GetVisualDescendants().OfType<DicomViewerView>());
            for (var i = 0; i < 5 && gone.Any(w => w.TryGetTarget(out _)); i++)
            {
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            Assert.True(!gone.Any(w => w.TryGetTarget(out _)), "still alive: " + string.Join(", ", Survivors(gone)));
        }
        finally { window.Close(); }
    }

    /// <summary>The workspace views still alive, by type and switch number (a method of its own, so no hidden local keeps one alive).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IEnumerable<string> Survivors(List<WeakReference<Control>> gone) =>
        gone.Select((w, i) => w.TryGetTarget(out var c) ? $"{c.GetType().Name} (switch {i + 1})" : null).OfType<string>().ToList();

    /// <summary>Switches through all four workspaces 20 times; returns weak references to every workspace view no longer on screen.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference<Control>> Switch20Times(StudyScreenView view, StudyScreenViewModel study, DicomViewerView viewer)
    {
        var gone = new List<WeakReference<Control>>();
        var order = SimulationLayouts.All;
        for (var i = 1; i <= 20; i++)
        {
            var before = view.WorkspaceView!;
            study.SwitchWorkspaceCommand.Execute(order[i % order.Count]);
            Dispatcher.UIThread.RunJobs();
            var now = view.WorkspaceView!;
            Assert.NotSame(before, now);
            Assert.Equal(order[i % order.Count], ((WorkspaceViewModel)now.DataContext!).Layout);
            Assert.Same(now.FindControl<Decorator>(StudyScreenView.ViewerSlotName), viewer.Parent);
            Assert.True(viewer.IsEffectivelyVisible);
            gone.Add(new WeakReference<Control>(before));
        }
        return gone;
    }
}
