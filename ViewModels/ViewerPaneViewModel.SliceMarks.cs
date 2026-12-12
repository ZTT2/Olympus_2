using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>What a tick on the slice strip marks (DCM.12).</summary>
public enum SliceMarkKind { Measurement, KeyImage, Station }

/// <summary>One tick on the slice strip: the slice, what it marks and its tooltip text.</summary>
public sealed record SliceMark(int SliceIndex, SliceMarkKind Kind, string Text);

// The slice strip's marks (DCM.12): slices with measurements, key images and phantom stations.
public sealed partial class ViewerPaneViewModel
{
    private IReadOnlyDictionary<int, string> _stationSlices = new Dictionary<int, string>();

    /// <summary>The slices where the phantom analysis found its stations, with the station names (set by the QA tab).</summary>
    public IReadOnlyDictionary<int, string> StationSlices
    {
        get => _stationSlices;
        set
        {
            _stationSlices = value ?? new Dictionary<int, string>();
            OnPropertyChanged(nameof(StationSlices));
            SliceMarksChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when the strip's marks may have changed (measurements, key images, stations).</summary>
    public event EventHandler? SliceMarksChanged;

    /// <summary>Tells the strip to redraw its marks.</summary>
    public void RaiseSliceMarksChanged() => SliceMarksChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Every mark of the series shown, by slice; key images and stations before measurements on the same slice.</summary>
    public IReadOnlyList<SliceMark> SliceMarks()
    {
        var marks = new List<SliceMark>();
        if (Series is null || IsMpr) return marks;
        foreach (var (index, name) in _stationSlices) marks.Add(new SliceMark(index, SliceMarkKind.Station, name));
        foreach (var index in KeyImages.Keys) marks.Add(new SliceMark(index, SliceMarkKind.KeyImage, "Key image"));
        foreach (var group in AllAnnotations().Where(x => !x.Annotation.IsTransient).GroupBy(x => x.Slice))
            marks.Add(new SliceMark(group.Key, SliceMarkKind.Measurement, Models.TextTools.Plural(group.Count(), "measurement")));
        return marks.Where(m => m.SliceIndex >= 0 && m.SliceIndex < SliceCount).OrderBy(m => m.SliceIndex).ThenBy(m => m.Kind).ToList();
    }
}
