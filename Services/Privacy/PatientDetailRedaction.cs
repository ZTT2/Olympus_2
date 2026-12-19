using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;
using FellowOakDicom;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services.Privacy;

/// <summary>The redacted copy of a file and, when it can't be trusted, why (it is then not offered as clean).</summary>
public sealed record RedactedCopy(byte[] Data, string? Warning);

/// <summary>
/// The redacted copy of a file the patient-detail scan flagged (B3.29): always a NEW file, the original is not changed. A PDF becomes
/// pictures of its pages with black boxes over each labelled value (its text is gone, so nothing under a box can be copied out); a
/// text or table file has each value (and each patient column's cells) replaced by "[removed]"; a DICOM file gets the practice's
/// anonymisation (<see cref="Dicom.DicomAnonymiser"/>). Each copy is checked again: when a detail is still there, no box could be placed,
/// or the copy is over the 10 MB a file may be, the copy carries a warning.
/// </summary>
public static class PatientDetailRedaction
{
    /// <summary>PDF pages are first drawn at this many pixels per point (144 dpi), then smaller while the copy is over 10 MB.</summary>
    internal const double PdfScale = 2.0;

    private static readonly (double Scale, int Quality)[] PdfSteps = [(PdfScale, 80), (1.5, 70), (1.25, 60), (1.0, 50)];


    /// <summary>"Service report (redacted).pdf".</summary>
    public static string NameFor(string fileName) =>
        $"{Path.GetFileNameWithoutExtension(fileName)} (redacted){Path.GetExtension(fileName)}";

    /// <summary>
    /// The redacted copy of <paramref name="data"/>. <paramref name="contentFound"/> false (only the name held a detail): the bytes as they
    /// are, for a renamed copy.
    /// </summary>
    /// <param name="maxBytes">The largest copy: a record's file limit unless a test says otherwise.</param>
    public static RedactedCopy Redact(string fileName, byte[] data, bool contentFound = true, long maxBytes = SyncPayload.MaxBlobColumnBytes)
    {
        if (!contentFound) return new RedactedCopy(data, null);
        RedactedCopy copy;
        if (PatientDetailScan.IsDicom(fileName, data)) copy = RedactDicom(data);
        else if (PatientTextFile.Handles(fileName))
        {
            var bytes = PatientTextFile.Redact(fileName, data);
            copy = new RedactedCopy(bytes, PatientTextFile.StillHolds(fileName, bytes) ? "Some patient details could not be removed from the copy." : null);
        }
        else if (Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) copy = RedactPdf(data, maxBytes);
        else throw new NotSupportedException($"Olympus can't make a redacted copy of {Path.GetExtension(fileName)} files.");

        return copy.Data.LongLength > maxBytes && copy.Warning is null
            ? copy with { Warning = $"The redacted copy is over {Math.Max(1, maxBytes / (1024 * 1024))} MB, too big to attach." }
            : copy;
    }

    /// <summary><see cref="Redact"/>, or null (logged) when the copy can't be made: the person can still attach the original or nothing.</summary>
    public static RedactedCopy? TryRedact(string fileName, byte[] data, bool contentFound)
    {
        try
        {
            return Redact(fileName, data, contentFound);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("Attachment check: the redacted copy could not be made.", e);
            return null;
        }
    }

    /// <summary>The text with each labelled value replaced by "[removed]" (the labels stay). Pure.</summary>
    public static string RedactText(string text) => PatientLabels.Cut(text, PatientLabels.Find(text));

    /// <summary>The boxes (pixels, at <paramref name="scale"/>) of every labelled value on each page, for tests and the copy.</summary>
    internal static List<(int Page, SKRectI Box)> PdfValueBoxes(byte[] pdf, double scale = PdfScale)
    {
        var boxes = new List<(int, SKRectI)>();
        Pages(pdf, scale, (index, page) => boxes.AddRange(PageBoxes(page.GetCharacters().ToList()).Select(b => (index, b))));
        return boxes;
    }

    /// <summary>
    /// Runs <paramref name="each"/> on every page. PDFium is not thread-safe, so the gate is held for one page at a time, not the whole
    /// document: a large copy does not stop the document viewer.
    /// </summary>
    private static void Pages(byte[] pdf, double scale, Action<int, IPageReader> each)
    {
        IDocReader reader;
        int count;
        lock (PdfRenderer.Gate)
        {
            reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(scale));
            count = reader.GetPageCount();
        }

