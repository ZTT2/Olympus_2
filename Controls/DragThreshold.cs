using System;
using Avalonia;

namespace Olympus_2.Controls;

/// <summary>
/// When a press becomes a drag, in every view that starts one (the block canvas and palette, the board, the outline, the walkthrough
/// steps and the viewer's series list): the pointer must move more than <see cref="Pixels"/> from where it was pressed. Smaller
/// movements are a click (selection and double-click work as before).
/// </summary>
public static class DragThreshold
{
    public const double Pixels = 4;

    public static bool Exceeded(Point start, Point current)
    {
        var dx = current.X - start.X;
        var dy = current.Y - start.Y;
        return Math.Sqrt(dx * dx + dy * dy) > Pixels;
    }
}
