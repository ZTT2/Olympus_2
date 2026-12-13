using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Shielding;

/// <summary>
/// The audit rows for a saved verification beyond the core list in <see cref="Save"/>: every changed header value
/// and every changed point, void, inspection item and barrier value, recorded under the verification (finding
/// A04-17). Child rows are stored by delete and re-insert, so they are matched by their key, never by row ID.
/// </summary>
public static partial class ShieldingVerificationManager
{
    /// <summary>Start of the read-time key of a point stored before point keys existed (its <c>PointKey</c> is NULL).</summary>
    internal const string LegacyPointKeyPrefix = "legacy-";

    /// <summary>
    /// The key of an old point without a stored key: "legacy-&lt;row id&gt;". It is the same on every read, so an
    /// amendment can match the point; the amendment's save then stores it. Nothing is written on read.
    /// </summary>
    internal static string LegacyPointKey(long rowId) => LegacyPointKeyPrefix + rowId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The header changes and the child changes, in that order.</summary>
    internal static IEnumerable<(string Field, string? Before, string? After)> AuditChanges(ShieldingVerification before, ShieldingVerification after) =>
        HeaderChanges(before, after).Concat(ChildChanges(before, after));

    /// <summary>
    /// The header columns that the UPDATE statement writes and that the core field list in <see cref="Save"/> does not
    /// cover. Ids, the version, the signature and the created and modified dates are left out (they have their own rows
    /// or are not values a user enters).
    /// </summary>
    internal static IEnumerable<(string Field, string? Before, string? After)> HeaderChanges(ShieldingVerification b, ShieldingVerification a)
    {
        yield return ("ResultReason", b.ResultReason, a.ResultReason);
        yield return ("SourceName", b.SourceName, a.SourceName);
        yield return ("SourceActivityUnit", b.SourceActivityUnit, a.SourceActivityUnit);
        yield return ("SourceReferenceDate", AuditDate(b.SourceReferenceDate), AuditDate(a.SourceReferenceDate));
        yield return ("SourceCalibrationDue", AuditDate(b.SourceCalibrationDue), AuditDate(a.SourceCalibrationDue));
        yield return ("MeterSerialNumber", b.MeterSerialNumber, a.MeterSerialNumber);
        yield return ("MeterCalibrationDue", AuditDate(b.MeterCalibrationDue), AuditDate(a.MeterCalibrationDue));
        yield return ("MeterMaxReading", AuditText(b.MeterMaxReading), AuditText(a.MeterMaxReading));
        yield return ("DetectionMode", b.DetectionMode, a.DetectionMode);
        yield return ("ReferenceTolerancePercent", AuditText(b.ReferenceTolerancePercent), AuditText(a.ReferenceTolerancePercent));
        yield return ("PassFraction", AuditText(b.PassFraction), AuditText(a.PassFraction));
        yield return ("XrayMas", AuditText(b.XrayMas), AuditText(a.XrayMas));
        yield return ("XrayFiltration", b.XrayFiltration, a.XrayFiltration);
    }

    /// <summary>
    /// One entry per changed child value, named "Point &lt;key&gt; · &lt;field&gt;", "Void &lt;key&gt; · &lt;field&gt;",
    /// "Item &lt;barrier&gt;/&lt;code&gt; · &lt;field&gt;" or "Barrier &lt;key&gt; · &lt;field&gt;", plus one entry per
    /// child present on one side only, named without the field. Photos are files and keep only their count row.
    /// </summary>
    internal static IEnumerable<(string Field, string? Before, string? After)> ChildChanges(ShieldingVerification before, ShieldingVerification after) =>
        Keyed("Point", before.Points, after.Points, PointAuditKey, p => p.Label, PointValues)
            .Concat(Keyed("Void", before.Voids, after.Voids, x => x.VoidKey, x => x.Label, VoidValues))
            .Concat(Keyed("Item", before.InspectionItems, after.InspectionItems, i => $"{i.BarrierKey}/{i.ItemCode}", i => i.ItemName, ItemValues))
            .Concat(Keyed("Barrier", before.Barriers, after.Barriers, b => b.BarrierKey, b => b.Label, BarrierValues));

