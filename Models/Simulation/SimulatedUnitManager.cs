using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// User-saved simulated units, owner of <c>SimulatedUnits</c> (built-in simulated units are code, D89). A simulated unit
/// is never a unit of a site; one may be based on a real unit (<see cref="SimulatedUnit.SourceUnitId"/>, with its label
/// kept as text). Every write calls <see cref="ClientAccess.EnsureCanEdit"/> and audits in the same transaction (entity
/// <see cref="Entity"/>, named by the simulated unit's name). Deleting one that studies used is allowed: the studies keep
/// their snapshot and lose the link (<see cref="SimulationManager.ForgetSimulatedUnit"/>).
/// </summary>
public static class SimulatedUnitManager
{
    public const string Entity = "SimulatedUnit";
    public const int MaxNameLength = 80;
    public const string EmptyNameMessage = "Enter a name for the simulated unit.";
    public const string LongNameMessage = "The simulated unit's name can be at most 80 characters.";
    public const string EmptyModalityMessage = "Choose the simulated unit's modality.";
    public const string NotFoundMessage = "This simulated unit no longer exists.";

    private const string Columns = "ID, Uid, Name, Modality, BasedOnKey, SourceUnitID, SourceLabel, ParametersJson, PhysicsJson, CreatedBy, ModifiedAt";

    public static List<SimulatedUnit> All() => Db.Query($"SELECT {Columns} FROM SimulatedUnits ORDER BY Name COLLATE NOCASE, ID", Read);

    public static SimulatedUnit? Get(int id) => Db.Query($"SELECT {Columns} FROM SimulatedUnits WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>Saves a new simulated unit (<see cref="SimulatedUnit.Id"/> 0) or changes an existing one; returns its id.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="ArgumentException">The name or modality is missing, or the name is too long.</exception>
    public static int Save(SimulatedUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ClientAccess.EnsureCanEdit();
        var name = SimulationText.Name(unit.Name, MaxNameLength, EmptyNameMessage, LongNameMessage);
        var modality = SimulationText.Optional(unit.Modality) ?? throw new ArgumentException(EmptyModalityMessage);
        var basedOn = SimulationText.Optional(unit.BasedOnKey);
        var sourceLabel = SimulationText.Optional(unit.SourceLabel);
        var parameters = string.IsNullOrWhiteSpace(unit.ParametersJson) ? "{}" : unit.ParametersJson;
        var physics = string.IsNullOrWhiteSpace(unit.PhysicsJson) ? "{}" : unit.PhysicsJson;
        var now = DateTime.UtcNow;
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        if (unit.Id == 0)
        {
            var by = AuditTrail.CurrentUserName;
            var id = (int)Db.ScalarLong(tx, """
                                            INSERT INTO SimulatedUnits (Name, Modality, BasedOnKey, SourceUnitID, SourceLabel, ParametersJson,
                                                PhysicsJson, CreatedBy, ModifiedAt)
                                            VALUES ($name, $mod, $based, $src, $label, $params, $physics, $by, $now);
                                            SELECT last_insert_rowid();
                                            """,
                ("$name", name), ("$mod", modality), ("$based", basedOn), ("$src", unit.SourceUnitId), ("$label", sourceLabel),
                ("$params", parameters), ("$physics", physics), ("$by", by), ("$now", now));
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Created, "Name", null, name, now);
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Created, "Modality", null, modality, now);
            if (sourceLabel is not null) AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Created, "SourceLabel", null, sourceLabel, now);
            tx.Commit();
            unit.Id = id;
            unit.CreatedBy = by;
        }
        else
        {
            var before = Db.Query(tx, "SELECT Name, Modality, SourceLabel, ParametersJson, PhysicsJson FROM SimulatedUnits WHERE ID = $id",
                r => (Name: r.Str(0), Modality: r.Str(1), Label: r.Str(2), Parameters: r.Str(3), Physics: r.Str(4)), ("$id", unit.Id)).FirstOrDefault();
            if (before.Name is null) throw new InvalidOperationException(NotFoundMessage);
            Db.Execute(tx, """
                           UPDATE SimulatedUnits SET Name = $name, Modality = $mod, BasedOnKey = $based, SourceUnitID = $src, SourceLabel = $label,
                               ParametersJson = $params, PhysicsJson = $physics, ModifiedAt = $now
                           WHERE ID = $id
                           """,
                ("$name", name), ("$mod", modality), ("$based", basedOn), ("$src", unit.SourceUnitId), ("$label", sourceLabel),
                ("$params", parameters), ("$physics", physics), ("$now", now), ("$id", unit.Id));
            AuditTrail.RecordChanges(tx, Entity, Key(unit.Id), new (string, string?, string?)[]
            {
                ("Name", before.Name, name), ("Modality", before.Modality, modality), ("SourceLabel", before.Label, sourceLabel)
            }, now);
            // Parameters and physics are long JSON: the entry says that they changed, not the text.
            if (!string.Equals(before.Parameters, parameters, StringComparison.Ordinal))
                AuditTrail.Record(tx, Entity, Key(unit.Id), AuditTrail.Changed, "Parameters", at: now);
            if (!string.Equals(before.Physics, physics, StringComparison.Ordinal))
                AuditTrail.Record(tx, Entity, Key(unit.Id), AuditTrail.Changed, "Physics", at: now);
            tx.Commit();
        }

        unit.Name = name;
        unit.ModifiedAt = now;
        return unit.Id;
    }

    /// <summary>Deletes a simulated unit; the studies that used it keep their snapshot and lose the link. An unknown id does nothing.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var name = Db.Query(tx, "SELECT Name FROM SimulatedUnits WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();
        if (name is null) return;
        SimulationManager.ForgetSimulatedUnit(tx, id);
        Db.Execute(tx, "DELETE FROM SimulatedUnits WHERE ID = $id", ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Deleted, "Name", name, null);
        tx.Commit();
    }

    /// <summary>
    /// Clears the link to a real unit that is being deleted, inside the caller's transaction (<c>EquipmentManager.DeleteUnit</c>);
    /// the simulated unit keeps its <see cref="SimulatedUnit.SourceLabel"/>. A database without the table has nothing to clear.
    /// </summary>
    internal static void ForgetUnit(SqliteTransaction transaction, int unitId)
    {
        try
        {
            Db.Execute(transaction, "UPDATE SimulatedUnits SET SourceUnitID = NULL WHERE SourceUnitID = $u", ("$u", unitId));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            // nothing to clear
        }
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static SimulatedUnit Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0) ?? 0, Uid = r.Str(1), Name = r.Str(2) ?? string.Empty, Modality = r.Str(3) ?? string.Empty, BasedOnKey = r.Str(4),
        SourceUnitId = r.Int(5), SourceLabel = r.Str(6), ParametersJson = r.Str(7) ?? "{}", PhysicsJson = r.Str(8) ?? "{}",
        CreatedBy = r.Str(9) ?? string.Empty, ModifiedAt = r.Date(10) ?? default
    };
}
