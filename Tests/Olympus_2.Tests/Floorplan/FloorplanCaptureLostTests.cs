using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Floorplan;

/// <summary>A02-17: losing pointer capture mid-draw must not leave a stub barrier or zone in the model.</summary>
public class FloorplanCaptureLostTests
{
    private static (FloorplanCanvas Canvas, Avalonia.Controls.Window Window) Show(FloorplanTool tool)
    {
        var canvas = new FloorplanCanvas { Model = new FloorplanModel(), Tool = tool };
        return (canvas, TestWindows.Show(canvas, 800, 600));
    }

    private static void LoseCapture(FloorplanCanvas canvas) =>
        canvas.RaiseEvent(new PointerCaptureLostEventArgs(canvas, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true))
        {
            RoutedEvent = InputElement.PointerCaptureLostEvent
        });

    [AvaloniaTheory]
    [InlineData(FloorplanTool.Wall)]
    [InlineData(FloorplanTool.Door)]
    [InlineData(FloorplanTool.Window)]
    public void Capture_lost_right_after_pressing_a_barrier_tool_leaves_no_barrier(FloorplanTool tool)
    {
        var (canvas, window) = Show(tool);
        window.MouseDown(new Point(300, 300), MouseButton.Left);
        LoseCapture(canvas);
        Assert.Empty(canvas.Model!.Walls);
        Assert.Null(canvas.SelectedItem);
    }

    [AvaloniaFact]
    public void Capture_lost_after_a_tiny_wall_drag_leaves_no_barrier()
    {
        var (canvas, window) = Show(FloorplanTool.Wall);
        window.MouseDown(new Point(300, 300), MouseButton.Left);
        window.MouseMove(new Point(301, 300));
        LoseCapture(canvas);
        Assert.Empty(canvas.Model!.Walls);
    }

    [AvaloniaFact]
    public void Capture_lost_right_after_pressing_the_zone_tool_leaves_no_zone()
    {
        var (canvas, window) = Show(FloorplanTool.Zone);
        window.MouseDown(new Point(300, 300), MouseButton.Left);
        LoseCapture(canvas);
        Assert.Empty(canvas.Model!.Zones);
        Assert.Null(canvas.SelectedItem);
    }

    [AvaloniaFact]
    public void Capture_lost_after_a_real_wall_drag_keeps_the_wall()
    {
        var (canvas, window) = Show(FloorplanTool.Wall);
        window.MouseDown(new Point(300, 300), MouseButton.Left);
        window.MouseMove(new Point(500, 300));
        LoseCapture(canvas);
        Assert.Single(canvas.Model!.Walls);
        Assert.True(canvas.Model.Walls[0].Length >= 0.05);
    }

    [AvaloniaFact]
    public void Capture_lost_during_a_move_keeps_the_barrier_where_it_was_dragged()
    {
        var (canvas, window) = Show(FloorplanTool.Wall);
        window.MouseDown(new Point(300, 300), MouseButton.Left);
        window.MouseMove(new Point(500, 300));
        window.MouseUp(new Point(500, 300), MouseButton.Left);
        canvas.Tool = FloorplanTool.Select;
        var (x1, x2) = (canvas.Model!.Walls[0].X1, canvas.Model.Walls[0].X2);
        window.MouseDown(new Point(400, 300), MouseButton.Left);
        window.MouseMove(new Point(400, 360));
        LoseCapture(canvas);
        Assert.Single(canvas.Model.Walls);
        Assert.Equal(x2 - x1, canvas.Model.Walls[0].X2 - canvas.Model.Walls[0].X1, 6);
        Assert.NotEqual(0, canvas.Model.Walls[0].Y1); // the partial move stays: a consistent, whole barrier
    }
}
