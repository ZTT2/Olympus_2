using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Imaging;

/// <summary>How an image of a series meets an earlier record (B4.13).</summary>
public enum RecycleKind
{
    /// <summary>The pixel data is byte for byte the same as an image saved before.</summary>
    SamePixels,

    /// <summary>The SOP Instance UID is the same as an image saved before (the pixels may differ).</summary>
    SameSopUid,

    /// <summary>The series was acquired before the date of the test it is saved against.</summary>
    OlderThanTest,
}

/// <summary>One thing the recycled image guard found about a series: what, where, and the record to look at.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="Text">A sentence for the physicist.</param>
/// <param name="OtherSeriesId">The earlier image series (the link); null for <see cref="RecycleKind.OlderThanTest"/>.</param>
/// <param name="OtherUnitId">The unit of the earlier series; null for <see cref="RecycleKind.OlderThanTest"/>.</param>
/// <param name="Images">How many images of this series matched.</param>
public sealed record RecycleFinding(RecycleKind Kind, string Text, int? OtherSeriesId = null, int? OtherUnitId = null, int Images = 0);

/// <summary>
/// The recycled image guard (B4.13): before a series is saved against a test, and again before the test is signed, finds images
/// that were saved before (the same pixel data or the same SOP Instance UID, <see cref="ImageFingerprint"/>) in an earlier test,
/// another unit or another site, and a series acquired before the date of its test. A warning only: the physicist saves or signs
/// anyway after writing a note (<see cref="ImageSeriesManager.AcknowledgeRecycled"/>). Exact matches only; series saved before the
/// guard existed carry no fingerprint and are not found. Artifact records are not checked as subjects (they are evidence of a
/// fault, often from clinical scans), but are found as the earlier record. Staff only.
/// </summary>
public static class RecycledImageGuard
{
    /// <summary>
    /// What the series about to be saved matches. <paramref name="prints"/> are its files' fingerprints; <paramref name="acquired"/> its
    /// study date and <paramref name="testDate"/> the date of the test it goes to (both null when unknown). Reads the database.
    /// </summary>
    public static IReadOnlyList<RecycleFinding> Check(IReadOnlyList<ImageFingerprint> prints, int unitId, int? sessionId,
        DateTime? acquired, DateTime? testDate)
    {
        var findings = new List<RecycleFinding>();
        if (AcquiredBeforeTest(acquired, testDate) is { } older) findings.Add(older);
        findings.AddRange(Matches(prints, unitId, sessionId, excludeSeriesId: null, onlyBeforeSeriesId: null));
        return findings;
    }

    /// <summary>
    /// What a saved series matches (the check before signing, and the series' details): its own stored fingerprints against the
    /// series saved before it. Empty when it is an artifact record or the note was already written.
    /// </summary>
    public static IReadOnlyList<RecycleFinding> CheckStored(int seriesId, bool includeAcknowledged = false)
    {
        using var c = Db.Open();
        if (!Db.HasColumn(c, "ImageSeriesFiles", "PixelSha256")) return Array.Empty<RecycleFinding>();
        var head = Db.QueryFirst(c, """
                                    SELECT s.UnitID, s.TestSessionID, s.AcquisitionDate, s.Kind, s.RecycleNote, t.TestDate
                                    FROM ImageSeries s LEFT JOIN TestSessions t ON t.ID = s.TestSessionID WHERE s.ID = $id
                                    """, r => (Unit: r.GetInt32(0), Session: r.Int(1), Acquired: r.Date(2), Kind: r.Str(3), Note: r.Str(4), TestDate: r.Date(5)),
            ("$id", seriesId));
        if (head.Kind is null or SeriesKinds.Artifact) return Array.Empty<RecycleFinding>();
        if (!includeAcknowledged && !string.IsNullOrWhiteSpace(head.Note)) return Array.Empty<RecycleFinding>();
        var prints = Db.Query(c, "SELECT PixelSha256, SopUidHash FROM ImageSeriesFiles WHERE ImageSeriesID = $id ORDER BY FileIndex",
            r => new ImageFingerprint(r.Str(0), r.Str(1)), ("$id", seriesId));
        var findings = new List<RecycleFinding>();
        if (AcquiredBeforeTest(head.Acquired, head.TestDate) is { } older) findings.Add(older);
        findings.AddRange(Matches(c, prints, head.Unit, head.Session, seriesId, seriesId));
        return findings;
    }

    /// <summary>"Acquired 2026-01-02, before the test date 2026-03-01." when the series is older than its test; otherwise null.</summary>
    public static RecycleFinding? AcquiredBeforeTest(DateTime? acquired, DateTime? testDate) =>
        acquired is { } a && testDate is { } t && a.Date < t.Date
            ? new RecycleFinding(RecycleKind.OlderThanTest,
                $"Acquired {a.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, before the test date {t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.")
            : null;

    private static IReadOnlyList<RecycleFinding> Matches(IReadOnlyList<ImageFingerprint> prints, int unitId, int? sessionId,
        int? excludeSeriesId, int? onlyBeforeSeriesId)
    {
        if (prints.All(p => p.IsEmpty)) return Array.Empty<RecycleFinding>();
        using var c = Db.Open();
        if (!Db.HasColumn(c, "ImageSeriesFiles", "PixelSha256")) return Array.Empty<RecycleFinding>();
        return Matches(c, prints, unitId, sessionId, excludeSeriesId, onlyBeforeSeriesId);
    }

