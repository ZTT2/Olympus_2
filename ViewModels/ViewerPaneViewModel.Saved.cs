using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    // ------------------------------------------------------------------ opening a saved series (DCM-07)

    private CancellationTokenSource? _openingCts;

    /// <summary>The progress card's title while a saved series opens in this pane ("Opening the baseline").</summary>
    [ObservableProperty] private string _openingTitle = "Opening the series";

    /// <summary>What is happening while a saved series opens in this pane ("Downloading from the sync service · 42 %"); null otherwise.</summary>
    [ObservableProperty] private string? _openingText;

    /// <summary>How far the download is (0 to 1).</summary>
    [ObservableProperty] private double _openingFraction;

    /// <summary>True while the images are read (no fraction to show).</summary>
    [ObservableProperty] private bool _isOpeningIndeterminate;

    /// <summary>Cancel shows while an opening can still be stopped.</summary>
    public bool CanCancelOpening => _openingCts is not null;

    /// <summary>Starts the progress card on this pane; the token is cancelled by its Cancel. End it with <see cref="EndOpening"/>.</summary>
    internal CancellationToken BeginOpening(string title)
    {
        _openingCts?.Cancel();
        _openingCts = new CancellationTokenSource();
        OpeningTitle = title;
        OpeningFraction = 0;
        IsOpeningIndeterminate = true;
        OpeningText = "Reading the images…";
        OnPropertyChanged(nameof(CanCancelOpening));
        return _openingCts.Token;
    }

    /// <summary>The download moved on: the card shows its percentage.</summary>
    internal void ReportDownload(double fraction)
    {
        OpeningFraction = System.Math.Clamp(fraction, 0, 1);
        IsOpeningIndeterminate = false;
        OpeningText = $"Downloading from the sync service · {(int)System.Math.Round(OpeningFraction * 100)} %";
    }

    /// <summary>The download is done: the card says the images are being read.</summary>
    internal void ReportReading(bool fromIndex)
    {
        IsOpeningIndeterminate = true;
        OpeningText = fromIndex ? "Reading the images (scan index reused)…" : "Reading the images…";
    }

    /// <summary>Takes the progress card away (opened, failed or cancelled), unless a newer opening (another <paramref name="token"/>) took over.</summary>
    internal void EndOpening(CancellationToken token)
    {
        if (_openingCts is null || _openingCts.Token != token) return;
        _openingCts.Dispose();
        _openingCts = null;
        OpeningText = null;
        OnPropertyChanged(nameof(CanCancelOpening));
    }

    /// <summary>Stops the opening of a saved series (the card's Cancel): the pane keeps what it showed.</summary>
    [RelayCommand]
    private void CancelOpening() => _openingCts?.Cancel();
}
