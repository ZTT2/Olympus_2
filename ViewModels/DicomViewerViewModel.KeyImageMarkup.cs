using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using ShadUI;

namespace Olympus_2.ViewModels;

// Mark up key image (DCM.17): arrows, rings and captions on the slice shown of a saved series (most often an artifact record), kept
// with its key image (under "marks" in the key image's geometry) and drawn on it in the test report. The slice becomes a key image
// when it is not one yet.
public sealed partial class DicomViewerViewModel
{
    /// <summary>Opens Mark up key image for the slice shown; Save keeps the marks.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveAnnotations))]
    private void MarkUpKeyImage()
    {
        if (KeyImageToMarkUp() is not { } target) return;
        var (pane, _, key) = target;
        if (pane.Frame is not { } frame)
        {
            StatusText = "Wait for the slice to show, then mark it up.";
            return;
        }
        byte[] png;
        try
        {
            png = ImageRenderer.RenderPng(frame, pane.Window, false, [], new ImageTextContent(), scale: 1, lut: pane.Lut);
        }
        catch (SystemException e) when (e is InvalidOperationException or ArgumentException)
        {
            StatusText = "Could not show the slice to mark up: " + e.Message;
            LogService.Warn("Could not render a key image to mark up.", e);
            return;
        }
        var editor = new KeyImageMarkupViewModel(Dialog, png, MarkupMarks.FromGeometry(key?.GeometryJson),
            $"Slice {pane.SliceIndex + 1}: the marks print on the key image in the test report");
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ => SaveKeyImageMarks(editor.Result))
            .Show();
    }

    /// <summary>
    /// Keeps <paramref name="marks"/> on the key image of the slice shown (marking the slice as a key image, shown in the report,
    /// when it is not one yet); empty marks clear them. True when saved.
    /// </summary>
    public bool SaveKeyImageMarks(MarkupMarks marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if (KeyImageToMarkUp() is not { } target) return false;
        var (pane, seriesId, key) = target;
        var slice = pane.SliceIndex;
        var current = key ?? SavedAnnotationMapper.KeyImage(seriesId, slice, pane.Window, showInReport: true, lut: pane.Lut);
        var marked = current with { GeometryJson = marks.WithGeometry(current.GeometryJson) };
        if (!TryWrite(() => ImageSeriesManager.SetKeyImage(seriesId, slice, marked), "Could not save the marks: ", "Could not save key image marks.")) return false;
        pane.SetKeyImage(slice, marked);
        StatusText = marks.IsEmpty ? $"Marks cleared from slice {slice + 1}." : $"Marks saved on the key image of slice {slice + 1}.";
        return true;
    }

    /// <summary>The pane, series and stored key image (null when the slice is not one yet) to mark up; null with a status line when it can't be marked.</summary>
    private (ViewerPaneViewModel Pane, int SeriesId, SavedAnnotation? Key)? KeyImageToMarkUp()
    {
        var pane = ActivePane;
        if (pane.SavedSeries is not { } s)
        {
            StatusText = "Open a saved image series to mark up a key image.";
            return null;
        }
        if (!OpenedBySignedInAccount()) return null;
        if (pane.HasShiftedSlices)
        {
            StatusText = ShiftedSlicesMessage;
            return null;
        }
        if (ImageSeriesManager.IsLinkedToSignedSession(s.Id))
        {
            StatusText = ImageSeriesManager.SignedKeyImageMessage;
            return null;
        }
        FlushAnnotations();
        return (pane, s.Id, pane.KeyImages.TryGetValue(pane.SliceIndex, out var key) ? key : null);
    }
}
