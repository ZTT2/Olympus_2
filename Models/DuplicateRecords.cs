using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>A site or unit that can be merged with another one (Q72): how it reads in a list and, for a likely duplicate, why.</summary>
public sealed record MergeCandidate(int Id, string Name, string Detail, string? Reason)
{
    public string Caption => Reason is null ? Detail : Detail.Length == 0 ? Reason : $"{Reason} · {Detail}";
    public override string ToString() => Name;
}

/// <summary>The other records of the same kind for the merge dialog: likely duplicates first, with the reason, then the rest by name.</summary>
public static class DuplicateRecords
{
    public static IReadOnlyList<MergeCandidate> Sites(Sites site, IEnumerable<Sites> all)
    {
        var others = all.Where(s => s.SiteID is not null && s.SiteID != site.SiteID && !s.IsArchived).ToList();
        var alike = SiteDuplicates.Find(site.Name, site.AddressLine1, site.ZIP, others, site.SiteID).ToDictionary(m => m.Site.SiteID!.Value, m => m.Reason);
        return Sorted(others.Select(s => new MergeCandidate(s.SiteID!.Value, s.Name ?? "Site", Place(s), alike.GetValueOrDefault(s.SiteID.Value))));
    }

    /// <summary>Units of the same modality only; the units of the same site come before the rest.</summary>
    public static IReadOnlyList<MergeCandidate> Units(Units unit, IEnumerable<Units> all, IReadOnlyDictionary<int, string> siteNames) =>
        Sorted(all.Where(u => u.id is not null && u.id != unit.id && string.Equals(u.Modality?.Trim(), unit.Modality?.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(u => new MergeCandidate(u.id!.Value, Models.Units.LabelWithSerial(u),
                string.Join(" · ", new[] { u.SiteID is { } s ? siteNames.GetValueOrDefault(s) : null, string.IsNullOrWhiteSpace(u.Room) ? null : "Room " + u.Room }.Where(t => !string.IsNullOrWhiteSpace(t))),
                Reason(unit, u))));

    /// <summary>Why two units look like one: a serial number that differs only in spaces, dashes or leading zeros, or the same place and model.</summary>
    internal static string? Reason(Units a, Units b)
    {
        if (Serial(a.SerialNumber) is { Length: > 1 } serial && serial == Serial(b.SerialNumber)) return "Same serial number";
        var sameModel = Words(a.Make) == Words(b.Make) && Words(a.Model) == Words(b.Model) && Words(a.Model).Length > 0;
        if (a.SiteID != b.SiteID || !sameModel) return null;
        return Words(a.Room).Length > 0 && Words(a.Room) == Words(b.Room) ? "Same room and model" : Words(a.Room).Length == 0 || Words(b.Room).Length == 0 ? "Same site and model" : null;
    }

    /// <summary>Letters and digits only, each run of digits without its leading zeros: "CT-01" and "ct 1" are one serial number.</summary>
    internal static string Serial(string? text) =>
        System.Text.RegularExpressions.Regex.Replace(new string((text ?? "").ToUpperInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()), @"(?<!\d)0+(?=\d)", "").Replace(" ", "", StringComparison.Ordinal);

    private static string Words(string? text) => SiteDuplicates.Normalise(text);

    private static string Place(Sites site) => string.Join(", ", new[] { site.AddressLine1, site.City, site.State }.Where(t => !string.IsNullOrWhiteSpace(t)));

    private static List<MergeCandidate> Sorted(IEnumerable<MergeCandidate> candidates) =>
        candidates.OrderBy(c => c.Reason is null).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
}
