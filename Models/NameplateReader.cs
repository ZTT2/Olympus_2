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
public sealed record NameplateFinding(NameplateField Field, string Value, string Snippet, string Source = NameplateReader.RulesSource)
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
    public static IReadOnlyList<NameplateFinding> Read(string? text)
    {
        var found = new List<NameplateFinding>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (DateLine().Match(line) is { Success: true } d && Date(d.Groups["v"].Value) is { } day)
                Add(found, NameplateField.ManufactureDate, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), line);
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

    private static void Add(List<NameplateFinding> found, NameplateField field, string value, string line)
    {
        if (value.Length == 0 || found.Any(f => f.Field == field)) return;
        found.Add(new NameplateFinding(field, value, line.Length > 90 ? line[..89] + "…" : line));
    }

    /// <summary>The value without trailing punctuation and runs of spaces.</summary>
    private static string Clean(string value) => Regex.Replace(value, @"\s+", " ").Trim().TrimEnd('.', ',', '-', '/').Trim();

    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "yyyy-MM", "yyyy/MM", "MM/yyyy", "MM-yyyy", "M/yyyy", "MM.yyyy", "MMM yyyy", "MMMM yyyy", "MMM. yyyy", "yyyy.MM", "yyyy"];

    /// <summary>The date in <paramref name="text"/> (a month alone reads as its first day); null when it is not a date from 1950 to next year.</summary>
    public static DateTime? Date(string text)
    {
        var t = text.Trim().TrimEnd('.', ',');
        var match = Regex.Match(t, @"\d{4}-\d{2}-\d{2}|\d{4}[-/.]\d{1,2}|\d{1,2}[-/.]\d{4}|[A-Za-z]{3,9}\.?\s+\d{4}|\b\d{4}\b");
        if (!match.Success) return null;
        if (!DateTime.TryParseExact(match.Value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        return day.Year >= 1950 && day.Year <= DateTime.Today.Year + 1 ? day.Date : null;
    }
}
