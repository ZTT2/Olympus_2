using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

// The MPR crosshair (D251): where the other two planes cross this pane, a round handle to rotate (axial pane) or tilt (sagittal
// pane) them, and dragging with the Select tool to move the crosshair.
public partial class DicomImageCanvas
{
    private enum MprDrag { None, Move, Rotate }

    private MprDrag _mprDrag;

    /// <summary>Distance of the rotate handle from the crosshair, as a share of the pane's shorter side.</summary>
    private const double HandleReach = 0.32;

    /// <summary>Hit radius of the handle and gap left around the crosshair centre, screen pixels.</summary>
    private const double HandleRadius = 7, CentreGap = 10;

    /// <summary>The plane colours used by reading stations: axial yellow, coronal green, sagittal red.</summary>
    private static readonly IBrush AxialBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xD3, 0x6B));
    private static readonly IBrush CoronalBrush = new SolidColorBrush(Color.FromRgb(0x4F, 0xD4, 0x6B));
    private static readonly IBrush SagittalBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

    private static IBrush BrushOf(MprOrientation o) => o switch
    {
        MprOrientation.Axial => AxialBrush,
        MprOrientation.Coronal => CoronalBrush,
        _ => SagittalBrush,
    };

    /// <summary>The orientation whose line carries this pane's handle: coronal on the axial pane, axial on the sagittal pane.</summary>
    private static MprOrientation? HandleLineOf(ViewerPaneViewModel pane) => pane.IsMprProjection ? null : pane.MprOrientation switch
    {
        MprOrientation.Axial => MprOrientation.Coronal,
        MprOrientation.Sagittal => MprOrientation.Axial,
        _ => null,
    };

    /// <summary>The crosshair centre on screen, or null when the pane shows no plane yet.</summary>
    private Point? MprCentreOnScreen(ViewerPaneViewModel pane) =>
        pane.MprPlane is { } plane && pane.Mpr is { } s ? ImageToScreen(plane.ToPixel(s.Crosshair.Centre)) : null;

    /// <summary>Where the line of <paramref name="other"/> runs on screen: a point and a unit direction.</summary>
    private (Point At, Vector Dir)? MprLineOnScreen(ViewerPaneViewModel pane, MprOrientation other)
    {
        if (pane.MprPlane is not { } plane || pane.Mpr is not { } s) return null;
        if (plane.Intersection(s.PlaneFor(other)) is not { } line) return null;
        return (ImageToScreen(line.Point), new Vector(line.Dx, line.Dy));
    }

    private Point? MprHandle(ViewerPaneViewModel pane)
    {
        if (HandleLineOf(pane) is not { } o || MprCentreOnScreen(pane) is not { } c || MprLineOnScreen(pane, o) is not { } line) return null;
        var dir = line.Dir.X < 0 ? -line.Dir : line.Dir;   // the handle sits on the right-hand end
        return c + dir * (Math.Min(Bounds.Width, Bounds.Height) * HandleReach);
    }

    private void DrawMprOverlay(DrawingContext context, ViewerPaneViewModel pane)
    {
        if (!pane.IsMpr || pane.MprPlane is null) return;
        var reach = Bounds.Width + Bounds.Height;
        var centre = MprCentreOnScreen(pane);
        foreach (var other in Enum.GetValues<MprOrientation>())
        {
            if (other == pane.MprOrientation && !pane.IsMprProjection) continue;
            if (pane.IsMprProjection && other != MprOrientation.Axial) continue;
            if (MprLineOnScreen(pane, other) is not { } line) continue;
            var pen = new Pen(BrushOf(other), 1.2);
            var c = centre ?? line.At;
            if (pane.IsMprProjection)
            {
                context.DrawLine(pen, line.At - line.Dir * reach, line.At + line.Dir * reach);
                continue;
            }
            context.DrawLine(pen, c - line.Dir * reach, c - line.Dir * CentreGap);
            context.DrawLine(pen, c + line.Dir * CentreGap, c + line.Dir * reach);
        }
        if (MprHandle(pane) is { } h && HandleLineOf(pane) is { } ho)
            context.DrawEllipse(BrushOf(ho), new Pen(Brushes.Black, 1), h, HandleRadius - 1, HandleRadius - 1);
        // The pane's own plane colour as a thin inner border, so the lines in the other panes can be matched to it.
        var own = pane.IsMprProjection ? Brushes.Gray : BrushOf(pane.MprOrientation);
        context.DrawRectangle(null, new Pen(own, 2), new Rect(Bounds.Size).Deflate(3));
    }

    /// <summary>Select tool on an MPR pane, away from any measurement: grab the handle to rotate, else move the crosshair.</summary>
    private bool OnMprPressed(PointerPressedEventArgs e, Point at, ViewerPaneViewModel pane)
    {
        if (!pane.IsMpr || pane.IsMprProjection || pane.Mpr is null || pane.MprPlane is null) return false;
        _mprDrag = MprHandle(pane) is { } h && Distance(h, at) <= HandleRadius + 3 ? MprDrag.Rotate : MprDrag.Move;
        e.Pointer.Capture(this);
        OnMprMoved(at, pane);
        return true;
    }

    private bool OnMprMoved(Point at, ViewerPaneViewModel pane)
    {
        if (_mprDrag == MprDrag.None || pane.Mpr is not { } s || pane.MprPlane is not { } plane) return false;
        if (_mprDrag == MprDrag.Move)
        {
            s.Crosshair = s.Crosshair with { Centre = plane.ToPatient(ScreenToImage(at)) };
            return true;
        }
        if (MprCentreOnScreen(pane) is not { } c) return true;
        var angle = Math.Atan2(at.Y - c.Y, at.X - c.X) * 180 / Math.PI;
        if (angle > 90) angle -= 180;
        if (angle < -90) angle += 180;
        s.Crosshair = (pane.MprOrientation == MprOrientation.Axial
            ? s.Crosshair with { RotationDeg = angle }
            : s.Crosshair with { TiltDeg = -angle }).Clamped();
        return true;
    }

    private bool OnMprReleased()
    {
        if (_mprDrag == MprDrag.None) return false;
        _mprDrag = MprDrag.None;
        return true;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
