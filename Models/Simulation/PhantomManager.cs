using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// User-saved synthetic phantoms, owner of <c>Phantoms</c> (built-in phantoms are code, D89, never rows). Every write
/// calls <see cref="ClientAccess.EnsureCanEdit"/> and audits in the same transaction (entity <see cref="Entity"/>,
/// named by the phantom's name). Deleting a phantom that studies used is allowed: the studies keep their snapshot and
/// lose the link (<see cref="SimulationManager.ForgetPhantom"/>).
/// </summary>
public static class PhantomManager
{
    public const string Entity = "Phantom";
    public const int MaxNameLength = 80;
    public const string EmptyNameMessage = "Enter a name for the phantom.";
    public const string LongNameMessage = "The phantom's name can be at most 80 characters.";
    public const string EmptyDefinitionMessage = "The phantom has no definition.";
    public const string NotFoundMessage = "This phantom no longer exists.";

    private const string Columns = "ID, Uid, Name, Description, BasedOnKey, DefinitionJson, CreatedBy, CreatedAt, ModifiedAt";

    public static List<Phantom> All() => Db.Query($"SELECT {Columns} FROM Phantoms ORDER BY Name COLLATE NOCASE, ID", Read);

    public static Phantom? Get(int id) => Db.Query($"SELECT {Columns} FROM Phantoms WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    /// <summary>Saves a new phantom (<see cref="Phantom.Id"/> 0) or changes an existing one; returns its id.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="ArgumentException">The name or definition is missing or too long.</exception>
    public static int Save(Phantom phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ClientAccess.EnsureCanEdit();
        var name = SimulationText.Name(phantom.Name, MaxNameLength, EmptyNameMessage, LongNameMessage);
        if (string.IsNullOrWhiteSpace(phantom.DefinitionJson)) throw new ArgumentException(EmptyDefinitionMessage);
        var description = SimulationText.Optional(phantom.Description);
        var basedOn = SimulationText.Optional(phantom.BasedOnKey);
        var now = DateTime.UtcNow;
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        if (phantom.Id == 0)
        {
            var by = AuditTrail.CurrentUserName;
            var id = (int)Db.ScalarLong(tx, """
                                            INSERT INTO Phantoms (Name, Description, BasedOnKey, DefinitionJson, CreatedBy, CreatedAt, ModifiedAt)
                                            VALUES ($name, $desc, $based, $def, $by, $now, $now);
                                            SELECT last_insert_rowid();
                                            """,
                ("$name", name), ("$desc", description), ("$based", basedOn), ("$def", phantom.DefinitionJson), ("$by", by), ("$now", now));
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Created, "Name", null, name, now);
            if (basedOn is not null) AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Created, "BasedOnKey", null, basedOn, now);
            tx.Commit();
            phantom.Id = id;
            phantom.CreatedBy = by;
            phantom.CreatedAt = now;
        }
        else
        {
            var before = Db.Query(tx, "SELECT Name, Description, DefinitionJson FROM Phantoms WHERE ID = $id",
                r => (Name: r.Str(0), Description: r.Str(1), Definition: r.Str(2)), ("$id", phantom.Id)).FirstOrDefault();
            if (before.Name is null) throw new InvalidOperationException(NotFoundMessage);
            Db.Execute(tx, "UPDATE Phantoms SET Name = $name, Description = $desc, BasedOnKey = $based, DefinitionJson = $def, ModifiedAt = $now WHERE ID = $id",
                ("$name", name), ("$desc", description), ("$based", basedOn), ("$def", phantom.DefinitionJson), ("$now", now), ("$id", phantom.Id));
            AuditTrail.RecordChanges(tx, Entity, Key(phantom.Id), new (string, string?, string?)[]
            {
                ("Name", before.Name, name), ("Description", before.Description, description)
            }, now);
            // The definition is long JSON: the entry says that it changed, not the text.
            if (!string.Equals(before.Definition, phantom.DefinitionJson, StringComparison.Ordinal))
                AuditTrail.Record(tx, Entity, Key(phantom.Id), AuditTrail.Changed, "Definition", at: now);
            tx.Commit();
        }

        phantom.Name = name;
        phantom.ModifiedAt = now;
        return phantom.Id;
    }

    /// <summary>Deletes a phantom; the simulated studies that used it keep their snapshot and lose the link. An unknown id does nothing.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var name = Db.Query(tx, "SELECT Name FROM Phantoms WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();
        if (name is null) return;
        SimulationManager.ForgetPhantom(tx, id);
        Db.Execute(tx, "DELETE FROM Phantoms WHERE ID = $id", ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Deleted, "Name", name, null);
        tx.Commit();
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static Phantom Read(Microsoft.Data.Sqlite.SqliteDataReader r) => new()
    {
        Id = r.Int(0) ?? 0, Uid = r.Str(1), Name = r.Str(2) ?? string.Empty, Description = r.Str(3), BasedOnKey = r.Str(4),
        DefinitionJson = r.Str(5) ?? "{}", CreatedBy = r.Str(6) ?? string.Empty, CreatedAt = r.Date(7) ?? default, ModifiedAt = r.Date(8) ?? default
    };
}

/// <summary>Text rules shared by the simulation managers: trimmed names with a length limit, blank as null.</summary>
internal static class SimulationText
{
    /// <summary>The trimmed name; throws <see cref="ArgumentException"/> with the given message when it is empty or too long.</summary>
    public static string Name(string? value, int maxLength, string emptyMessage, string longMessage)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new ArgumentException(emptyMessage);
        if (trimmed.Length > maxLength) throw new ArgumentException(longMessage);
        return trimmed;
    }

    /// <summary>The trimmed text, or null when blank.</summary>
    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
