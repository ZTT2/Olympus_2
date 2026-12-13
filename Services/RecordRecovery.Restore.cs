using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

public static partial class RecordRecovery
{
    /// <summary>
    /// Restores the record <paramref name="seen"/> compares, in one write transaction on the current database: a changed record
    /// takes the backup's values and its children (a test's results) after the administrator chose the backup version; a deleted
    /// one comes back with its Uid and the records that went with it. Compared again inside the transaction first: refused when
    /// the record changed since <paramref name="seen"/> was made, is signed, or its parent or name is missing or taken. Each
    /// changed field gets a Changed audit row and each restored record a Restored row naming the backup. The sync triggers queue
    /// every written record (nothing runs as the sync applier), so the restore reaches the other computers like an edit.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">Not an administrator (checked before anything is read).</exception>
    /// <exception cref="InvalidOperationException">The restore was refused; nothing was written.</exception>
    public static RecoveryResult Restore(string backupPath, RecoveryComparison seen, DatabaseKey? backupKey = null)
    {
        ClientAccess.EnsureAdministrator(Refusal);
        ArgumentNullException.ThrowIfNull(seen);
        var def = Def(seen.Record.Kind);
        var table = Table(def.Table);
        var note = RestoredNote(backupPath);

        using var backup = OpenBackup(backupPath, backupKey);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var current = Source.InTransaction(transaction);

        var fresh = Compare(backup, current, def, seen.Record.Uid);
        if (fresh.CurrentSignature != seen.CurrentSignature || fresh.Record.State != seen.Record.State)
            throw new InvalidOperationException(ChangedMeanwhile);
        if (fresh.Refusal is { } refusal) throw new InvalidOperationException(refusal);
        if (!fresh.HasDifferences) throw new InvalidOperationException($"The current {def.Noun} already matches the backup. There is nothing to restore.");

        var row = backup.RowByUid(table.Name, seen.Record.Uid)!;
        var context = new Context(backup, current, transaction, note);
        RecoveryResult result;
        if (fresh.Record.State == RecoveryState.Deleted)
        {
            var id = Insert(context, table, row, null, null, def.Entity);
            RestoreDependents(context, def.Dependents, table, row, id);
            var brought = fresh.Brings.Count == 0 ? string.Empty : $" with {string.Join(", ", fresh.Brings)}";
            result = new RecoveryResult(context.Restored, $"Restored the {def.Noun} {fresh.Record.Label}{brought}.");
        }
        else
        {
            var id = Replace(context, table, row, def.Entity, fresh.Fields.Where(f => f.Differs).ToList());
            if (table.Name == "TestSessions") context.Units.Add(id is { } sid ? current.Scalar("SELECT COALESCE(MAX(UnitID), 0) FROM TestSessions WHERE ID = $id", ("$id", sid)) : 0);
            result = new RecoveryResult(1, $"The {def.Noun} {fresh.Record.Label} now has the backup's values.");
        }

        foreach (var unit in context.Units.Where(u => u > 0).Distinct()) TestManager.UpdateUnitStatus(transaction, (int)unit);
        transaction.Commit();
        LogService.Info($"Record recovery: {def.Noun} {seen.Record.Uid} restored from {Path.GetFileName(backupPath)} ({result.Records.ToString(CultureInfo.InvariantCulture)} records)");
        return result;
    }

    /// <summary>"Restored from backup taken 2026-12-01 08:02 UTC (Olympus backup … .db)": the text of each Restored audit row.</summary>
    internal static string RestoredNote(string backupPath)
    {
        var taken = File.GetLastWriteTimeUtc(backupPath).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return $"Restored from backup taken {taken} UTC ({Path.GetFileName(backupPath)})";
    }

    /// <summary>What one restore carries: both databases, the backup ids already given a new current id, and what it touched.</summary>
    private sealed class Context(Source backup, Source current, Microsoft.Data.Sqlite.SqliteTransaction transaction, string note)
    {
        public Source Backup { get; } = backup;
        public Source Current { get; } = current;
        public Microsoft.Data.Sqlite.SqliteTransaction Transaction { get; } = transaction;
        public string Note { get; } = note;
        public Dictionary<(string Table, long Id), long> IdMap { get; } = new();
        public List<long> Units { get; } = [];
        public int Restored { get; set; }
    }

    /// <summary>
    /// The current value for a backup value: a link is translated through the Uid of the row it names (a row restored in this
    /// run first); a required link whose row is not in the current database refuses, an optional one becomes empty.
    /// </summary>
    private static object? CurrentValue(Context context, ColumnDef column, object? value)
    {
        if (column.Kind != ColumnKind.Link || value is null) return value;
        var target = column.Target!;
        var id = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        if (context.IdMap.TryGetValue((Table(target).Name, id), out var mapped)) return mapped;
        long? found = context.Backup.UidOf(target, id) is { } uid ? context.Current.IdOf(target, uid) : null;
        if (found is null && !column.Optional) throw new InvalidOperationException(MissingParent(target));
        return found;
    }

    /// <summary>The columns a restore writes: in the catalogue and in both databases, never the local key.</summary>
    private static List<ColumnDef> WrittenColumns(Context context, TableDef table) =>
        table.Columns.Where(c => c.Kind != ColumnKind.LocalKey && context.Current.Has(table.Name, c.Name) && context.Backup.Has(table.Name, c.Name)).ToList();

