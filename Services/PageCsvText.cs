using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Olympus_2.Services;

/// <summary>
/// Builds the CSV text of the input page exports and adds the UTF-8 byte order mark. Text cells that start with = + - @
/// get an apostrophe (board rule 1, 2026-11-10). Quoting is done by <see cref="CsvWriter.Field"/>, not here.
/// </summary>
public static class PageCsvText
{
    /// <summary>The first row is the header row; every later row is a data row.</summary>
    public static string Build(IReadOnlyList<IReadOnlyList<string>> rows) =>
        CsvWriter.Build(rows[0], rows.Skip(1));

    /// <summary>UTF-8 byte order mark followed by the UTF-8 bytes of the text, so Excel reads µ, ° and accents.</summary>
    public static byte[] ToBytes(string csv) =>
        Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
}
