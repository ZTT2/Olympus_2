using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// Reads and changes clinical protocols (table <c>ClinicalProtocols</c>; the clinical-protocols decision): a site's library
/// (rows with no unit), the units' copies of library protocols (rows naming their library protocol, keeping only the
/// unit's own values) and protocols only a unit has. Technique values and series rows are stored as JSON, keyed as
/// <see cref="ClinicalProtocolFields"/> says. Every change is written to the audit trail.
/// </summary>
public static class ClinicalProtocols
{
    public const string Entity = "ClinicalProtocol";

    private const string Own =
        "p.ID, p.SiteID, p.UnitID, p.LibraryProtocolID, p.Kind, p.Name, p.BodyRegion, p.PatientGroup, p.Status, p.AcrProtocol, p.ValuesJson, p.SeriesJson, p.Notes, p.ReviewedDate, p.ReviewedBy, p.ModifiedDate";

    private const string Lib = "l.ID, l.Name, l.BodyRegion, l.PatientGroup, l.Status, l.AcrProtocol, l.ValuesJson, l.SeriesJson";

    private const string Select = $"SELECT {Own}, {Lib} FROM ClinicalProtocols p LEFT JOIN ClinicalProtocols l ON l.ID = p.LibraryProtocolID";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ClinicalProtocols (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   UnitID  INTEGER,
                                   LibraryProtocolID  INTEGER,
                                   Kind  TEXT NOT NULL,
                                   Name  TEXT NOT NULL,
                                   BodyRegion  TEXT NOT NULL,
                                   PatientGroup  TEXT,
                                   Status  TEXT NOT NULL,
                                   AcrProtocol  TEXT,
                                   ValuesJson  TEXT,
                                   SeriesJson  TEXT,
                                   Notes  TEXT,
                                   ReviewedDate  TEXT,
                                   ReviewedBy  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   ModifiedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_ClinicalProtocols_Unit ON ClinicalProtocols(UnitID);
                               CREATE INDEX IF NOT EXISTS IX_ClinicalProtocols_Site ON ClinicalProtocols(SiteID);
                               CREATE INDEX IF NOT EXISTS IX_ClinicalProtocols_Library ON ClinicalProtocols(LibraryProtocolID);
                               """);
        ConvertOldCt();
        ConvertOldMr();
    }

    /// <summary>
    /// Moves CT protocols saved before scans (technique on the protocol, one series table) to scans, all in one go, so a
    /// unit copy is converted against its library protocol as it was: a copy's own technique or own series becomes its own
    /// scans (only when they differ from the library's). Only the stored format changes, not what a protocol says, so it is
    /// not audited and the modified date stays. Rows synced from an older version are converted at the next start; until
    /// then they read the same (<see cref="CtScans.Read(ClinicalProtocol)"/>). Returns how many rows changed.
    /// </summary>
    public static int ConvertOldCt() => ConvertOld(ClinicalProtocolKind.Ct);

    /// <summary>
    /// Moves MR protocols saved before scans (a sequence table: FOV in cm, matrix, NEX, bandwidth in kHz) to scans in
    /// physical units, the same way as <see cref="ConvertOldCt"/>: a copy against its library protocol as it was.
    /// </summary>
    public static int ConvertOldMr() => ConvertOld(ClinicalProtocolKind.Mr);

    private static int ConvertOld(ClinicalProtocolKind kind)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var known = ClinicalProtocolFields.For(kind).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = Db.Query(transaction, $"{Select} WHERE p.Kind = $k", r => (P: Read(r), Values: r.Str(10), Series: r.Str(11)),
            ("$k", ClinicalProtocolFields.KindText(kind)));
        var byId = rows.ToDictionary(x => x.P.Id);
        // CT technique on the protocol moved onto its scans; MR protocol values stayed where they were.
        bool Old(string? values, string? series) =>
            kind == ClinicalProtocolKind.Ct && ReadValues(values).Keys.Any(k => !known.Contains(k))
            || ReadSeries(series) is { Count: > 0 } s && s.All(row => !row.ContainsKey(CtScans.RowKey));

        var changed = 0;
        foreach (var (p, values, _) in rows.Where(x => Old(x.Values, x.Series)))
        {
            string valuesJson;
            string? ownSeries;
            try
            {
                if (p.IsCopy && byId.TryGetValue(p.LibraryId!.Value, out var library))
                {
                    var own = new SortedDictionary<string, string?>(StringComparer.Ordinal);
                    foreach (var (key, value) in ReadValues(values).Where(v => known.Contains(v.Key))) own[key] = value ?? "";
                    valuesJson = JsonSerializer.Serialize(own, Json);
                    var seriesJson = Check(ClinicalProtocolDraft.From(p)).SeriesJson;
                    ownSeries = seriesJson == Check(ClinicalProtocolDraft.From(library.P)).SeriesJson ? null : seriesJson;
                }
                else
                {
                    var c = Check(ClinicalProtocolDraft.From(p));
                    valuesJson = c.ValuesJson;
                    ownSeries = c.SeriesJson;
                }
            }
            catch (ArgumentException e)
            {
                // A row the checks refuse stays as it is: it still reads as scans, and is converted when it is next saved.
                Services.LogService.Warn($"Could not convert {ClinicalProtocolFields.KindText(kind)} protocol {p.Id} to scans.", e);
                continue;
            }

            Db.Execute(transaction, "UPDATE ClinicalProtocols SET ValuesJson = $v, SeriesJson = $s WHERE ID = $id",
                ("$v", valuesJson), ("$s", ownSeries), ("$id", p.Id));
            changed++;
        }

        transaction.Commit();
        return changed;
    }

    // ------------------------------------------------------------------ reading

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private static Dictionary<string, string?> ReadValues(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string?>(JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);

    private static List<IReadOnlyDictionary<string, string?>>? ReadSeries(string? json) =>
        json is null ? null
        : (JsonSerializer.Deserialize<List<Dictionary<string, string?>>>(json) ?? new())
        .Select(d => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(d, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>One row as it applies: a unit copy over its library protocol.</summary>
    private static ClinicalProtocol Read(SqliteDataReader r)
    {
        var kind = r.Str(4) == "MR" ? ClinicalProtocolKind.Mr : ClinicalProtocolKind.Ct;
        var own = ReadValues(r.Str(10));
        var ownSeries = ReadSeries(r.Str(11));
        var hasLibrary = r.Int(3) is not null && r.Int(16) is not null;
        if (!hasLibrary)
            return new ClinicalProtocol(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), null, kind, r.Str(5) ?? "", r.Str(6) ?? "", r.Str(7),
                r.Str(8) ?? ClinicalProtocolStatus.Draft, r.Str(9), own, ownSeries ?? new(), r.Str(12), r.Date(13), r.Str(14),
                r.Date(15) ?? DateTime.MinValue);

        var values = ReadValues(r.Str(22));
        foreach (var (key, value) in own) values[key] = value.NullIfBlank();
        var libraryStatus = r.Str(20);
        var status = libraryStatus == ClinicalProtocolStatus.Retired ? ClinicalProtocolStatus.Retired : r.Str(8) ?? ClinicalProtocolStatus.Draft;
        return new ClinicalProtocol(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), r.Int(3), kind, r.Str(17) ?? "", r.Str(18) ?? "", r.Str(19),
            status, r.Str(21), values, ownSeries ?? ReadSeries(r.Str(23)) ?? new(), r.Str(12), r.Date(13), r.Str(14),
            r.Date(15) ?? DateTime.MinValue)
        {
            OwnKeys = own.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase),
            OwnSeries = ownSeries is not null,
            OwnStatus = r.Str(8) ?? ClinicalProtocolStatus.Draft
        };
    }

    /// <summary>The unit's clinical protocols (its copies of library protocols and its own), by body region and name.</summary>
    public static List<ClinicalProtocol> GetForUnit(int unitId) => Sorted(Db.Query($"{Select} WHERE p.UnitID = $u", Read, ("$u", unitId)));

    /// <summary>The site's library protocols of <paramref name="kind"/>.</summary>
    public static List<ClinicalProtocol> GetLibrary(int siteId, ClinicalProtocolKind kind) =>
        Sorted(Db.Query($"{Select} WHERE p.SiteID = $s AND p.UnitID IS NULL AND p.Kind = $k", Read, ("$s", siteId), ("$k", ClinicalProtocolFields.KindText(kind))));

    /// <summary>Every unit protocol of <paramref name="kind"/> at the site (copies and units' own), for the site comparison.</summary>
    public static List<ClinicalProtocol> GetUnitProtocolsOfSite(int siteId, ClinicalProtocolKind kind) =>
        Sorted(Db.Query($"""
                         {Select} JOIN Units u ON u.ID = p.UnitID
                         WHERE CAST(u.SiteID AS INTEGER) = $s AND p.Kind = $k
                         """, Read, ("$s", siteId), ("$k", ClinicalProtocolFields.KindText(kind))));

    public static ClinicalProtocol? Find(int id) => Db.Query($"{Select} WHERE p.ID = $id", Read, ("$id", id)).FirstOrDefault();

    private static ClinicalProtocol? Find(SqliteTransaction transaction, int id) =>
        Db.Query(transaction, $"{Select} WHERE p.ID = $id", Read, ("$id", id)).FirstOrDefault();

    private static List<ClinicalProtocol> Sorted(IEnumerable<ClinicalProtocol> rows) =>
        rows.OrderBy(p => p.BodyRegion, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id).ToList();

    /// <summary>A protocol's history: its audit entries, newest first.</summary>
    public static List<AuditEntry> History(int id) => AuditTrail.For(Entity, Id(id));

    // ------------------------------------------------------------------ adding

    /// <summary>Adds a protocol to the site's library and returns its ID.</summary>
    public static int AddToLibrary(int siteId, ClinicalProtocolDraft draft)
    {
        ClientAccess.EnsureCanEdit();
        var c = Check(draft);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Insert(transaction, siteId, null, null, c, c.ValuesJson, c.SeriesJson, $"Site library of {SiteLabel(transaction, siteId)}");
        transaction.Commit();
        return id;
    }

    /// <summary>Adds a protocol only this unit has and returns its ID.</summary>
    public static int AddToUnit(int unitId, ClinicalProtocolDraft draft)
    {
        ClientAccess.EnsureCanEdit();
        var c = Check(draft);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Insert(transaction, SiteOf(transaction, unitId), unitId, null, c, c.ValuesJson, c.SeriesJson, UnitText(transaction, unitId));
        transaction.Commit();
        return id;
    }

    /// <summary>Adds several protocols only this unit has, in one transaction; returns how many.</summary>
    public static int AddAllToUnit(int unitId, IEnumerable<ClinicalProtocolDraft> drafts)
    {
        ClientAccess.EnsureCanEdit();
        var clean = drafts.Select(Check).ToList();
        if (clean.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var site = SiteOf(transaction, unitId);
        var label = UnitText(transaction, unitId);
        foreach (var c in clean) Insert(transaction, site, unitId, null, c, c.ValuesJson, c.SeriesJson, label);
        transaction.Commit();
        return clean.Count;
    }

    /// <summary>
    /// Gives each of <paramref name="unitIds"/> a copy of a library protocol (units that have one already are skipped). A new
    /// copy follows the library in everything and starts with the library protocol's status. Returns how many were made.
    /// </summary>
    public static int UseOnUnits(int libraryId, IEnumerable<int> unitIds)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var library = Find(transaction, libraryId) is { IsLibrary: true } l ? l : throw new InvalidOperationException("That site protocol no longer exists.");
        var made = 0;
        foreach (var unitId in unitIds.Distinct())
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ClinicalProtocols WHERE UnitID = $u AND LibraryProtocolID = $l", ("$u", unitId), ("$l", libraryId)) > 0)
                continue;
            var unitKind = ClinicalProtocolFields.KindFor(Db.Query(transaction, "SELECT Modality FROM Units WHERE ID = $u", r => r.Str(0), ("$u", unitId)).FirstOrDefault());
            if (unitKind != library.Kind) throw new InvalidOperationException("A site protocol can only be used on a unit of its kind.");
            if (SiteOf(transaction, unitId) != library.SiteId) throw new InvalidOperationException("A site protocol can only be used on a unit of its site.");
            var c = Check(ClinicalProtocolDraft.From(library) with { Notes = null });
            Insert(transaction, SiteOf(transaction, unitId), unitId, libraryId, c, "{}", null, $"{UnitText(transaction, unitId)}, from the site library");
            made++;
        }

        transaction.Commit();
        return made;
    }

    /// <summary>
    /// Moves a protocol only one unit has into the site's library: a library protocol is made from it, and the unit's row
    /// becomes that library protocol's copy with nothing of its own. Returns the library protocol's ID.
    /// </summary>
    public static int MoveToLibrary(int unitProtocolId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var p = Find(transaction, unitProtocolId) ?? throw new InvalidOperationException("That protocol no longer exists.");
        if (p.Scope != ClinicalProtocolScope.UnitOnly) throw new InvalidOperationException("Only a protocol this unit alone has can be moved to the site library.");
        var c = Check(ClinicalProtocolDraft.From(p));
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ClinicalProtocols WHERE SiteID = $s AND UnitID IS NULL AND Kind = $k AND Name = $n COLLATE NOCASE",
                ("$s", p.SiteId), ("$k", ClinicalProtocolFields.KindText(p.Kind)), ("$n", p.Name)) > 0)
            throw new InvalidOperationException($"The site library already has a protocol named {p.Name}.");
        var libraryId = Insert(transaction, p.SiteId, null, null, c, c.ValuesJson, c.SeriesJson,
            $"Site library of {SiteLabel(transaction, p.SiteId)}, from {UnitText(transaction, p.UnitId!.Value)}");
        Db.Execute(transaction, "UPDATE ClinicalProtocols SET LibraryProtocolID = $l, ValuesJson = '{}', SeriesJson = NULL, ModifiedDate = $now WHERE ID = $id",
            ("$l", libraryId), ("$now", DateTime.UtcNow), ("$id", p.Id));
        AuditTrail.Record(transaction, Entity, Id(p.Id), AuditTrail.Changed, "LibraryProtocolID", null, Id(libraryId));
        transaction.Commit();
        return libraryId;
    }

    /// <summary>
    /// Copies the protocols of <paramref name="fromUnitId"/> of <paramref name="kind"/> to <paramref name="toUnitId"/> as drafts
    /// (never reviewed: they are another scanner's settings until someone checks them here): a copy of a library protocol of
    /// this unit's site becomes this unit's copy of the same library protocol, with the same own values; anything else
    /// becomes a protocol only this unit has. A name the unit already has is skipped. Returns how many were copied.
    /// </summary>
    public static int CopyFrom(int fromUnitId, int toUnitId, ClinicalProtocolKind kind)
    {
        ClientAccess.EnsureCanEdit();
        if (fromUnitId == toUnitId) throw new ArgumentException("Pick another unit to copy from.", nameof(fromUnitId));
        var have = GetForUnit(toUnitId).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var copy = GetForUnit(fromUnitId).Where(p => p.Kind == kind && !have.Contains(p.Name)).ToList();
        if (copy.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var site = SiteOf(transaction, toUnitId);
        var label = $"{UnitText(transaction, toUnitId)}, copied from {UnitText(transaction, fromUnitId)}";
        foreach (var p in copy)
        {
            var c = Check(ClinicalProtocolDraft.From(p) with { Status = ClinicalProtocolStatus.Draft });
            if (p.IsCopy && p.SiteId == site)
            {
                var own = p.OwnKeys.ToDictionary(k => k, k => p[k] ?? "", StringComparer.OrdinalIgnoreCase);
                Insert(transaction, site, toUnitId, p.LibraryId, c, JsonSerializer.Serialize(own, Json),
                    p.OwnSeries ? SeriesJson(p.Series) : null, label);
            }
            else Insert(transaction, site, toUnitId, null, c, c.ValuesJson, c.SeriesJson, label);
        }

        transaction.Commit();
        return copy.Count;
    }

    private static int Insert(SqliteTransaction transaction, int siteId, int? unitId, int? libraryId, Clean c, string valuesJson, string? seriesJson, string where)
    {
        var now = DateTime.UtcNow;
        var id = (int)Db.Insert(transaction, """
                                INSERT INTO ClinicalProtocols (SiteID, UnitID, LibraryProtocolID, Kind, Name, BodyRegion, PatientGroup, Status, AcrProtocol,
                                    ValuesJson, SeriesJson, Notes, CreatedDate, ModifiedDate)
                                VALUES ($s, $u, $l, $k, $n, $r, $p, $st, $a, $v, $ser, $notes, $now, $now)
                                """, ("$s", siteId), ("$u", unitId), ("$l", libraryId), ("$k", ClinicalProtocolFields.KindText(c.Kind)), ("$n", c.Name),
            ("$r", c.Region), ("$p", c.Patient), ("$st", c.Status), ("$a", c.Acr), ("$v", valuesJson), ("$ser", seriesJson), ("$notes", c.Notes), ("$now", now));
        AuditTrail.Record(transaction, Entity, Id(id), AuditTrail.Created, null, null, $"{where}: {c.Name} ({c.Region}, {c.Status})");
        return id;
    }

    // ------------------------------------------------------------------ changing

    /// <summary>
    /// Changes a protocol. A library protocol or a unit's own protocol takes the draft as it is; a unit copy keeps only the
    /// values and series that differ from its library protocol (its name, region, patient group and ACR mapping are the
    /// library's), with its own status and notes.
    /// </summary>
    public static void Update(int id, ClinicalProtocolDraft draft)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var old = Find(transaction, id) ?? throw new InvalidOperationException("That protocol no longer exists.");
        if (old.Kind != draft.Kind) throw new InvalidOperationException("A protocol's kind can't change.");
        var c = Check(old.IsCopy ? draft with { Name = old.Name, BodyRegion = old.BodyRegion, PatientGroup = old.PatientGroup, AcrProtocol = old.AcrProtocol } : draft);
        var changes = new List<(string, string?, string?)> { ("Status", old.Status, c.Status), ("Notes", old.Notes, c.Notes) };
        // Only the values a protocol holds itself now: a CT technique saved on the protocol before scans moves onto its scans (logged as the scans' change).
        var known = ClinicalProtocolFields.For(c.Kind).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in old.Values.Keys.Union(c.Values.Keys, StringComparer.OrdinalIgnoreCase).Where(known.Contains))
            changes.Add(($"Values.{key}", old[key].NullIfBlank(), c.Values.TryGetValue(key, out var v) ? v : null));
        var oldSeries = SeriesJson(old.Series);
        if (oldSeries != c.SeriesJson) changes.Add((ClinicalProtocolFields.SeriesName(c.Kind), oldSeries, c.SeriesJson));

        if (old.IsCopy)
        {
            var library = Find(transaction, old.LibraryId!.Value)!;
            var own = new SortedDictionary<string, string?>(StringComparer.Ordinal);
            foreach (var key in library.Values.Keys.Union(c.Values.Keys, StringComparer.OrdinalIgnoreCase).Where(known.Contains))
            {
                var mine = c.Values.TryGetValue(key, out var m) ? m : null;
                if (!string.Equals(mine, library[key].NullIfBlank(), StringComparison.Ordinal)) own[key] = mine ?? "";   // "" = cleared on this unit
            }

            // Compared as saved now (a library protocol saved before scans reads as scans).
            var ownSeries = c.SeriesJson == Check(ClinicalProtocolDraft.From(library)).SeriesJson ? null : c.SeriesJson;
            // While the library protocol is retired the copy reads as Retired; that is the library's, not the unit's, so keep the unit's own.
            var status = library.IsRetired && c.Status == ClinicalProtocolStatus.Retired ? old.OwnStatus ?? c.Status : c.Status;
            changes[0] = ("Status", old.OwnStatus ?? old.Status, status);
            Db.Execute(transaction, "UPDATE ClinicalProtocols SET Status = $s, ValuesJson = $v, SeriesJson = $ser, Notes = $notes, ModifiedDate = $now WHERE ID = $id",
                ("$s", status), ("$v", JsonSerializer.Serialize(own, Json)), ("$ser", ownSeries), ("$notes", c.Notes), ("$now", DateTime.UtcNow), ("$id", id));
        }
        else
        {
            changes.AddRange(new (string, string?, string?)[]
            {
                ("Name", old.Name, c.Name), ("BodyRegion", old.BodyRegion, c.Region), ("PatientGroup", old.PatientGroup, c.Patient),
                ("AcrProtocol", old.AcrProtocol, c.Acr)
            });
            Db.Execute(transaction, """
                                    UPDATE ClinicalProtocols SET Name = $n, BodyRegion = $r, PatientGroup = $p, Status = $s, AcrProtocol = $a,
                                        ValuesJson = $v, SeriesJson = $ser, Notes = $notes, ModifiedDate = $now WHERE ID = $id
                                    """, ("$n", c.Name), ("$r", c.Region), ("$p", c.Patient), ("$s", c.Status), ("$a", c.Acr),
                ("$v", c.ValuesJson), ("$ser", c.SeriesJson), ("$notes", c.Notes), ("$now", DateTime.UtcNow), ("$id", id));
            if (old.IsLibrary)
                // The copies keep the library's name in their own row too, so a search finds them by it.
                Db.Execute(transaction, "UPDATE ClinicalProtocols SET Name = $n, BodyRegion = $r, PatientGroup = $p, AcrProtocol = $a WHERE LibraryProtocolID = $id",
                    ("$n", c.Name), ("$r", c.Region), ("$p", c.Patient), ("$a", c.Acr), ("$id", id));
        }

        AuditTrail.RecordChanges(transaction, Entity, Id(id), changes);
        transaction.Commit();
    }

    /// <summary>Drops everything a unit copy sets itself, so it follows its library protocol again.</summary>
    public static void FollowLibrary(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var old = Find(transaction, id) ?? throw new InvalidOperationException("That protocol no longer exists.");
        if (!old.IsCopy) throw new InvalidOperationException("Only a copy of a site protocol can follow the site library.");
        if (!old.DiffersFromLibrary) return;
        var library = Find(transaction, old.LibraryId!.Value)!;
        Db.Execute(transaction, "UPDATE ClinicalProtocols SET ValuesJson = '{}', SeriesJson = NULL, ModifiedDate = $now WHERE ID = $id", ("$now", DateTime.UtcNow), ("$id", id));
        var changes = old.OwnKeys.Select(k => ($"Values.{k}", old[k].NullIfBlank(), library[k].NullIfBlank())).ToList();
        if (old.OwnSeries) changes.Add((ClinicalProtocolFields.SeriesName(old.Kind), SeriesJson(old.Series), SeriesJson(library.Series)));
        AuditTrail.RecordChanges(transaction, Entity, Id(id), changes);
        transaction.Commit();
    }

    /// <summary>Records a review: the protocol was checked on <paramref name="date"/> by the signed-in account.</summary>
    public static void MarkReviewed(int id, DateTime date)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        MarkReviewed(transaction, id, date, AuditTrail.CurrentUserName);
        transaction.Commit();
    }

    /// <summary>Records a review of one protocol by <paramref name="who"/> inside the caller's transaction (an annual protocol review marks each protocol).</summary>
    internal static void MarkReviewed(SqliteTransaction transaction, int id, DateTime date, string who)
    {
        var old = Find(transaction, id) ?? throw new InvalidOperationException("That protocol no longer exists.");
        Db.Execute(transaction, "UPDATE ClinicalProtocols SET ReviewedDate = $d, ReviewedBy = $w, ModifiedDate = $now WHERE ID = $id",
            ("$d", date.Date), ("$w", who), ("$now", DateTime.UtcNow), ("$id", id));
        AuditTrail.RecordChanges(transaction, Entity, Id(id), new (string, string?, string?)[]
        {
            ("ReviewedDate", old.ReviewedDate is { } r ? Day(r) : null, Day(date)),
            ("ReviewedBy", old.ReviewedBy, who)
        });
    }

    // ------------------------------------------------------------------ deleting

    /// <summary>Deletes a protocol; a library protocol takes its units' copies with it.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Delete(transaction, id);
        transaction.Commit();
    }

    /// <summary>How many unit copies a library protocol has.</summary>
    public static int CopyCount(int libraryId)
    {
        using var connection = Db.Open();
        return (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM ClinicalProtocols WHERE LibraryProtocolID = $l", ("$l", libraryId));
    }

    /// <summary>Deletes one protocol (and a library protocol's copies) with Deleted audit rows, inside the caller's transaction.</summary>
    internal static void Delete(SqliteTransaction transaction, int id)
    {
        foreach (var copy in Db.Query(transaction, "SELECT ID FROM ClinicalProtocols WHERE LibraryProtocolID = $l", r => r.GetInt32(0), ("$l", id)))
            Delete(transaction, copy);
        var before = Find(transaction, id);
        if (before is null) return;
        var where = before.UnitId is { } u ? UnitText(transaction, u) : $"Site library of {SiteLabel(transaction, before.SiteId)}";
        // Written first, so the row still names the protocol by Uid.
        AuditTrail.Record(transaction, Entity, Id(id), AuditTrail.Deleted, null, $"{where}: {before.Name} ({before.BodyRegion})", null);
        Db.Execute(transaction, "DELETE FROM ClinicalProtocols WHERE ID = $id", ("$id", id));
    }

    /// <summary>Removes a unit's protocols inside the unit's own deletion (the site library stays).</summary>
    public static void DeleteForUnit(SqliteTransaction transaction, int unitId)
    {
        foreach (var id in Db.Query(transaction, "SELECT ID FROM ClinicalProtocols WHERE UnitID = $u", r => r.GetInt32(0), ("$u", unitId)))
            Delete(transaction, id);
    }

    /// <summary>
    /// Inside the unit's own change, when a unit moves to another site: its protocols move with it, and its copies of the old
    /// site's library protocols become protocols only it has, holding the values and series they showed (the new site's
    /// library is not the old one's).
    /// </summary>
    public static void MoveUnitToSite(SqliteTransaction transaction, int unitId, int newSiteId)
    {
        foreach (var p in Db.Query(transaction, $"{Select} WHERE p.UnitID = $u", Read, ("$u", unitId)))
        {
            if (p.IsCopy)
            {
                var values = p.Values.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value);
                Db.Execute(transaction, "UPDATE ClinicalProtocols SET LibraryProtocolID = NULL, ValuesJson = $v, SeriesJson = $ser, ModifiedDate = $now WHERE ID = $id",
                    ("$v", JsonSerializer.Serialize(values, Json)), ("$ser", SeriesJson(p.Series)), ("$now", DateTime.UtcNow), ("$id", p.Id));
                AuditTrail.Record(transaction, Entity, Id(p.Id), AuditTrail.Changed, "LibraryProtocolID", Id(p.LibraryId!.Value), null);
            }

            Db.Execute(transaction, "UPDATE ClinicalProtocols SET SiteID = $s WHERE ID = $id", ("$s", newSiteId), ("$id", p.Id));
        }
    }

    /// <summary>Removes a site's library inside the site's own deletion (its units, and so their copies, are gone first).</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        foreach (var id in Db.Query(transaction, "SELECT ID FROM ClinicalProtocols WHERE SiteID = $s AND UnitID IS NULL", r => r.GetInt32(0), ("$s", siteId)))
            Delete(transaction, id);
    }

    // ------------------------------------------------------------------ reference model

    /// <summary>
    /// The four ACR CT accreditation protocols as drafts made from the manufacturer's defaults recorded on a CT reference
    /// model (only those it records anything for, and only names not in <paramref name="existingNames"/>).
    /// </summary>
    public static IReadOnlyList<ClinicalProtocolDraft> AcrDraftsFrom(ReferenceModel model, IEnumerable<string> existingNames)
    {
        var have = existingNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var drafts = new List<ClinicalProtocolDraft>();
        foreach (var acr in CtProtocols.All)
        {
            var values = CtProtocols.ParametersFor(acr).Where(f => f.Key != "name")
                .Select(f => (f.Key, Value: model[CtProtocols.Key(acr, f)].NullIfBlank()))
                .Where(x => x.Value is not null)
                .ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
            if (values.Count == 0) continue;
            var name = model[CtProtocols.Key(acr.Key, "name")].NullIfBlank() ?? acr.Name;
            if (have.Contains(name)) continue;
            var region = acr.Key.EndsWith("Head", StringComparison.Ordinal) ? "Head" : "Abdomen";
            var patient = acr.Patient.StartsWith("Adult", StringComparison.Ordinal) ? "Adult" : "Pediatric";
            drafts.Add(new ClinicalProtocolDraft(ClinicalProtocolKind.Ct, name, region, patient, ClinicalProtocolStatus.Draft, acr.Key,
                values, Array.Empty<IReadOnlyDictionary<string, string?>>(), "Started from the manufacturer's defaults on the reference model."));
        }

        return drafts;
    }

    // ------------------------------------------------------------------ checks

    private sealed record Clean(ClinicalProtocolKind Kind, string Name, string Region, string? Patient, string Status, string? Acr,
        IReadOnlyDictionary<string, string?> Values, string ValuesJson, string SeriesJson, string? Notes);

    private static string SeriesJson(IEnumerable<IReadOnlyDictionary<string, string?>> series) => JsonSerializer.Serialize(series, Json);

    /// <summary>Checks and tidies a draft: a name and region are required; blank values and empty series rows are dropped.</summary>
    private static Clean Check(ClinicalProtocolDraft d)
    {
        var name = d.Name.NullIfBlank() ?? throw new ArgumentException("Enter the protocol's name.", nameof(d));
        var region = d.BodyRegion.NullIfBlank() ?? throw new ArgumentException("Pick the body region.", nameof(d));
        var status = ClinicalProtocolStatus.All.FirstOrDefault(s => string.Equals(s, d.Status?.Trim(), StringComparison.OrdinalIgnoreCase))
                     ?? throw new ArgumentException("Pick Draft, Active or Retired.", nameof(d));
        var acr = d.AcrProtocol.NullIfBlank();
        if (acr is not null && (d.Kind == ClinicalProtocolKind.Ct
                ? CtProtocols.All.All(p => p.Key != acr)
                : !ClinicalProtocolFields.AcrMrProtocols.Contains(acr)))
            throw new ArgumentException("That ACR protocol is not one this kind of unit has.", nameof(d));
        var known = ClinicalProtocolFields.For(d.Kind).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var values = d.Values.Where(kv => known.Contains(kv.Key) && kv.Value.NullIfBlank() is not null)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(kv => kv.Key, kv => kv.Value.NullIfBlank(), StringComparer.OrdinalIgnoreCase);
        // CT: scans and their recons (a protocol saved before scans is turned into scans here, its technique moving onto them).
        // MR: scans (a protocol saved before scans has its sequence rows turned into scans here).
        var columns = d.Kind == ClinicalProtocolKind.Ct ? CtScans.RowKeys : MrScans.RowKeys;
        var rows = d.Kind == ClinicalProtocolKind.Ct ? CtScans.ToRows(CtScans.Read(d.Series, d.Values)) : MrScans.ToRows(MrScans.Read(d.Series));
        var series = rows
            .Select(row => (IReadOnlyDictionary<string, string?>)columns.Where(k => row.TryGetValue(k, out var v) && v.NullIfBlank() is not null)
                .ToDictionary(k => k, k => row[k].NullIfBlank()))
            .Where(row => row.Count > 0).ToList();
        return new Clean(d.Kind, name, region, d.PatientGroup.NullIfBlank(), status, acr, values,
            JsonSerializer.Serialize(values, Json), SeriesJson(series), d.Notes.NullIfBlank());
    }

    private static int SiteOf(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $u", r => r.Int(0), ("$u", unitId)).FirstOrDefault()
        ?? throw new InvalidOperationException("That unit no longer exists.");

    private static string UnitText(SqliteTransaction transaction, int unitId) => $"Unit {AuditTrail.UnitLabel(transaction, unitId)}";

    private static string SiteLabel(SqliteTransaction transaction, int siteId) =>
        Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", siteId)).FirstOrDefault() ?? "(site no longer exists)";

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
