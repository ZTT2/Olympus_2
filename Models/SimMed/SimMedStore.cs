using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Sim Med storage (D152), owner of the <c>SimMed*</c> tables: saved scenarios, saved drugs and comorbidities, and finished
/// sim runs with their trainees. Every write checks <see cref="SimMedAccess"/> and audits in the same transaction. A row
/// whose JSON this version can't read (from a newer Olympus) is left out of the lists, never changed.
/// </summary>
public static class SimMedStore
{
    public const string ScenarioEntity = "SimMedScenario";
    public const string DrugEntity = "SimMedDrug";
    public const string ComorbidityEntity = "SimMedComorbidity";
    public const string RunEntity = "SimMedRun";

    public const int MaxNameLength = 120;
    public const string EmptyNameMessage = "Enter a name.";
    public const string LongNameMessage = "A name can be at most 120 characters.";
    public const string NotFoundMessage = "This no longer exists.";

    // The owner's display name, as User.DisplayName: "First Last", else the username.
    private const string OwnerName =
        "COALESCE(NULLIF(TRIM(COALESCE(u.FirstName, '') || ' ' || COALESCE(u.LastName, '')), ''), u.Username, '')";

    // ------------------------------------------------------------------ scenarios

    public static List<SavedScenario> Scenarios() =>
        ReadAll($"""
                 SELECT s.ID, s.Uid, s.OwnerUserID, {OwnerName}, s.CreatedAt, s.ModifiedAt, s.DefinitionJson
                 FROM SimMedScenarios s LEFT JOIN Users u ON u.ID = s.OwnerUserID
                 ORDER BY s.Name COLLATE NOCASE, s.ID
                 """, r => Owned(new SavedScenario { Scenario = SimMedJson.Read<Scenario>(r.Str(6)!) }, r));

    public static SavedScenario? Scenario(int id) => Scenarios().FirstOrDefault(s => s.Id == id);

    /// <summary>Saves a new scenario (<see cref="SimMedOwned.Id"/> 0, owned by the signed-in account) or changes one; returns its id.</summary>
    /// <exception cref="ArgumentException">The scenario has no name or the name is too long.</exception>
    /// <exception cref="UnauthorizedAccessException">The account may not change this scenario.</exception>
    public static int Save(SavedScenario saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var name = Name(saved.Scenario.Name);
        saved.Scenario = saved.Scenario with { Name = name };
        var json = SimMedJson.Write(saved.Scenario);
        var brief = string.IsNullOrWhiteSpace(saved.Scenario.Brief) ? null : saved.Scenario.Brief.Trim();
        var now = DateTime.UtcNow;
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        if (saved.Id == 0)
        {
            var owner = SimMedAccess.OwnerForNewRow();
            saved.Id = (int)Db.Insert(tx, """
                                              INSERT INTO SimMedScenarios (Name, Brief, DefinitionJson, OwnerUserID, CreatedAt, ModifiedAt)
                                              VALUES ($name, $brief, $json, $owner, $now, $now)
                                              """, ("$name", name), ("$brief", brief), ("$json", json), ("$owner", owner), ("$now", now));
            AuditTrail.Record(tx, ScenarioEntity, Key(saved.Id), AuditTrail.Created, "Name", null, name, now);
            saved.OwnerUserId = owner;
            saved.CreatedAt = now;
        }
        else
        {
            var before = Existing(tx, "SimMedScenarios", saved.Id);
            SimMedAccess.EnsureCanEdit(before.Owner);
            Db.Execute(tx, "UPDATE SimMedScenarios SET Name = $name, Brief = $brief, DefinitionJson = $json, ModifiedAt = $now WHERE ID = $id",
                ("$name", name), ("$brief", brief), ("$json", json), ("$now", now), ("$id", saved.Id));
            AuditTrail.RecordChanges(tx, ScenarioEntity, Key(saved.Id), [("Name", before.Name, name)], now);
            if (!string.Equals(before.Json, json, StringComparison.Ordinal))
                AuditTrail.Record(tx, ScenarioEntity, Key(saved.Id), AuditTrail.Changed, "Definition", at: now);
        }

        tx.Commit();
        saved.ModifiedAt = now;
        return saved.Id;
    }