    /// <summary>The point's key; a point saved without one is read back as its legacy key.</summary>
    private static string PointAuditKey(ShieldingVerificationPoint p) =>
        string.IsNullOrEmpty(p.PointKey) && p.Id is { } id ? LegacyPointKey(id) : p.PointKey;

    /// <summary>
    /// Matches the children of both sides by key. A key that repeats on one side gets "#&lt;n&gt;" added (n from 2),
    /// so every key is unique.
    /// </summary>
    private static IEnumerable<(string Field, string? Before, string? After)> Keyed<T>(string kind, IEnumerable<T> before, IEnumerable<T> after,
        Func<T, string> key, Func<T, string?> name, Func<T, T, IEnumerable<(string Field, string? Before, string? After)>> values)
    {
        var old = UniqueKeys(before, key);
        var now = UniqueKeys(after, key);
        var nowByKey = now.ToDictionary(k => k.Key, k => k.Item, StringComparer.Ordinal);
        var oldKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (k, b) in old)
        {
            oldKeys.Add(k);
            if (!nowByKey.TryGetValue(k, out var a))
            {
                yield return ($"{kind} {k}", name(b), ShieldingManager.AuditRemoved);
                continue;
            }

            foreach (var (field, was, isNow) in values(b, a))
                yield return ($"{kind} {k} · {field}", was, isNow);
        }

