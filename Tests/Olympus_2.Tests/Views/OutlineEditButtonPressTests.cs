using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>A27-17 (WP-75): pressing the Edit Test button in the outline never arms a row drag, while a press on the row still does.</summary>
public class OutlineEditButtonPressTests
{
    private static object? PressArmed(OutlinePane pane) =>
        typeof(OutlinePane).GetField("_press", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pane);

    private static Point At(Window window, Control control, double fx, double fy) =>
        control.TranslatePoint(new Point(control.Bounds.Width * fx, control.Bounds.Height * fy), window)!.Value;

    [AvaloniaFact]
    public void A_press_on_the_Edit_Test_button_does_not_start_a_drag_but_a_press_on_the_row_does()
    {
        var definition = new SuiteDefinition();
        definition.Tests.Add(new SuiteTest { Id = "t1", Name = "Alpha", Section = "First" });
        definition.Tests.Add(new SuiteTest { Id = "t2", Name = "Bravo", Section = "First" });
        var pane = new OutlinePane { DataContext = new OutlineViewModel(definition, () => { }) };
        var window = TestWindows.Show(pane, 1200, 800);
        try
        {
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var row = pane.GetVisualDescendants().OfType<ListBoxItem>().First(i => (i.DataContext as OutlineRow)?.Test?.Id == "t2");
            var button = row.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Bounds.Width > 0);

            var onRow = At(window, row, 0.1, 0.5);
            window.MouseDown(onRow, MouseButton.Left);
            Assert.NotNull(PressArmed(pane));                      // the control case: a drag handle
            window.MouseUp(onRow, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(PressArmed(pane));

            // A headless click does not land on this button (the hit test returns the row's presenter), so the press is routed
            // with its Source set to the button, as a real click on it would be.
            PointerPressedEventArgs Press(Visual source) => new(source, new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Mouse, true), window,
                At(window, button, 0.5, 0.5), 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None) { RoutedEvent = InputElement.PointerPressedEvent };
            row.RaiseEvent(Press(row));
            Assert.NotNull(PressArmed(pane));                      // routed the same way, from the row: armed (the routing works)
            button.RaiseEvent(Press(button));
            Assert.Null(PressArmed(pane));                         // the Edit Test button: a click, not a drag handle
        }
        finally { window.Close(); }
    }
}
