using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// The wrong-unit check before an image series is saved to a unit: compares the series' Device Serial Number (0018,1000) and
/// Station Name (0008,1010), and as a weaker hint its Manufacturer, with the unit's serial number, room and make. Units store
/// no station name, so the station only counts as a match when it equals the unit's serial number or room (as the save
/// dialog's unit guess does). Silent when either side has no value to compare. Pure: no database, no DICOM reading.
/// </summary>
public static class SeriesUnitCheck
{
    /// <summary>Makers that sold the same scanners under another name; compared as one.</summary>
    private static readonly Dictionary<string, string> MakerAliases = new(StringComparer.Ordinal)
    {
        ["GENERAL"] = "GE", ["GEMS"] = "GE", ["GEHC"] = "GE",
        ["TOSHIBA"] = "CANON",
        ["LORAD"] = "HOLOGIC",
        ["PICKER"] = "PHILIPS", ["MARCONI"] = "PHILIPS",
    };

    /// <summary>
    /// The question to ask before saving, or null when the series may be from this unit (or there is nothing to compare).
    /// </summary>
    public static string? Warning(string? deviceSerial, string? stationName, string? manufacturer, string? model, Units unit)
    {
        var unitSerial = Key(unit.SerialNumber);
        var serial = Key(deviceSerial);
        var station = Key(stationName);
        var stationMatches = station is not null && (SameId(station, unitSerial) || SameId(station, Key(unit.Room)));

        if (unitSerial is not null && serial is not null)
        {
            if (SameId(serial, unitSerial) || stationMatches) return null;
            var from = string.IsNullOrWhiteSpace(stationName) ? $"serial {deviceSerial!.Trim()}" : $"serial {deviceSerial!.Trim()} / station {stationName.Trim()}";
            return $"This series is from {from}, but {UnitName(unit)} is serial {unit.SerialNumber!.Trim()}. Save anyway?";
        }

        if (stationMatches) return null;
        if (MakersDiffer(manufacturer, unit.Make))
        {
            var device = Join(manufacturer, model);
            return $"This series is from a {device}, but the unit is a {Join(unit.Make, unit.Model)}. Save anyway?";
        }
        return null;
    }

    /// <summary>
    /// The unit a series most likely comes from (the save dialog's unit guess, *Import DICOM*): the unit whose serial number is the
    /// series' Device Serial Number, then one whose serial number or room is its Station Name; an exact match (letters and digits)
    /// before one that holds the other (<see cref="SameId"/>). Null when nothing matches.
    /// </summary>
    public static Units? BestMatch(string? deviceSerial, string? stationName, IEnumerable<Units> units)
    {
        var list = units as IReadOnlyList<Units> ?? units.ToList();
        var serial = Key(deviceSerial);
        var station = Key(stationName);
        if (serial is null && station is null) return null;
        bool Exact(string? a, string? b) => a is not null && a == Key(b);
        bool BySerial(Units u, Func<string?, string?, bool> same) => same(serial, u.SerialNumber);
        bool ByStation(Units u, Func<string?, string?, bool> same) => same(station, u.SerialNumber) || same(station, u.Room);
        bool Similar(string? a, string? b) => SameId(a, Key(b));
        return list.FirstOrDefault(u => BySerial(u, Exact))
               ?? list.FirstOrDefault(u => ByStation(u, Exact))
               ?? list.FirstOrDefault(u => BySerial(u, Similar))
               ?? list.FirstOrDefault(u => ByStation(u, Similar));
    }

    /// <summary>"Make Model" of the unit, or "the unit" when neither is set.</summary>
    public static string UnitName(Units unit)
    {
        var name = Join(unit.Make, unit.Model);
        return string.IsNullOrEmpty(name) ? "the unit" : name;
    }

    /// <summary>Letters and digits only, upper case; null when nothing is left.</summary>
    internal static string? Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var b = new StringBuilder(text.Length);
        foreach (var c in text)
            if (char.IsLetterOrDigit(c)) b.Append(char.ToUpperInvariant(c));
        return b.Length == 0 ? null : b.ToString();
    }

    /// <summary>
    /// Equal, or one holds the other when the shorter has at least 4 characters ("SN 12345" and "12345", a station "CT12345"
    /// named after the serial).
    /// </summary>
    internal static bool SameId(string? a, string? b)
    {
        if (a is null || b is null) return false;
        if (a == b) return true;
        var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
        return shorter.Length >= 4 && longer.Contains(shorter, StringComparison.Ordinal);
    }

    /// <summary>True only when both makers are given and clearly differ (first word, aliases joined; neither holds the other).</summary>
    internal static bool MakersDiffer(string? seriesMaker, string? unitMaker)
    {
        var a = Key(seriesMaker);
        var b = Key(unitMaker);
        if (a is null || b is null) return false;
        if (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal)) return false;
        return FirstWord(seriesMaker!) != FirstWord(unitMaker!);
    }

    private static string FirstWord(string maker)
    {
        var word = Key(maker.Trim().Split(new[] { ' ', '-', '_', ',', '.' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()) ?? string.Empty;
        return MakerAliases.TryGetValue(word, out var alias) ? alias : word;
    }

    private static string Join(string? a, string? b) =>
        string.Join(" ", new[] { a, b }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
}
