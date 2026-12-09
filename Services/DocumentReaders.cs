using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;

namespace Olympus_2.Services;

/// <summary>What the document viewer can show a file as.</summary>
public enum DocumentKind
{
    Pdf,
    Word,
    Image,
    Text,
    Unsupported
}

public static class DocumentTypes
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico" };

    private static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".csv", ".log", ".json", ".xml", ".ini", ".cfg" };

    public static DocumentKind KindOf(string? path)
    {
        var ext = Path.GetExtension(path ?? string.Empty);
        if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return DocumentKind.Pdf;
        if (ext.Equals(".docx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".docm", StringComparison.OrdinalIgnoreCase))
            return DocumentKind.Word;
        if (Images.Contains(ext)) return DocumentKind.Image;
        if (Texts.Contains(ext)) return DocumentKind.Text;
        return DocumentKind.Unsupported;
    }

    public static string Describe(DocumentKind kind) => kind switch
    {
        DocumentKind.Pdf => "PDF document",
        DocumentKind.Word => "Word document",
        DocumentKind.Image => "Image",
        DocumentKind.Text => "Text file",
        _ => "File"
    };

    /// <summary>Why a file can't be shown, for the viewer's message.</summary>
    public static string UnsupportedReason(string? path)
    {
        var ext = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".doc" => "Older Word documents (.doc) can't be shown here. Open it in Word, or save it as .docx to view it in Olympus.",
            ".tif" or ".tiff" => "TIFF images can't be shown here.",
            "" => "This file has no extension, so Olympus doesn't know how to show it.",
            _ => $"{ext} files can't be shown here."
        };
    }
}

/// <summary>A rendered PDF page: BGRA pixels on a white background.</summary>
public sealed record RenderedPage(byte[] Bgra, int Width, int Height);

/// <summary>
/// Renders PDF pages with PDFium (Docnet.Core). Pages are rendered one at a time, so long documents
/// don't hold every page in memory.
/// </summary>
public sealed class PdfRenderer : IDisposable
{
    // PDFium is not thread-safe; every call goes through this lock.
    internal static readonly object Gate = new();

    // Fits a page inside 1700 × 2200 px (US Letter at 200 dpi): sharp up to about 200 % zoom.
    private const int ShortSide = 1700;
    private const int LongSide = 2200;

    private readonly IDocReader _reader;

    public PdfRenderer(string path)
    {
        lock (Gate)
        {
            _reader = DocLib.Instance.GetDocReader(path, new PageDimensions(ShortSide, LongSide));
            PageCount = _reader.GetPageCount();
        }
    }

    /// <summary>Opens a PDF file, rendering its pages to fit inside <paramref name="shortSide"/> × <paramref name="longSide"/> px (the viewer's page strip, RES-07).</summary>
    public PdfRenderer(string path, int shortSide, int longSide)
    {
        lock (Gate)
        {
            _reader = DocLib.Instance.GetDocReader(path, new PageDimensions(shortSide, longSide));
            PageCount = _reader.GetPageCount();
        }
    }

    /// <summary>Opens a PDF held in memory, rendering its pages to fit inside <paramref name="shortSide"/> × <paramref name="longSide"/> px.</summary>
    public PdfRenderer(byte[] pdf, int shortSide, int longSide)
    {
        lock (Gate)
        {
            _reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(shortSide, longSide));
            PageCount = _reader.GetPageCount();
        }
    }

    public int PageCount { get; }

    /// <summary>Renders a page (0-based).</summary>
    public RenderedPage RenderPage(int index)
    {
        if (index < 0 || index >= PageCount) throw new ArgumentOutOfRangeException(nameof(index));
        byte[] pixels;
        int width, height;
        lock (Gate)
        {
            using var page = _reader.GetPageReader(index);
            pixels = page.GetImage();
            width = page.GetPageWidth();
            height = page.GetPageHeight();
        }

        FlattenOntoWhite(pixels);
        return new RenderedPage(pixels, width, height);
    }

    /// <summary>PDFium leaves the page background transparent; put it on white paper.</summary>
    internal static void FlattenOntoWhite(byte[] bgra)
    {
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var alpha = bgra[i + 3];
            if (alpha == 255) continue;
            var white = 255 - alpha;
            bgra[i] = (byte)((bgra[i] * alpha + 255 * white) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * alpha + 255 * white) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * alpha + 255 * white) / 255);
            bgra[i + 3] = 255;
        }
    }

    public void Dispose()
    {
        lock (Gate) _reader.Dispose();
    }
}

