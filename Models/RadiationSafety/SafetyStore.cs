using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>
/// The writes the Radiation Safety records share (B3.15 to B3.20): one row saved or deleted in its own table, checked with
/// <see cref="ClientAccess.EnsureCanEdit()"/> and audited under the record's entity name. Table and column names come from the model classes,
/// never from typed text.
/// </summary>
internal static class SafetyStore
{
    /// <summary>Inserts (<paramref name="id"/> 0) or updates a row and audits it; returns its id.</summary>
    public static int Save(string table, string entity, int id, IReadOnlyList<(string Column, object? Value)> values, string summary)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = values.Select((v, i) => ($"$p{i}", v.Value)).ToArray();
        if (id == 0)
        {
            var columns = string.Join(", ", values.Select(v => v.Column));
            var names = string.Join(", ", parameters.Select(p => p.Item1));
            id = (int)Db.Insert(transaction, $"INSERT INTO {table} ({columns}) VALUES ({names})", parameters);
            AuditTrail.Record(transaction, entity, Key(id), AuditTrail.Created, entity, null, summary);
        }
        else
        {
            var sets = string.Join(", ", values.Select((v, i) => $"{v.Column} = $p{i}"));
            if (Db.Execute(transaction, $"UPDATE {table} SET {sets} WHERE ID = $id", [.. parameters, ("$id", id)]) == 0)
                throw new InvalidOperationException("That record no longer exists.");
            AuditTrail.Record(transaction, entity, Key(id), AuditTrail.Changed, entity, null, summary);
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Sets one column of a row and audits the change under <paramref name="field"/>.</summary>
    public static void Set(string table, string entity, int id, string column, object? value, string field, string? shown = null)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, $"UPDATE {table} SET {column} = $v WHERE ID = $id", ("$v", value), ("$id", id)) == 0)
            throw new InvalidOperationException("That record no longer exists.");
        AuditTrail.Record(transaction, entity, Key(id), AuditTrail.Changed, field, null, shown ?? Convert.ToString(value, CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>Deletes a row and audits it; <paramref name="administratorOnly"/> refuses anyone else with that sentence.</summary>
    public static void Delete(string table, string entity, int id, string? administratorOnly = null)
    {
        ClientAccess.EnsureCanEdit();
        if (administratorOnly is not null) ClientAccess.EnsureAdministrator(administratorOnly);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, $"DELETE FROM {table} WHERE ID = $id", ("$id", id)) > 0)
            AuditTrail.Record(transaction, entity, Key(id), AuditTrail.Deleted, entity, null, null);
        transaction.Commit();
    }

    public static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>A number typed in the current culture or with a point; null for blank or not a finite number.</summary>
    public static double? Number(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) && double.IsFinite(v)) return v;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v) ? v : null;
    }

    /// <summary>A number for a stored column, written the same on every computer.</summary>
    public static string Text(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>A number as the person reads it.</summary>
    public static string Show(double value, string format = "0.###") => value.ToString(format, CultureInfo.CurrentCulture);
}
