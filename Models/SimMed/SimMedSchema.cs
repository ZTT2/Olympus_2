using Olympus_2.Data;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The tables of Sim Med storage (D152), created by <see cref="DatabaseSchema.EnsureCreated(bool)"/> before the sync schema
/// step. Additive and idempotent (architecture §5.3). Every table gets its <c>Uid</c> from <c>SyncStore</c>. All are read
/// and written only by <see cref="SimMedStore"/>. <c>OwnerUserID</c> is the account that made the row: it decides who may
/// delete it and, for a client account, which rows it may change and push (§10.2).
/// </summary>
public static class SimMedSchema
{
    public static void CreateTables()
    {
        using var c = Db.Open();
        // A saved scenario: the Scenario JSON (patient, baseline, phases) and its name and brief for the list.
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedScenarios (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Name  TEXT NOT NULL,
                          Brief  TEXT,
                          DefinitionJson  TEXT NOT NULL,
                          OwnerUserID  INTEGER NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        // Saved drugs and comorbidities: added to the built-in libraries. Key is the stable library key (custom-...).
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedDrugs (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Key  TEXT NOT NULL UNIQUE,
                          Name  TEXT NOT NULL,
                          DefinitionJson  TEXT NOT NULL,
                          OwnerUserID  INTEGER NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedComorbidities (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Key  TEXT NOT NULL UNIQUE,
                          Name  TEXT NOT NULL,
                          DefinitionJson  TEXT NOT NULL,
                          OwnerUserID  INTEGER NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        // A finished sim run: the scenario as it was run (snapshot), the patient at the start, the event log and the
        // 1 s trend with the rhythm. ScenarioID is cleared when the scenario is deleted; the snapshot stays.
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedRuns (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          ScenarioID  INTEGER,
                          ScenarioName  TEXT,
                          ScenarioJson  TEXT,
                          PatientJson  TEXT NOT NULL,
                          EventsJson  TEXT NOT NULL,
                          TrendJson  TEXT NOT NULL,
                          TeamLabel  TEXT,
                          Notes  TEXT,
                          OwnerUserID  INTEGER NOT NULL,
                          StartedAt  TEXT NOT NULL,
                          EndedAt  TEXT NOT NULL,
                          DurationSeconds  REAL NOT NULL);
                      """);
        // The people on a run: an Olympus account when they have one (UserID), else a typed name; each with a role.
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedRunTrainees (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          RunID  INTEGER NOT NULL,
                          UserID  INTEGER,
                          Name  TEXT,
                          Role  TEXT,
                          SortOrder  INTEGER NOT NULL);
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimMedRunTrainees_Run ON SimMedRunTrainees (RunID)");
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimMedRunTrainees_User ON SimMedRunTrainees (UserID)");
        // SMD-09: a CBT item to read before the next session, per missed or late expectation of a saved run (SyncSchema 32).
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimMedRunReadings (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          RunID  INTEGER NOT NULL,
                          ActionKey  TEXT NOT NULL,
                          NodeID  INTEGER,
                          SortOrder  INTEGER NOT NULL);
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimMedRunReadings_Run ON SimMedRunReadings (RunID)");
    }
}
