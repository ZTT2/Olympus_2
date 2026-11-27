using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// A25-01: the viewer's pane and key handlers leave alone what happens in a dialog shown inside the viewer (the
/// black-out editor's own image canvas), and the shortcut keys act only without a modifier.
/// </summary>
public class ViewerHostedDialogInputTests
{
    private static async Task<DicomViewerViewModel> Viewer(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    private static KeyEventArgs Press(Avalonia.Interactivity.Interactive target, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target };
        target.RaiseEvent(e);
        return e;
    }

    /// <summary>Opens the black-out editor in the viewer's own dialog host and returns its image canvas.</summary>
    private static async Task<(BlackoutEditorViewModel Editor, DicomImageCanvas Canvas)> OpenEditor(DicomViewerViewModel vm, DicomViewerView view)
    {
        vm.Dialog.Register<BlackoutEditorView, BlackoutEditorViewModel>();
        var editor = new BlackoutEditorViewModel(vm.Dialog, vm.Series.Single().Series);
        await editor.Pane.LoadTask;
        vm.Dialog.CreateDialog(editor).Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = view.GetVisualDescendants().OfType<DicomImageCanvas>().Single(c => ReferenceEquals(c.Pane, editor.Pane));
        return (editor, canvas);
    }

    [AvaloniaFact]
    public async Task A_click_on_the_canvas_in_a_hosted_dialog_leaves_the_active_pane_unchanged()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var view = new DicomViewerView { DataContext = vm };
        var window = TestWindows.Show(view, 1600, 1000);
        try
        {
            var (editor, canvas) = await OpenEditor(vm, view);
            var centre = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), window)!.Value;
            window.MouseDown(centre, MouseButton.Left);
            window.MouseUp(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(vm.Panes[0], vm.ActivePane);
            Assert.True(vm.Panes[0].IsActive);
            editor.Dispose();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Keys_pressed_in_a_hosted_dialog_do_not_reach_the_viewer()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var view = new DicomViewerView { DataContext = vm };
        var window = TestWindows.Show(view, 1600, 1000);
        try
        {
            var (editor, canvas) = await OpenEditor(vm, view);
            vm.Tool = ViewerTool.Distance;
            var showsText = vm.ShowImageText;
            var slice = vm.ActivePane.SliceIndex;

            Press(canvas, Key.T);
            Press(canvas, Key.R);
            Press(canvas, Key.Down);
            Press(canvas, Key.Delete);
            Assert.Equal(ViewerTool.Distance, vm.Tool);
            Assert.Equal(showsText, vm.ShowImageText);
            Assert.Equal(slice, vm.ActivePane.SliceIndex);

            // Esc is left to the dialog (its Cancel): the viewer's tool stays, and the key is not taken unless the dialog took it.
            var escape = Press(canvas, Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ViewerTool.Distance, vm.Tool);
            Assert.True(!escape.Handled || !view.GetVisualDescendants().OfType<BlackoutEditorView>().Any());
            editor.Dispose();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_shortcut_with_a_modifier_held_does_nothing()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var view = new DicomViewerView { DataContext = vm };
        var window = TestWindows.Show(view, 1200, 800);
        try
        {
            var pane = vm.Panes[0];
            var showsText = vm.ShowImageText;
            vm.Tool = ViewerTool.Distance;
            pane.Selected = pane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
            pane.EndShape(new PixelPoint(10, 2));
            foreach (var modifiers in new[] { KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Meta })
            {
                Assert.False(Press(view, Key.Space, modifiers).Handled);
                Assert.False(Press(view, Key.T, modifiers).Handled);
                Assert.False(Press(view, Key.Escape, modifiers).Handled);
                Assert.False(Press(view, Key.Delete, modifiers).Handled);
                Assert.False(Press(view, Key.Back, modifiers).Handled);
            }
            Assert.False(pane.IsPlaying);
            Assert.Equal(showsText, vm.ShowImageText);
            Assert.Equal(ViewerTool.Distance, vm.Tool);
            Assert.Single(pane.Annotations);

            // The same keys without a modifier still work.
            Press(view, Key.Space);
            Assert.True(pane.IsPlaying);
            Press(view, Key.Space);
            Assert.False(pane.IsPlaying);
            Press(view, Key.Escape);
            Assert.Equal(ViewerTool.Pointer, vm.Tool);
            pane.Selected = pane.Annotations.Single();
            Press(view, Key.Delete);
            Assert.Empty(pane.Annotations);
        }
        finally { window.Close(); }
    }
}
