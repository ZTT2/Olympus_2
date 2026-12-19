using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models;

/// <summary>What a value read from a unit's nameplate fills in the unit editor (B3.32).</summary>
public enum NameplateField
{
    Make,
    Model,
    ModelNumber,
    SerialNumber,
    ManufactureDate
}

/// <summary>
/// One value read from a nameplate (B3.32): the field, the value as the editor takes it (a date as yyyy-MM-dd), the words it was read
/// from, and who read it ("Rules" or "Claude"). Shown for review before anything is used.
/// </summary>
public sealed record NameplateFinding(NameplateField Field, string Value, string Snippet, string Source = NameplateReader.RulesSource, string? Note = null)
{
    /// <summary>The unit editor's label of the field.</summary>
    public string Label => Field switch
    {
        NameplateField.Make => "Manufacturer",
        NameplateField.Model => "Model",
        NameplateField.ModelNumber => "Model Number",
        NameplateField.SerialNumber => "Serial Number",
        _ => "Manufacture Date"
    };
}

/// <summary>
/// Reads a unit's nameplate (B3.32, b2 #18) from text: the manufacturer, model, model number, serial number and date of manufacture,
/// by the labels nameplates use ("Mfr.", "Type", "S/N", "REF", "Date of Mfr.", the IEC 60417 factory symbol read as "Manufactured").
/// Rules first; the text comes from a PDF (a scanned label sheet or a service document). A photo has no text Olympus can read itself, so
/// the Claude assistant reads it when the practice has a key (<see cref="Services.NameplateAssistant"/>). Pure; nothing is stored here.
/// </summary>
public static partial class NameplateReader
{
    public const string RulesSource = "Rules";

