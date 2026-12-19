using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

/// <summary>A unit's patient dose page as stored (B3.09): its code, what it shows, and whether it is published.</summary>
public sealed record DoseExplainer(int Id, int UnitId, string Code, DoseExplainerContent? Content, string? PublishedBy, DateTime? PublishedDate, DateTime? RevokedDate)
{
    public bool IsPublished => RevokedDate is null;
}

/// <summary>
/// Patient dose pages (B3.09): per unit, a plain-language page of typical effective doses for common exams with a comparison to natural
/// background radiation, served read-only by the sync service at <c>/dose/{code}</c> and linked from a QR poster. CT doses come from the unit's own
/// dose monitoring (median DLP of at least <see cref="MinStudies"/> studies × the region's k-factor) where there are enough, else from built-in
/// typical adult values; staff can change every line before publishing. Table <c>DoseExplainers</c>, synced, staff only.
/// </summary>
public static class DoseExplainers
{
    private const string Entity = "DoseExplainer";

    /// <summary>Natural background radiation, mSv a year (a typical world-wide value).</summary>
    public const double BackgroundMsvPerYear = 3.0;

    /// <summary>Studies of one CT region a unit needs before its own median is used.</summary>
    public const int MinStudies = 5;

    public const string BuiltInSource = "Typical adult value";

    /// <summary>Typical adult effective doses (mSv) of common exams by modality group; published typical values, rounded.</summary>
    private static readonly IReadOnlyDictionary<string, (string Exam, double Msv)[]> Typical = new Dictionary<string, (string, double)[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["X-Ray"] = [("Chest X-ray", 0.1), ("Arm, hand, leg or foot X-ray", 0.001), ("Spine X-ray (lower back)", 1.4), ("Abdomen X-ray", 0.7), ("Pelvis or hip X-ray", 0.6)],
        ["Fluoroscopy"] = [("Barium swallow", 1.5), ("Barium enema", 6.0), ("Cardiac catheter (diagnostic)", 7.0)],
        ["CT"] = [("CT head", 2.0), ("CT chest", 7.0), ("CT abdomen and pelvis", 10.0)],
        ["Mammography"] = [("Screening mammogram (both breasts)", 0.4)],
        ["Dental"] = [("Dental X-ray (bitewing)", 0.005), ("Panoramic dental X-ray", 0.01)],
        ["Bone densitometry"] = [("Bone density scan (DEXA)", 0.001)],
    };

