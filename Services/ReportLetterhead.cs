using System;
using System.Collections.Generic;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// The practice brand as a client PDF report prints it (glossary: report letterhead): the practice name, up to three contact
/// lines and the logo as PNG bytes. Report services get it as plain data and never read the database or the disk.
/// </summary>
public sealed record ReportLetterhead(string? Name, IReadOnlyList<string> ContactLines, byte[]? Logo)
{
    /// <summary>No practice brand: the report prints without a letterhead.</summary>
    public static ReportLetterhead None { get; } = new(null, Array.Empty<string>(), null);

    private const float MaxLogoHeight = 36f; // 0.5 in
    private const float MaxLogoWidth = 144f; // 2.0 in
    private const int MaxSingleLineChars = 70;
    private const string Rule = "#D4D4D8";

    private Image? _image;
    private bool _imageTried;

    /// <summary>The PDF <c>Creator</c> metadata: the practice name when set, else "Olympus".</summary>
    public string CreatorName => string.IsNullOrWhiteSpace(Name) ? "Olympus" : Name.Trim();

    /// <summary>True when there is nothing to print.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && (Logo is not { Length: > 0 }) && ContactLines.Count == 0;

    /// <summary>The PDF image, made once per letterhead (so once per document) and null when the logo is missing or unreadable.</summary>
    private Image? LogoImage()
    {
        if (_imageTried) return _image;
        _imageTried = true;
        if (Logo is not { Length: > 0 }) return null;
        try
        {
            // QuestPDF decodes lazily, while the PDF is laid out; check here that the bytes are an image at all.
            using var probe = SKCodec.Create(new SKMemoryStream(Logo));
            if (probe is not null) _image = Image.FromBinaryData(Logo);
        }
        catch (Exception) { _image = null; }
        return _image;
    }

    /// <summary>
    /// Draws the letterhead into <paramref name="container"/>: logo (at most 0.5 in high, 2.0 in wide) and name side by
    /// side, contact lines under the name, a thin rule below. Draws nothing for <see cref="None"/>. Callers wrap it in
    /// <c>ShowOnce()</c> so it prints on the first page only.
    /// </summary>
    public static void Compose(IContainer container, ReportLetterhead letterhead)
    {
        var image = letterhead.LogoImage();
        var name = string.IsNullOrWhiteSpace(letterhead.Name) ? null : letterhead.Name.Trim();
        var lines = letterhead.ContactLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).Take(3).ToList();
        if (image is null && name is null && lines.Count == 0) return;

        var (logoWidth, logoHeight) = LogoSize(letterhead.Logo);
        container.PaddingBottom(8).BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Row(row =>
        {
            row.Spacing(10);
            if (image is not null)
                row.ConstantItem(logoWidth).Height(logoHeight).Image(image).FitArea();
            row.RelativeItem().AlignMiddle().Column(col =>
            {
                if (name is not null) col.Item().Text(name).FontSize(10.5f).SemiBold();
                if (lines.Count == 0) return;
                if (lines.Sum(l => l.Length) <= MaxSingleLineChars)
                    col.Item().Text(string.Join(" · ", lines)).FontSize(7.5f).FontColor("#5F5F66");
                else
                    foreach (var line in lines) col.Item().Text(line).FontSize(7.5f).FontColor("#5F5F66");
            });
        });
    }

    /// <summary>The logo box in points: the PNG's aspect ratio kept inside 2.0 in × 0.5 in. A PNG header that can't be read gives a square.</summary>
    internal static (float Width, float Height) LogoSize(byte[]? png)
    {
        if (png is not { Length: >= 24 }) return (MaxLogoHeight, MaxLogoHeight);
        var w = ReadInt(png, 16);
        var h = ReadInt(png, 20);
        if (w <= 0 || h <= 0) return (MaxLogoHeight, MaxLogoHeight);
        var scale = Math.Min(MaxLogoWidth / w, MaxLogoHeight / h);
        return (w * scale, h * scale);
    }

    private static int ReadInt(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
}