    // "Serial No.: 12345", "S/N 12345", "SN: AB-123"
    [GeneratedRegex(@"\b(?:serial\s*(?:no\.?|number|#)?|s\s*/\s*n|sn)(?![A-Za-z])\s*[:#.]?\s*(?<v>[A-Z0-9][A-Z0-9\-/.]{2,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Serial();

    // "Model: Optima XR240", "Type: DRX-Evolution", "Model No. 5184000"
    [GeneratedRegex(@"\b(?<label>model\s*(?:no\.?|number|#)|ref\.?|cat(?:alog)?\.?\s*no\.?|part\s*(?:no\.?|number)|model|type)(?![A-Za-z])\s*[:#.]?\s*(?<v>[^\n:;]{2,40})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModelLine();

    // "Manufacturer: GE Healthcare", "Mfr: Siemens", "Manufactured by Hologic, Inc."
    [GeneratedRegex(@"\b(?:manufacturer|mfr\.?|mfd\.?\s*by|manufactured\s+by|made\s+by)(?![A-Za-z])\s*[:#.]?\s*(?<v>[^\n:;,]{2,40})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MakerLine();

    // "Date of manufacture: 2019-05", "Mfg. date 05/2019", "Manufactured: May 2019", "DOM 2019-05-14"
    [GeneratedRegex(@"\b(?:date\s+of\s+(?:manufacture|mfr\.?|mfg\.?)|(?:mfg|mfr|mfd|manufacture|manufacturing|production)\.?\s*date|manufactured(?!\s+by)|dom|built)(?![A-Za-z])\s*[:#.]?\s*(?<v>[^\n;]{4,20})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateLine();

    /// <summary>The values found in <paramref name="text"/>, one per field (the first one found).</summary>
    /// <param name="culture">Decides whether 05/06/2019 is May or June (null: the current culture).</param>
    public static IReadOnlyList<NameplateFinding> Read(string? text, CultureInfo? culture = null)
    {
        var found = new List<NameplateFinding>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (DateLine().Match(line) is { Success: true } d && DateOf(d.Groups["v"].Value, culture) is ({ } day, var note))
                Add(found, NameplateField.ManufactureDate, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), line, note);
            else if (MakerLine().Match(line) is { Success: true } m)
                Add(found, NameplateField.Make, Clean(Regex.Split(m.Groups["v"].Value, @"\s{2,}|\t")[0]), line);
            if (Serial().Match(line) is { Success: true } s)
                Add(found, NameplateField.SerialNumber, s.Groups["v"].Value.TrimEnd('.', '/', '-'), line);
            foreach (Match model in ModelLine().Matches(line))
            {
                var label = model.Groups["label"].Value.ToLowerInvariant();
                var field = label is "model" or "type" ? NameplateField.Model : NameplateField.ModelNumber;
                var value = Clean(Regex.Replace(Regex.Split(model.Groups["v"].Value, @"\s{2,}|\t")[0], @"\s+(?:s\s*/\s*n|sn|serial(?:\s*no\.?)?)\s*$", string.Empty,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                if (value.Length >= 2) Add(found, field, value, line);
            }
        }

        return found;
    }

    private static void Add(List<NameplateFinding> found, NameplateField field, string value, string line, string? note = null)
    {
        if (value.Length == 0 || found.Any(f => f.Field == field)) return;
        found.Add(new NameplateFinding(field, value, line.Length > 90 ? line[..89] + "…" : line, Note: note));
    }

    /// <summary>
    /// The lines of <paramref name="text"/> that a label is on, with <paramref name="window"/> lines around each, at most
    /// <paramref name="maxChars"/> characters: what the Claude assistant is sent of a nameplate's text, not the whole document.
    /// </summary>
    public static string RelevantLines(string? text, int window = 1, int maxChars = 2_000)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        var keep = new SortedSet<int>();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (!(Serial().IsMatch(l) || ModelLine().IsMatch(l) || MakerLine().IsMatch(l) || DateLine().IsMatch(l) ||
                  l.Contains("made in", StringComparison.OrdinalIgnoreCase))) continue;
            for (var k = Math.Max(0, i - window); k <= Math.Min(lines.Count - 1, i + window); k++) keep.Add(k);
        }

        var result = string.Join("\n", keep.Select(k => lines[k]).Where(l => l.Length > 0));
        return result.Length > maxChars ? result[..maxChars] : result;
    }

    /// <summary>The value without trailing punctuation and runs of spaces.</summary>
    private static string Clean(string value) => Regex.Replace(value, @"\s+", " ").Trim().TrimEnd('.', ',', '-', '/').Trim();

    private static readonly string[] MonthFormats =
        ["yyyy-MM", "yyyy/MM", "MM/yyyy", "MM-yyyy", "M/yyyy", "MM.yyyy", "MMM yyyy", "MMMM yyyy", "MMM. yyyy", "yyyy.MM", "yyyy"];

    /// <summary>The date in <paramref name="text"/> (a month alone reads as its first day); null when it is not a date from 1950 to next year.</summary>
    public static DateTime? Date(string text, CultureInfo? culture = null) => DateOf(text, culture).Day;

    /// <summary>
    /// The date in <paramref name="text"/> and, for a day and month that could be either way round (05/06/2019), a note saying how it
    /// was read: in the order of <paramref name="culture"/> (day first in most of the world, month first in the US).
    /// </summary>
    public static (DateTime? Day, string? Note) DateOf(string text, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var t = text.Trim().TrimEnd('.', ',');
        DateTime? day = null;
        string? note = null;
        if (Regex.Match(t, @"\b\d{4}-\d{1,2}-\d{1,2}\b") is { Success: true } iso &&
            DateTime.TryParseExact(iso.Value, ["yyyy-MM-dd", "yyyy-M-d"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var isoDay))
            day = isoDay;
        else if (Regex.Match(t, @"\b(?<a>\d{1,2})[/.\-](?<b>\d{1,2})[/.\-](?<y>\d{4})\b") is { Success: true } full)
        {
            var (a, b, y) = (int.Parse(full.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(full.Groups["b"].Value, CultureInfo.InvariantCulture),
                int.Parse(full.Groups["y"].Value, CultureInfo.InvariantCulture));
            var monthFirst = culture.DateTimeFormat.ShortDatePattern.TrimStart().StartsWith('M');
            var (month, d) = a > 12 ? (b, a) : b > 12 ? (a, b) : monthFirst ? (a, b) : (b, a);
            if (y is >= 1 and <= 9999 && month is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, month)) day = new DateTime(y, month, d);
            if (day is { } read && a <= 12 && b <= 12 && a != b)
                note = $"Read as {read.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} ({(monthFirst ? "month" : "day")} first). Check it on the nameplate.";
        }
        else if (Regex.Match(t, @"\d{4}[-/.]\d{1,2}|\d{1,2}[-/.]\d{4}|[A-Za-z]{3,9}\.?\s+\d{4}|\b\d{4}\b") is { Success: true } month &&
                 DateTime.TryParseExact(month.Value, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthDay))
            day = monthDay;

        return day is { } found && found.Year >= 1950 && found.Year <= DateTime.Today.Year + 1 ? (found.Date, note) : (null, null);
    }
}
