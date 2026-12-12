using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// Contact sheet PDF (DCM.18): the key images of the active pane's series, or the image of every pane, as a labelled montage.
public sealed partial class DicomViewerViewModel
{
    /// <summary>
    /// The tiles of the contact sheet: the active pane's key images when it has any, else the image shown in each pane; each with
    /// its measurements drawn and a caption (series, image, window, measurement values).
    /// </summary>
    public async Task<IReadOnlyList<ContactSheetTile>> ContactSheetTilesAsync(CancellationToken ct)
    {
        var tiles = new List<ContactSheetTile>();
        var active = ActivePane;
        var keyImages = active.IsMpr ? [] : active.KeyImages.Keys.OrderBy(i => i).ToList();
        IEnumerable<(ViewerPaneViewModel Pane, int Slice)> picks = keyImages.Count > 0
            ? keyImages.Select(i => (active, i))
            : Panes.Where(p => p.IsFrameCurrent).Select(p => (p, p.SliceIndex));
        foreach (var (pane, slice) in picks)
        {
            var frame = slice == pane.SliceIndex && pane.IsFrameCurrent ? pane.Frame : await pane.FrameOfAsync(slice, ct);
            if (frame is null) continue;
            var annotations = (slice == pane.SliceIndex ? pane.Annotations : pane.AnnotationsOf(slice)).Where(a => !a.IsTransient).ToList();
            foreach (var a in annotations) a.Measure(frame);
            var window = pane.Window;
            var text = pane.ImageText with { Zoom = null, ShowText = false };
            var png = await Task.Run(() => ImageRenderer.RenderPng(frame, window, pane.Invert, annotations, text, scale: 1, lut: pane.Lut), ct);
            tiles.Add(new ContactSheetTile(png, ContactSheetCaption(pane, slice, annotations, CultureInfo.CurrentCulture)));
        }
        return tiles;
    }

    /// <summary>"CT · Head 5 mm · image 12 / 40", "W 80 / L 40", then one line per measurement.</summary>
    public static IReadOnlyList<string> ContactSheetCaption(ViewerPaneViewModel pane, int slice, IReadOnlyList<Annotation> annotations, CultureInfo culture)
    {
        var lines = new List<string>
        {
            $"{pane.Series?.Modality} · {pane.Series?.Description} · image {slice + 1} / {pane.SliceCount}".Trim(' ', '·'),
            $"W {pane.Window.Width.ToString("0", culture)} / L {pane.Window.Centre.ToString("0", culture)}",
        };
        foreach (var a in annotations.Where(a => a.ValueText.Length > 0).Take(4))
            lines.Add(a.Label.Length > 0 ? $"{a.Label}: {a.ValueText}" : a.ValueText);
        return lines;
    }

    /// <summary>Saves the contact sheet PDF (DCM.18).</summary>
    [RelayCommand]
    private Task ExportContactSheet() => TryAsync("Contact sheet", async () =>
    {
        var tiles = await ContactSheetTilesAsync(CancellationToken.None);
        if (tiles.Count == 0) { NotifyUser("Contact sheet", "Open a series first.", success: false); return; }
        var title = ActivePane.Series is { } s ? $"{s.Modality} {s.Description}".Trim() : "Contact sheet";
        var subtitle = new List<string> { ActivePane.KeyImages.Count > 0 ? tiles.Count.Plural("key image") : tiles.Count.Plural("pane") };
        var sheet = new ContactSheet(title, subtitle, tiles, Columns: tiles.Count <= 4 ? 2 : 3, Letterhead: PracticeBrandManager.LoadLetterhead());
        var saved = await ExportService.SaveAsync(null, "Save contact sheet", ContactSheetPdf.FileName(title, DateTime.Now), ExportService.PdfFile,
            () => Task.Run(() => ContactSheetPdf.GeneratePdf(sheet)));
        if (saved is not null) StatusText = "Contact sheet saved: " + saved;
    });
}
