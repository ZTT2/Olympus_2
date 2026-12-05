using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Imaging.Mpr;

namespace Olympus_2.ViewModels;

// A pane that shows one plane of a live multiplanar reformat (D251) instead of a stored slice.
public sealed partial class ViewerPaneViewModel
{
    private MprSession? _mpr;
    private bool _mprProjection;

    /// <summary>The reformat this pane follows, or null for an ordinary pane.</summary>
    public MprSession? Mpr => _mpr;

    /// <summary>Which plane of the reformat the pane shows.</summary>
    public MprOrientation MprOrientation { get; private set; }

    /// <summary>True when the pane shows a whole-volume projection (MIP) that does not page with the crosshair.</summary>
    public bool IsMprProjection => _mprProjection;

    /// <summary>True when the pane shows a reformatted plane.</summary>
    public bool IsMpr => _mpr is not null;

    /// <summary>The plane of the frame on screen (null before the first frame or outside MPR).</summary>
    public MprPlane? MprPlane { get; private set; }

    /// <summary>The pane's name for its plane, shown in the title.</summary>
    public string MprLabel => !IsMpr ? string.Empty
        : _mprProjection ? $"{MprOrientation} MIP"
        : MprOrientation.ToString();

    /// <summary>
    /// Shows plane <paramref name="orientation"/> of <paramref name="session"/>; with <paramref name="projection"/> the pane shows a
    /// maximum intensity projection through the whole volume. Annotations are not saved on MPR panes.
    /// </summary>
    public void ShowMpr(MprSession session, MprOrientation orientation, bool projection = false)
    {
        ForgetSaved();
        StopCine();
        CancelPendingShape();
        _cache?.Dispose();
        _cache = null;
        DetachMpr();
        _mpr = session;
        _mprProjection = projection;
        MprOrientation = orientation;
        session.PropertyChanged += OnMprChanged;
        _windowChosen = false;
        _slicePositions = Array.Empty<double?>();
        Series = session.Source;
        Zoom = 1; PanX = 0; PanY = 0; Invert = false; Lut = ColourLuts.Grey;
        Frame = null;
        FrameIndex = -1;
        FrameError = null;
        ClearAnnotations();
        OnPropertyChanged(nameof(IsMpr));
        OnPropertyChanged(nameof(Presets));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasSeries));
        UpdateMprSlices();
        RenderMpr();
    }

    /// <summary>Stops following a reformat (the pane is loaded with a series again, or MPR closes).</summary>
    internal void DetachMpr()
    {
        if (_mpr is null) return;
        _mpr.PropertyChanged -= OnMprChanged;
        _mpr = null;
        MprPlane = null;
        OnPropertyChanged(nameof(IsMpr));
    }

    private void OnMprChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_mpr is null) return;
        if (e.PropertyName == nameof(MprSession.Crosshair)) UpdateMprSlices();
        RenderMpr();
    }

    /// <summary>The slice counter of an MPR pane: positions along the normal one step apart, the current one at the crosshair.</summary>
    private void UpdateMprSlices()
    {
        if (_mpr is not { } s) return;
        if (_mprProjection)
        {
            SliceCount = 1;
            SliceIndex = 0;
            SliceText = "MIP";
            return;
        }
        var (min, max) = s.DepthRange(MprOrientation);
        var count = Math.Max(1, (int)Math.Floor((max - min) / s.StepMm) + 1);
        var at = (s.Crosshair.Centre - s.Volume.Centre).Dot(s.PlaneFor(MprOrientation).Normal);
        var index = Math.Clamp((int)Math.Round((at - min) / s.StepMm), 0, count - 1);
        SliceCount = count;
        SliceIndex = index;
        SliceText = $"{index + 1} / {count}";
    }

    /// <summary>Paging an MPR pane moves the shared crosshair along this pane's normal, so the other panes follow.</summary>
    private void ShowMprSlice(int index)
    {
        if (_mpr is not { } s || _mprProjection) return;
        index = Math.Clamp(index, 0, SliceCount - 1);
        var delta = (index - SliceIndex) * s.StepMm;
        if (delta == 0) return;
        s.Crosshair = s.Crosshair.Paged(MprOrientation, delta);
    }

    /// <summary>Renders the pane's plane off the UI thread; a newer render cancels an older one.</summary>
    private void RenderMpr()
    {
        if (_mpr is not { } s) return;
        MprPlane plane;
        double slab;
        MprSlabMode mode;
        if (_mprProjection)
        {
            (plane, slab) = s.ProjectionFor(MprOrientation);
            mode = MprSlabMode.Maximum;
        }
        else
        {
            plane = s.PlaneFor(MprOrientation);
            slab = s.SlabMm;
            mode = s.SlabMode;
        }
        LoadTask = RenderMprAsync(s, plane, slab, mode);
    }

    private async Task RenderMprAsync(MprSession s, MprPlane plane, double slab, MprSlabMode mode)
    {
        bool isCurrent;
        ImageFrame? frame;
        try
        {
            (isCurrent, frame) = await _latest.Run(ct => Task.Run<ImageFrame?>(() => MprRenderer.Render(s.Volume, plane, slab, mode, _mprProjection ? null : s.HeaderWindow, ct), ct));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (!isCurrent || !ReferenceEquals(s, _mpr) || frame is null) return;
        MprPlane = plane;
        ApplyFrame(SliceIndex, frame, null);
        OnPropertyChanged(nameof(MprPlane));
    }
}