    /// <summary>Deletes a scenario; runs keep their snapshot and lose the link. An unknown id does nothing.</summary>
    /// <exception cref="UnauthorizedAccessException">The account is neither the owner nor an administrator.</exception>
    public static void DeleteScenario(int id) =>
        Delete("SimMedScenarios", ScenarioEntity, id, tx => Db.Execute(tx, "UPDATE SimMedRuns SET ScenarioID = NULL WHERE ScenarioID = $id", ("$id", id)));

    // ------------------------------------------------------------------ saved drugs and comorbidities

    public static List<SavedDrug> Drugs() =>
        ReadAll(LibraryQuery("SimMedDrugs"), r => Owned(new SavedDrug { Drug = SimMedJson.Read<SimDrug>(r.Str(6)!) }, r));

    public static List<SavedComorbidity> SavedComorbidities() =>
        ReadAll(LibraryQuery("SimMedComorbidities"), r => Owned(new SavedComorbidity { Comorbidity = SimMedJson.Read<CustomComorbidity>(r.Str(6)!) }, r));

    /// <summary>A new key for a saved drug or comorbidity: the prefix and 12 hex characters.</summary>
    public static string NewKey() => SimDrugs.CustomPrefix + SyncUid.New()[..12];

    /// <summary>Saves a drug (a new one gets a <see cref="NewKey"/> when its key is not a custom key); returns its id.</summary>
    public static int Save(SavedDrug saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var name = Name(saved.Drug.Name);
        if (!saved.Drug.Key.StartsWith(SimDrugs.CustomPrefix, StringComparison.Ordinal)) saved.Drug = saved.Drug with { Key = NewKey() };
        saved.Drug = saved.Drug with { Name = name };
        saved.Id = SaveLibrary("SimMedDrugs", DrugEntity, saved, saved.Drug.Key, name, SimMedJson.Write(saved.Drug));
        return saved.Id;
    }

    /// <summary>Saves a comorbidity (a new one gets a <see cref="NewKey"/> when its key is not a custom key); returns its id.</summary>
    public static int Save(SavedComorbidity saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var name = Name(saved.Comorbidity.Name);
        if (!saved.Comorbidity.Key.StartsWith(Comorbidities.CustomPrefix, StringComparison.Ordinal))
            saved.Comorbidity = saved.Comorbidity with { Key = NewKey() };
        saved.Comorbidity = saved.Comorbidity with { Name = name };
        saved.Id = SaveLibrary("SimMedComorbidities", ComorbidityEntity, saved, saved.Comorbidity.Key, name, SimMedJson.Write(saved.Comorbidity));
        return saved.Id;
    }

    public static void DeleteDrug(int id) => Delete("SimMedDrugs", DrugEntity, id);

    public static void DeleteComorbidity(int id) => Delete("SimMedComorbidities", ComorbidityEntity, id);

    /// <summary>Puts the saved drugs and comorbidities into the libraries the console offers (<see cref="SimDrugs.Custom"/>, <see cref="Comorbidities.Custom"/>).</summary>
    public static void LoadLibraries()
    {
        SimDrugs.UseCustom(Drugs().Select(d => d.Drug));
        Comorbidities.UseCustom(SavedComorbidities().Select(c => c.Comorbidity));
    }

    // ------------------------------------------------------------------ runs

    /// <summary>The runs the signed-in account may see (<see cref="SimMedAccess.CanSee"/>), newest first, without their events and trend.</summary>
    public static List<SimRunRecord> Runs() => Runs(GlobalConfig.currentUser);

    public static List<SimRunRecord> Runs(User? user)
    {
        var runs = ReadAll($"""
                            SELECT r.ID, r.Uid, r.OwnerUserID, {OwnerName}, r.StartedAt, r.EndedAt, r.ScenarioID, r.ScenarioName,
                                   r.TeamLabel, r.Notes, r.DurationSeconds
                            FROM SimMedRuns r LEFT JOIN Users u ON u.ID = r.OwnerUserID
                            ORDER BY r.StartedAt DESC, r.ID DESC
                            """, r => Owned(new SimRunRecord
        {
            StartedAt = r.Date(4) ?? default, EndedAt = r.Date(5) ?? default, ScenarioId = r.Int(6), ScenarioName = r.Str(7),
            TeamLabel = r.Str(8), Notes = r.Str(9), DurationSeconds = r.Real(10) ?? 0
        }, r));
        var trainees = Trainees(runs.Select(r => r.Id));
        foreach (var run in runs) run.Trainees = trainees.TryGetValue(run.Id, out var t) ? t : [];
        return runs.Where(r => SimMedAccess.CanSee(user, r)).ToList();
    }

