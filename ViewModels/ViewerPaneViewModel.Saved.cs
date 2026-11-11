using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// A pane showing a saved image series: which series it is, its key images and restoring its saved annotations.
public sealed partial class ViewerPaneViewModel
{
    private readonly Dictionary<int, SavedAnnotation> _keyImages = new();

    /// <summary>The saved image series shown, or null for an imported series.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSavedSeries))]
    private ImageSeries? _savedSeries;

    public bool HasSavedSeries => SavedSeries is not null;

    /// <summary>Key images of the saved series by slice.</summary>
    public IReadOnlyDictionary<int, SavedAnnotation> KeyImages => _keyImages;

    /// <summary>True when the slice shown is a key image.</summary>
    public bool IsKeyImage => _keyImages.ContainsKey(SliceIndex);

    partial void OnSliceIndexChanged(int value) => OnPropertyChanged(nameof(IsKeyImage));

    /// <summary>
    /// How saved slice indexes find the images on disk (null: unchanged). When it isn't the identity (a file of the
    /// series is missing), saved annotations are shown on their own images but the pane's slice indexes differ from
    /// the saved ones, so the viewer doesn't save changes (D115).
    /// </summary>
    public SavedSliceMap? SliceMap { get; private set; }

    /// <summary>True when changes on this pane can't be saved because a file of its series is missing.</summary>
    public bool HasShiftedSlices => SliceMap is { IsIdentity: false };

    /// <summary>The pane's slice index of saved slice <paramref name="savedSlice"/>, or null when its image is missing.</summary>
    public int? ScannedSliceOf(int savedSlice) => SliceMap is { } map ? map.ToScanned(savedSlice) : savedSlice;

    /// <summary>
    /// Marks the series loaded last as the saved series <paramref name="s"/> and puts its saved annotations back on
    /// their slices, found through <paramref name="map"/> when given.
    /// </summary>
    public void RestoreSaved(ImageSeries s, IEnumerable<SavedAnnotation> saved, SavedSliceMap? map = null)
    {
        SavedSeries = s;
        SliceMap = map;
        _keyImages.Clear();
        foreach (var stored in saved)
        {
            if (ScannedSliceOf(stored.SliceIndex) is not { } slice) continue;
            var row = slice == stored.SliceIndex ? stored : stored with { SliceIndex = slice };
            if (row.SliceIndex < 0 || row.SliceIndex >= SliceCount) continue;
            if (row.IsKeyImage)
            {
                _keyImages[row.SliceIndex] = row;
                continue;
            }
            if (SavedAnnotationMapper.FromSaved(row) is not { } a) continue;
            AnnotationsOf(row.SliceIndex).Add(a);
            if (IsFrameCurrent && FrameIndex == row.SliceIndex) a.Measure(Frame!);
        }
        OnPropertyChanged(nameof(IsKeyImage));
        AnnotationsChanged?.Invoke(this, System.EventArgs.Empty);
    }

    /// <summary>Sets (or with null clears) the key image of a slice.</summary>
    public void SetKeyImage(int sliceIndex, SavedAnnotation? key)
    {
        if (key is null) _keyImages.Remove(sliceIndex);
        else _keyImages[sliceIndex] = key;
        OnPropertyChanged(nameof(IsKeyImage));
    }

    /// <summary>The slice an annotation is on, or null when it isn't on this pane.</summary>
    public int? SliceOf(Annotation a)
    {
        foreach (var (slice, list) in _bySlice)
            if (list.Contains(a)) return slice;
        return null;
    }

    /// <summary>Every annotation on the pane with its slice.</summary>
    public IEnumerable<(int Slice, Annotation Annotation)> AllAnnotations() =>
        _bySlice.SelectMany(kv => kv.Value.Select(a => (kv.Key, a))).ToList();

    private void ForgetSaved()
    {
        SavedSeries = null;
        SliceMap = null;
        _keyImages.Clear();
    }
}
