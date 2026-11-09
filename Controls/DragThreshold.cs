using System;
using Avalonia;

namespace Olympus_2.Controls;

/// <summary>
/// When a press on the series list becomes a drag: the pointer must move more than <see cref="Pixels"/> from where it
/// was pressed. Smaller movements are a click (selection and double-click work as before).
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
