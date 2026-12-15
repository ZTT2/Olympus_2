using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Olympus_2.Services;

/// <summary>One sheet of a spreadsheet file: its name and its table. <see cref="MoreRows"/>: the sheet has rows past the limit that were not read.</summary>
public sealed record SpreadsheetSheet(string Name, CsvTable Table, bool MoreRows = false);

/// <summary>
/// Reads the cell values of an Excel workbook (.xlsx) as text tables, for an import that also takes CSV. It shows what the sheet shows:
/// a cell in a date format gives its day (2021-03-04), one in a percent format gives the percent (1.2 %), a formula gives its stored
/// result. Nothing is run or looked up: formulas, links, macros and pictures are not read. The file is treated as untrusted: the size
/// each part and the whole workbook unpack to, the sheets, the rows, the columns and the shared texts are limited, and XML with a document type is refused.
/// </summary>
public static partial class XlsxReader
{
    public const int MaxColumns = 200;
    private const long MaxPartBytes = 80L * 1024 * 1024;

    /// <summary>What all the parts that are read may unpack to together, a part named twice counted twice.</summary>
    private const long MaxWorkbookBytes = 160L * 1024 * 1024;

    public const int MaxCellText = 2000;

    /// <summary>The longest number format Excel takes; a longer code in a file is not looked at.</summary>
    private const int MaxFormatCode = 255;
    private const int MaxSharedTexts = 500_000;

    /// <summary>The most sheets one workbook may have; a larger one is refused, not cut.</summary>
    public const int MaxSheets = 50;

    public static readonly string TooManySheets = $"The workbook has more than {MaxSheets} sheets. Save the sheets with past results as their own file.";

    public const string TooMuch = "The workbook holds too much to read. Save the sheet with the past results as its own file.";
    public const string NotAWorkbook = "The file is not an Excel workbook (.xlsx) that Olympus can read. Save it again as .xlsx or CSV.";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Links = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private enum CellFormat { Plain, Date, Percent }

    /// <summary>The sheets with at least one filled cell, in workbook order, each with at most <paramref name="maxRows"/> rows under its header row.</summary>
    public static IReadOnlyList<SpreadsheetSheet> Read(byte[] data, int maxRows)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
            var budget = new Budget();
            var workbook = Load(zip, "xl/workbook.xml", budget) ?? throw new InvalidDataException(NotAWorkbook);
            var targets = (Load(zip, "xl/_rels/workbook.xml.rels", budget)?.Root?.Elements() ?? Enumerable.Empty<XElement>())
                .Where(r => (string?)r.Attribute("TargetMode") != "External" && r.Attribute("Id") is not null)
                .GroupBy(r => (string)r.Attribute("Id")!).ToDictionary(g => g.Key, g => (string?)g.First().Attribute("Target") ?? string.Empty);
            var date1904 = (string?)workbook.Root?.Element(Main + "workbookPr")?.Attribute("date1904") is "1" or "true";
            var listed = (workbook.Root?.Element(Main + "sheets")?.Elements(Main + "sheet") ?? Enumerable.Empty<XElement>()).ToList();
            if (listed.Count > MaxSheets) throw new InvalidOperationException(TooManySheets);
            var texts = SharedTexts(zip, budget);
            var formats = Formats(zip, budget);
            var sheets = new List<SpreadsheetSheet>();
            foreach (var sheet in listed)
            {
                if ((string?)sheet.Attribute(Links + "id") is not { } id || !targets.TryGetValue(id, out var target)) continue;
                var part = target.StartsWith('/') ? target[1..] : "xl/" + target;
                if (zip.GetEntry(part) is not { } entry) continue;
                var (table, more) = Sheet(entry, budget, texts, formats, date1904, maxRows);
                if (table.Headers.Count > 0) sheets.Add(new SpreadsheetSheet((string?)sheet.Attribute("name") ?? "Sheet", table, more));
            }