    /// <summary>One run in full (events, trend, scenario snapshot), or null when it doesn't exist, can't be read or the account may not see it.</summary>
    public static SimRunRecord? Run(int id)
    {
        var run = ReadAll($"""
                           SELECT r.ID, r.Uid, r.OwnerUserID, {OwnerName}, r.StartedAt, r.EndedAt, r.ScenarioID, r.ScenarioName, r.TeamLabel,
                                  r.Notes, r.DurationSeconds, r.ScenarioJson, r.PatientJson, r.EventsJson, r.TrendJson
                           FROM SimMedRuns r LEFT JOIN Users u ON u.ID = r.OwnerUserID WHERE r.ID = $id
                           """, r => Owned(new SimRunRecord
        {
            StartedAt = r.Date(4) ?? default, EndedAt = r.Date(5) ?? default, ScenarioId = r.Int(6), ScenarioName = r.Str(7),
            TeamLabel = r.Str(8), Notes = r.Str(9), DurationSeconds = r.Real(10) ?? 0,
            Scenario = r.Str(11) is { } s ? SimMedJson.Read<Scenario>(s) : null,
            Patient = SimMedJson.Read<SimPatient>(r.Str(12)!),
            Events = SimMedJson.Read<List<SimEvent>>(r.Str(13)!),
            Trend = SimMedJson.Read<SimTrend>(r.Str(14)!)
        }, r), ("$id", id)).FirstOrDefault();
        if (run is null) return null;
        run.Trainees = Trainees([id]).GetValueOrDefault(id) ?? [];
        return SimMedAccess.CanSee(GlobalConfig.currentUser, run) ? run : null;
    }

    /// <summary>
    /// Saves a finished run (new: owned by the signed-in account, with everything) or changes a saved one's team label, notes
    /// and trainees (the record of what happened never changes). Returns its id.
    /// </summary>
    public static int Save(SimRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var team = string.IsNullOrWhiteSpace(run.TeamLabel) ? null : run.TeamLabel.Trim();
        var notes = string.IsNullOrWhiteSpace(run.Notes) ? null : run.Notes.Trim();
        var now = DateTime.UtcNow;
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        if (run.Id == 0)
        {
            var owner = SimMedAccess.OwnerForNewRow();
            run.Id = (int)Db.Insert(tx, """
                                            INSERT INTO SimMedRuns (ScenarioID, ScenarioName, ScenarioJson, PatientJson, EventsJson, TrendJson, TeamLabel,
                                                                    Notes, OwnerUserID, StartedAt, EndedAt, DurationSeconds)
                                            VALUES ($scenario, $sname, $sjson, $patient, $events, $trend, $team, $notes, $owner, $start, $end, $duration)
                                            """,
                ("$scenario", run.ScenarioId), ("$sname", run.Scenario?.Name ?? run.ScenarioName),
                ("$sjson", run.Scenario is null ? null : SimMedJson.Write(run.Scenario)), ("$patient", SimMedJson.Write(run.Patient)),
                ("$events", SimMedJson.Write(run.Events)), ("$trend", SimMedJson.Write(run.Trend)), ("$team", team), ("$notes", notes),
                ("$owner", owner), ("$start", run.StartedAt), ("$end", run.EndedAt), ("$duration", run.DurationSeconds));
            AuditTrail.Record(tx, RunEntity, Key(run.Id), AuditTrail.Created, "Scenario", null, run.Scenario?.Name ?? run.ScenarioName ?? "Free run", now);
            run.OwnerUserId = owner;
            run.CreatedAt = now;
        }
        else
        {
            var before = Db.Query(tx, "SELECT OwnerUserID, TeamLabel, Notes FROM SimMedRuns WHERE ID = $id",
                r => (Owner: r.Int(0) ?? 0, Team: r.Str(1), Notes: r.Str(2)), ("$id", run.Id)).FirstOrDefault();
            if (before == default) throw new InvalidOperationException(NotFoundMessage);
            SimMedAccess.EnsureCanEdit(before.Owner);
            Db.Execute(tx, "UPDATE SimMedRuns SET TeamLabel = $team, Notes = $notes WHERE ID = $id", ("$team", team), ("$notes", notes), ("$id", run.Id));
            AuditTrail.RecordChanges(tx, RunEntity, Key(run.Id), [("TeamLabel", before.Team, team), ("Notes", before.Notes, notes)], now);
            Db.Execute(tx, "DELETE FROM SimMedRunTrainees WHERE RunID = $id", ("$id", run.Id));
        }

        var order = 0;
        foreach (var t in run.Trainees.Where(t => t.UserId is not null || !string.IsNullOrWhiteSpace(t.Name)))
            Db.Execute(tx, "INSERT INTO SimMedRunTrainees (RunID, UserID, Name, Role, SortOrder) VALUES ($run, $user, $name, $role, $order)",
                ("$run", run.Id), ("$user", t.UserId), ("$name", t.UserId is null ? t.Name?.Trim() : null),
                ("$role", string.IsNullOrWhiteSpace(t.Role) ? null : t.Role.Trim()), ("$order", order++));
        tx.Commit();
        run.TeamLabel = team;
        run.Notes = notes;
        run.ModifiedAt = now;
        return run.Id;
    }

