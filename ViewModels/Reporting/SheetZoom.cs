using System;

namespace Olympus_2.ViewModels;

/// <summary>
/// The zoom of the report designer's Design canvas, in percent: 100 shows a sheet at its base width. The canvas (Ctrl and the mouse
/// wheel) and the designer's zoom buttons both step through these values, so they cannot disagree.
/// </summary>
public static class SheetZoom
{
    /// <summary>The smallest zoom, in percent.</summary>
    public const double Min = 50;

    /// <summary>The largest zoom, in percent.</summary>
    public const double Max = 200;

    /// <summary>One step of a zoom button or of the mouse wheel, in percent.</summary>
    public const double Step = 25;

    /// <summary>The zoom a designer opens with, in percent.</summary>
    public const double Default = 100;

    /// <summary>The zoom kept between <see cref="Min"/> and <see cref="Max"/>; not a number gives <see cref="Default"/>.</summary>
    public static double Clamp(double zoom) => double.IsNaN(zoom) ? Default : Math.Clamp(zoom, Min, Max);

    /// <summary>One step in from this zoom.</summary>
    public static double In(double zoom) => Clamp(zoom + Step);

    /// <summary>One step out from this zoom.</summary>
    public static double Out(double zoom) => Clamp(zoom - Step);
}