            return sheets;
        }
        catch (Exception e) when (e is XmlException or InvalidDataException or NotSupportedException or EndOfStreamException)
        {
            throw new InvalidOperationException(NotAWorkbook, e);
        }
    }

    // ------------------------------------------------------------------ a sheet

    private static (CsvTable Table, bool More) Sheet(ZipArchiveEntry entry, Budget budget, IReadOnlyList<string> texts, IReadOnlyList<CellFormat> formats, bool date1904, int maxRows)
    {
        var rows = new List<(int Number, List<string> Cells)>();
        var more = false;
        using (var xml = Open(entry, budget))
        {
            var number = 0;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "row") continue;
                number = int.TryParse(xml.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : number + 1;
                if (xml.IsEmptyElement) continue;
                var cells = Row(xml, texts, formats, date1904);
                if (cells.All(string.IsNullOrWhiteSpace)) continue;
                // Some rows over the table may be a title, so a few more than the limit are kept until the header row is known.
                if (rows.Count > maxRows + TitleRows)
                {
                    more = true;
                    break;
                }

                rows.Add((number, cells));
            }
        }

        // The header row is the first with two filled cells; a title over the table has one.
        var header = rows.Take(TitleRows).ToList().FindIndex(r => r.Cells.Count(c => c.Length > 0) > 1);
        if (header < 0) header = 0;
        if (rows.Count == 0) return (new CsvTable(Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>()), false);
        var body = rows.Skip(header + 1).ToList();
        var width = Math.Max(rows[header].Cells.Count, body.Count == 0 ? 0 : body.Max(r => r.Cells.Count));
        List<string> Pad(List<string> cells) => cells.Concat(Enumerable.Repeat(string.Empty, width - cells.Count)).ToList();
        return (new CsvTable(Pad(rows[header].Cells), body.Take(maxRows).Select(r => (IReadOnlyList<string>)Pad(r.Cells)).ToList())
        {
            RowNumbers = body.Take(maxRows).Select(r => r.Number).ToList()
        }, more || body.Count > maxRows);
    }

    private const int TitleRows = 20;

    private static List<string> Row(XmlReader xml, IReadOnlyList<string> texts, IReadOnlyList<CellFormat> formats, bool date1904)
    {
        var cells = new List<string>();
        var depth = xml.Depth;
        var next = 0;
        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "c" || xml.Depth != depth + 1) continue;
            var column = ColumnOf(xml.GetAttribute("r")) ?? next;
            next = column + 1;
            var (type, style) = (xml.GetAttribute("t"), xml.GetAttribute("s"));
            var text = xml.IsEmptyElement ? string.Empty : CellText(xml, type, style, texts, formats, date1904);
            if (column >= MaxColumns || text.Length == 0) continue;
            while (cells.Count < column) cells.Add(string.Empty);
            if (cells.Count == column) cells.Add(text);
        }

        return cells;
    }

    private static string CellText(XmlReader xml, string? type, string? style, IReadOnlyList<string> texts, IReadOnlyList<CellFormat> formats, bool date1904)
    {
        var depth = xml.Depth;
        string? value = null;
        var inline = new StringBuilder();
        var formula = false;
        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.LocalName == "f") formula = true;
            else if (xml is { LocalName: "v", IsEmptyElement: false }) value = Content(xml);
            else if (xml is { LocalName: "t", IsEmptyElement: false } && inline.Length < MaxCellText) inline.Append(Content(xml));
        }

        if (type == "inlineStr") return Clean(inline.ToString());
        if (string.IsNullOrEmpty(value)) return formula ? "(formula without a stored result)" : string.Empty;
        switch (type)
        {
            case "s": return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < texts.Count ? texts[i] : string.Empty;
            case "str" or "e" or "d": return Clean(value);
            case "b": return value == "1" ? "TRUE" : "FALSE";
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return Clean(value);
        var format = int.TryParse(style, NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s < formats.Count ? formats[s] : CellFormat.Plain;
        return format switch
        {
            CellFormat.Date when DateOf(number, date1904) is { } at => at.TimeOfDay == TimeSpan.Zero
                ? at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            CellFormat.Percent => Number(number * 100) + " %",
            _ => Number(number)
        };
    }

    /// <summary>The text up to the element's end; the reader then stands on that end.</summary>
    private static string Content(XmlReader xml)
    {
        var depth = xml.Depth;
        var text = new StringBuilder();
        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
            if (xml.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace or XmlNodeType.CDATA && text.Length < MaxCellText)
                text.Append(xml.Value);
        return text.ToString();
    }

    /// <summary>Moves to the element's end (<see cref="XmlReader.Skip"/> goes one node past it).</summary>
    private static void SkipToEnd(XmlReader xml)
    {
        var depth = xml.Depth;
        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth)) { }
    }

    /// <summary>15 digits, as Excel shows: 0.1 + 0.2 is 0.3.</summary>
    private static string Number(double value) => ((decimal?)Safe(value))?.ToString("0.###############", CultureInfo.InvariantCulture) ?? value.ToString("G15", CultureInfo.InvariantCulture);

    private static decimal? Safe(double value) => Math.Abs(value) is < 1e12 and >= 1e-9 or 0
        ? decimal.Parse(value.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) : null;

    private static DateTime? DateOf(double serial, bool date1904)
    {
        if (date1904) serial += 1462;
        // Excel counts a 29 February 1900 that never was, so a serial before March 1900 is not a day to trust; it stays a number.
        if (serial is < 61 or > 2958465) return null;
        var minutes = Math.Round(serial * 1440);
        return new DateTime(1899, 12, 30).AddMinutes(minutes);
    }

    private static string Clean(string text) => (text.Length > MaxCellText ? text[..MaxCellText] : text).Trim();

    /// <summary>The zero-based column of "BC12", or null.</summary>
    internal static int? ColumnOf(string? cell)
    {
        var column = 0;
        var letters = 0;
        foreach (var c in cell ?? string.Empty)
        {
            if (c is < 'A' or > 'Z') break;
            column = column * 26 + (c - 'A' + 1);
            if (++letters > 3) return null;
        }

        return letters == 0 ? null : column - 1;
    }

    // ------------------------------------------------------------------ shared parts

    private static List<string> SharedTexts(ZipArchive zip, Budget budget)
    {
        var list = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is not { } entry) return list;
        using var xml = Open(entry, budget);
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "si") continue;
            if (list.Count >= MaxSharedTexts) throw new InvalidOperationException(TooMuch);
            if (xml.IsEmptyElement)
            {
                list.Add(string.Empty);
                continue;
            }

            var text = new StringBuilder();
            var depth = xml.Depth;
            while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
            {
                if (xml.NodeType != XmlNodeType.Element) continue;
                // A reading aid (rPh) is not part of the text.
                if (xml is { LocalName: "rPh", IsEmptyElement: false }) SkipToEnd(xml);
                else if (xml is { LocalName: "t", IsEmptyElement: false } && text.Length < MaxCellText) text.Append(Content(xml));
            }

            list.Add(Clean(text.ToString()));
        }

        return list;
    }

    /// <summary>What each cell style shows: a date, a percent, or a plain value.</summary>
    private static List<CellFormat> Formats(ZipArchive zip, Budget budget)
    {
        var styles = Load(zip, "xl/styles.xml", budget)?.Root;
        var codes = (styles?.Element(Main + "numFmts")?.Elements(Main + "numFmt") ?? Enumerable.Empty<XElement>())
            .GroupBy(f => (string?)f.Attribute("numFmtId") ?? string.Empty).ToDictionary(g => g.Key, g => (string?)g.First().Attribute("formatCode") ?? string.Empty);
        return (styles?.Element(Main + "cellXfs")?.Elements(Main + "xf") ?? Enumerable.Empty<XElement>())
            .Select(xf => FormatOf((string?)xf.Attribute("numFmtId") ?? "0", codes)).ToList();
    }

    private static CellFormat FormatOf(string id, Dictionary<string, string> codes)
    {
        if (codes.TryGetValue(id, out var code))
        {
            if (code.Length > MaxFormatCode) return CellFormat.Plain;
            var plain = QuotedOrBracketed().Replace(code, string.Empty);
            if (plain.Contains('%')) return CellFormat.Percent;
            // A day needs a year or a day letter; a time alone (h:mm) is not a date.
            return plain.IndexOfAny(['y', 'Y', 'd', 'D']) >= 0 ? CellFormat.Date : CellFormat.Plain;
        }

        return id switch
        {
            "9" or "10" => CellFormat.Percent,
            "14" or "15" or "16" or "17" or "22" => CellFormat.Date,
            _ => CellFormat.Plain
        };
    }

    [GeneratedRegex("\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.|_.", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedOrBracketed();

    private static XDocument? Load(ZipArchive zip, string part, Budget budget)
    {
        if (zip.GetEntry(part) is not { } entry) return null;
        using var xml = Open(entry, budget);
        return XDocument.Load(xml);
    }

    private static XmlReader Open(ZipArchiveEntry entry, Budget budget) => XmlReader.Create(new LimitedStream(entry.Open(), budget), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true
    });

    /// <summary>The bytes the parts of one workbook unpacked to so far.</summary>
    private sealed class Budget
    {
        private long _read;

        public void Add(int bytes)
        {
            if ((_read += bytes) > MaxWorkbookBytes) throw new InvalidOperationException(TooMuch);
        }
    }

    /// <summary>Stops a part, or a workbook, that unpacks to more than it may (a small file can hold gigabytes of zeros).</summary>
    private sealed class LimitedStream(Stream inner, Budget budget) : Stream
    {
        private long _read;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            _read += n;
            budget.Add(n);
            return _read > MaxPartBytes ? throw new InvalidOperationException(TooMuch) : n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
