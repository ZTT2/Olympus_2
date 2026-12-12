using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// Layouts (1, 2 or 4 panes), synchronisation between panes, mirrored ROIs and PNG export.
public sealed partial class DicomViewerViewModel
{
    private bool _syncing;

    [ObservableProperty] private int _layout = 1;
    [ObservableProperty] private bool _syncSlices = true;
    [ObservableProperty] private bool _syncWindow;
    [ObservableProperty] private bool _syncZoom;

    /// <summary>Columns of the pane grid: one pane fills the page, two sit side by side, four make a 2 × 2 grid.</summary>
    public int PaneColumns => Layout == 1 ? 1 : Layout == 2 && Compare.IsDifference ? 3 : 2;

    /// <summary>Which layout button is current, for the selected style in the toolbar.</summary>
    public bool IsLayout1 => Layout == 1;
    public bool IsLayout2 => Layout == 2;
    public bool IsLayout4 => Layout == 4;

    partial void OnLayoutChanged(int value)
    {
        var count = value is 1 or 2 or 4 ? value : 1;
        if (Panes.Count > count) FlushAnnotations();
        while (Panes.Count < count)
        {
            var pane = new ViewerPaneViewModel();
            Panes.Add(pane);
            Attach(pane);
        }
        while (Panes.Count > count)
        {
            var pane = Panes[^1];
            Panes.RemoveAt(Panes.Count - 1);
            Detach(pane);
            pane.Dispose();
        }
        if (!Panes.Contains(ActivePane)) ActivePane = Panes[0];
        ForgetMprIfUnused();
        OnPropertyChanged(nameof(PaneColumns));
        OnPropertyChanged(nameof(IsLayout1));
        OnPropertyChanged(nameof(IsLayout2));
        OnPropertyChanged(nameof(IsLayout4));
        UpdateCompare();
    }

