using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>The mouse tool chosen on the DICOM Viewer toolbar.</summary>
public enum ViewerTool { Pointer, Pan, Zoom, Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text }

/// <summary>What changed in a pane, for synchronising the others.</summary>
public enum ViewChangeKind { Slice, Window, Zoom, Pan }

/// <summary>
/// One viewer pane: the series shown, the current slice, window/level, zoom and pan, cine, and the
/// annotations on each slice. Frames are decoded off the UI thread through a <see cref="FrameCache"/>.
/// </summary>
public sealed partial class ViewerPaneViewModel : ObservableObject, IDisposable
{
    private FrameCache? _cache;
    private readonly LatestOnly<ImageFrame?> _latest = new();
    private DispatcherTimer? _cine;
    private bool _windowChosen;

    [ObservableProperty] private ImportedSeries? _series;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SliderSlice))] private int _sliceIndex;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LastSliceIndex), nameof(HasManySlices))] private int _sliceCount;
    [ObservableProperty] private ImageFrame? _frame;
    [ObservableProperty] private WindowLevel _window = new(40, 400);
    [ObservableProperty] private bool _invert;

    /// <summary>The colour LUT applied after window/level (the pane's Invert applies before it). Grey until changed; reset to Grey when a series is shown.</summary>
    [ObservableProperty] private ColourLut _lut = ColourLuts.Grey;
    [ObservableProperty] private double _zoom = 1;
    [ObservableProperty] private double _panX;
    [ObservableProperty] private double _panY;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private string? _frameError;
    [ObservableProperty] private string _sliceText = string.Empty;
    [ObservableProperty] private string _positionText = string.Empty;
    [ObservableProperty] private bool _isActive;

    /// <summary>Black-out rectangles drawn over the image (black-out editor); null elsewhere.</summary>
    [ObservableProperty] private IReadOnlyList<BlackoutRect>? _blackoutPreview;

    /// <summary>True: the black-out rectangles are filled black after window/level; false: outlined only.</summary>
    [ObservableProperty] private bool _blackoutFill = true;

    private ImageTextContent _imageText = new();

    /// <summary>
    /// The image text of this pane (corner text, orientation letters, scale): a new instance whenever one of its
    /// inputs changes, and default content when no series is shown.
    /// </summary>
    public ImageTextContent ImageText
    {
        get => _imageText;
        private set
        {
            _imageText = value;
            OnPropertyChanged(nameof(ImageText));
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(Series): case nameof(SliceIndex): case nameof(SliceCount): case nameof(SliceText):
            case nameof(PositionText): case nameof(Window): case nameof(Zoom): case nameof(IsKeyImage):
            case nameof(SavedSeries): case nameof(Title): case nameof(Presets):
                ImageText = BuildImageText();
                break;
        }
    }

    /// <summary>Builds the image text of the slice shown from the pane's current state.</summary>
    private ImageTextContent BuildImageText()
    {
        if (Series is null || SliceCount < 1) return new ImageTextContent();
        var image = Series.FrameAt(Math.Clamp(SliceIndex, 0, Math.Min(SliceCount, Series.FrameCount) - 1)).Header.Image;
        var markers = new List<string>();
        if (IsKeyImage) markers.Add("Key image");
        if (SavedSeries?.IsBaseline == true) markers.Add("Baseline");
        // DX, CR and mammography (DCM.14): the exposure index in the corner, flagged when the DI is outside ±1.
        if (!IsMpr && ExposureIndexReading.From(image?.Technique) is { } ei)
            markers.Add(ei.Text(CultureInfo.CurrentCulture) + (ei.IsOutside ? " (outside ±1)" : string.Empty));
        var technique = new List<string>();
        if (image is not null && !IsMpr)   // a reformatted plane crosses many slices, so one slice's technique would mislead
            foreach (var name in TechniqueFormat.CornerOrder)
                if (image.Technique.TryGetValue(name, out var raw)) technique.Add(TechniqueFormat.Corner(name, raw));
        return new ImageTextContent
        {
            Title = Title,
            StudyDate = Series.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
            Markers = markers,
            SliceCounter = SliceText,
            WidestSliceCounter = $"{SliceCount} / {SliceCount}",
            Position = PositionText,
            Technique = technique,
            Window = WindowText,
            PresetName = Presets.FirstOrDefault(p => p.Value == Window)?.Name,
            Zoom = "Zoom " + (Zoom * 100).ToString("0", CultureInfo.CurrentCulture) + " %",
            Letters = IsMpr ? ImageGeometry.EdgeLettersOf(Frame?.Orientation, null)
                : image is null ? null : ImageGeometry.EdgeLettersOf(image.Orientation, image.PatientOrientation),
            MmPerPixel = IsMpr ? Frame?.ColumnSpacingMm : image?.ColumnSpacingMm,
        };
    }
    public int CineFps { get; set; } = 10;

    private double?[] _slicePositions = Array.Empty<double?>();

    /// <summary>The slice shown before the last change (for synchronising panes without positions).</summary>
    public int PreviousSliceIndex { get; private set; }

    /// <summary>True when every slice has a position along the slice normal.</summary>
    public bool HasSlicePositions => _slicePositions.Length > 0 && _slicePositions.All(p => p.HasValue);

    /// <summary>Position (mm) of slice <paramref name="index"/> along the normal, from its header.</summary>
    public double? SlicePositionOf(int index) => index >= 0 && index < _slicePositions.Length ? _slicePositions[index] : null;

    /// <summary>The slice whose position is closest to <paramref name="positionMm"/>.</summary>
    public int NearestSliceTo(double positionMm)
    {
        var best = 0; var bestDistance = double.MaxValue;
        for (var i = 0; i < _slicePositions.Length; i++)
        {
            if (_slicePositions[i] is not { } z) continue;
            var d = Math.Abs(z - positionMm);
            if (d < bestDistance) { best = i; bestDistance = d; }
        }
        return best;
    }

    /// <summary>The load started by the last slice change; tests and callers can await it.</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The built-in presets of the series' modality (keys 1–6), then the windows of the shown frame's header (header
    /// presets: its windows and VOI LUT, keys after the built-in ones; one equal to a built-in preset is left out), then the signed-in account's custom window/level
    /// presets (no key). Read from the <see cref="WindowPresetManager"/> cache, so it costs no database query.
    /// </summary>
    public IReadOnlyList<WindowPreset> Presets
    {
        get
        {
            var all = WindowPresetManager.All(Series?.Modality ?? string.Empty);
            var builtIn = all.Where(p => !p.IsCustom).ToList();
            // A header window equal to a built-in preset (a CT's 40 / 400) adds nothing.
            var header = WindowLevel.HeaderPresets(Frame).Where(h => builtIn.All(b => b.Value != h.Value)).ToList();
            if (header.Count == 0) return all;
            var list = new List<WindowPreset>(all.Count + header.Count);
            list.AddRange(builtIn);
            list.AddRange(header);
            list.AddRange(all.Where(p => p.IsCustom));
            return list;
        }
    }

    /// <summary>Tells bindings that <see cref="Presets"/> changed (a custom preset was saved or deleted).</summary>
    public void RefreshPresets() => OnPropertyChanged(nameof(Presets));

    public string WindowText => $"W {Window.Width.ToString("0", CultureInfo.CurrentCulture)}  L {Window.Centre.ToString("0", CultureInfo.CurrentCulture)}";

    public decimal WindowWidthEditor
    {
        get => (decimal)Window.Width;
        set => SetWindow(Window.With(Window.Centre, (double)value), notify: true);
    }

    public decimal WindowLevelEditor
    {
        get => (decimal)Window.Centre;
        set => SetWindow(Window.With((double)value, Window.Width), notify: true);
    }

    /// <summary>What an empty pane says (the DICOM Viewer page's drag hint; a host such as the Simulation study screen sets its own).</summary>
    public const string DefaultEmptyText = "Drag a series here from the Series tab, or double-click it.";

    /// <summary>What the pane says while it shows no series.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _emptyText = DefaultEmptyText;

    public string Title => Series is null ? EmptyText
        : IsMpr ? $"{Series.Modality} · {Series.Description} · {MprLabel}"
        : $"{Series.Modality} · {Series.Description}";

    public bool HasSeries => Series is not null;

    /// <summary>The slice <see cref="Frame"/> belongs to (−1 before the first frame arrives).</summary>
    public int FrameIndex { get; private set; } = -1;

    /// <summary>
    /// True when <see cref="Frame"/> is the decoded image of <see cref="SliceIndex"/>. While a new slice decodes
    /// the previous image stays on screen dimmed, without annotations, and nothing can be measured on it.
    /// </summary>
    public bool IsFrameCurrent => Frame is not null && (IsMpr || FrameIndex == SliceIndex);

    /// <summary>Raised when the frame shown changes (new slice decoded).</summary>
    public event EventHandler? FrameChanged;

    /// <summary>Raised when the user changes slice, window or zoom (not when a pane is synchronised).</summary>
    public event EventHandler<ViewChangeKind>? ViewChanged;

    /// <summary>Shows <paramref name="series"/> from its first slice. <paramref name="loader"/> replaces the DICOM decoder (tests).</summary>
    public void Load(ImportedSeries series, Func<int, CancellationToken, ImageFrame>? loader = null)
    {
        DetachMpr();
        ForgetSaved();   // before the old annotations are removed, so their removal isn't saved to the old series
        StopCine();
        CancelPendingShape();
        _cache?.Dispose();
        // Frames preloaded after the import are shown at once; the rest are decoded as the user gets to them.
        Func<int, ImageFrame?>? ready = null;
        if (loader is null)
        {
            var preloaded = SeriesPreloader.FramesOf(series);
            ready = preloaded.Get;
            loader = (i, _) =>
            {
                var (header, frame) = series.FrameAt(i);
                return DicomPixelLoader.Load(header, frame);
            };
        }
        _cache = new FrameCache(series.FrameCount, loader, ready: ready);
        _windowChosen = false;
        SliceCount = series.FrameCount;
        // Worked out once per series, on the thread pool after the import or scan (DCM-06); shared, never changed here.
        _slicePositions = SlicePositionIndex.Of(series);
        Series = series;
        Zoom = 1; PanX = 0; PanY = 0; Invert = false; Lut = ColourLuts.Grey;
        Frame = null;
        FrameIndex = -1;
        FrameError = null;
        ClearAnnotations();
        OnPropertyChanged(nameof(Presets));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasSeries));
        ShowSlice(0, notify: false);
    }

    /// <summary>Moves by <paramref name="delta"/> slices, clamped to the series.</summary>
    public void Step(int delta)
    {
        if (Series is null) return;
        ShowSlice(Math.Clamp(SliceIndex + delta, 0, SliceCount - 1), notify: true);
    }

    /// <summary>Shows slice <paramref name="index"/>; <paramref name="notify"/> is false when another pane drives the change.</summary>
    public void ShowSlice(int index, bool notify)
    {
        if (IsMpr) { ShowMprSlice(index); return; }
        if (Series is null || _cache is null) return;
        index = Math.Clamp(index, 0, SliceCount - 1);
        var changed = index != SliceIndex;
        if (changed) CancelPendingShape();
        PreviousSliceIndex = SliceIndex;
        SliceIndex = index;
        SliceText = $"{index + 1} / {SliceCount}";
        ShowAnnotationsOf(index);
        if (_cache.TryGetCached(index, out var cached))
        {
            ApplyFrame(index, cached, null);
            LoadTask = Task.CompletedTask;
            _cache.Prefetch(index);
        }
        else
        {
            OnPropertyChanged(nameof(IsFrameCurrent));
            LoadTask = ShowAsync(index);
        }
        if (notify && changed) ViewChanged?.Invoke(this, ViewChangeKind.Slice);
    }

    private async Task ShowAsync(int index)
    {
        var cache = _cache!;
        bool isCurrent;
        ImageFrame? frame;
        try
        {
            (isCurrent, frame) = await _latest.Run(ct => cache.GetAsync(index, ct));
        }
        catch (OperationCanceledException)
        {
            return;   // a newer request took over
        }

        if (!isCurrent || !ReferenceEquals(cache, _cache) || index != SliceIndex) return;
        ApplyFrame(index, frame, frame is null ? cache.Failures.GetValueOrDefault(index, "This slice could not be shown.") : null);
        cache.Prefetch(index);
    }

    /// <summary>
    /// The slice position for the corner overlay, named after the patient axis the slice normal points along
    /// (x sagittal, y coronal, z axial); "pos" for oblique slices.
    /// </summary>
    internal static string PositionLabel(ImageFrame frame) => ImageGeometry.PositionLabel(frame);

    /// <summary>Shows the decoded frame of slice <paramref name="index"/> and measures that slice's annotations on it.</summary>
    private void ApplyFrame(int index, ImageFrame? frame, string? error)
    {
        FrameIndex = index;
        Frame = frame;
        FrameError = error;
        if (frame is not null)
        {
            if (!_windowChosen)
            {
                Window = WindowLevel.Default(frame);
                _windowChosen = true;
                OnPropertyChanged(nameof(Presets));   // the header presets come with the first frame
            }
            PositionText = PositionLabel(frame);
        }
        else PositionText = string.Empty;
        OnPropertyChanged(nameof(IsFrameCurrent));
        if (frame is not null)
            foreach (var a in AnnotationsOf(index)) a.Measure(frame);
        RaiseSelectedMeasures();
        FrameChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Applies the 1-based preset; ignored when there is no such preset.</summary>
    public void ApplyPreset(int number)
    {
        var presets = Presets;
        if (number < 1 || number > presets.Count) return;
        SetWindow(presets[number - 1].Value, notify: true);
    }

    /// <summary>Window/level drag: right/left changes width, down/up changes centre, scaled to the current width.</summary>
    public void AdjustWindow(double dx, double dy)
    {
        var step = Window.Width / 256;
        SetWindow(Window.With(Window.Centre + dy * step, Window.Width + dx * step), notify: true);
    }

    /// <summary>
    /// Fine-tunes the window: each step is 1 % of the current width, at least 1; <paramref name="widthSteps"/> widens
    /// (or narrows) the window, <paramref name="levelSteps"/> raises (or lowers) the level. The width stays at least 1.
    /// No effect without a series. Notifies, so Sync W/L follows.
    /// </summary>
    public void NudgeWindow(int widthSteps, int levelSteps)
    {
        if (Series is null) return;
        var step = Math.Max(1, Window.Width / 100);
        SetWindow(Window.With(Window.Centre + levelSteps * step, Window.Width + widthSteps * step), notify: true);
    }

    public void SetWindow(WindowLevel value, bool notify)
    {
        _windowChosen = true;
        Window = value;
        if (notify) ViewChanged?.Invoke(this, ViewChangeKind.Window);
    }

    /// <summary>Moves the image by (<paramref name="dx"/>, <paramref name="dy"/>) screen pixels.</summary>
    public void Pan(double dx, double dy, bool notify)
    {
        PanX += dx;
        PanY += dy;
        if (notify) ViewChanged?.Invoke(this, ViewChangeKind.Pan);
    }

    public void SetZoom(double zoom, bool notify)
    {
        Zoom = Math.Clamp(zoom, 0.1, 20);
        if (notify) ViewChanged?.Invoke(this, ViewChangeKind.Zoom);
    }

    /// <summary>Fit to window, no pan, the default window and no inversion.</summary>
    public void ResetView()
    {
        Zoom = 1; PanX = 0; PanY = 0; Invert = false; Lut = ColourLuts.Grey;
        if (Frame is not null) Window = WindowLevel.Default(Frame);
        ViewChanged?.Invoke(this, ViewChangeKind.Zoom);
    }

    public void ToggleCine()
    {
        if (IsPlaying) { StopCine(); return; }
        if (Series is null || SliceCount < 2) return;
        _cine = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, CineFps)) };
        _cine.Tick += (_, _) => ShowSlice(SliceIndex + 1 >= SliceCount ? 0 : SliceIndex + 1, notify: true);
        _cine.Start();
        IsPlaying = true;
    }

    private void StopCine()
    {
        _cine?.Stop();
        _cine = null;
        IsPlaying = false;
    }

    partial void OnWindowChanged(WindowLevel value)
    {
        OnPropertyChanged(nameof(WindowText));
        OnPropertyChanged(nameof(WindowWidthEditor));
        OnPropertyChanged(nameof(WindowLevelEditor));
    }

    public void Dispose()
    {
        DetachMpr();
        StopCine();
        _cache?.Dispose();
        _cache = null;
    }
}
