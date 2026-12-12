using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Documents;

/// <summary>A known software or firmware version of a reference model (RES.13): its release day and notes.</summary>
public sealed record ReferenceSoftwareVersion(int Id, int ModelId, string Version, DateTime? ReleaseDate, string? Notes);

/// <summary>A software version seen on the model's units (<c>Units.SoftwareVersion</c>) and on how many.</summary>
public sealed record SoftwareVersionSeen(string Version, int Units);

/// <summary>
/// One line of a model's software matrix: a known version (with its release day and notes) or a version seen only on units, and how
/// many of the model's units run it.
/// </summary>
public sealed record SoftwareMatrixRow(string Version, DateTime? ReleaseDate, string? Notes, int UnitsSeen, int? Id)
{
    /// <summary>False for a version seen on units but not in the model's list.</summary>
    public bool IsKnown => Id is not null;
}

/// <summary>
/// A reference model's software and firmware versions (RES.13), table <c>ReferenceSoftwareVersions</c> (synced, staff only; created by
/// <see cref="DocumentLibraryTables"/>). Adds and deletes are audited on the reference model. The versions go with the model
/// (<see cref="DocumentLibraryTables.DeleteForModel"/>) and move with it in a merge.
/// </summary>
public static class ReferenceSoftwareVersions
{
    /// <summary>The audit field of a version entry.</summary>
    public const string AuditField = "Software version";

    /// <summary>The model's known versions, newest release first (versions with no day last, by name).</summary>
    public static List<ReferenceSoftwareVersion> For(int modelId) =>
        Db.Query("SELECT ID, ModelID, Version, ReleaseDate, Notes FROM ReferenceSoftwareVersions WHERE ModelID = $id",
                r => new ReferenceSoftwareVersion(r.GetInt32(0), r.GetInt32(1), r.Str(2) ?? string.Empty, r.Date(3), r.Str(4)), ("$id", modelId))
            .OrderByDescending(v => v.ReleaseDate.HasValue).ThenByDescending(v => v.ReleaseDate)
            .ThenBy(v => v.Version, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The software versions recorded on the units linked to the model, with how many units run each.</summary>
    public static List<SoftwareVersionSeen> SeenOnUnits(int modelId) =>
        Seen(Db.Query("SELECT SoftwareVersion FROM Units WHERE ReferenceModelID = $id", r => r.Str(0), ("$id", modelId)));

    /// <summary>Counts versions (case and spacing ignored; the first spelling is shown), most units first.</summary>
    public static List<SoftwareVersionSeen> Seen(IEnumerable<string?> versions) =>
        versions.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim())
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SoftwareVersionSeen(g.First(), g.Count()))
            .OrderByDescending(s => s.Units).ThenBy(s => s.Version, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The matrix: every known version with its unit count, then the versions seen only on units.</summary>
    public static List<SoftwareMatrixRow> Matrix(IReadOnlyList<ReferenceSoftwareVersion> known, IReadOnlyList<SoftwareVersionSeen> seen)
    {
        var counts = seen.ToDictionary(s => s.Version, s => s.Units, StringComparer.OrdinalIgnoreCase);
        var rows = known.Select(k => new SoftwareMatrixRow(k.Version, k.ReleaseDate, k.Notes, counts.GetValueOrDefault(k.Version.Trim()), k.Id)).ToList();
        var listed = known.Select(k => k.Version.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        rows.AddRange(seen.Where(s => !listed.Contains(s.Version)).Select(s => new SoftwareMatrixRow(s.Version, null, null, s.Units, null)));
        return rows;
    }

    /// <summary>Adds a version to the model's list; returns its ID. Refused when the model already lists it.</summary>
    public static int Add(int modelId, string version, DateTime? releaseDate, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(version)) throw new ArgumentException("Enter the version.");
        var name = version.Trim();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM ReferenceSoftwareVersions WHERE ModelID = $id AND TRIM(Version) = $v COLLATE NOCASE",
                ("$id", modelId), ("$v", name)) > 0)
            throw new InvalidOperationException($"Version {name} is already in the list.");
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO ReferenceSoftwareVersions (ModelID, Version, ReleaseDate, Notes, CreatedAt)
                                             VALUES ($model, $version, $date, $notes, $at)
                                             """,
            ("$model", modelId), ("$version", name), ("$date", releaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("$notes", notes.NullIfBlank()), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, ReferenceDataManager.ModelEntity, modelId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            AuditField, null, name);
        transaction.Commit();
        return id;
    }

    /// <summary>Removes a version from its model's list.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Db.QueryFirst(transaction, "SELECT ModelID, Version FROM ReferenceSoftwareVersions WHERE ID = $id",
            r => (Model: r.GetInt32(0), Version: r.Str(1)), ("$id", id));
        if (row.Version is null) return;
        Db.Execute(transaction, "DELETE FROM ReferenceSoftwareVersions WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, ReferenceDataManager.ModelEntity, row.Model.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            AuditField, row.Version, null);
        transaction.Commit();
    }
}
