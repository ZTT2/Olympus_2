using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What the suite steps of <see cref="DatabaseSchema.EnsureCreated(bool)"/> did.</summary>
public enum SeedOutcome
{
    /// <summary>The 14 suites, the "Imported protocols" release and the back-fill were written.</summary>
    Seeded,

    /// <summary>The marker was already set; nothing changed.</summary>
    AlreadySeeded,

    /// <summary>The seed failed and rolled back; the next start (or Try again) retries.</summary>
    Failed,

    /// <summary>Try again could not take the before-upgrade backup, so nothing was changed.</summary>
    Postponed
}

public sealed record SeedResult(SeedOutcome Outcome, string? Error = null);

/// <summary>
/// The in-memory view of the suite upgrade. <see cref="Pending"/> is true while the seed hasn't completed;
/// <see cref="PostponedReason"/> is the backup error while the seed is postponed (no suite table exists then, so
/// nothing can be read from the database).
/// </summary>
public sealed record SeedState(bool Pending, string? PostponedReason);

/// <summary>
/// First start-up after the upgrade: backs the database up, creates the suite tables and imports the 14
/// effective test protocols as published version 1 of each suite, in one release, "Imported protocols", made
/// the practice default (spec §2.3). Built and tested against <c>TestDatabase</c> only in Step 2:
/// <see cref="DatabaseSchema.EnsureCreated(bool)"/> defaults to no suites and nothing calls
/// <see cref="PrepareStartup"/> yet (Step 5 wires it).
/// </summary>
public static class SuiteSeeder
{
    public const string ImportedReleaseName = "Imported protocols";
    public const string SystemUser = "system";

    /// <summary>
    /// The date a seeded row carries as created / published (the date of the commit that added deterministic seeds,
    /// design OLY-19 §4.5). A fixed value, so two installations that seed the same row write the same payload and
    /// the sync server accepts the second copy as already present.
    /// </summary>
    public static readonly DateTime SeedDate = new(2026, 11, 8, 0, 0, 0, DateTimeKind.Utc);

    private static readonly object Gate = new();

    /// <summary>Set at start-up and updated by the seed; <see cref="DatabaseSchema.SuiteSeedPending"/> is its source.</summary>
    public static SeedState State { get; private set; } = new(false, null);

    /// <summary>The result of the latest <see cref="Run"/>.</summary>
    public static SeedResult? LastResult { get; private set; }

    /// <summary>The message of the last seed failure (kept in the database), or null.</summary>
    public static string? LastError => AppSettings.Get(AppSettings.SuiteSeedLastError);

    /// <summary>Modalities whose local protocol file couldn't be imported (the built-in one was used), or none.</summary>
    public static IReadOnlyList<string> Fallbacks =>
        (AppSettings.Get(AppSettings.SuiteSeedFallbacks) ?? string.Empty)
        .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Forgets the in-memory state and the cached pending answer (tests; a new database).</summary>
    internal static void ResetState()
    {
        lock (Gate)
        {
            State = new SeedState(false, null);
            LastResult = null;
            DatabaseSchema.SetSuiteSeedPendingCache(null);
        }
    }

    // ------------------------------------------------------------------ start-up

    /// <summary>
    /// The start-up decision of spec §2.3: reads <see cref="DatabaseSchema.SuiteSeedPending"/> once, takes (or
    /// reuses) the before-upgrade backup when a seed is pending in the desktop lifetime, and returns the
    /// <c>includeSuites</c> value for <see cref="DatabaseSchema.EnsureCreated(bool)"/>: false when the backup
    /// failed (the upgrade is postponed). Headless runs and tests take no backup.
    /// </summary>
    public static bool PrepareStartup(bool desktopLifetime, DateTime now)
    {
        var pending = DatabaseSchema.SuiteSeedPending();
        State = new SeedState(pending, null);
        return !(desktopLifetime && pending) || TryBackupBeforeUpgrade(now);
    }