    /// <summary>Deletes a run, its trainees and its CBT readings (SMD-09). An unknown id does nothing.</summary>
    public static void DeleteRun(int id) =>
        Delete("SimMedRuns", RunEntity, id, tx =>
        {
            Db.Execute(tx, "DELETE FROM SimMedRunTrainees WHERE RunID = $id", ("$id", id));
            Db.Execute(tx, "DELETE FROM SimMedRunReadings WHERE RunID = $id", ("$id", id));
            TimeEntries.DeleteFor(tx, "SimMedRuns", "ID = $id", ("$id", id));   // SMD.13 rotation times (shared block 20)
        });

    /// <summary>Every account by display name, for linking a trainee.</summary>
    public static List<(int Id, string Name)> Accounts() =>
        Db.Query($"SELECT u.ID, {OwnerName} FROM Users u ORDER BY 2 COLLATE NOCASE", r => (r.Int(0) ?? 0, r.Str(1) ?? string.Empty));

    // ---- for the console: a page opened without a database (a preview, a console test) gets the built-ins and empty lists

    /// <summary><see cref="LoadLibraries"/>, or the built-ins alone when there is no database to read.</summary>
    public static void LoadLibrariesIfAny()
    {
        try
        {
            LoadLibraries();
        }
        catch (SqliteException)
        {
            SimDrugs.UseCustom([]);
            Comorbidities.UseCustom([]);
        }
    }

    /// <summary><see cref="Accounts"/>, or none when there is no database to read.</summary>
    public static List<(int Id, string Name)> AccountsIfAny() => OrEmpty(Accounts);

    /// <summary><see cref="Scenarios"/>, or none when there is no database to read.</summary>
    public static List<SavedScenario> ScenariosIfAny() => OrEmpty(Scenarios);

    public static List<SavedDrug> DrugsIfAny() => OrEmpty(Drugs);

    public static List<SavedComorbidity> ComorbiditiesIfAny() => OrEmpty(SavedComorbidities);

    /// <summary><see cref="Runs()"/>, or none when there is no database to read.</summary>
    public static List<SimRunRecord> RunsIfAny() => OrEmpty(Runs);

