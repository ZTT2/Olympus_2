using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What the suite steps of <see cref="DatabaseSchema.EnsureCreated(bool)"/> did.</summary>
public enum SeedOutcome
{
    /// <summary>The 14 suites, the "Imported protocols" release and the back-fill were written.</summary>
    Seeded,

    /// <summary>The marker was already set; nothing changed.</summary>
    AlreadySeeded,

    /// <summary>A new database: the markers were written and nothing else, so it starts with no suite, release or report template (D380).</summary>
    StartedEmpty,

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
/// the practice default (spec §2.3). A new database gets none of it and starts empty (D380, <see cref="GetsBuiltIns"/>). <c>App</c> calls <see cref="PrepareStartup"/> and then
/// <see cref="DatabaseSchema.EnsureCreated(bool)"/>, so a database with test sessions is backed up first.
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

    /// <summary>True only in the test run, where most tests need a seeded new database. The app never seeds one (<see cref="GetsBuiltIns"/>).</summary>
    internal static bool SeedNewDatabases { get; set; }

    /// <summary>Set at start-up and updated by the seed; <see cref="DatabaseSchema.SuiteSeedPending"/> is its source.</summary>
    public static SeedState State { get; private set; } = new(false, null);

    /// <summary>The result of the latest <see cref="Run"/>.</summary>
    public static SeedResult? LastResult { get; private set; }

