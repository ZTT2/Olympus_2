using Olympus_2.Data;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// The tables of phantom simulation (D90), created by <see cref="DatabaseSchema.EnsureCreated(bool)"/> before the sync
/// schema step. Additive and idempotent (architecture §5.3). <c>Phantoms</c>, <c>SimulatedUnits</c> and
/// <c>UserSimulationSettings</c> get their <c>Uid</c> from <c>SyncStore</c>; <c>SimulatedStudies</c> and
/// <c>SimulationReconstructions</c> declare their own <c>Uid</c> (written by <see cref="SimulationManager"/>) because their
/// folders are named by it. Each table is read and written only by its manager.
/// </summary>
public static class SimulationSchema
{
    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS Phantoms (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Name  TEXT NOT NULL,
                          Description  TEXT,
                          BasedOnKey  TEXT,
                          DefinitionJson  TEXT NOT NULL,
                          CreatedBy  TEXT NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimulatedUnits (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Name  TEXT NOT NULL,
                          Modality  TEXT NOT NULL,
                          BasedOnKey  TEXT,
                          SourceUnitID  INTEGER,
                          SourceLabel  TEXT,
                          ParametersJson  TEXT NOT NULL,
                          PhysicsJson  TEXT NOT NULL,
                          CreatedBy  TEXT NOT NULL,
                          ModifiedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS UserSimulationSettings (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          UserID  INTEGER NOT NULL UNIQUE,
                          Layout  TEXT NOT NULL DEFAULT 'Ribbon',
                          AutoPreview  INTEGER NOT NULL DEFAULT 1,
                          LastTab  TEXT,
                          LayoutHintSeen  INTEGER NOT NULL DEFAULT 0);
                      """);
        // At most one source per study: a study is created with exactly one (checked by SimulationManager), and deleting a
        // user-saved phantom or simulated unit clears the link while the study keeps its snapshot.
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimulatedStudies (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          Name  TEXT NOT NULL,
                          PhantomID  INTEGER,
                          BuiltInPhantomKey  TEXT,
                          PhantomSnapshotJson  TEXT NOT NULL,
                          SimulatedUnitID  INTEGER,
                          BuiltInUnitKey  TEXT,
                          UnitSnapshotJson  TEXT NOT NULL,
                          PlacementJson  TEXT NOT NULL,
                          ParametersJson  TEXT NOT NULL,
                          PhysicsJson  TEXT NOT NULL,
                          Quality  TEXT NOT NULL,
                          Seed  INTEGER NOT NULL,
                          FingerprintJson  TEXT,
                          GroupUid  TEXT,
                          GroupKind  TEXT,
                          GroupRole  TEXT,
                          Notes  TEXT,
                          State  TEXT NOT NULL,
                          Error  TEXT,
                          RawBytes  INTEGER NOT NULL DEFAULT 0,
                          IsDemo  INTEGER NOT NULL DEFAULT 0,
                          CreatedBy  TEXT NOT NULL,
                          CreatedAt  TEXT NOT NULL,
                          CompletedAt  TEXT,
                          DurationSeconds  REAL,
                          CHECK (PhantomID IS NULL OR BuiltInPhantomKey IS NULL),
                          CHECK (SimulatedUnitID IS NULL OR BuiltInUnitKey IS NULL));
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimulatedStudies_Phantom ON SimulatedStudies(PhantomID)");
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimulatedStudies_Unit ON SimulatedStudies(SimulatedUnitID)");
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimulatedStudies_Group ON SimulatedStudies(GroupUid)");
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimulationReconstructions (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          StudyID  INTEGER NOT NULL,
                          Name  TEXT NOT NULL,
                          ParametersJson  TEXT NOT NULL,
                          Path  TEXT NOT NULL,
                          IsDefault  INTEGER NOT NULL DEFAULT 0,
                          SizeBytes  INTEGER NOT NULL DEFAULT 0,
                          FileCount  INTEGER NOT NULL DEFAULT 0,
                          CreatedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimulationReconstructions_Study ON SimulationReconstructions(StudyID)");
        // One default reconstruction per study.
        Db.Execute(c, "CREATE UNIQUE INDEX IF NOT EXISTS UX_SimulationReconstructions_Default ON SimulationReconstructions(StudyID) WHERE IsDefault = 1");
    }
}