        foreach (var (k, _) in now)
            if (!oldKeys.Contains(k))
                yield return ($"{kind} {k}", null, ShieldingManager.AuditAdded);
    }

    private static List<(string Key, T Item)> UniqueKeys<T>(IEnumerable<T> items, Func<T, string> key)
    {
        var keyed = new List<(string, T)>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var k = key(item);
            var unique = k;
            for (var n = 2; !used.Add(unique); n++) unique = $"{k}#{n.ToString(CultureInfo.InvariantCulture)}";
            keyed.Add((unique, item));
        }

        return keyed;
    }

    /// <summary>Every stored point column except the row ids, PointKey (the key) and SortOrder (ordering only).</summary>
    private static IEnumerable<(string Field, string? Before, string? After)> PointValues(ShieldingVerificationPoint b, ShieldingVerificationPoint a)
    {
        yield return ("BarrierKey", b.BarrierKey, a.BarrierKey);
        yield return ("Label", b.Label, a.Label);
        yield return ("X", AuditText(b.X), AuditText(a.X));
        yield return ("Y", AuditText(b.Y), AuditText(a.Y));
        yield return ("SourceDistance", AuditText(b.SourceDistance), AuditText(a.SourceDistance));
        yield return ("DetectorDistance", AuditText(b.DetectorDistance), AuditText(a.DetectorDistance));
        yield return ("OpenDistance", AuditText(b.OpenDistance), AuditText(a.OpenDistance));
        yield return ("OpenReading", AuditText(b.OpenReading), AuditText(a.OpenReading));
        yield return ("ShieldedReading", AuditText(b.ShieldedReading), AuditText(a.ShieldedReading));
        yield return ("PointBackground", AuditText(b.PointBackground), AuditText(a.PointBackground));
        yield return ("CountTimeSeconds", AuditText(b.CountTimeSeconds), AuditText(a.CountTimeSeconds));
        yield return ("Notes", b.Notes, a.Notes);
        yield return ("Transmission", AuditText(b.Transmission), AuditText(a.Transmission));
        yield return ("InferredLeadEquivalent", AuditText(b.InferredLeadEquivalent), AuditText(a.InferredLeadEquivalent));
        yield return ("SpecifiedLeadEquivalent", AuditText(b.SpecifiedLeadEquivalent), AuditText(a.SpecifiedLeadEquivalent));
        yield return ("BelowDetection", AuditText(b.BelowDetection), AuditText(a.BelowDetection));
        yield return ("MeetsRequired", AuditText(b.MeetsRequired), AuditText(a.MeetsRequired));
        yield return ("Result", b.Result, a.Result);
        yield return ("ResultReason", b.ResultReason, a.ResultReason);
    }

    /// <summary>Every stored void column except the row ids, VoidKey (the key) and SortOrder (ordering only).</summary>
    private static IEnumerable<(string Field, string? Before, string? After)> VoidValues(ShieldingVoid b, ShieldingVoid a)
    {
        yield return ("BarrierKey", b.BarrierKey, a.BarrierKey);
        yield return ("Label", b.Label, a.Label);
        yield return ("X", AuditText(b.X), AuditText(a.X));
        yield return ("Y", AuditText(b.Y), AuditText(a.Y));
        yield return ("HeightAboveFloor", AuditText(b.HeightAboveFloor), AuditText(a.HeightAboveFloor));
        yield return ("Description", b.Description, a.Description);
        yield return ("Reading", AuditText(b.Reading), AuditText(a.Reading));
        yield return ("ApproximateSize", b.ApproximateSize, a.ApproximateSize);
        yield return ("Notes", b.Notes, a.Notes);
    }

    /// <summary>Every stored inspection item column except the row ids, BarrierKey and ItemCode (the key) and SortOrder.</summary>
    private static IEnumerable<(string Field, string? Before, string? After)> ItemValues(ShieldingInspectionItem b, ShieldingInspectionItem a)
    {
        yield return ("ItemName", b.ItemName, a.ItemName);
        yield return ("Result", b.Result, a.Result);
        yield return ("Notes", b.Notes, a.Notes);
    }

    /// <summary>Every stored verification-barrier column except the row ids and BarrierKey (the key).</summary>
    private static IEnumerable<(string Field, string? Before, string? After)> BarrierValues(ShieldingVerificationBarrier b, ShieldingVerificationBarrier a)
    {
        yield return ("BarrierName", b.BarrierName, a.BarrierName);
        yield return ("Material", b.Material, a.Material);
        yield return ("SpecifiedThickness", b.SpecifiedThickness, a.SpecifiedThickness);
        yield return ("RequiredLeadEquivalent", AuditText(b.RequiredLeadEquivalent), AuditText(a.RequiredLeadEquivalent));
        yield return ("Result", b.Result, a.Result);
        yield return ("ResultReason", b.ResultReason, a.ResultReason);
        yield return ("Notes", b.Notes, a.Notes);
        yield return ("ThicknessResult", b.ThicknessResult, a.ThicknessResult);
        yield return ("InspectionStage", b.InspectionStage, a.InspectionStage);
        yield return ("InspectionHeight", AuditText(b.InspectionHeight), AuditText(a.InspectionHeight));
        yield return ("InspectionFullHeight", AuditText(b.InspectionFullHeight), AuditText(a.InspectionFullHeight));
        yield return ("InspectionResult", b.InspectionResult, a.InspectionResult);
        yield return ("VoidTestResult", b.VoidTestResult, a.VoidTestResult);
        yield return ("VoidTestMethod", b.VoidTestMethod, a.VoidTestMethod);
        yield return ("VoidTestCoverage", b.VoidTestCoverage, a.VoidTestCoverage);
        yield return ("VoidBaseline", AuditText(b.VoidBaseline), AuditText(a.VoidBaseline));
        yield return ("VoidThresholdFactor", AuditText(b.VoidThresholdFactor), AuditText(a.VoidThresholdFactor));
        yield return ("VoidThreshold", AuditText(b.VoidThreshold), AuditText(a.VoidThreshold));
        yield return ("ScanLane", b.ScanLane, a.ScanLane);
    }

    /// <summary>The date format of the "Date" row in <see cref="Save"/>.</summary>
    private static string? AuditDate(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? AuditText(double? value) => value?.ToString("R", CultureInfo.InvariantCulture);

    private static string? AuditText(bool? value) => value?.ToString(CultureInfo.InvariantCulture);
}
