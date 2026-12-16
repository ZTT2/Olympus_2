using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>A saved map from the fields of one state's AcroForm PDF to Olympus data (Q50): the form file itself lives as a synced file, the map is JSON.</summary>
public sealed record StateFormMap(int Id, string Name, string State, string? FormFile, string? FormHash, IReadOnlyDictionary<string, string> Fields, string? Notes, DateTime? Created, DateTime? Modified)
{
    public bool IsEmpty => string.IsNullOrEmpty(FormFile) || Fields.Count == 0;
}

/// <summary>
/// Maps for state forms (Q50; table <c>StateFormMaps</c>, synced, administrator-written, staff read). No form is shipped: until an administrator adds a form and maps its fields the page
/// says so. The map is a field name to Olympus data key list (the keys of the form filler). Filling never sends anything: the user saves the filled form.
/// </summary>
public static class StateFormMaps
{
    public const string Entity = "StateFormMap";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS StateFormMaps (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   State  TEXT,
                                   FormFile  TEXT,
                                   FormHash  TEXT,
                                   FieldMap  TEXT,
                                   Notes  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
    }

    public static string SerializeFields(IReadOnlyDictionary<string, string> fields) => JsonSerializer.Serialize(fields.Where(f => f.Value.Length > 0).ToDictionary(f => f.Key, f => f.Value));

    public static IReadOnlyDictionary<string, string> ParseFields(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []; }
        catch (JsonException) { return new Dictionary<string, string>(); }
    }

    public static List<StateFormMap> All()
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("SELECT ID, Name, State, FormFile, FormHash, FieldMap, Notes, CreatedDate, ModifiedDate FROM StateFormMaps ORDER BY Name COLLATE NOCASE",
            r => new StateFormMap(r.Int(0) ?? 0, r.Str(1) ?? "", r.Str(2) ?? "", r.Str(3), r.Str(4), ParseFields(r.Str(5)), r.Str(6), r.Date(7), r.Date(8)));
    }

    public static string? Problem(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "Enter a name for the form." : name.Trim().Length > 200 ? "Keep the name to 200 characters." : null;

    public static int Save(int id, string? name, string? state, string? formFile, string? formHash, IReadOnlyDictionary<string, string> fields, string? notes)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the state form maps.");
        if (Problem(name) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var now = DateTime.Today.ToIsoDay();
        var parameters = new (string, object?)[] { ("$n", name!.Trim()), ("$s", state.NullIfBlank()), ("$f", formFile.NullIfBlank()), ("$h", formHash.NullIfBlank()), ("$m", SerializeFields(fields)), ("$no", notes.NullIfBlank()), ("$now", now) };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO StateFormMaps (Name, State, FormFile, FormHash, FieldMap, Notes, CreatedDate, ModifiedDate) VALUES ($n, $s, $f, $h, $m, $no, $now, $now)", parameters);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Form", null, name.Trim());
        }
        else
        {
            Db.Execute(transaction, "UPDATE StateFormMaps SET Name = $n, State = $s, FormFile = $f, FormHash = $h, FieldMap = $m, Notes = $no, ModifiedDate = $now WHERE ID = $id", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Form", null, name.Trim());
        }

        transaction.Commit();
        return id;
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the state form maps.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM StateFormMaps WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Form", null, null);
        transaction.Commit();
    }
}