    [RelayCommand]
    private void SetLayout(string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) Layout = n;
    }

    // ------------------------------------------------------------------ synchronisation

    private void OnPaneViewChanged(object? sender, ViewChangeKind kind)
    {
        if (_syncing || sender is not ViewerPaneViewModel source) return;
        _syncing = true;
        try
        {
            foreach (var target in Panes)
            {
                if (ReferenceEquals(target, source) || target.Series is null) continue;
                switch (kind)
                {
                    case ViewChangeKind.Slice when SyncSlices && !target.IsMpr:
                        var position = source.SlicePositionOf(source.SliceIndex);
                        var index = position is { } z && target.HasSlicePositions
                            ? target.NearestSliceTo(z)
                            : target.SliceIndex + (source.SliceIndex - source.PreviousSliceIndex);
                        target.ShowSlice(index, notify: false);
                        break;
                    case ViewChangeKind.Window when SyncWindow:
                        target.SetWindow(source.Window, notify: false);
                        break;
                    case ViewChangeKind.Pan when SyncZoom:
                        target.PanX = source.PanX;
                        target.PanY = source.PanY;
                        break;
                    case ViewChangeKind.Zoom when SyncZoom:
                        target.SetZoom(source.Zoom, notify: false);
                        target.PanX = source.PanX;
                        target.PanY = source.PanY;
                        break;
                }
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    // ------------------------------------------------------------------ mirrored ROIs

    private void OnAnnotationCompleted(object? sender, Annotation a)
    {
        if (ReferenceEquals(sender, ActivePane) && a.MirrorOf is null) SelectedSideTab = a.Kind == AnnotationKind.Profile ? SidePanelTab.Profile : SidePanelTab.Measurements;
        if (sender is not ViewerPaneViewModel source || !a.IsRoi || a.MirrorOf is not null || !SyncSlices || Panes.Count < 2) return;
        foreach (var target in Panes)
        {
            if (ReferenceEquals(target, source) || target.Frame is null) continue;
            var mirror = new Annotation(a.Kind) { MirrorOf = a.Id, Label = a.Label };
            mirror.Points.AddRange(MapPoints(source, target, a));
            target.Annotations.Add(mirror);
            UpdateMirror(a, target, mirror);
        }
    }

    /// <summary>A pane's slice arrived: refresh the Δ of mirrors in it and of mirrors of its ROIs elsewhere.</summary>
    private void OnPaneFrameChanged(object? sender, EventArgs e)
    {
        if (sender is not ViewerPaneViewModel pane) return;
        foreach (var a in pane.Annotations.ToList())
        {
            if (a.MirrorOf is { } sourceId)
            {
                foreach (var other in Panes)
                    if (other.Annotations.FirstOrDefault(x => x.Id == sourceId) is { } original) UpdateMirror(original, pane, a);
            }
            else if (a.IsRoi)
            {
                foreach (var other in Panes)
                {
                    if (ReferenceEquals(other, pane)) continue;
                    foreach (var mirror in other.Annotations.Where(m => m.MirrorOf == a.Id).ToList()) UpdateMirror(a, other, mirror);
                }
            }
        }
    }

    private void OnAnnotationMoved(object? sender, Annotation a)
    {
        if (sender is not ViewerPaneViewModel source) return;
        if (a.MirrorOf is { } sourceId)
        {
            // The user moved a mirror: keep its position, refresh the difference.
            foreach (var other in Panes)
                if (other.Annotations.FirstOrDefault(x => x.Id == sourceId) is { } original)
                    UpdateMirror(original, source, a);
            return;
        }
        foreach (var target in Panes)
        {
            if (ReferenceEquals(target, source)) continue;
            foreach (var mirror in target.Annotations.Where(m => m.MirrorOf == a.Id).ToList())
            {
                mirror.Points.Clear();
                mirror.Points.AddRange(MapPoints(source, target, a));
                UpdateMirror(a, target, mirror);
            }
        }
    }

    private void OnAnnotationRemoved(object? sender, Annotation a)
    {
        if (a.MirrorOf is not null) return;
        foreach (var target in Panes)
        {
            if (ReferenceEquals(target, sender)) continue;
            foreach (var mirror in target.Annotations.Where(m => m.MirrorOf == a.Id).ToList()) target.Remove(mirror);
        }
    }

    /// <summary>Source points mapped to the target image through patient coordinates (same pixels when geometry is missing).</summary>
    private static System.Collections.Generic.IEnumerable<PixelPoint> MapPoints(ViewerPaneViewModel source, ViewerPaneViewModel target, Annotation a)
    {
        foreach (var p in a.Points)
        {
            if (source.Frame is { } sf && target.Frame is { } tf && ImageGeometry.ToPatient(sf, p) is { } patient
                && ImageGeometry.FromPatient(tf, patient) is { } q)
                yield return q;
            else
                yield return p;
        }
    }

    /// <summary>Measures the mirror and appends its difference from the original ROI's mean.</summary>
    private static void UpdateMirror(Annotation original, ViewerPaneViewModel target, Annotation mirror)
    {
        mirror.Suffix = null;
        target.Remeasure(mirror);
        if (original.Stats is { } s && mirror.Stats is { } m)
        {
            mirror.Suffix = "  Δ " + (m.Mean - s.Mean).ToString("0.0", CultureInfo.CurrentCulture);
            target.Remeasure(mirror);
        }
    }

    // ------------------------------------------------------------------ export

    /// <summary>The active pane's current slice with its measurements and corner text, as PNG (null without an image).</summary>
    public byte[]? BuildPng()
    {
        var pane = ActivePane;
        if (pane.Frame is not { } frame) return null;
        return ImageRenderer.RenderPng(frame, pane.Window, pane.Invert, pane.Annotations.ToList(), ExportImageText(), scale: 2, lut: pane.Lut);
    }

    /// <summary>The image text an exported PNG gets: the active pane's, without the zoom line; hidden when image text is switched off.</summary>
    internal ImageTextContent ExportImageText() => ActivePane.ImageText with { Zoom = null, ShowText = ShowImageText };

    /// <summary>"CT_Head_12.png": modality, series description and slice number, safe for file names.</summary>
    public string SuggestedPngName()
    {
        var pane = ActivePane;
        var raw = $"{pane.Series?.Modality}_{pane.Series?.Description}_{pane.SliceIndex + 1}";
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(raw.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
        return safe + ".png";
    }

    [RelayCommand]
    private async Task ExportPng()
    {
        if (BuildPng() is not { } bytes) { StatusText = "Open a series first."; return; }
        try
        {
            var saved = await ExportService.SaveAsync(null, "Export image", SuggestedPngName(), ExportService.PngFile, () => Task.FromResult(bytes));
            if (saved is not null) StatusText = "Image saved: " + saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusText = "Could not save the image: " + e.Message;
            LogService.Warn("PNG export failed.", e);
        }
    }
}