    /// <summary>
    /// Adds the backup row to the current database with a new local id (its Uid kept), then its aggregate children; writes a
    /// Restored audit row when <paramref name="entity"/> is given. Returns the new id.
    /// </summary>
    private static long Insert(Context context, TableDef table, Row row, string? parentColumn, long? parentId, string? entity)
    {
        var columns = WrittenColumns(context, table);
        var parameters = columns.Select((c, i) => ($"$p{i.ToString(CultureInfo.InvariantCulture)}",
            string.Equals(c.Name, parentColumn, StringComparison.OrdinalIgnoreCase) ? parentId : CurrentValue(context, c, row.Get(c.Name)))).ToArray();
        var sql = $"INSERT INTO {table.Name} ({string.Join(", ", columns.Select(c => c.Name))}) VALUES ({string.Join(", ", parameters.Select(p => p.Item1))})";
        var id = Db.Insert(context.Transaction, sql, parameters.Select(p => (p.Item1, (object?)p.Item2)).ToArray());
        context.Current.Forget(table.Name);
        if (table.LocalKeyColumn is { } key && row.Long(key) is { } backupId) context.IdMap[(table.Name, backupId)] = id;

        InsertChildren(context, table, row, id);
        if (entity is not null)
        {
            AuditTrail.Record(context.Transaction, entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Restored, null, null, context.Note);
            context.Restored++;
        }

        if (table.Name == "TestSessions" && row.Get("UnitID") is not null)
            context.Units.Add(Convert.ToInt64(CurrentValue(context, table.Column("UnitID")!, row.Get("UnitID")), CultureInfo.InvariantCulture));
        return id;
    }

    /// <summary>The backup's aggregate children of a record (a test's results and test equipment) under the current record <paramref name="id"/>.</summary>
    private static void InsertChildren(Context context, TableDef table, Row row, long id)
    {
        var backupId = row.Long(KeyOf(table));
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (child.ParentColumn is not { } parent || !context.Backup.Has(child.Name) || !context.Current.Has(child.Name)) continue;
            foreach (var childRow in context.Backup.Rows(child.Name, $"{parent} = $id", ("$id", backupId)))
                Insert(context, child, childRow, parent, id, null);
        }
    }

    /// <summary>
    /// Brings back the records that went with a deleted record (<see cref="Dependent"/>), each only when its Uid is not in the
    /// current database, and theirs in turn.
    /// </summary>
    private static void RestoreDependents(Context context, Dependent[] dependents, TableDef parentTable, Row parent, long parentId)
    {
        var backupId = parent.Long(KeyOf(parentTable));
        foreach (var dependent in dependents)
        {
            var table = Table(dependent.Table);
            if (!context.Backup.Has(table.Name) || !context.Current.Has(table.Name)) continue;
            foreach (var row in context.Backup.Rows(table.Name, $"{dependent.LinkColumn} = $id", ("$id", backupId)))
            {
                if (row.Text(SyncSchema.UidColumn) is { } uid && context.Current.IdOf(table.Name, uid) is not null) continue;
                var id = Insert(context, table, row, dependent.LinkColumn, parentId, dependent.Entity);
                RestoreDependents(context, dependent.Then, table, row, id);
            }
        }
    }

    /// <summary>
    /// Gives the current record the backup's content columns (not its version or local-only columns) and replaces its aggregate
    /// children with the backup's; audits each changed field (<paramref name="changed"/>) and the restore. Returns the record's id.
    /// </summary>
    private static long? Replace(Context context, TableDef table, Row row, string entity, IReadOnlyList<RecoveryField> changed)
    {
        var uid = row.Text(SyncSchema.UidColumn)!;
        var id = context.Current.IdOf(table.Name, uid) ?? throw new InvalidOperationException(ChangedMeanwhile);
        var columns = ContentColumns(table, context.Backup, context.Current);
        var parameters = columns.Select((c, i) => ($"$p{i.ToString(CultureInfo.InvariantCulture)}", CurrentValue(context, c, row.Get(c.Name)))).ToList();
        if (columns.Count > 0)
        {
            var set = string.Join(", ", columns.Select((c, i) => $"{c.Name} = {parameters[i].Item1}"));
            Db.Execute(context.Transaction, $"UPDATE {table.Name} SET {set} WHERE {SyncSchema.UidColumn} = $uid",
                parameters.Select(p => (p.Item1, (object?)p.Item2)).Append(("$uid", uid)).ToArray());
        }

        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (child.ParentColumn is not { } parent || !context.Backup.Has(child.Name) || !context.Current.Has(child.Name)) continue;
            Db.Execute(context.Transaction, $"DELETE FROM {child.Name} WHERE {parent} = $id", ("$id", id));
        }

        InsertChildren(context, table, row, id);
        var entityId = id.ToString(CultureInfo.InvariantCulture);
        AuditTrail.RecordChanges(context.Transaction, entity, entityId, changed.Select(f => (f.Column, f.Current, f.Backup)));
        AuditTrail.Record(context.Transaction, entity, entityId, AuditTrail.Restored, null, null, context.Note);
        return id;
    }
}
