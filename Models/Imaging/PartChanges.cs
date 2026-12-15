using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Imaging;

/// <summary>What one saved image series says of its device (Q13), with the fields the physicist has already looked at.</summary>
public sealed record SeriesParts(int SeriesId, DateTime On, DateTime SavedAt, string? DeviceSerial, string? StationName,
    string? SoftwareVersion, string? DetectorSerial, string? TubeSerial, string? Checked)
{
    public string? Value(string field) => field switch
    {
        PartChanges.Software => SoftwareVersion.NullIfBlank(),
        PartChanges.Detector => DetectorSerial.NullIfBlank(),
        _ => TubeSerial.NullIfBlank()
    };

    public bool IsChecked(string field) => (Checked ?? "").Split(',').Contains(field);
}

/// <summary>One difference between the newest images and the unit's own field.</summary>
/// <param name="Before">The unit's value, else the value of older images; null when neither says one.</param>
public sealed record PartChange(string Field, string? Before, string Seen, DateTime SeenOn, int SeriesId)
{
    /// <summary>An older value is known, so this is a change (a post-service test may be due), not only a field to fill in.</summary>
    public bool IsChange => Before is not null;

    public string Label => Field switch
    {
        PartChanges.Software => "Software version",
        PartChanges.Detector => "Detector serial",
        _ => "X-ray tube serial"
    };

    /// <summary>"Software version: VA50A before, VA60A on the images of 2026-12-10".</summary>
    public string Text => Before is null
        ? $"{Label}: {Seen} on the images of {SeenOn.ToIsoDay()}. The unit has none recorded."
        : $"{Label}: {Before} before, {Seen} on the images of {SeenOn.ToIsoDay()}.";
}

/// <summary>
/// Spots a new software version, detector or X-ray tube on a unit from its saved image series (Q13). Only the newest series that names
/// the part counts. Quiet when the physicist typed the field after that series was saved, said it is not a change, or the series
/// comes from another device. Pure: no database.
/// </summary>
public static class PartChanges
{
    public const string Software = "SoftwareVersion", Detector = "DetectorSerial", Tube = "TubeSerial";

    public static readonly IReadOnlyList<string> Fields = new[] { Software, Detector, Tube };

    /// <param name="typedAt">When the unit's field was last changed by hand or by Update Unit; null when never.</param>
    public static IReadOnlyList<PartChange> Find(Units unit, IEnumerable<SeriesParts> series, Func<string, DateTime?> typedAt)
    {
        var own = series.Where(s => SeriesUnitCheck.Warning(s.DeviceSerial, s.StationName, null, null, unit) is null)
            .OrderByDescending(s => s.On).ThenByDescending(s => s.SeriesId).ToList();
        var found = new List<PartChange>();
        foreach (var field in Fields)
        {
            if (own.FirstOrDefault(s => s.Value(field) is not null) is not { } newest || newest.IsChecked(field)) continue;
            var seen = newest.Value(field)!;
            var current = ValueOf(unit, field);
            if (Same(field, current, seen) || typedAt(field) is { } typed && typed > newest.SavedAt) continue;
            var older = own.Select(s => s.Value(field)).FirstOrDefault(v => v is not null && !Same(field, v, seen));
            found.Add(new PartChange(field, current ?? older, seen, newest.On, newest.SeriesId));
        }

        return found;
    }

    public static string? ValueOf(Units unit, string field) => field switch
    {
        Software => unit.SoftwareVersion.NullIfBlank(),
        Detector => unit.DetectorSerial.NullIfBlank(),
        _ => unit.TubeSerial.NullIfBlank()
    };

    public static void SetValue(Units unit, string field, string value)
    {
        if (field == Software) unit.SoftwareVersion = value;
        else if (field == Detector) unit.DetectorSerial = value;
        else unit.TubeSerial = value;
    }

    /// <summary>
    /// The same value written differently. A serial number compares by its letters and digits. A software version is the same when every
    /// word with a number in the shorter text is in the other: "VA50A" typed, "syngo CT VA50A" in the images.
    /// </summary>
    internal static bool Same(string field, string? a, string? b)
    {
        if (a is null || b is null) return false;
        if (string.Equals(SeriesUnitCheck.Key(a), SeriesUnitCheck.Key(b), StringComparison.Ordinal)) return true;
        if (field != Software) return false;
        var (wordsA, wordsB) = (NumberWords(a), NumberWords(b));
        if (wordsA.Count == 0 || wordsB.Count == 0) return false;
        return wordsA.IsSubsetOf(wordsB) || wordsB.IsSubsetOf(wordsA);
    }

    private static HashSet<string> NumberWords(string text) => text.Split(new[] { ' ', ';', ',', '\\', '/', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
        .Where(w => w.Any(char.IsDigit)).Select(w => w.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
}