    /// <summary>
    /// Takes the copy that protects the database before any schema change, or reuses the one already taken for
    /// this pending upgrade, so a seed that keeps failing doesn't pile up a copy per start. Returns false (and
    /// logs <c>[ERROR]</c>) when the backup fails; <see cref="State"/> then holds the reason.
    /// </summary>
    public static bool TryBackupBeforeUpgrade(DateTime now)
    {
        try
        {
            if (FindPendingUpgradeBackup() is { } existing)
                LogService.Info($"Reusing {existing.FileName}, the backup taken before the test-suite upgrade");
            else
                BackupService.CreateBackup(UpgradePrefix(), now);
            State = new SeedState(true, null);
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Backup before the test-suite upgrade failed; the upgrade is postponed", e);
            State = new SeedState(true, e.Message);
            return false;
        }
    }

    /// <summary>
    /// The name prefix of this database's before-upgrade copies: the shared prefix plus the database file name,
    /// so <c>Olympus2.db</c> and <c>Olympus2_Test.db</c> never take each other's copy.
    /// </summary>
    internal static string UpgradePrefix() =>
        BackupService.BeforeUpgradePrefix + Path.GetFileNameWithoutExtension(GlobalConfig.currentDBPath) + " ";

    /// <summary>
    /// The newest before-upgrade backup that can be reused for this pending upgrade: it was taken from this
    /// database file (the name has the file name), it is a valid copy with no <c>SuiteSeedCompleted</c> marker,
    /// and the live database already has the suite tables. Those tables exist only after a backup succeeded,
    /// so a live database without them (a first attempt, or a restore after an earlier upgrade) gets a new
    /// copy instead of a stale one. It is found from the Backups folder, so it survives a restart.
    /// </summary>
    public static BackupInfo? FindPendingUpgradeBackup()
    {
        if (!LiveHasSuiteTables()) return null;
        var prefix = UpgradePrefix();
        return BackupService.GetBackups()
            .Where(b => b.FileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(IsPreUpgradeCopy);
    }

    private static bool LiveHasSuiteTables()
    {
        if (!File.Exists(GlobalConfig.currentDBPath)) return false;
        using var connection = Db.Open();
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TestSuites'") > 0;
    }

    private static bool IsPreUpgradeCopy(BackupInfo backup)
    {
        if (!BackupService.Validate(backup.Path).IsValid) return false;
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = backup.Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        connection.Open();
        return AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is null;
    }

    /// <summary>
    /// The administrator's <b>Try again</b>: makes sure a before-upgrade backup exists (taking one first when
    /// none does, and stopping, still postponed, when that fails), then runs the schema and the seed. On
    /// success the cached pending answer and <see cref="State"/> are cleared in the same run.
    /// </summary>
    public static SeedResult TryAgain(DateTime now)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set up the test suites.");
        if (!TryBackupBeforeUpgrade(now))
            return LastResult = new SeedResult(SeedOutcome.Postponed, State.PostponedReason);
        LastResult = null;
        DatabaseSchema.EnsureCreated(includeSuites: true);
        return LastResult ?? new SeedResult(SeedOutcome.Failed, "The seed did not run.");
    }

    // ------------------------------------------------------------------ the seed

    /// <summary>
    /// The suite steps (spec §2.3), idempotent and guarded by <c>AppSettings['SuiteSeedCompleted']</c>. Never
    /// throws: a failure rolls the seed back, is logged and stored in <c>SuiteSeedLastError</c>, and the next
    /// start retries.
    /// </summary>
    public static SeedResult Run()
    {
        try
        {
            using var connection = Db.Open();
            CreateSuiteSchema(connection);
            if (AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is not null)
                return Finish(new SeedResult(SeedOutcome.AlreadySeeded));

            var plan = ImportPlan.Build();
            using (var transaction = connection.BeginTransaction())
            {
                Seed(transaction, plan);
                transaction.Commit();
            }

            foreach (var fallback in plan.Entries.Where(e => e.FallbackReason is not null))
                LogService.Warn($"{fallback.File}: {fallback.FallbackReason}; the built-in protocol was imported instead");
            return Finish(new SeedResult(SeedOutcome.Seeded));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Test suites could not be set up", e);
            RememberError(e.Message);
            return Finish(new SeedResult(SeedOutcome.Failed, e.Message));
        }
    }

    private static SeedResult Finish(SeedResult result)
    {
        lock (Gate)
        {
            LastResult = result;
            if (result.Outcome is SeedOutcome.Seeded or SeedOutcome.AlreadySeeded)
            {
                State = new SeedState(false, null);
                DatabaseSchema.SetSuiteSeedPendingCache(false);
            }
        }

        return result;
    }

