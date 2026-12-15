using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>
/// Reads the file of an import of past results (Q37): a CSV file (UTF-8, or the Windows text Excel writes) or an Excel workbook, as its
/// sheets. Refused in plain words: too large, empty, an old .xls file, or not a spreadsheet. Run it off the UI thread.
/// </summary>
public static class PastResultFile
{
    /// <summary>The rows one import reads; the rest of a longer file is said and not read.</summary>
    public const int MaxRows = 5000;

    public static readonly string TooLarge = $"The file is larger than {SyncPayload.MaxBlobColumnBytes / (1024 * 1024)} MB. Split it and import the parts.";

    public static IReadOnlyList<SpreadsheetSheet> Read(string fileName, byte[] data)
    {
        if (data.Length == 0) throw new InvalidOperationException("The file is empty.");
        if (data.Length > SyncPayload.MaxBlobColumnBytes) throw new InvalidOperationException(TooLarge);
        var sheets = data.AsSpan().StartsWith("PK"u8) ? XlsxReader.Read(data, MaxRows)
            : data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]) ? throw new InvalidOperationException("This is an old Excel file (.xls) or one with a password. Save it as .xlsx or CSV without a password.")
            : Csv(fileName, data);
        return sheets.Where(s => s.Table.Rows.Count > 0).ToList() is { Count: > 0 } filled ? filled
            : throw new InvalidOperationException("The file has no rows to import (the first row must name the columns).");
    }

    private static IReadOnlyList<SpreadsheetSheet> Csv(string fileName, byte[] data)
    {
        if (data.AsSpan(0, Math.Min(data.Length, 4096)).Contains((byte)0) && !data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) && !data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            throw new InvalidOperationException("The file is not a CSV file or an Excel workbook (.xlsx).");
        // One row more than the limit, so a longer file is said; the cells as a workbook's.
        var table = CsvReader.Read(Text(data), new CsvLimits(MaxRows + 1, XlsxReader.MaxColumns, XlsxReader.MaxCellText));
        return new[] { new SpreadsheetSheet(Path.GetFileNameWithoutExtension(fileName), table with { Rows = table.Rows.Take(MaxRows).ToList() }, table.Rows.Count > MaxRows) };
    }

    /// <summary>The text by its byte-order mark, else UTF-8; bytes that are not UTF-8 are the Windows text Excel writes ("±" as one byte).</summary>
    private static string Text(byte[] data)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(data), new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(data);
        }
    }
}