    /// <summary>The differences the latest self-check logged, one line each (tests read them).</summary>
    internal static IReadOnlyList<string> LastSelfCheck { get; private set; } = Array.Empty<string>();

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
            LastSelfCheck = Array.Empty<string>();
            DatabaseSchema.SetSuiteSeedPendingCache(null);
            PracticeDefaults.ResetState();
        }
    }

    // ------------------------------------------------------------------ start-up

    /// <summary>
    /// The start-up decision of spec §2.3: reads <see cref="DatabaseSchema.SuiteSeedPending"/> once, takes (or
    /// reuses) the before-upgrade backup when a seed is pending in the desktop lifetime, and returns the
    /// <c>includeSuites</c> value for <see cref="DatabaseSchema.EnsureCreated(bool)"/>: false when the backup
    /// failed (the upgrade is postponed). Headless runs and tests take no backup.
    /// </summary>
    /// <remarks>
    /// An installation that already went through the suite seed but not the practice defaults (<see cref="PracticeDefaults.Pending"/>) is
    /// backed up too; when that backup fails only the practice defaults are postponed, and testing goes on with the current release.
    /// </remarks>
    public static bool PrepareStartup(bool desktopLifetime, DateTime now)
    {
        var pending = DatabaseSchema.SuiteSeedPending();
        State = new SeedState(pending, null);
        PracticeDefaults.ResetState();
        if (!desktopLifetime) return true;
        if (pending) return TryBackupBeforeUpgrade(now);
        if (PracticeDefaults.Pending()) PracticeDefaults.TryBackupBeforeUpgrade(now);
        return true;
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
    /// so a copy of another database file is never taken for this one.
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
    public static BackupInfo? FindPendingUpgradeBackup() =>
        LiveHasSuiteTables() ? FindBeforeUpgradeCopy(copy => AppSettings.Get(copy, AppSettings.SuiteSeedCompleted) is null) : null;

    /// <summary>The newest valid before-upgrade copy of this database file whose (read-only) connection satisfies <paramref name="isPendingCopy"/>.</summary>
    internal static BackupInfo? FindBeforeUpgradeCopy(Func<SqliteConnection, bool> isPendingCopy)
    {
        var prefix = UpgradePrefix();
        return BackupService.GetBackups()
            .Where(b => b.FileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(b => IsPreUpgradeCopy(b, isPendingCopy));
    }

    private static bool LiveHasSuiteTables()
    {
        if (!File.Exists(GlobalConfig.currentDBPath)) return false;
        using var connection = Db.Open();
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TestSuites'") > 0;
    }

    private static bool IsPreUpgradeCopy(BackupInfo backup, Func<SqliteConnection, bool> isPendingCopy)
    {
        if (!BackupService.Validate(backup.Path).IsValid) return false;
        var key = DatabaseEncryption.IsPlainFile(backup.Path) ? null : GlobalConfig.databaseKey;
        using var connection = Db.Open(Db.ConnectionStringFor(backup.Path, key, readOnly: true, pooling: false));
        return isPendingCopy(connection);
    }

    /// <summary>
    /// The administrator's <b>Try again</b>: makes sure a before-upgrade backup exists (taking one first when
    /// none does, and stopping, still postponed, when that fails), then runs the schema and the seed. On
    /// success the cached pending answer and <see cref="State"/> are cleared in the same run.
    /// </summary>
    public static SeedResult TryAgain(DateTime now)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set up the test suites.");
        if (!State.Pending && PracticeDefaults.Pending())
        {
            // Only the practice defaults are left: their own backup, and the suite seed stays done whatever happens.
            if (!PracticeDefaults.TryBackupBeforeUpgrade(now))
                return LastResult = new SeedResult(SeedOutcome.Postponed, PracticeDefaults.PostponedReason);
            DatabaseSchema.EnsureCreated(includeSuites: true);
            return PracticeDefaults.LastResult ?? new SeedResult(SeedOutcome.Failed, "The practice defaults did not run.");
        }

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
            // A joining database seeds nothing until its first full pull (D166): the server's suites, templates and
            // practice defaults arrive with their Uids, and a seed made here first would be a second copy of them.
            if (SyncStore.IsJoinPending(connection)) return new SeedResult(SeedOutcome.Postponed, "Waiting for the first sync of a joining database.");
            if (AppSettings.Get(connection, AppSettings.SuiteSeedCompleted) is not null)
            {
                ReportTemplateManager.SeedStandard(connection);
                PracticeDefaults.Run(connection);
                return Finish(new SeedResult(SeedOutcome.AlreadySeeded));
            }

            if (!GetsBuiltIns(connection))
            {
                StartEmpty(connection);
                return Finish(new SeedResult(SeedOutcome.StartedEmpty));
            }

            var plan = ImportPlan.Build();
            Dictionary<string, int> versionIds;
            using (var transaction = Db.BeginWrite(connection))
            {
                versionIds = Seed(transaction, plan);
                transaction.Commit();
            }

            foreach (var fallback in plan.Entries.Where(e => e.FallbackReason is not null))
                LogService.Warn($"{fallback.File}: {fallback.FallbackReason}; the built-in protocol was imported instead");
            RunSelfCheck(plan, versionIds);
            ReportTemplateManager.SeedStandard(connection);
            var result = Finish(new SeedResult(SeedOutcome.Seeded));
            // The practice suites become version 2 and the practice default; a failure there leaves this seed done.
            PracticeDefaults.Run(connection);
            return result;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Test suites could not be set up", e);
            RememberError(e.Message);
            return Finish(new SeedResult(SeedOutcome.Failed, e.Message));
        }
    }

    /// <summary>
    /// Whether a database with no <c>SuiteSeedCompleted</c> marker gets the built-in suites and report templates (D380). They are one
    /// practice's own, so a new database does not: only one connected to that practice's sync server (whose records normally bring them
    /// already, markers included), or one with test sessions from before suites, which need their version 1 to be read.
    /// </summary>
    internal static bool GetsBuiltIns(SqliteConnection connection) =>
        SeedNewDatabases || IsOnPracticeServer(connection)
        || Db.ScalarLong(connection, "SELECT COUNT(*) FROM (SELECT 1 FROM TestSessions LIMIT 1)") > 0;

    /// <summary>True when the database is connected to the sync server of the practice the built-in suites belong to.</summary>
    internal static bool IsOnPracticeServer(SqliteConnection connection) =>
        SyncSettings.Normalise(SyncStore.GetState(connection, SyncSettings.ServerAddressKey), out var address) is null
        && SyncSettings.Normalise(SyncServerSignIn.DefaultServer, out var practice) is null
        && address is not null && address == practice;

    /// <summary>
    /// A new database's suite step: every marker of the built-in suites, practice defaults and Standard template, and no row of them.
    /// All markers are written, so neither a later start nor an older Olympus on the same sync server adds them.
    /// </summary>
    private static void StartEmpty(SqliteConnection connection)
    {
        using var transaction = Db.BeginWrite(connection);
        AppSettings.Set(transaction, AppSettings.SuiteSeedCompleted, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        AppSettings.Set(transaction, ReportTemplateManager.SeedCompletedKey, PracticeDefaults.NotShipped);
        PracticeDefaults.MarkNotShipped(transaction);
        AppSettings.Remove(transaction, AppSettings.SuiteSeedLastError);
        transaction.Commit();
        LogService.Info("New database: no built-in test suites or report templates were added");
    }

    private static SeedResult Finish(SeedResult result)
    {
        lock (Gate)
        {
            LastResult = result;
            if (result.Outcome is SeedOutcome.Seeded or SeedOutcome.AlreadySeeded or SeedOutcome.StartedEmpty)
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
        ReportTemplateManager.CreateTables(connection);
        foreach (var table in new[] { "ReleaseItems", "TestSessions" })
            Db.EnsureColumns(connection, table, ("TemplateVersionID", "INTEGER"));
        TestLibrary.CreateTable(connection);
        Db.EnsureColumns(connection, "TestSessions",
            ("SuiteVersionID", "INTEGER"), ("ReleaseID", "INTEGER"), ("OverrideMake", "TEXT"),
            ("OverrideModel", "TEXT"), ("AssignmentSource", "TEXT"), ("ReportTemplate", "TEXT"),
            ("UnitAttributes", "TEXT"));
        // WP-69 (D139): the formula rules a test session was saved with; NULL, the original rules, for every existing row.
        Db.EnsureColumns(connection, "TestSessions", ("FormulaRules", "INTEGER"));

        // The new tables get their Uid column, index and trigger before the seed writes a row.
        SyncStore.EnsureSchema(connection);
    }

    /// <summary>Steps 3 and 4 inside one transaction: suites, v1, release, default, back-fill, audit, marker.</summary>
    private static Dictionary<string, int> Seed(SqliteTransaction t, ImportPlan plan)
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
        return versionIds;
    }

    /// <summary>
    /// Step 4: every unlinked session whose unit type is one of the 14 modalities gets v1 (source <c>legacy</c>;
    /// release and template stay null). Sessions of an unknown or empty unit type stay unlinked with source
    /// <c>legacy</c> and are read with the legacy reader.
    /// </summary>
    private static void BackFill(SqliteTransaction t, Dictionary<string, int> versionIds, DateTime now)
    {
        var rows = Db.Query(t, "SELECT ID, UnitType FROM TestSessions WHERE SuiteVersionID IS NULL AND Status <> 'Imported' ORDER BY ID",
            reader => (Id: reader.GetInt64(0), UnitType: reader.IsDBNull(1) ? string.Empty : reader.GetString(1)));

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

    /// <summary>
    /// Step 7, after the commit and changing no data: re-evaluates every Complete test session linked to version 1
    /// and logs each stored value or result status that version 1 doesn't reproduce at stored precision. The seed
    /// has already succeeded, so a problem here is only logged and never fails start-up.
    /// </summary>
    private static void RunSelfCheck(ImportPlan plan, Dictionary<string, int> versionIds)
    {
        var differences = new List<string>();
        var checkedSessions = 0;
        try
        {
            var entries = plan.Entries.ToDictionary(e => versionIds[e.Modality]);
            List<int> sessionIds;
            using (var connection = Db.Open())
                sessionIds = Db.Query(connection, "SELECT ID FROM TestSessions WHERE Status = $s AND SuiteVersionID IS NOT NULL ORDER BY ID",
                    r => r.Int(0) ?? 0, ("$s", TestSession.Complete));

            foreach (var sessionId in sessionIds)
            {
                try
                {
                    if (TestManager.GetSession(sessionId) is not { SuiteVersionId: { } versionId } session ||
                        !entries.TryGetValue(versionId, out var entry)) continue;
                    differences.AddRange(CheckSession(session, entry));
                    checkedSessions++;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    LogService.Warn($"Suite self-check: session {sessionId.ToString(CultureInfo.InvariantCulture)} could not be checked", e);
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("Suite self-check could not finish", e);
        }

        foreach (var difference in differences) LogService.Warn(difference);
        LastSelfCheck = differences;
        LogService.Info($"Suite self-check: {checkedSessions.ToString(CultureInfo.InvariantCulture)} completed test sessions checked, " +
                        $"{differences.Count.ToString(CultureInfo.InvariantCulture)} differences");
    }

    /// <summary>One line for each stored result of the test session that version 1 doesn't reproduce.</summary>
    private static IEnumerable<string> CheckSession(TestSession session, Entry entry)
    {
        var values = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
        var notPerformed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var result in session.Results)
        {
            values[result.TestId] = result.Inputs;
            if (result.Status == TestStatus.NotPerformed) notPerformed.Add(result.TestId);
        }

        // A stored test session from before suites keeps the original formula rules (WP-69).
        var evaluated = SuiteTestEvaluator.EvaluateSuite(entry.Definition.Tests, entry.Definition.Constants, values, notPerformed, rules: FormulaRuleSet.Original)
            .ToDictionary(e => e.TestId, StringComparer.Ordinal);
        var prefix = $"Suite self-check: session {session.Id!.Value.ToString(CultureInfo.InvariantCulture)} " +
                     $"(protocol version {session.ProtocolVersion.ToString(CultureInfo.InvariantCulture)}, " +
                     $"imported version {entry.ProtocolVersion.ToString(CultureInfo.InvariantCulture)})";
        foreach (var stored in session.Results)
        {
            var now = evaluated.GetValueOrDefault(stored.TestId);
            if (now is not null && SameStored(stored.ResultValue, now.StoredValue) && stored.Status == now.Evaluation.Status) continue;
            yield return $"{prefix} test {stored.TestId}: stored {Show(stored.ResultValue)} {stored.Status}, " +
                         $"v1 gives {(now is null ? "nothing (the test isn't in version 1)" : $"{Show(now.StoredValue)} {now.Evaluation.Status}")}";
        }
    }

    /// <summary>Equal at stored precision; the margin only absorbs floating-point noise (stored values have at most 8 decimals).</summary>
    private static bool SameStored(double? a, double? b) =>
        a is { } x && b is { } y ? Math.Abs(x - y) <= 1e-9 : a is null && b is null;

    private static string Show(double? value) => value?.ToString("0.########", CultureInfo.InvariantCulture) ?? "none";

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ what to import

    private sealed record Entry(string Modality, string File, string Name, string? Description, SuiteDefinition Definition,
        string Source, string? FallbackReason, int ProtocolVersion);

    /// <summary>The effective protocols (one per modality) mapped to definitions, built before the transaction opens.</summary>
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
                    reason, protocol.Version));
            }

            return plan;
        }
    }
}
