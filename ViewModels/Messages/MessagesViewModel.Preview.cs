using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Messages;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// Inline preview of a message file (MSG.15): a picture or PDF opens in a panel beside the conversation, with zoom, and a picture
/// takes quick rings to point at the issue, sent back as a marked copy. Other files open with the computer's own app as before.
/// </summary>
public sealed partial class MessagesViewModel
{
    /// <summary>At most this many PDF pages are drawn in the preview (Open With App shows the rest).</summary>
    public const int PreviewPageLimit = 20;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPreviewing), nameof(PreviewTitle))]
    private MessageAttachment? _previewFile;

    [ObservableProperty] private IReadOnlyList<Bitmap> _previewPages = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PreviewZoomText), nameof(PreviewImageWidth))] private double _previewZoom = 1;

    /// <summary>The width of a previewed picture or page at 100 % (the preview panel's width less its padding).</summary>
    public const double PreviewBaseWidth = 520;

    /// <summary>The previewed picture's or page's width at the zoom.</summary>
    public double PreviewImageWidth => PreviewBaseWidth * PreviewZoom;

    [ObservableProperty] private bool _isPicturePreview;

    /// <summary>Dragging on the picture draws a ring (instead of nothing).</summary>
    [ObservableProperty] private bool _isDrawingRings;

    private byte[]? _previewData;

    public bool IsPreviewing => PreviewFile is not null;
    public string PreviewTitle => PreviewFile?.Text ?? "";
    public string PreviewZoomText => $"{PreviewZoom * 100:0} %";
    public string? PreviewNote { get; private set; }
    public bool HasPreviewNote => PreviewNote is not null;

    /// <summary>The rings drawn on the picture, in parts of its width and height.</summary>
    public ObservableCollection<MarkupEllipse> PreviewRings { get; } = [];

    public static bool CanPreview(MessageAttachment? file) => file is not null && (ImageMarkup.IsPicture(file.FileName) || ImageMarkup.IsPdf(file.FileName));

    /// <summary>A file of a message: a picture or PDF opens in the preview, anything else with the computer's own app.</summary>
    [RelayCommand]
    private void ShowFile(MessageAttachment? file)
    {
        if (file is null) return;
        if (!CanPreview(file))
        {
            OpenFile(file);
            return;
        }
        byte[]? data = null;
        IReadOnlyList<Bitmap> pages = [];
        string? note = null;
        if (!Try("Preview", () =>
            {
                data = Conversations.AttachmentData(file.Id) ?? throw new InvalidOperationException("That file is no longer there.");
                if (ImageMarkup.IsPicture(file.FileName))
                {
                    using var stream = new MemoryStream(data);
                    pages = [new Bitmap(stream)];
                }
                else
                {
                    using var pdf = new PdfRenderer(data, 1100, 1450);
                    pages = Enumerable.Range(0, Math.Min(pdf.PageCount, PreviewPageLimit)).Select(i => DocumentViewerViewModel.ToBitmap(pdf.RenderPage(i))).ToList();
                    if (pdf.PageCount > PreviewPageLimit) note = $"The first {PreviewPageLimit} of {pdf.PageCount} pages. Open With App shows them all.";
                }
            }))
            return;
        ClosePreview();
        _previewData = data;
        PreviewPages = pages;
        PreviewNote = note;
        IsPicturePreview = ImageMarkup.IsPicture(file.FileName);
        PreviewZoom = 1;
        PreviewFile = file;
        OnPropertyChanged(nameof(PreviewNote));
        OnPropertyChanged(nameof(HasPreviewNote));
    }

    [RelayCommand]
    private void ClosePreview()
    {
        var old = PreviewPages;
        PreviewFile = null;
        PreviewPages = [];
        foreach (var page in old) page.Dispose();
        _previewData = null;
        PreviewRings.Clear();
        IsDrawingRings = false;
    }

    [RelayCommand]
    private void ZoomPreviewIn() => PreviewZoom = Math.Min(4, Math.Round(PreviewZoom * 1.25, 2));

    [RelayCommand]
    private void ZoomPreviewOut() => PreviewZoom = Math.Max(0.25, Math.Round(PreviewZoom / 1.25, 2));

    [RelayCommand]
    private void ZoomPreviewReset() => PreviewZoom = 1;

    [RelayCommand]
    private void OpenPreviewWithApp()
    {
        if (PreviewFile is { } file) OpenFile(file);
    }

    [RelayCommand]
    private void ClearRings() => PreviewRings.Clear();

    /// <summary>Puts a copy of the picture with its rings in the message box's files, to send back (the original is unchanged).</summary>
    [RelayCommand]
    private void AttachMarkedCopy()
    {
        if (PreviewFile is not { } file || _previewData is not { } data || !IsPicturePreview) return;
        if (PreviewRings.Count == 0)
        {
            NotifyUser("Marked copy", "Draw a ring on the picture first: turn on Draw Rings and drag over the issue.", success: false);
            return;
        }
        byte[]? marked = null;
        if (!Try("Marked copy", () => marked = ImageMarkup.Draw(data, PreviewRings.ToList()))) return;
        AddFiles([new AttachmentFile(ImageMarkup.MarkedName(file.FileName), marked!)]);
        NotifyUser("Marked copy", "The marked copy is ready to send with your message.");
    }
}
