using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.Simulation;

namespace Olympus_2.Controls;

/// <summary>
/// The small line drawing of a simulation workspace in the Workspace menu (plan §3.0): outlines of its regions, drawn to
/// the control's size in <see cref="Foreground"/>. Decorative: the menu row's text names the workspace.
/// </summary>
public sealed class WorkspaceGlyph : Control
{
    public static readonly StyledProperty<SimulationLayout> LayoutProperty =
        AvaloniaProperty.Register<WorkspaceGlyph, SimulationLayout>(nameof(Layout));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<WorkspaceGlyph, IBrush?>(nameof(Foreground));

    /// <summary>The stroke of the outlines, device-independent pixels.</summary>
    private const double StrokeThickness = 1;

    /// <summary>A region's corner rounding as a share of the glyph's height (our choice: just enough to soften the corners).</summary>
    private const double CornerShare = 0.04;

    static WorkspaceGlyph()
    {
        AffectsRender<WorkspaceGlyph>(LayoutProperty, ForegroundProperty);
    }

    /// <summary>The workspace drawn.</summary>
    public SimulationLayout Layout
    {
        get => GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    /// <summary>The outline colour.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The regions of a workspace as rectangles in a unit square (x, y, width, height; 0–1), the arrangement of plan §3.0.</summary>
    public static IReadOnlyList<Rect> RegionsOf(SimulationLayout layout) => layout switch
    {
        // Pipeline canvas: five stage nodes in a row, the image node largest, and a bottom drawer.
        SimulationLayout.Pipeline =>
        [
            new(0.00, 0.30, 0.12, 0.20), new(0.16, 0.30, 0.12, 0.20), new(0.32, 0.30, 0.12, 0.20), new(0.48, 0.30, 0.12, 0.20),
            new(0.66, 0.10, 0.34, 0.60), new(0.00, 0.80, 1.00, 0.20),
        ],
        // Instrument console: the gantry square with the scan plane, readouts on the right, a filmstrip under them.
        SimulationLayout.Instrument =>
        [
            new(0.00, 0.00, 0.52, 0.72), new(0.20, 0.00, 0.12, 0.72), new(0.58, 0.00, 0.42, 0.20), new(0.58, 0.26, 0.42, 0.20),
            new(0.58, 0.52, 0.42, 0.20), new(0.00, 0.80, 0.18, 0.20), new(0.21, 0.80, 0.18, 0.20), new(0.42, 0.80, 0.18, 0.20),
            new(0.63, 0.80, 0.18, 0.20), new(0.84, 0.80, 0.16, 0.20),
        ],
        // Teaching notebook: an outline margin and a column of numbered cells, the image cell tallest.
        SimulationLayout.Notebook =>
        [
            new(0.00, 0.00, 0.14, 1.00), new(0.20, 0.00, 0.80, 0.22), new(0.20, 0.28, 0.80, 0.44), new(0.20, 0.78, 0.80, 0.22),
        ],
        // Ribbon console: the ribbon on top, the study rail left, the viewer centre and the side panel right.
        _ =>
        [
            new(0.00, 0.00, 1.00, 0.18), new(0.00, 0.24, 0.10, 0.76), new(0.14, 0.24, 0.58, 0.76), new(0.76, 0.24, 0.24, 0.76),
        ],
    };

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Foreground is not { } brush || Bounds.Width <= StrokeThickness * 2 || Bounds.Height <= StrokeThickness * 2) return;
        var pen = new Pen(brush, StrokeThickness);
        var half = StrokeThickness / 2;
        var width = Bounds.Width - StrokeThickness;
        var height = Bounds.Height - StrokeThickness;
        var corner = height * CornerShare;
        foreach (var r in RegionsOf(Layout))
        {
            var rect = new Rect(half + r.X * width, half + r.Y * height, r.Width * width, r.Height * height);
            context.DrawRectangle(null, pen, rect, corner, corner);
        }
    }
}