/// <summary>
/// Renders one page of a PDF drawing (an architect's floorplan) as the shielding design's imported drawing:
/// at <see cref="DrawingDpi"/>, but never more than <see cref="MaxLongSide"/> pixels on the long side, so a
/// large sheet (24 × 36 in and up) stays a manageable bitmap.
/// </summary>
public static class PdfDrawingImporter
{
    public const double DrawingDpi = 200;
    public const int MaxLongSide = 6000;

    public static int PageCount(byte[] pdf)
    {
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0));
            return reader.GetPageCount();
        }
    }

    /// <summary>Pixels per PDF point for a page of the given size in points (1/72 in).</summary>
    public static double ScaleFor(double widthPoints, double heightPoints, double dpi = DrawingDpi, int maxLongSide = MaxLongSide)
    {
        var longSide = Math.Max(widthPoints, heightPoints);
        var scale = dpi / 72.0;
        return longSide > 0 ? Math.Min(scale, maxLongSide / longSide) : scale;
    }

    /// <summary>Renders a page (0-based) onto white.</summary>
    public static RenderedPage RenderPage(byte[] pdf, int index, double dpi = DrawingDpi, int maxLongSide = MaxLongSide)
    {
        byte[] pixels;
        int width, height;
        lock (PdfRenderer.Gate)
        {
            double scale;
            using (var probe = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0)))
            {
                if (index < 0 || index >= probe.GetPageCount()) throw new ArgumentOutOfRangeException(nameof(index));
                using var page = probe.GetPageReader(index);
                scale = ScaleFor(page.GetPageWidth(), page.GetPageHeight(), dpi, maxLongSide);
            }

            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(scale));
            using var pr = reader.GetPageReader(index);
            pixels = pr.GetImage();
            width = pr.GetPageWidth();
            height = pr.GetPageHeight();
        }

        PdfRenderer.FlattenOntoWhite(pixels);
        return new RenderedPage(pixels, width, height);
    }
}

// ---------------------------------------------------------------------- Word (.docx)

public enum DocAlignment
{
    Left,
    Center,
    Right,
    Justify
}

/// <summary>A stretch of text with one set of formatting.</summary>
public sealed record DocRun(
    string Text,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false,
    bool Strike = false,
    double? SizePt = null,
    string? Color = null,
    bool Superscript = false,
    bool Subscript = false);

public abstract record DocBlock;

/// <summary>A paragraph. <see cref="HeadingLevel"/> 0 is body text; <see cref="IsTitle"/> is the document title style.</summary>
public sealed record DocParagraph(
    IReadOnlyList<DocRun> Runs,
    int HeadingLevel = 0,
    bool IsTitle = false,
    string? ListMarker = null,
    int ListLevel = 0,
    DocAlignment Alignment = DocAlignment.Left) : DocBlock
{
    public string Text => string.Concat(Runs.Select(r => r.Text));
}

/// <summary>A picture from the document (PNG, JPEG, GIF or BMP).</summary>
public sealed record DocImage(byte[] Data) : DocBlock;

/// <summary>A table: rows of cells, each cell holding blocks.</summary>
public sealed record DocTable(IReadOnlyList<IReadOnlyList<IReadOnlyList<DocBlock>>> Rows) : DocBlock;

public sealed record DocxDocument(IReadOnlyList<DocBlock> Blocks)
{
    public IEnumerable<DocParagraph> Paragraphs => Flatten(Blocks).OfType<DocParagraph>();
    public int ImageCount => Flatten(Blocks).OfType<DocImage>().Count();
    public int TableCount => Flatten(Blocks).OfType<DocTable>().Count();
    public string PlainText => string.Join("\n", Paragraphs.Select(p => p.Text));

    private static IEnumerable<DocBlock> Flatten(IEnumerable<DocBlock> blocks)
    {
        foreach (var block in blocks)
        {
            yield return block;
            if (block is DocTable table)
                foreach (var inner in Flatten(table.Rows.SelectMany(r => r).SelectMany(c => c)))
                    yield return inner;
        }
    }
}