        try
        {
            for (var index = 0; index < count; index++)
                lock (PdfRenderer.Gate)
                {
                    using var page = reader.GetPageReader(index);
                    each(index, page);
                }
        }
        finally
        {
            lock (PdfRenderer.Gate) reader.Dispose();
        }
    }

    private static IEnumerable<SKRectI> PageBoxes(IReadOnlyList<Character> characters)
    {
        var text = new string(characters.Select(c => c.Char).ToArray());
        foreach (var span in PatientLabels.Find(text))
        {
            // a value stands on one line of text (upright or turned with the page): one box round its characters
            SKRectI? joined = null;
            for (var i = span.Start; i < span.Start + span.Length && i < characters.Count; i++)
            {
                if (char.IsWhiteSpace(characters[i].Char)) continue;
                var b = characters[i].Box;
                // a rotated page can give the corners the other way round
                var box = new SKRectI(Math.Min(b.Left, b.Right), Math.Min(b.Top, b.Bottom), Math.Max(b.Left, b.Right), Math.Max(b.Top, b.Bottom));
                if (box.Width == 0 && box.Height == 0) continue;
                joined = joined is { } j ? SKRectI.Union(j, box) : box;
            }

            if (joined is { } done) yield return done;
        }
    }

    /// <summary>A new PDF of page pictures with the labelled values blacked out; the page sizes stay. Drawn smaller until it fits 10 MB.</summary>
    public static RedactedCopy RedactPdf(byte[] pdf, long maxBytes = SyncPayload.MaxBlobColumnBytes)
    {
        if (PdfDrawingImporter.PageCount(pdf) > PatientDetailScan.MaxPages)
            return new RedactedCopy([], $"Olympus makes redacted copies of PDFs up to {PatientDetailScan.MaxPages} pages.");
        byte[] result = [];
        var boxes = 0;
        var unplaced = 0;
        foreach (var (scale, quality) in PdfSteps)
        {
            var pages = new List<(byte[] Jpeg, float WidthPt, float HeightPt)>();
            boxes = unplaced = 0;
            Pages(pdf, scale, (_, page) =>
            {
                var (width, height) = (page.GetPageWidth(), page.GetPageHeight());
                var pixels = page.GetImage();
                PdfRenderer.FlattenOntoWhite(pixels);
                var characters = page.GetCharacters().ToList();
                var spans = PatientLabels.Find(new string(characters.Select(c => c.Char).ToArray())).Count;
                var found = PageBoxes(characters).ToList();
                boxes += found.Count;
                if (found.Count != spans) unplaced++;   // a value with no box of its own on this page
                pages.Add((PageJpeg(pixels, width, height, found, quality), (float)(width / scale), (float)(height / scale)));
            });

            QuestPDF.Settings.License = LicenseType.Community;
            result = Document.Create(doc =>
            {
                foreach (var (jpeg, w, h) in pages)
                    doc.Page(p =>
                    {
                        p.Size(new QuestPDF.Helpers.PageSize(w, h));
                        p.Margin(0);
                        p.Content().Image(jpeg).FitArea();
                    });
            }).GeneratePdf();
            if (result.LongLength <= maxBytes) break;
        }

        var warning = boxes == 0 ? "Olympus could not find where the details stand on the page, so nothing was blacked out."
            : unplaced > 0 ? $"On {unplaced.Plural("page")} Olympus could not place a box over every detail. Check the copy, or don't attach it."
            : null;
        return new RedactedCopy(result, warning);
    }

    private static byte[] PageJpeg(byte[] bgra, int width, int height, IReadOnlyList<SKRectI> boxes, int quality)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bitmap.GetPixels(), Math.Min(bgra.Length, width * height * 4));
        using (var canvas = new SKCanvas(bitmap))
        using (var black = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Fill })
        {
            foreach (var box in boxes)
                canvas.DrawRect(SKRect.Create(box.Left - 3, box.Top - 3, box.Width + 6, box.Height + 6), black);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data.ToArray();
    }

    /// <summary>The DICOM file with its patient fields replaced and other identifying fields cleared (the practice's anonymisation).</summary>
    public static RedactedCopy RedactDicom(byte[] data)
    {
        using var input = new MemoryStream(data);
        var file = DicomFile.Open(input);
        var clean = new Dicom.DicomAnonymiser(Dicom.DicomAnonymiser.ArtifactName).Anonymise(file.Dataset);
        using var output = new MemoryStream();
        new DicomFile(clean).Save(output);
        var bytes = output.ToArray();
        return new RedactedCopy(bytes, PatientDetailScan.DicomFindings(bytes).Count > 0 ? "Some patient fields are still in the copy's header." : null);
    }
}