    private static List<T> OrEmpty<T>(Func<List<T>> read)
    {
        try
        {
            return read();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    // ------------------------------------------------------------------ helpers

    private static Dictionary<int, List<SimRunTrainee>> Trainees(IEnumerable<int> runIds)
    {
        var ids = runIds.ToList();
        if (ids.Count == 0) return [];
        return Db.Query($"""
                         SELECT t.RunID, t.UserID, t.Name, t.Role, {OwnerName}
                         FROM SimMedRunTrainees t LEFT JOIN Users u ON u.ID = t.UserID
                         WHERE t.RunID IN ({string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)))})
                         ORDER BY t.RunID, t.SortOrder
                         """, r => (Run: r.Int(0) ?? 0, Trainee: new SimRunTrainee(r.Int(1), r.Str(2), r.Str(3))
        {
            DisplayName = r.Int(1) is not null && r.Str(4) is { Length: > 0 } account ? account : r.Str(2) ?? string.Empty
        }))
            .GroupBy(x => x.Run).ToDictionary(g => g.Key, g => g.Select(x => x.Trainee).ToList());
    }

    private static string LibraryQuery(string table) => $"""
                                                         SELECT s.ID, s.Uid, s.OwnerUserID, {OwnerName}, s.CreatedAt, s.ModifiedAt, s.DefinitionJson
                                                         FROM {table} s LEFT JOIN Users u ON u.ID = s.OwnerUserID
                                                         ORDER BY s.Name COLLATE NOCASE, s.ID
                                                         """;

    private static int SaveLibrary(string table, string entity, SimMedOwned saved, string key, string name, string json)
    {
        var now = DateTime.UtcNow;
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        if (saved.Id == 0)
        {
            var owner = SimMedAccess.OwnerForNewRow();
            saved.Id = (int)Db.Insert(tx, $"""
                                               INSERT INTO {table} (Key, Name, DefinitionJson, OwnerUserID, CreatedAt, ModifiedAt)
                                               VALUES ($key, $name, $json, $owner, $now, $now)
                                               """, ("$key", key), ("$name", name), ("$json", json), ("$owner", owner), ("$now", now));
            AuditTrail.Record(tx, entity, Key(saved.Id), AuditTrail.Created, "Name", null, name, now);
            saved.OwnerUserId = owner;
            saved.CreatedAt = now;
        }
        else
        {
            var before = Existing(tx, table, saved.Id);
            SimMedAccess.EnsureCanEdit(before.Owner);
            Db.Execute(tx, $"UPDATE {table} SET Name = $name, DefinitionJson = $json, ModifiedAt = $now WHERE ID = $id",
                ("$name", name), ("$json", json), ("$now", now), ("$id", saved.Id));
            AuditTrail.RecordChanges(tx, entity, Key(saved.Id), [("Name", before.Name, name)], now);
            if (!string.Equals(before.Json, json, StringComparison.Ordinal))
                AuditTrail.Record(tx, entity, Key(saved.Id), AuditTrail.Changed, "Definition", at: now);
        }

        tx.Commit();
        saved.ModifiedAt = now;
        return saved.Id;
    }

    private static (int Owner, string? Name, string? Json) Existing(SqliteTransaction tx, string table, int id)
    {
        var row = Db.Query(tx, $"SELECT OwnerUserID, Name, DefinitionJson FROM {table} WHERE ID = $id",
            r => (Owner: r.Int(0) ?? 0, Name: r.Str(1), Json: r.Str(2)), ("$id", id)).FirstOrDefault();
        return row.Name is null ? throw new InvalidOperationException(NotFoundMessage) : row;
    }

    private static void Delete(string table, string entity, int id, Action<SqliteTransaction>? before = null)
    {
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var owner = Db.Query(tx, $"SELECT OwnerUserID FROM {table} WHERE ID = $id", r => r.Int(0), ("$id", id)).FirstOrDefault();
        if (owner is null) return;
        SimMedAccess.EnsureCanDelete(owner.Value);
        before?.Invoke(tx);
        Db.Execute(tx, $"DELETE FROM {table} WHERE ID = $id", ("$id", id));
        AuditTrail.Record(tx, entity, Key(id), AuditTrail.Deleted);
        tx.Commit();
    }

    private static string Name(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new ArgumentException(EmptyNameMessage);
        if (trimmed.Length > MaxNameLength) throw new ArgumentException(LongNameMessage);
        return trimmed;
    }

    private static T Owned<T>(T row, SqliteDataReader r) where T : SimMedOwned
    {
        row.Id = r.Int(0) ?? 0;
        row.Uid = r.Str(1);
        row.OwnerUserId = r.Int(2) ?? 0;
        row.OwnerName = r.Str(3) ?? string.Empty;
        if (row is not SimRunRecord)
        {
            row.CreatedAt = r.Date(4) ?? default;
            row.ModifiedAt = r.Date(5) ?? default;
        }

        return row;
    }

    // A row this version can't read is skipped (a newer Olympus wrote it), so one bad row never empties a list.
    private static List<T> ReadAll<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters) where T : class =>
        Db.Query(sql, r =>
        {
            try
            {
                return map(r);
            }
            catch (JsonException)
            {
                return null;
            }
        }, parameters).OfType<T>().ToList();

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
