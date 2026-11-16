using System;

namespace Olympus_2.ViewModels;

/// <summary>A slice slider bound to the pane (the Teaching notebook's slider under the image, T7).</summary>
public sealed partial class ViewerPaneViewModel
{
    /// <summary>The slice a slider shows; setting it shows that slice as the arrow keys do (linked panes follow).</summary>
    public int SliderSlice
    {
        get => SliceIndex;
        set
        {
            if (value != SliceIndex) ShowSlice(value, notify: true);
        }
    }

    /// <summary>The last slice's index (0 with no series): the slider's maximum.</summary>
    public int LastSliceIndex => Math.Max(0, SliceCount - 1);

    /// <summary>The series has more than one slice, so a slider has somewhere to go.</summary>
    public bool HasManySlices => SliceCount > 1;
}
