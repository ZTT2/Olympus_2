using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using FellowOakDicom;
using Olympus_2.Services.Assistant;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services.Privacy;

/// <summary>
/// The redacted copy of a file the patient-detail scan flagged (B3.29): always a NEW file, the original is not changed. A PDF becomes
/// pictures of its pages with black boxes over each labelled value (its text is gone, so nothing under a box can be copied out); a
/// text file has each value replaced by "[removed]"; a DICOM file gets the practice's anonymisation (<see cref="Dicom.DicomAnonymiser"/>).
/// </summary>
public static class PatientDetailRedaction
{
    /// <summary>PDF pages are drawn at this many pixels per point (144 dpi): sharp enough to read a report.</summary>
    internal const double PdfScale = 2.0;

    /// <summary>"Service report (redacted).pdf".</summary>
    public static string NameFor(string fileName) =>
        $"{Path.GetFileNameWithoutExtension(fileName)} (redacted){Path.GetExtension(fileName)}";

    /// <summary>The redacted copy of <paramref name="data"/>, or throws <see cref="NotSupportedException"/> for a type it can't redact.</summary>
    public static byte[] Redact(string fileName, byte[] data) => Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant() switch
    {
        "pdf" => RedactPdf(data),
        "txt" or "md" or "csv" => Encoding.UTF8.GetBytes(RedactText(Encoding.UTF8.GetString(data))),
        "dcm" => RedactDicom(data),
        _ => throw new NotSupportedException($"Olympus can't make a redacted copy of {Path.GetExtension(fileName)} files.")
    };

    /// <summary>The text with each labelled value replaced by <see cref="AssistantPrivacy.Removed"/> (the labels stay). Pure.</summary>
    public static string RedactText(string text)
    {
        var result = new StringBuilder(text);
        foreach (var (_, start, length) in AssistantPrivacy.LabelledIdentifiers(text).OrderByDescending(m => m.Start))
            result.Remove(start, length).Insert(start, AssistantPrivacy.Removed);
        return result.ToString();
    }

    /// <summary>The boxes (pixels, at <see cref="PdfScale"/>) of every labelled value on each page, for tests and the copy.</summary>
    internal static List<(int Page, SKRectI Box)> PdfValueBoxes(byte[] pdf)
    {
        var boxes = new List<(int, SKRectI)>();
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(PdfScale));
            for (var index = 0; index < reader.GetPageCount(); index++)
            {
                using var page = reader.GetPageReader(index);
                boxes.AddRange(PageBoxes(page.GetCharacters().ToList()).Select(b => (index, b)));
            }
        }

        return boxes;
    }

    private static IEnumerable<SKRectI> PageBoxes(IReadOnlyList<Character> characters)
    {
        var text = new string(characters.Select(c => c.Char).ToArray());
        foreach (var (_, start, length) in AssistantPrivacy.LabelledIdentifiers(text))
        {
            // one box per line of the value: the characters' boxes joined while they stay on one line
            SKRectI? line = null;
            for (var i = start; i < start + length && i < characters.Count; i++)
            {
                var b = characters[i].Box;
                if (char.IsWhiteSpace(characters[i].Char) || b.Right <= b.Left || b.Bottom <= b.Top) continue;
                var box = new SKRectI(b.Left, b.Top, b.Right, b.Bottom);
                if (line is { } l && box.Top < l.Bottom && box.Bottom > l.Top) line = SKRectI.Union(l, box);
                else
                {
                    if (line is { } done) yield return done;
                    line = box;
                }
            }

            if (line is { } last) yield return last;
        }
    }

    /// <summary>A new PDF of page pictures with the labelled values blacked out; the page sizes stay.</summary>
    public static byte[] RedactPdf(byte[] pdf)
    {
        var pages = new List<(byte[] Jpeg, float WidthPt, float HeightPt)>();
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(PdfScale));
            for (var index = 0; index < reader.GetPageCount(); index++)
            {
                using var page = reader.GetPageReader(index);
                var (width, height) = (page.GetPageWidth(), page.GetPageHeight());
                var pixels = page.GetImage();
                PdfRenderer.FlattenOntoWhite(pixels);
                var boxes = PageBoxes(page.GetCharacters().ToList()).ToList();
                pages.Add((PageJpeg(pixels, width, height, boxes), (float)(width / PdfScale), (float)(height / PdfScale)));
            }
        }

        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(doc =>
        {
            foreach (var (jpeg, w, h) in pages)
                doc.Page(p =>
                {
                    p.Size(new QuestPDF.Helpers.PageSize(w, h));
                    p.Margin(0);
                    p.Content().Image(jpeg).FitArea();
                });
        }).GeneratePdf();
    }

    private static byte[] PageJpeg(byte[] bgra, int width, int height, IReadOnlyList<SKRectI> boxes)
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
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    /// <summary>The DICOM file with its patient fields replaced and other identifying fields cleared (the practice's anonymisation).</summary>
    public static byte[] RedactDicom(byte[] data)
    {
        using var input = new MemoryStream(data);
        var file = DicomFile.Open(input);
        var clean = new Dicom.DicomAnonymiser(Dicom.DicomAnonymiser.ArtifactName).Anonymise(file.Dataset);
        using var output = new MemoryStream();
        new DicomFile(clean).Save(output);
        return output.ToArray();
    }
}