    /// <summary>Written outside the rolled-back transaction; if even that fails the log has the cause.</summary>
    private static void RememberError(string message)
    {
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, AppSettings.SuiteSeedLastError, message);
        }
        catch (Exception e) when (e is SqliteException or IOException)
        {
            LogService.Warn("Could not store the test-suite seed error", e);
        }
    }

    /// <summary>Step 1: the tables, indexes and columns (additive; harmless if the seed later fails).</summary>
    internal static void CreateSuiteSchema(SqliteConnection connection)
    {
        Db.Execute(connection, AppSettings.TableSql);
        SuiteManager.CreateTables(connection);
        ReleaseManager.CreateTables(connection);
        foreach (var (column, type) in new[]
                 {
                     ("SuiteVersionID", "INTEGER"), ("ReleaseID", "INTEGER"), ("OverrideMake", "TEXT"),
                     ("OverrideModel", "TEXT"), ("AssignmentSource", "TEXT"), ("ReportTemplate", "TEXT")
                 })
            if (!Db.HasColumn(connection, "TestSessions", column))
                Db.Execute(connection, $"ALTER TABLE TestSessions ADD COLUMN {column} {type}");

        // The new tables get their Uid column, index and trigger before the seed writes a row.
        SyncStore.EnsureSchema(connection);
    }

    /// <summary>Steps 3 and 4 inside one transaction: suites, v1, release, default, back-fill, audit, marker.</summary>
    private static void Seed(SqliteTransaction t, ImportPlan plan)
    {
        var now = DateTime.UtcNow;
        var seedDate = SeedDate;   // the seeded rows' own dates; the audit entries and the marker keep the real time
        var versionIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in plan.Entries)
        {
            var json = entry.Definition.ToJson();
            var suiteId = SuiteManager.InsertSuite(t, new TestSuite
            {
                Modality = entry.Modality, Name = entry.Name, Description = entry.Description, CreatedDate = seedDate, CreatedBy = SystemUser
            }, SyncStore.SuiteUid(entry.Modality));
            var versionId = SuiteManager.InsertVersion(t, new SuiteVersion
            {
                SuiteId = suiteId, VersionNumber = 1, State = SuiteStates.Published,
                SchemaVersion = SuiteDefinition.CurrentSchemaVersion, Definition = json, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(json)),
                ChangeNote = entry.Source, Source = entry.Source, CreatedDate = seedDate, CreatedBy = SystemUser, ModifiedDate = seedDate,
                PublishedDate = seedDate, PublishedBy = SystemUser
            }, SyncStore.SuiteVersionUid(entry.Modality, 1));
            versionIds[entry.Modality] = versionId;
            AuditTrail.Record(t, "TestSuiteVersion", Id(versionId), "Published", "Source", null, entry.Source, now, SystemUser);
        }

        var releaseId = ReleaseManager.InsertRelease(t, new Release
        {
            Name = ImportedReleaseName, State = SuiteStates.Published, ReportTemplate = Release.StandardTemplate,
            Notes = "The test protocols that were in use when test suites were introduced.",
            CreatedDate = seedDate, CreatedBy = SystemUser, PublishedDate = seedDate, PublishedBy = SystemUser
        }, SyncStore.Seeded("Releases", ImportedReleaseName));
        foreach (var (modality, versionId) in versionIds)
            ReleaseManager.InsertItem(t, new ReleaseItem { ReleaseId = releaseId, Modality = modality, SuiteVersionId = versionId });
        AuditTrail.Record(t, "Release", Id(releaseId), "Published", null, null, ImportedReleaseName, now, SystemUser);

        AppSettings.Set(t, AppSettings.DefaultReleaseId, Id(releaseId));
        AuditTrail.Record(t, "PracticeDefaultRelease", "default", AuditTrail.Changed, "ReleaseID", null, Id(releaseId), now, SystemUser);

        BackFill(t, versionIds, now);

        var fallbacks = plan.Entries.Where(e => e.FallbackReason is not null).Select(e => e.Modality).ToList();
        if (fallbacks.Count > 0) AppSettings.Set(t, AppSettings.SuiteSeedFallbacks, string.Join('|', fallbacks));
        else AppSettings.Remove(t, AppSettings.SuiteSeedFallbacks);
        AppSettings.Remove(t, AppSettings.SuiteSeedLastError);
        AppSettings.Set(t, AppSettings.SuiteSeedCompleted, now.ToString("O", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Step 4: every unlinked session whose unit type is one of the 14 modalities gets v1 (source <c>legacy</c>;
    /// release and template stay null). Sessions of an unknown or empty unit type stay unlinked with source
    /// <c>legacy</c> and are read with the legacy reader.
    /// </summary>
    private static void BackFill(SqliteTransaction t, Dictionary<string, int> versionIds, DateTime now)
    {
        var rows = new List<(long Id, string UnitType)>();
        using (var command = Db.Command(t.Connection!, "SELECT ID, UnitType FROM TestSessions WHERE SuiteVersionID IS NULL ORDER BY ID"))
        {
            command.Transaction = t;
            using var reader = command.ExecuteReader();
            while (reader.Read()) rows.Add((reader.GetInt64(0), reader.IsDBNull(1) ? string.Empty : reader.GetString(1)));
        }

        var unlinked = new List<long>();
        foreach (var (id, unitType) in rows)
        {
            if (Modalities.Normalize(unitType) is { } modality && versionIds.TryGetValue(modality, out var versionId))
                Db.Execute(t, "UPDATE TestSessions SET SuiteVersionID = $v, AssignmentSource = 'legacy' WHERE ID = $id", ("$v", versionId), ("$id", id));
            else
            {
                Db.Execute(t, "UPDATE TestSessions SET AssignmentSource = 'legacy' WHERE ID = $id", ("$id", id));
                unlinked.Add(id);
            }
        }

        if (unlinked.Count > 0)
            LogService.Warn($"{unlinked.Count.ToString(CultureInfo.InvariantCulture)} test sessions have a unit type with no test suite and stay unlinked " +
                            $"(sessions {string.Join(", ", unlinked)}); they are read with the legacy reader");
        if (rows.Count > 0)
            AuditTrail.Record(t, "TestSession", "all", AuditTrail.Changed, "SuiteVersionID", null,
                $"{(rows.Count - unlinked.Count).ToString(CultureInfo.InvariantCulture)} sessions linked to version 1", now, SystemUser);
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ what to import

    private sealed record Entry(string Modality, string File, string Name, string? Description, SuiteDefinition Definition,
        string Source, string? FallbackReason);

    /// <summary>The 14 effective protocols mapped to definitions, built before the transaction opens.</summary>
    private sealed class ImportPlan
    {
        public List<Entry> Entries { get; } = new();

        public static ImportPlan Build()
        {
            var plan = new ImportPlan();
            foreach (var modality in Modalities.All)
            {
                var file = TestProtocolService.FileNames[modality];
                var protocol = TestProtocolService.For(modality)
                               ?? throw new InvalidOperationException($"There is no test protocol for {modality}.");
                var reason = TestProtocolService.ProblemFor(modality);   // the loader already fell back to the built-in file
                LegacyMapResult? mapped = null;
                if (reason is null)
                {
                    mapped = LegacyProtocolMapper.Map(protocol);
                    reason = mapped.FailureReason;
                }

                if (reason is not null)
                {
                    protocol = TestProtocolService.Default(modality)
                               ?? throw new InvalidOperationException($"There is no built-in test protocol for {modality}.");
                    mapped = LegacyProtocolMapper.Map(protocol);
                    if (mapped.Definition is null)
                        throw new InvalidOperationException($"The built-in protocol for {modality} can't be imported: {mapped.FailureReason}");
                }

                foreach (var warning in mapped!.Warnings) LogService.Warn($"{file}: {warning}");
                var version = protocol.Version.ToString(CultureInfo.InvariantCulture);
                plan.Entries.Add(new Entry(modality, file, protocol.Name, protocol.Description, mapped.Definition!,
                    reason is null
                        ? $"Imported from {file} (protocol version {version})"
                        : $"Built-in default; {file} could not be imported: {reason}",
                    reason));
            }

            return plan;
        }
    }
}
