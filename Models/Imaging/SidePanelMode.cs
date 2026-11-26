using System;

namespace Olympus_2.Models.Imaging;

/// <summary>Where the DICOM Viewer's side panel is shown.</summary>
public enum SidePanelMode
{
    /// <summary>At its fixed docked width, beside the panes.</summary>
    Docked,

    /// <summary>Wider, in place, beside the panes.</summary>
    Expanded,

    /// <summary>In its own window.</summary>
    PoppedOut,
}

/// <summary>The side panel's tabs, in the order shown.</summary>
public enum SidePanelTab { Series, Measurements, Profile, Header, PhantomAnalysis }

/// <summary>The side panel's widths. Pure, so the rule can be tested without a window.</summary>
public static class SidePanelLayout
{
    /// <summary>The docked width (the side panel's width in the theme, SidePanelWidth).</summary>
    public const double Docked = 580;

    /// <summary>The narrowest the panes may be made by an expanded side panel.</summary>
    public const double MinPanes = 480;

    /// <summary>The share of the width that panes and side panel share which the expanded side panel takes.</summary>
    public const double ExpandedShare = 0.45;

    /// <summary>
    /// The expanded width for <paramref name="available"/>, the width shared by the panes and the side panel: 45 %
    /// of it, reduced so the panes keep <see cref="MinPanes"/>, and never narrower than <see cref="Docked"/>.
    /// </summary>
    public static double ExpandedWidth(double available) =>
        Math.Max(Docked, Math.Min(available * ExpandedShare, available - MinPanes));
}
