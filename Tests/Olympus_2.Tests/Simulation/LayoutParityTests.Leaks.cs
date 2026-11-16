using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The one viewer's moves between workspace views leave no workspace view alive (plan §3.0; T5): every built workspace hosts the
/// viewer's ribbon tabs in its own layout, and the study screen hides the viewer's own ribbon while the viewer is in no view, so no
/// hidden part of the viewer keeps a composition parent that points at the view it left (the leak the Notebook first showed).
/// </summary>
public partial class LayoutParityTests
{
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

    /// <summary>Every ordered pair of built workspaces, the tool row toggled in the first before the switch (the viewer's hidden copy changes too).</summary>
    [AvaloniaFact]
    public void No_workspace_view_outlives_a_switch_between_any_pair_of_workspaces()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { AutoPreview = false });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var gone = SwitchEveryPair(view, study);
            Assert.Equal(BuiltLayouts.Count * (BuiltLayouts.Count - 1), gone.Count);
            for (var i = 0; i < 5 && gone.Any(w => w.View.TryGetTarget(out _)); i++)
            {
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            var alive = gone.Where(w => w.View.TryGetTarget(out _)).Select(w => w.Pair).ToList();
            Assert.True(alive.Count == 0, "still alive after: " + string.Join(", ", alive));
        }
        finally { window.Close(); }
    }

    /// <summary>For each ordered pair (a, b): to a (when not there), the tool row toggled twice, then to b; weak references to each a view left.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<(string Pair, WeakReference<Control> View)> SwitchEveryPair(StudyScreenView view, StudyScreenViewModel study)
    {
        var gone = new List<(string, WeakReference<Control>)>();
        foreach (var from in BuiltLayouts)
            foreach (var to in BuiltLayouts.Where(l => l != from))
            {
                if (study.Layout != from)
                {
                    study.SwitchWorkspaceCommand.Execute(from);
                    Dispatcher.UIThread.RunJobs();
                }
                var left = view.WorkspaceView!;
                Assert.IsType(ViewOf(from), left);
                study.Viewer.IsRibbonMinimised = !study.Viewer.IsRibbonMinimised;
                Dispatcher.UIThread.RunJobs();
                study.Viewer.IsRibbonMinimised = !study.Viewer.IsRibbonMinimised;
                Dispatcher.UIThread.RunJobs();
                study.SwitchWorkspaceCommand.Execute(to);
                Dispatcher.UIThread.RunJobs();
                Assert.IsType(ViewOf(to), view.WorkspaceView);
                Assert.Same(view.WorkspaceView!.FindControl<Decorator>(StudyScreenView.ViewerSlotName), view.ViewerView!.Parent);
                Assert.False(study.Viewer.ShowsRibbon);
                gone.Add(($"{from} → {to}", new WeakReference<Control>(left)));
            }
        return gone;
    }
}