    private static readonly (string Exam, string Region, double K)[] CtRegions =
        [("CT head", "Head", 0.0021), ("CT chest", "Chest", 0.014), ("CT abdomen and pelvis", "Abdomen-pelvis", 0.015)];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseExplainers (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UnitID  INTEGER NOT NULL,
                                   Code  TEXT NOT NULL,
                                   Content  TEXT NOT NULL,
                                   PublishedBy  TEXT,
                                   PublishedDate  TEXT,
                                   RevokedDate  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS IX_DoseExplainers_Unit ON DoseExplainers(UnitID);
                               """);
    }

    /// <summary>"about 12 days of natural background radiation".</summary>
    public static string Comparison(double msv)
    {
        var days = msv / BackgroundMsvPerYear * 365;
        return days switch
        {
            < 1 => "less than one day of natural background radiation",
            < 1.5 => "about 1 day of natural background radiation",
            < 60 => $"about {Math.Round(days):0} days of natural background radiation",
            < 730 => $"about {Math.Round(days / 30.4):0} months of natural background radiation",
            _ => $"about {days / 365:0.#} years of natural background radiation"
        };
    }

    /// <summary>"0.1 mSv", "0.005 mSv", "10 mSv".</summary>
    public static string DoseText(double msv) => (msv < 0.01 ? msv.ToString("0.###", CultureInfo.InvariantCulture)
        : msv < 1 ? msv.ToString("0.##", CultureInfo.InvariantCulture) : msv.ToString("0.#", CultureInfo.InvariantCulture)) + " mSv";

    /// <summary>The draft lines for a unit: its own CT medians where it has enough studies, else the built-in values of its modality.</summary>
    public static IReadOnlyList<(string Exam, double Msv, string Source)> Draft(Units unit, IReadOnlyList<DoseMonitoringStudy> studies)
    {
        var canonical = ModalityNames.Canonical(unit.Modality);
        var group = ModalityNames.Groups.FirstOrDefault(g => g.Modalities.Contains(canonical ?? "")).Group;
        if (group is null || !Typical.TryGetValue(group, out var typical)) return [];
        if (group != "CT") return typical.Select(t => (t.Exam, t.Msv, BuiltInSource)).ToList();
        return CtRegions.Select(r =>
        {
            var dlps = studies.Where(s => s.UnitId == unit.id && s.DlpMgyCm is > 0 && DoseReferenceLevels.For(s.Protocol, s.TargetRegion)?.Exam == r.Region)
                .Select(s => s.DlpMgyCm!.Value).Order().ToList();
            if (dlps.Count < MinStudies) return (r.Exam, typical.First(t => t.Exam == r.Exam).Msv, BuiltInSource);
            var median = dlps.Count % 2 == 1 ? dlps[dlps.Count / 2] : (dlps[dlps.Count / 2 - 1] + dlps[dlps.Count / 2]) / 2;
            return (r.Exam, Math.Round(median * r.K, 2), $"Median of {dlps.Count} studies on this unit");
        }).ToList();
    }

    public static DoseExplainer? For(int unitId)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, DoseExplainerPages.Table)) return null;
        return Db.Query(connection, "SELECT ID, UnitID, Code, Content, PublishedBy, PublishedDate, RevokedDate FROM DoseExplainers WHERE UnitID = $u",
            r => new DoseExplainer(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, DoseExplainerPages.Read(r.Str(3)), r.Str(4), r.Date(5), r.Date(6)),
            ("$u", unitId)).FirstOrDefault();
    }

    /// <summary>Why the content can't be published, or null.</summary>
    public static string? Problem(DoseExplainerContent content)
    {
        if (content.Rows.Count == 0) return "Add at least one exam.";
        if (content.Rows.Count > DoseExplainerPages.MaxRows) return $"A page shows at most {DoseExplainerPages.MaxRows} exams.";
        if (content.Rows.Any(r => string.IsNullOrWhiteSpace(r.Exam) || string.IsNullOrWhiteSpace(r.Dose))) return "Every exam needs a name and a dose.";
        if (new[] { content.Practice, content.Unit }.Concat(content.Rows.SelectMany(r => new[] { r.Exam, r.Dose, r.Comparison, r.Source }))
            .Any(t => t?.Length > DoseExplainerPages.MaxTextLength)) return $"Keep each line under {DoseExplainerPages.MaxTextLength} characters.";
        return DoseExplainerPages.Write(content).Length > DoseExplainerPages.MaxContentLength ? "The page is too long." : null;
    }

    /// <summary>Publishes (or republishes) the unit's page; its code stays the same, so a printed poster keeps working. Returns the code.</summary>
    public static string Publish(int unitId, DoseExplainerContent content, User actor, DateTime now)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (Problem(content) is { } problem) throw new ArgumentException(problem, nameof(content));
        var json = DoseExplainerPages.Write(content);
        var day = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT ID, Code FROM DoseExplainers WHERE UnitID = $u", r => (Id: r.Int(0) ?? 0, Code: r.Str(1)), ("$u", unitId)).FirstOrDefault();
        string code;
        if (existing.Id == 0)
        {
            code = DoseExplainerPages.NewCode();
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO DoseExplainers (UnitID, Code, Content, PublishedBy, PublishedDate)
                                                 VALUES ($u, $c, $json, $by, $d)
                                                 """, ("$u", unitId), ("$c", code), ("$json", json), ("$by", actor.DisplayName), ("$d", day));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "UnitID", null, Key(unitId));
        }
        else
        {
            code = existing.Code is { } kept && DoseExplainerPages.IsCode(kept) ? kept : DoseExplainerPages.NewCode();
            Db.Execute(transaction, "UPDATE DoseExplainers SET Code = $c, Content = $json, PublishedBy = $by, PublishedDate = $d, RevokedDate = NULL WHERE ID = $id",
                ("$c", code), ("$json", json), ("$by", actor.DisplayName), ("$d", day), ("$id", existing.Id));
            AuditTrail.Record(transaction, Entity, Key(existing.Id), AuditTrail.Changed, "PublishedDate", null, day);
        }
        transaction.Commit();
        return code;
    }

    /// <summary>Takes the page down: the poster's address then shows "not valid". Publishing again brings it back at the same address.</summary>
    public static void Revoke(int unitId, User actor, DateTime now)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Db.Query(transaction, "SELECT ID FROM DoseExplainers WHERE UnitID = $u AND RevokedDate IS NULL", r => r.Int(0), ("$u", unitId)).FirstOrDefault();
        if (id is null) throw new InvalidOperationException("The page is not published.");
        var day = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        Db.Execute(transaction, "UPDATE DoseExplainers SET RevokedDate = $d WHERE ID = $id", ("$d", day), ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id.Value), AuditTrail.Changed, "RevokedDate", null, day);
        transaction.Commit();
    }

    /// <summary>Removes the unit's page with the unit (inside its delete).</summary>
    internal static void DeleteForUnit(Microsoft.Data.Sqlite.SqliteTransaction transaction, int unitId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'DoseExplainers'") == 0) return;
        Db.Execute(transaction, "DELETE FROM DoseExplainers WHERE UnitID = $u", ("$u", unitId));
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