    private sealed record Hit(int SeriesId, int PixelImages, int SopImages);

    private static IReadOnlyList<RecycleFinding> Matches(SqliteConnection c, IReadOnlyList<ImageFingerprint> prints, int unitId, int? sessionId,
        int? excludeSeriesId, int? onlyBeforeSeriesId)
    {
        var pixels = prints.Select(p => p.PixelSha256).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var sops = prints.Select(p => p.SopUidHash).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        if (pixels.Count == 0 && sops.Count == 0) return Array.Empty<RecycleFinding>();

        // The hashes are lower-case hex written by this program (never user text), so they are safe to inline in the IN lists.
        string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + new string(v.Where(Uri.IsHexDigit).ToArray()) + "'"));
        var where = new List<string>();
        if (pixels.Count > 0) where.Add($"f.PixelSha256 IN ({In(pixels)})");
        if (sops.Count > 0) where.Add($"f.SopUidHash IN ({In(sops)})");
        var rows = Db.Query(c, $"SELECT f.ImageSeriesID, f.PixelSha256, f.SopUidHash FROM ImageSeriesFiles f WHERE {string.Join(" OR ", where)}",
            r => (SeriesId: r.GetInt32(0), Pixel: r.Str(1), Sop: r.Str(2)));
        var pixelSet = pixels.ToHashSet(StringComparer.Ordinal);
        var sopSet = sops.ToHashSet(StringComparer.Ordinal);
        var hits = rows
            .Where(r => r.SeriesId != excludeSeriesId && (onlyBeforeSeriesId is not { } limit || r.SeriesId < limit))
            .GroupBy(r => r.SeriesId)
            .Select(g => new Hit(g.Key, g.Count(r => r.Pixel is not null && pixelSet.Contains(r.Pixel)),
                g.Count(r => r.Sop is not null && sopSet.Contains(r.Sop))))
            .Where(h => h.PixelImages > 0 || h.SopImages > 0)
            .OrderBy(h => h.SeriesId)
            .ToList();

        var findings = new List<RecycleFinding>();
        foreach (var hit in hits)
        {
            var other = Db.QueryFirst(c, """
                                         SELECT s.UnitID, CAST(u.SiteID AS INTEGER), s.TestSessionID, s.ScanSetting, s.AcquisitionDate, s.CreatedAt, t.TestDate,
                                                u.Modality, u.Make, u.Model, u.SerialNumber, st.SiteName
                                         FROM ImageSeries s LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites st ON st.ID = u.SiteID
                                              LEFT JOIN TestSessions t ON t.ID = s.TestSessionID
                                         WHERE s.ID = $id
                                         """, r => new Other(r.GetInt32(0), r.Int(1), r.Int(2), r.Str(3) ?? string.Empty, r.Date(4) ?? r.Date(5), r.Date(6),
                    r.Str(7), r.Str(8), r.Str(9), r.Str(10), r.Str(11)), ("$id", hit.SeriesId));
            if (other is null) continue;
            var mySite = Db.QueryFirst(c, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $id", r => r.Int(0), ("$id", unitId));
            findings.Add(Describe(hit.PixelImages, hit.SopImages, prints.Count, hit.SeriesId, other, unitId, mySite, sessionId));
        }
        return findings;
    }

    internal sealed record Other(int UnitId, int? SiteId, int? SessionId, string ScanSetting, DateTime? Date, DateTime? TestDate,
        string? Modality, string? Make, string? Model, string? Serial, string? SiteName);

    /// <summary>The sentence for one earlier series that shares images with the one being saved or signed. Pure.</summary>
    internal static RecycleFinding Describe(int pixelImages, int sopImages, int total, int otherSeriesId, Other other, int unitId, int? siteId, int? sessionId)
    {
        var kind = pixelImages > 0 ? RecycleKind.SamePixels : RecycleKind.SameSopUid;
        var images = Math.Max(pixelImages, sopImages);
        var what = pixelImages > 0 && sopImages > 0 ? "the same pixels and UID"
            : pixelImages > 0 ? "exactly the same pixels" : "the same SOP Instance UID";
        var unitName = string.Join(" ", new[] { other.Modality, other.Make, other.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(other.Serial)) unitName += $" ({other.Serial!.Trim()})";
        var date = other.TestDate ?? other.Date;
        var dateText = date is { } d ? $" of {d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" : string.Empty;
        var scan = string.IsNullOrWhiteSpace(other.ScanSetting) ? "a series" : other.ScanSetting;
        string where;
        if (other.UnitId == unitId)
            where = sessionId is not null && other.SessionId == sessionId ? $"{scan}, already saved to this same test"
                : other.SessionId is not null ? $"{scan}, saved to an earlier test{dateText} of this unit"
                : $"{scan}{dateText}, saved to this unit";
        else if (other.SiteId is { } os && siteId is { } ms && os == ms)
            where = $"{scan}{dateText}, saved to another unit at this site ({unitName.Trim()})";
        else
            where = $"{scan}{dateText}, saved to a unit at another site ({(string.IsNullOrWhiteSpace(other.SiteName) ? "unknown site" : other.SiteName)}, {unitName.Trim()})";
        var share = images >= total ? "All" : $"{images} of {total}";
        return new RecycleFinding(kind, $"{share} images have {what} as {where}.", otherSeriesId, other.UnitId, images);
    }
}
