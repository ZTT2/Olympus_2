using System;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// A pane that shows a computed image (the difference pane of ImageCompareViewModel, block #25) instead of a series.
public sealed partial class ViewerPaneViewModel
{
    /// <summary>The title of a computed image (null for a pane that shows a series).</summary>
    public string? ComputedTitle { get; private set; }

    /// <summary>True while the pane shows a computed image rather than a series.</summary>
    public bool ShowsComputedFrame => ComputedTitle is not null;

    /// <summary>
    /// Shows <paramref name="frame"/> as a computed image (no series): with this window and LUT, measurable like slice 0 (an ROI
    /// drawn on a difference image gives the Δ statistics of that region and is measured again on each new image).
    /// </summary>
    public void ShowComputedFrame(ImageFrame frame, WindowLevel window, ColourLut lut, string title)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ComputedTitle = title;
        EmptyText = title;
        SliceIndex = 0;
        FrameIndex = 0;
        FrameError = null;
        Window = window;
        Lut = lut;
        Frame = frame;
        foreach (var a in AnnotationsOf(0)) a.Measure(frame);
        Annotations = AnnotationsOf(0);
        OnPropertyChanged(nameof(IsFrameCurrent));
        OnPropertyChanged(nameof(ShowsComputedFrame));
        FrameChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows nothing again (keeps the ROIs drawn on the computed image for the next one).</summary>
    public void ClearComputedFrame()
    {
        if (Frame is null && ComputedTitle is null) return;
        ComputedTitle = null;
        Frame = null;
        FrameIndex = -1;
        OnPropertyChanged(nameof(IsFrameCurrent));
        OnPropertyChanged(nameof(ShowsComputedFrame));
    }
}
