using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// The levels a report is checked against (DOS.11): the practice's levels per exam type, and the sites' own levels that replace
/// them for one exam type at one site. Pure: built from <see cref="DoseNotificationLevels.GetAll"/> and
/// <see cref="DoseNotificationLevels.GetSiteLevels"/>.
/// </summary>
public sealed class DoseLevelTable
{
    public static readonly DoseLevelTable Empty = new(new Dictionary<string, IReadOnlyList<double>>(), new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>>());

    public DoseLevelTable(IReadOnlyDictionary<string, IReadOnlyList<double>> practice,
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>> sites)
    {
        Practice = practice;
        Sites = sites;
    }

    /// <summary>The practice's levels per exam type.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<double>> Practice { get; }

    /// <summary>The sites' own levels: site ID, then exam type.</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>> Sites { get; }

    /// <summary>The site has its own levels for the exam type.</summary>
    public bool HasSiteLevels(int? siteId, string examType) =>
        siteId is { } id && Sites.TryGetValue(id, out var own) && own.TryGetValue(examType, out var l) && l.Count > 0;

    /// <summary>The levels in force for the exam type at the site: the site's own when it has them, else the practice's (empty: none).</summary>
    public IReadOnlyList<double> For(int? siteId, string examType) =>
        siteId is { } id && Sites.TryGetValue(id, out var own) && own.TryGetValue(examType, out var l) && l.Count > 0 ? l
        : Practice.TryGetValue(examType, out var p) ? p : Array.Empty<double>();

    /// <summary>The report checked against the levels in force at its site; <paramref name="siteName"/> names the site on the pill's tooltip.</summary>
    public DoseLevelCheck Check(DoseReport report, string? siteName) =>
        DoseNotificationLevels.Check(report, For(report.SiteId, report.ExamType)) with
        {
            SiteLevelsOf = HasSiteLevels(report.SiteId, report.ExamType) ? siteName ?? "This site" : null
        };
}

public static partial class DoseNotificationLevels
{
    /// <summary>The audit entity of a site's own levels (entity ID "siteId:exam type"), field <see cref="AuditField"/>.</summary>
    public const string SiteAuditEntity = "DoseSiteNotificationLevel";

    /// <summary>Table <c>DoseSiteNotificationLevels</c>: one row per site and exam type whose levels replace the practice's (DOS.11).</summary>
    private static void CreateSiteTable(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseSiteNotificationLevels (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   ExamType  TEXT NOT NULL COLLATE NOCASE,
                                   Levels  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_DoseSiteNotificationLevels_Site ON DoseSiteNotificationLevels(SiteID, ExamType);
                               """);

    /// <summary>Every site's own levels (site ID, then exam type; lowest first). A pair stored twice (two computers) reads the newest row.</summary>
    public static Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>> GetSiteLevels()
    {
        var result = new Dictionary<int, Dictionary<string, IReadOnlyList<double>>>();
        foreach (var (site, type, text) in Db.Query("SELECT SiteID, ExamType, Levels FROM DoseSiteNotificationLevels ORDER BY ID",
                     r => (r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2))))
        {
            if (DoseReport.ExamTypes.FirstOrDefault(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase)) is not { } examType) continue;
            var levels = ParseStored(text);
            if (levels.Count == 0) continue;
            if (!result.TryGetValue(site, out var own)) result[site] = own = new Dictionary<string, IReadOnlyList<double>>(StringComparer.OrdinalIgnoreCase);
            own[examType] = levels;
        }
        return result.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, IReadOnlyList<double>>)p.Value);
    }

    /// <summary>The practice's levels and every site's own, read together.</summary>
    public static DoseLevelTable ReadTable() => new(GetAll(), GetSiteLevels());

    /// <summary>
    /// Sets a site's own levels for an exam type (an empty list removes them, so the practice's apply again). Administrators only,
    /// like the practice's levels; audited under <see cref="SiteAuditEntity"/> keyed "siteId:exam type".
    /// </summary>
    public static void SetForSite(int siteId, string examType, IReadOnlyList<double> levels)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator(AdminMessage);
        var type = DoseReport.ExamTypes.FirstOrDefault(t => string.Equals(t, examType, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException("Choose an exam type.", nameof(examType));
        if (siteId <= 0) throw new ArgumentException("Choose a site.", nameof(siteId));
        if (Problem(levels) is { } problem) throw new ArgumentException(problem, nameof(levels));
        var after = levels.Count == 0 ? string.Empty : Store(levels);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Levels FROM DoseSiteNotificationLevels WHERE SiteID = $s AND ExamType = $t ORDER BY ID DESC",
            r => r.Str(0), ("$s", siteId), ("$t", type)).FirstOrDefault() ?? string.Empty;
        Db.Execute(transaction, "DELETE FROM DoseSiteNotificationLevels WHERE SiteID = $s AND ExamType = $t", ("$s", siteId), ("$t", type));
        if (after.Length > 0)
            Db.Execute(transaction, "INSERT INTO DoseSiteNotificationLevels (SiteID, ExamType, Levels) VALUES ($s, $t, $l)",
                ("$s", siteId), ("$t", type), ("$l", after));
        AuditTrail.RecordChanges(transaction, SiteAuditEntity, $"{siteId.ToString(CultureInfo.InvariantCulture)}:{type}",
            new (string, string?, string?)[] { (AuditField, before.NullIfBlank(), after.NullIfBlank()) });
        transaction.Commit();
    }

    /// <summary>A deleted site's own levels go with it (inside the site's delete transaction).</summary>
    internal static void DeleteForSite(SqliteTransaction transaction, int siteId) =>
        Db.Execute(transaction, "DELETE FROM DoseSiteNotificationLevels WHERE SiteID = $s", ("$s", siteId));
}
