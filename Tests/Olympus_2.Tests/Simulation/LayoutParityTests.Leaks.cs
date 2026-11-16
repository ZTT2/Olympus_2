using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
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

    /// <summary>
    /// Measurements opened and closed inside a workspace (the viewer's side panel hidden while the viewer sits in that view), and the
    /// compact status shown and cleared there, leave no workspace view alive after 20 switches, every step drawn (the merge round's
    /// open risk: a hidden side panel's borders kept composition visuals whose parents ran up to the view it left; the viewer now
    /// replaces a hidden side panel when it moves, DicomViewerView.MoveOutOf).
    /// </summary>
    [AvaloniaFact]
    public async Task Opening_and_closing_Measurements_leaves_no_workspace_view_alive_after_20_switches()
    {
        using var db = TestDatabase.Create();
        // a Complete study with its series: the viewer (and so Measurements) shows only once there is a reconstruction
        using var study = new StudyScreenViewModel(await CompleteStudyWithSeries(),
            settings: UserSimulationSettings.Default with { AutoPreview = false });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.Viewer.ActivePane.HasSeries, "the viewer did not load the default reconstruction");
            var viewer = view.ViewerView!;
            var side = viewer.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SidePanelHost");
            // in each workspace: Measurements opened and closed with its toolbar toggle (each step drawn), then on to the next
            var gone = ToggleMeasurementsInEachWorkspace(view, study, window, side);
            gone.AddRange(Switch20Times(view, study, viewer));
            window.CaptureRenderedFrame();
            // (collected while the panel is still hidden: showing it again would hide the leak)
            for (var i = 0; i < 5 && gone.Any(w => w.TryGetTarget(out _)); i++)
            {
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            if (gone.Any(w => w.TryGetTarget(out _)))
                Assert.Fail("still alive: " + string.Join(", ", Survivors(gone)) + "; held by: " + ReferencePathTo(gone, window));
            study.Viewer.IsSidePanelOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(side.IsEffectivelyVisible, "Measurements did not open after the switches");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// The chain of fields from the window (or a static field of Avalonia or the app) to the last workspace view still alive, for the
    /// failure message: a reflection walk standing in for a heap dump (it found the hidden side panel's stale composition visuals).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ReferencePathTo(List<WeakReference<Control>> gone, object root)
    {
        object? target = null;
        foreach (var w in gone) if (w.TryGetTarget(out var c)) target = c;
        if (target is null) return "none alive";
        var parent = new Dictionary<object, (object? From, string Via)>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>();
        void Add(object v, object? from, string via)
        {
            if (v.GetType().IsPrimitive || v is string || v is Type || v is System.Reflection.MemberInfo || v is System.Reflection.Assembly) return;
            if (parent.ContainsKey(v)) return;
            parent[v] = (from, via);
            queue.Enqueue(v);
        }
        Add(root, null, "window");
        foreach (var asm in new[] { typeof(Avalonia.Visual).Assembly, typeof(Avalonia.Controls.Control).Assembly, typeof(Avalonia.Threading.Dispatcher).Assembly, typeof(StudyScreenView).Assembly }.Distinct())
        foreach (var t in asm.GetTypes())
        {
            if (t.ContainsGenericParameters) continue;
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (f.IsLiteral) continue;
                try { if (f.GetValue(null) is { } v) Add(v, null, $"static {t.FullName}.{f.Name}"); } catch { }
            }
        }
        var found = false;
        while (queue.Count > 0 && parent.Count < 4_000_000)
        {
            var obj = queue.Dequeue();
            if (ReferenceEquals(obj, target)) { found = true; break; }
            var type = obj.GetType();
            if (obj is Array array)
            {
                if (type.GetElementType()!.IsPrimitive) continue;
                var i = 0;
                foreach (var e in array) { if (e is not null) Add(e, obj, $"[{i}]"); i++; }
                continue;
            }
            for (var t = type; t is not null; t = t.BaseType)
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType.IsPrimitive || f.FieldType.IsPointer || f.FieldType.IsByRefLike) continue;
                    object? v;
                    try { v = f.GetValue(obj); } catch { continue; }
                    if (v is not null) Add(v, obj, t.Name + ":" + f.Name);
                }
        }
        if (!found) return $"not found ({parent.Count} objects)";
        var steps = new List<string>();
        for (object? o = target; o is not null; o = parent[o].From) steps.Add(parent[o].Via + " (" + o.GetType().Name + (o is Avalonia.StyledElement se ? "#" + se.Name + " vis=" + (se as Avalonia.Visual)?.IsVisible + " attached=" + (se as Avalonia.Visual)?.IsAttachedToVisualTree() : "") + ")");
        steps.Reverse();
        return string.Join(" -> ", steps);
    }

    /// <summary>In each built workspace: Measurements on and off with the workspace's own toggle, every step drawn; weak references to each view left.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference<Control>> ToggleMeasurementsInEachWorkspace(StudyScreenView view, StudyScreenViewModel study, Window window, Border side)
    {
        var gone = new List<WeakReference<Control>>();
        foreach (var layout in BuiltLayouts.Concat(BuiltLayouts.Reverse()))
        {
            if (study.Layout != layout)
            {
                study.SwitchWorkspaceCommand.Execute(layout);
                Dispatcher.UIThread.RunJobs();
            }
            var workspace = view.WorkspaceView!;
            window.CaptureRenderedFrame();
            var toggle = workspace.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
                .FirstOrDefault(t => t.Name == "ViewerPanelToggle" && t.IsEffectivelyVisible);
            void Toggle(bool open)
            {
                if (toggle is not null) toggle.IsChecked = open;
                else study.Viewer.IsSidePanelOpen = open;
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame();
            }
            Toggle(true);
            Assert.True(side.IsEffectivelyVisible, $"{layout}: Measurements did not open");
            Toggle(false);
            Assert.False(side.IsEffectivelyVisible, $"{layout}: Measurements did not close");
            // the viewer's compact status line over the panes shows and clears in place too (a load that failed, then one that worked)
            study.Viewer.StatusText = "No simulated images to show.";
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
            study.Viewer.StatusText = null;
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
            gone.Add(new WeakReference<Control>(workspace));
            study.SwitchWorkspaceCommand.Execute(BuiltLayouts.First(l => l != layout));
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
        }
        return gone;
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
            // the viewer is the image once a reconstruction exists; until then the preview takes its place (review finding 3 of 6B)
            Assert.Equal(!study.ShowsPreviewPane, viewer.IsEffectivelyVisible);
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
