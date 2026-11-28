using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Models;
using Olympus_2.Services.Dicom;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One black-out rectangle in the editor: on every image of the series, or on one image.</summary>
public sealed class BlackoutRegionItem
{
    public BlackoutRegionItem(BlackoutRect rect, bool allFrames, int frameIndex)
    {
        Rect = rect;
        AllFrames = allFrames;
        FrameIndex = frameIndex;
    }

    public BlackoutRect Rect { get; }
    public bool AllFrames { get; }

    /// <summary>The image (frame index across the series) the rectangle belongs to when it isn't on all of them.</summary>
    public int FrameIndex { get; }

    public string Text => $"{Rect.Width} × {Rect.Height} px at ({Rect.X}, {Rect.Y})";
    public string ScopeText => AllFrames ? "All images" : $"Image {FrameIndex + 1}";
}

/// <summary>
/// Black-out editor (spec §6): rectangles drawn on the series, or suggested from the ultrasound regions, cover burned-in
/// text in the saved copy. The user must confirm that no identifying text remains; the result is a
/// <see cref="BlackoutPlan"/> for <see cref="Services.Imaging.SeriesSaver"/>.
/// </summary>
public sealed partial class BlackoutEditorViewModel : ViewModelBase, IDisposable
{
    public const string ConfirmMessage = "Tick “No identifying text remains” to finish.";

    private readonly DialogManager _dialog;
    private readonly ImportedSeries _series;

    public BlackoutEditorViewModel(DialogManager dialog, ImportedSeries series)
    {
        _dialog = dialog;
        _series = series;
        Title = $"Black out burned-in text · {series.Modality} · {series.Description}";
        Pane = new ViewerPaneViewModel { IsActive = true };
        Pane.AnnotationCompleted += OnShapeDrawn;
        Pane.PropertyChanged += OnPanePropertyChanged;
        Regions.CollectionChanged += (_, _) =>
        {
            RefreshPreview();
            OnPropertyChanged(nameof(HasRegions));
        };
        Pane.Load(series);
        RefreshPreview();
    }

    public string Title { get; }

    /// <summary>The series being blacked out, shown with the rectangle tool.</summary>
    public ViewerPaneViewModel Pane { get; }

    public ViewerTool Tool => ViewerTool.Rectangle;

    public ObservableCollection<BlackoutRegionItem> Regions { get; } = new();

    public bool HasRegions => Regions.Count > 0;

    public bool IsMultiImage => _series.FrameCount > 1;

    /// <summary>New rectangles cover every image (true) or only the image shown.</summary>
    [ObservableProperty] private bool _applyToAll = true;

    /// <summary>Fill the rectangles black on screen (true) or only outline them.</summary>
    [ObservableProperty] private bool _previewBlackout = true;

    [ObservableProperty] private bool _isConfirmed;
    [ObservableProperty] private string? _validationMessage;
    [ObservableProperty] private string? _statusText;

    /// <summary>The plan, set when the user finishes; null when cancelled.</summary>
    public BlackoutPlan? Result { get; private set; }

    partial void OnPreviewBlackoutChanged(bool value) => Pane.BlackoutFill = value;

    partial void OnIsConfirmedChanged(bool value)
    {
        if (value) ValidationMessage = null;
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewerPaneViewModel.SliceIndex)) RefreshPreview();
    }

    /// <summary>A rectangle drawn on the pane becomes a black-out region instead of a measurement.</summary>
    private void OnShapeDrawn(object? sender, Annotation a)
    {
        Pane.Remove(a);
        if (a.Kind != AnnotationKind.Rectangle || Pane.Frame is not { } frame) return;
        if (ToRect(a.Points[0], a.Points[1], frame.Width, frame.Height) is { } rect)
            Regions.Add(new BlackoutRegionItem(rect, ApplyToAll, Pane.SliceIndex));
    }

    /// <summary>The whole pixels covering the drawn rectangle, clamped to the image; null when nothing is left.</summary>
    internal static BlackoutRect? ToRect(PixelPoint a, PixelPoint b, int width, int height)
    {
        var x0 = Math.Clamp((int)Math.Floor(Math.Min(a.X, b.X)), 0, width);
        var y0 = Math.Clamp((int)Math.Floor(Math.Min(a.Y, b.Y)), 0, height);
        var x1 = Math.Clamp((int)Math.Ceiling(Math.Max(a.X, b.X)), 0, width);
        var y1 = Math.Clamp((int)Math.Ceiling(Math.Max(a.Y, b.Y)), 0, height);
        return x1 - x0 < 1 || y1 - y0 < 1 ? null : new BlackoutRect(x0, y0, x1 - x0, y1 - y0);
    }

    private void RefreshPreview()
    {
        Pane.BlackoutPreview = Regions.Where(r => r.AllFrames || r.FrameIndex == Pane.SliceIndex).Select(r => r.Rect).ToList();
        Pane.BlackoutFill = PreviewBlackout;
    }

    /// <summary>Adds rectangles covering everything outside the ultrasound image regions (Sequence of Ultrasound Regions).</summary>
    [RelayCommand]
    private void SuggestFromRegions()
    {
        IReadOnlyList<BlackoutRect> rects = Array.Empty<BlackoutRect>();
        var failure = Attempt(() =>
        {
            var header = _series.FrameAt(Pane.SliceIndex).Header;
            rects = DicomBlackout.SuggestFromUltrasoundRegions(DicomFile.Open(header.FilePath).Dataset);
        }, "Could not read the image file to suggest rectangles from.");
        if (failure is not null)
        {
            // An unreadable file is not the same as a series with no regions: the user must still black out the text by hand.
            StatusText = failure;
            return;
        }
        if (rects.Count == 0)
        {
            StatusText = "This series has no ultrasound regions to suggest rectangles from.";
            return;
        }
        var added = 0;
        foreach (var r in rects)
        {
            if (Regions.Any(x => x.AllFrames && x.Rect == r)) continue;
            Regions.Add(new BlackoutRegionItem(r, true, 0));
            added++;
        }
        StatusText = added == 0 ? "The suggested rectangles are already there."
            : $"Added {added.Plural("rectangle")} outside the ultrasound image.";
    }

    [RelayCommand]
    private void RemoveRegion(BlackoutRegionItem? region)
    {
        if (region is not null) Regions.Remove(region);
    }

    [RelayCommand]
    private void ClearRegions() => Regions.Clear();

    [RelayCommand]
    private void Apply()
    {
        if (!IsConfirmed)
        {
            ValidationMessage = ConfirmMessage;
            return;
        }
        var all = Regions.Where(r => r.AllFrames).Select(r => r.Rect).Distinct().ToList();
        var perFrame = Regions.Where(r => !r.AllFrames).GroupBy(r => r.FrameIndex)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<BlackoutRect>)g.Select(r => r.Rect).Distinct().ToList());
        Result = new BlackoutPlan(all, perFrame);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog.Close(this, new CloseDialogOptions { Success = false });
    }

    public void Dispose()
    {
        Pane.AnnotationCompleted -= OnShapeDrawn;
        Pane.PropertyChanged -= OnPanePropertyChanged;
        Pane.Dispose();
    }
}