/// <summary>
/// Reads the content of a Word (.docx) file for the viewer: paragraphs with headings, lists and basic
/// formatting, tables and pictures. A .docx file is a zip of XML parts, so no Word installation or extra
/// library is needed. Layout (pages, columns, headers, text boxes) is not reproduced.
/// </summary>
public static class DocxReader
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace V = "urn:schemas-microsoft-com:vml";
    private static readonly XNamespace Pr = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly HashSet<string> PictureTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp" };

    public static DocxDocument Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static DocxDocument Read(Stream stream)
    {
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("This file isn't a valid Word (.docx) document.");
        }

        using (zip)
        {
            var mainPath = MainDocumentPath(zip);
            var main = zip.GetEntry(mainPath)
                       ?? throw new InvalidDataException("This file isn't a Word document (it has no document part).");
            var body = LoadXml(main).Root?.Element(W + "body")
                       ?? throw new InvalidDataException("The Word document has no body.");

            var context = new Context(zip, mainPath, LoadStyles(zip), LoadNumbering(zip), LoadRelationships(zip, mainPath));
            var blocks = new List<DocBlock>();
            ReadBlocks(body, context, blocks);
            return new DocxDocument(blocks);
        }
    }

    private sealed record Context(
        ZipArchive Zip,
        string MainPath,
        Dictionary<string, string> Styles,
        Numbering Numbering,
        Dictionary<string, string> Relationships);

    // ------------------------------------------------------------------ blocks

    private static void ReadBlocks(XElement container, Context context, List<DocBlock> blocks)
    {
        foreach (var element in container.Elements())
        {
            var name = element.Name;
            if (name == W + "p") ReadParagraph(element, context, blocks);
            else if (name == W + "tbl") blocks.Add(ReadTable(element, context));
            else if (name == W + "sdt" && element.Element(W + "sdtContent") is { } content) ReadBlocks(content, context, blocks);
            else if (name == W + "customXml") ReadBlocks(element, context, blocks);
        }
    }

    private static DocTable ReadTable(XElement table, Context context)
    {
        var rows = new List<IReadOnlyList<IReadOnlyList<DocBlock>>>();
        foreach (var row in table.Elements(W + "tr"))
        {
            var cells = new List<IReadOnlyList<DocBlock>>();
            foreach (var cell in row.Elements(W + "tc"))
            {
                var blocks = new List<DocBlock>();
                ReadBlocks(cell, context, blocks);
                cells.Add(blocks);
            }

            if (cells.Count > 0) rows.Add(cells);
        }

        return new DocTable(rows);
    }

    private static void ReadParagraph(XElement paragraph, Context context, List<DocBlock> blocks)
    {
        var properties = paragraph.Element(W + "pPr");
        var styleId = Val(properties?.Element(W + "pStyle"));
        var styleName = styleId is not null && context.Styles.TryGetValue(styleId, out var n) ? n : styleId ?? string.Empty;

        var isTitle = styleName.Equals("Title", StringComparison.OrdinalIgnoreCase);
        var heading = HeadingLevel(styleName);
        if (heading == 0 && int.TryParse(Val(properties?.Element(W + "outlineLvl")), out var outline) && outline < 9)
            heading = outline + 1;

        string? marker = null;
        var level = 0;
        if (properties?.Element(W + "numPr") is { } numbering)
        {
            var numId = Val(numbering.Element(W + "numId"));
            int.TryParse(Val(numbering.Element(W + "ilvl")), out level);
            if (numId is not null && numId != "0") marker = context.Numbering.Next(numId, level);
        }

        var runs = new List<DocRun>();
        var images = new List<DocImage>();
        ReadInline(paragraph, context, runs, images);

        blocks.Add(new DocParagraph(Merge(runs), heading, isTitle, marker, level, Alignment(Val(properties?.Element(W + "jc")))));
        blocks.AddRange(images);
    }

    private static int HeadingLevel(string styleName)
    {
        var name = styleName.Replace(" ", string.Empty);
        return name.StartsWith("heading", StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(name.AsSpan("heading".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var level) &&
               level is >= 1 and <= 9
            ? level
            : 0;
    }

    private static DocAlignment Alignment(string? jc) => jc switch
    {
        "center" => DocAlignment.Center,
        "right" or "end" => DocAlignment.Right,
        "both" or "distribute" => DocAlignment.Justify,
        _ => DocAlignment.Left
    };

    // ------------------------------------------------------------------ runs

    private static void ReadInline(XElement parent, Context context, List<DocRun> runs, List<DocImage> images)
    {
        foreach (var element in parent.Elements())
        {
            var name = element.Name;
            if (name == W + "r") ReadRun(element, context, runs, images);
            else if (name == W + "hyperlink" || name == W + "ins" || name == W + "smartTag" || name == W + "fldSimple" ||
                     name == W + "customXml" || name == W + "moveTo" || name == W + "bdo" || name == W + "dir")
                ReadInline(element, context, runs, images);
            else if (name == W + "sdt" && element.Element(W + "sdtContent") is { } content)
                ReadInline(content, context, runs, images);
            // w:del (deleted text) and w:pPr are skipped.
        }
    }

    private static void ReadRun(XElement run, Context context, List<DocRun> runs, List<DocImage> images)
    {
        var p = run.Element(W + "rPr");
        var vertical = Val(p?.Element(W + "vertAlign"));
        var size = double.TryParse(Val(p?.Element(W + "sz")), NumberStyles.Float, CultureInfo.InvariantCulture, out var halfPoints)
            ? halfPoints / 2
            : (double?)null;
        var color = Val(p?.Element(W + "color"));
        var underline = Val(p?.Element(W + "u"));

        var format = new DocRun(string.Empty,
            Bold: On(p?.Element(W + "b")),
            Italic: On(p?.Element(W + "i")),
            Underline: p?.Element(W + "u") is not null && underline != "none",
            Strike: On(p?.Element(W + "strike")) || On(p?.Element(W + "dstrike")),
            SizePt: size,
            Color: color is null || color.Equals("auto", StringComparison.OrdinalIgnoreCase) ? null : "#" + color,
            Superscript: vertical == "superscript",
            Subscript: vertical == "subscript");

        var text = new StringBuilder();
        foreach (var element in run.Elements())
        {
            var name = element.Name;
            if (name == W + "t") text.Append(element.Value);
            else if (name == W + "tab") text.Append('\t');
            else if (name == W + "br" || name == W + "cr") text.Append('\n');
            else if (name == W + "noBreakHyphen") text.Append('-');
            else if (name == W + "drawing" || name == W + "pict" || name == W + "object")
            {
                var ids = element.Descendants(A + "blip").Select(b => (string?)b.Attribute(R + "embed"))
                    .Concat(element.Descendants(V + "imagedata").Select(i => (string?)i.Attribute(R + "id")))
                    .Where(id => id is not null);
                foreach (var id in ids)
                {
                    if (Picture(context, id!) is { } picture) images.Add(picture);
                    else text.Append("[picture]");
                }
            }
        }

        if (text.Length > 0) runs.Add(format with { Text = text.ToString() });
    }

    /// <summary>Joins neighbouring runs with identical formatting (Word splits text into many runs).</summary>
    private static List<DocRun> Merge(List<DocRun> runs)
    {
        var merged = new List<DocRun>();
        foreach (var run in runs)
        {
            if (merged.Count > 0 && merged[^1] with { Text = string.Empty } == run with { Text = string.Empty })
                merged[^1] = merged[^1] with { Text = merged[^1].Text + run.Text };
            else
                merged.Add(run);
        }

        return merged;
    }

    private static DocImage? Picture(Context context, string relationshipId)
    {
        if (!context.Relationships.TryGetValue(relationshipId, out var target)) return null;
        if (!PictureTypes.Contains(Path.GetExtension(target))) return null;
        var entry = context.Zip.GetEntry(ResolvePart(context.MainPath, target));
        if (entry is null) return null;
        using var stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return new DocImage(copy.ToArray());
    }

    /// <summary>On/off properties: present means on, unless w:val says 0, false or off.</summary>
    private static bool On(XElement? element) =>
        element is not null && Val(element) is not ("0" or "false" or "off" or "none");

    private static string? Val(XElement? element) => (string?)element?.Attribute(W + "val");

    // ------------------------------------------------------------------ package parts

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static string MainDocumentPath(ZipArchive zip)
    {
        if (zip.GetEntry("_rels/.rels") is { } rels)
        {
            var target = LoadXml(rels).Root?.Elements(Pr + "Relationship")
                .FirstOrDefault(r => ((string?)r.Attribute("Type"))?.EndsWith("/officeDocument", StringComparison.Ordinal) == true)
                ?.Attribute("Target")?.Value;
            if (!string.IsNullOrWhiteSpace(target)) return target.TrimStart('/');
        }

        return "word/document.xml";
    }

    private static Dictionary<string, string> LoadRelationships(ZipArchive zip, string mainPath)
    {
        var folder = Path.GetDirectoryName(mainPath)?.Replace('\\', '/') ?? string.Empty;
        var relsPath = (folder.Length > 0 ? folder + "/" : string.Empty) + "_rels/" + Path.GetFileName(mainPath) + ".rels";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (zip.GetEntry(relsPath) is not { } entry) return result;
        foreach (var r in LoadXml(entry).Root?.Elements(Pr + "Relationship") ?? Enumerable.Empty<XElement>())
        {
            var id = (string?)r.Attribute("Id");
            var target = (string?)r.Attribute("Target");
            if (id is not null && target is not null && (string?)r.Attribute("TargetMode") != "External")
                result[id] = target;
        }

        return result;
    }

    /// <summary>A relationship target ("media/image1.png") as a zip entry path ("word/media/image1.png").</summary>
    internal static string ResolvePart(string mainPath, string target)
    {
        if (target.StartsWith('/')) return target.TrimStart('/');
        var parts = (Path.GetDirectoryName(mainPath)?.Replace('\\', '/') ?? string.Empty)
            .Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var segment in target.Split('/'))
        {
            if (segment == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (segment != "." && segment.Length > 0) parts.Add(segment);
        }

        return string.Join("/", parts);
    }

    private static Dictionary<string, string> LoadStyles(ZipArchive zip)
    {
        var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (zip.GetEntry("word/styles.xml") is not { } entry) return styles;
        foreach (var style in LoadXml(entry).Root?.Elements(W + "style") ?? Enumerable.Empty<XElement>())
        {
            var id = (string?)style.Attribute(W + "styleId");
            var name = Val(style.Element(W + "name"));
            if (id is not null && name is not null) styles[id] = name;
        }

        return styles;
    }

    private static Numbering LoadNumbering(ZipArchive zip) =>
        zip.GetEntry("word/numbering.xml") is { } entry ? new Numbering(LoadXml(entry)) : new Numbering(null);

    /// <summary>List numbering: keeps a counter per list and level, and formats markers like "1.", "a)", "•".</summary>
    private sealed class Numbering
    {
        private sealed record Level(string Format, string Text, int Start);

        private readonly Dictionary<string, Dictionary<int, Level>> _levelsByNum = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int[]> _counters = new(StringComparer.Ordinal);

        public Numbering(XDocument? numbering)
        {
            var root = numbering?.Root;
            if (root is null) return;
            var abstracts = new Dictionary<string, Dictionary<int, Level>>(StringComparer.Ordinal);
            foreach (var a in root.Elements(W + "abstractNum"))
            {
                var id = (string?)a.Attribute(W + "abstractNumId");
                if (id is null) continue;
                var levels = new Dictionary<int, Level>();
                foreach (var l in a.Elements(W + "lvl"))
                {
                    if (!int.TryParse((string?)l.Attribute(W + "ilvl"), out var ilvl)) continue;
                    int.TryParse(Val(l.Element(W + "start")), out var start);
                    levels[ilvl] = new Level(Val(l.Element(W + "numFmt")) ?? "decimal",
                        Val(l.Element(W + "lvlText")) ?? $"%{ilvl + 1}.", start == 0 ? 1 : start);
                }

                abstracts[id] = levels;
            }

            foreach (var num in root.Elements(W + "num"))
            {
                var numId = (string?)num.Attribute(W + "numId");
                var abstractId = Val(num.Element(W + "abstractNumId"));
                if (numId is not null && abstractId is not null && abstracts.TryGetValue(abstractId, out var levels))
                    _levelsByNum[numId] = levels;
            }
        }

        public string Next(string numId, int level)
        {
            level = Math.Clamp(level, 0, 8);
            _levelsByNum.TryGetValue(numId, out var levels);
            var counters = _counters.TryGetValue(numId, out var c) ? c : _counters[numId] = new int[9];
            counters[level]++;
            for (var deeper = level + 1; deeper < 9; deeper++) counters[deeper] = 0;

            var current = levels is not null && levels.TryGetValue(level, out var l) ? l : new Level("bullet", "•", 1);
            if (current.Format == "bullet") return level % 2 == 0 ? "•" : "◦";
            if (current.Format == "none") return string.Empty;

            var text = current.Text;
            for (var i = 0; i <= level; i++)
            {
                var format = levels is not null && levels.TryGetValue(i, out var li) ? li : current;
                var value = Math.Max(counters[i], 1) + format.Start - 1;
                text = text.Replace($"%{i + 1}", FormatNumber(value, format.Format));
            }

            return text;
        }

        private static string FormatNumber(int value, string format) => format switch
        {
            "lowerLetter" => Letters(value).ToLowerInvariant(),
            "upperLetter" => Letters(value),
            "lowerRoman" => Roman(value).ToLowerInvariant(),
            "upperRoman" => Roman(value),
            _ => value.ToString(CultureInfo.InvariantCulture)
        };

        private static string Letters(int value)
        {
            var sb = new StringBuilder();
            for (var v = value; v > 0; v = (v - 1) / 26) sb.Insert(0, (char)('A' + (v - 1) % 26));
            return sb.ToString();
        }

        private static string Roman(int value)
        {
            var numerals = new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
            var sb = new StringBuilder();
            foreach (var (n, s) in numerals)
                while (value >= n) { sb.Append(s); value -= n; }
            return sb.ToString();
        }
    }
}
