using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>A refusal with a message for the person: wrong password, another practice, a file already applied, and so on.</summary>
public sealed class SyncFileException(string message) : Exception(message);

/// <summary>What <see cref="OfflineSyncFile.Export"/> made.</summary>
public sealed record SyncFileExport(string FileId, int Changes, byte[] Bytes);

/// <summary>What <see cref="OfflineSyncFile.ImportAsync"/> did: records applied, records left as they were here, and why.</summary>
public sealed record SyncFileImport(string FileId, int Applied, int KeptHere, int Refused, IReadOnlyList<string> Notes)
{
    public string Summary =>
        $"Applied {Applied} {(Applied == 1 ? "change" : "changes")}" +
        (KeptHere > 0 ? $"; kept this computer's version of {KeptHere} (newer here, or a change of its own waits for the sync service to judge)" : string.Empty) +
        (Refused > 0 ? $"; refused {Refused} (not allowed for this account or this kind of record)" : string.Empty) + ".";
}

/// <summary>
/// B5.25: sync by file for sites that never reach the sync service. <see cref="Export"/> writes this computer's pending sync changes
/// (those in the outbox since the last export, or all of them) into one file locked with a password
/// (<see cref="SyncFileCrypto"/>: PBKDF2-SHA256 and AES-256-GCM). <see cref="ImportAsync"/> opens such a file on another computer and
/// gives its changes to the same <see cref="SyncApplier"/> as a pull from the service, so the same rules hold: a record with a change of
/// its own waiting keeps this computer's version and the service judges it at the next push, and a record already newer here is
/// not overwritten. The applier checks no access (the service does that for a pull), so this class does it first, in
/// <see cref="Allows"/>: only staff accounts export or import; accounts, own-account rows, prices, the audit trail and administrator-only
/// settings never travel (the last only between administrators); a signed record is never changed. The file names the sync service it
/// belongs to (the <c>ServiceId</c> both computers joined) and carries a random id: a file for another practice is refused, and a
/// file already exported or applied here is refused (<c>SyncFileReceipts</c>). The computer that made the file still pushes its own
/// changes to the service, which judges them as it always does; the file only brings them to a computer on the way.
/// Not carried: deletes (they stay in the outbox until the service is reached).
/// </summary>
public static class OfflineSyncFile
{
    public const int Format = 1;
    public const string MarkKey = "FileExportMark";
    private const int MaxChanges = 200_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The save-as suggestion: "Olympus sync 2026-12-19 1430.olysync".</summary>
    public static string SuggestedName(DateTime local) => $"Olympus sync {local:yyyy-MM-dd HHmm}.olysync";

    public static bool IsStaff(int accessLevel) => accessLevel is AccessLevels.Administrator or AccessLevels.Physicist;

    /// <summary>
    /// Whether a change may travel in a file, and why not. <paramref name="localRow"/> is the record as this computer holds it now
    /// (null when it has none): a signed (locked) record is never changed by a file.
    /// </summary>
    public static string? Allows(TableDef? table, string uid, int accessLevel, JsonObject? localRow = null)
    {
        if (table is not { IsRecord: true }) return "not a record the sync catalogue knows";
        if (!IsStaff(accessLevel)) return "only staff accounts use sync files";
        if (table.IsChild) return "a part of another record";
        if (table.Name is "Users" or "AuditLog") return "accounts and the audit trail never travel in a file";
        if (table.Owner is not null || table.PrivateRows is not null || table.LocalOnlyRows is not null) return "an account's own or local rows stay where they are";
        if (table.ClientCanPush && table.HiddenFromClients) return "kept from client accounts";
        if (MoneyTables.WithPrices.Contains(table.Name, StringComparer.OrdinalIgnoreCase)) return "prices stay with the sync service's role rules";
        if (AdministratorTables.Covers(table, uid) && accessLevel != AccessLevels.Administrator) return "only an administrator changes this";
        if (localRow is not null && ConflictResolver.IsLocked(table, localRow)) return "the record is signed here";
        return null;
    }

    /// <summary>The context an import runs in: this database, this account's access level, and no connection to the service (none is made).</summary>
    public static SyncContext ContextFor(User user, string connectionString, string assetsRoot) =>
        new(connectionString, assetsRoot, new System.Net.Http.HttpClient(), new MemoryTokenStore(), DatabaseEncryption.IsEncrypted, user.AccessLevel ?? -1,
            AppSyncSetup.AppVersion, AppSyncNotifier.Instance, TimeProvider.System, AppSyncLog.Instance, SyncContext.DefaultApplyPause)
        {
            Account = user.Username
        };

    // ------------------------------------------------------------------ export

    /// <summary>
    /// Writes the pending changes of <paramref name="account"/> into a locked file. By default only those changed since the last export
    /// (the mark); <paramref name="everything"/> takes all of them. The mark moves on, and the file's id is kept as a receipt, so this
    /// computer never applies its own file.
    /// </summary>
    public static SyncFileExport Export(string connectionString, string assetsRoot, string account, int accessLevel, string password,
        bool everything = false, int iterations = SyncFileCrypto.DefaultIterations)
    {
        if (!IsStaff(accessLevel)) throw new SyncFileException("Only staff accounts make sync files.");
        if (SyncFileCrypto.PasswordProblem(password) is { } problem) throw new SyncFileException(problem);
        using var connection = Db.Open(connectionString);
        var serviceId = SyncStore.GetState(connection, SyncEngine.ServiceIdKey);
        if (string.IsNullOrEmpty(serviceId)) throw new SyncFileException("This computer has not joined a sync service, so a sync file has no practice to belong to.");
        var started = Now();
        var changes = new JsonArray();
        using (var transaction = connection.BeginTransaction())
        {
            var mark = everything ? null : SyncStore.GetState(connection, MarkKey);
            var translator = new SyncTranslator(transaction, assetsRoot);
            var pending = Db.Query(transaction,
                "SELECT TableName, RowUid, ChangedAt, BaseSeq FROM SyncOutbox WHERE State = 'Pending' AND ($mark IS NULL OR ChangedAt > $mark)" + SyncPacker.OwnRows(account) + " ORDER BY ChangedAt",
                r => (Table: r.GetString(0), Uid: r.GetString(1), At: r.GetString(2), Base: r.IsDBNull(3) ? 0L : r.GetInt64(3)),
                ("$mark", mark), ("$a", account));
            foreach (var p in pending.OrderBy(p => SyncPacker.RankOf(p.Table)).ThenBy(p => p.At, StringComparer.Ordinal))
            {
                var table = SyncSchema.Find(p.Table);
                if (Allows(table, p.Uid, accessLevel) is not null) continue;
                if (translator.Read(table!, p.Uid) is not { } payload) continue;   // gone since (a delete stays in the outbox)
                changes.Add(new JsonObject
                {
                    ["table"] = table!.Name, ["uid"] = p.Uid, ["baseSeq"] = p.Base,
                    ["changedAt"] = DateTimeOffset.TryParse(p.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at.ToString("O", CultureInfo.InvariantCulture) : p.At,
                    ["row"] = SyncPayload.Row(payload).DeepClone(), ["children"] = SyncPayload.Children(payload)?.DeepClone()
                });
            }
        }

        var fileId = Guid.NewGuid().ToString("N");
        var envelope = new JsonObject
        {
            ["format"] = Format, ["fileId"] = fileId, ["serviceId"] = serviceId, ["catalogue"] = SyncSchema.Version,
            ["exportedAt"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), ["account"] = account, ["accessLevel"] = accessLevel,
            ["device"] = SyncSettings.DeviceName(connectionString), ["changes"] = changes
        };
        var bytes = SyncFileCrypto.Seal(Encoding.UTF8.GetBytes(envelope.ToJsonString()), password, iterations);

        using var write = Db.BeginWrite(connection);
        SyncStore.SetState(write, MarkKey, started);
        Receipt(write, fileId, "Exported", account, changes.Count, 0);
        write.Commit();
        return new SyncFileExport(fileId, changes.Count, bytes);
    }

    /// <summary>The time written in the outbox's own format, so marks compare as text.</summary>
    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static void Receipt(SqliteTransaction transaction, string fileId, string direction, string? account, int applied, int skipped) =>
        Db.Execute(transaction, "INSERT INTO SyncFileReceipts (FileId, Direction, At, Account, Applied, Skipped) VALUES ($f, $d, $at, $a, $n, $s)",
            ("$f", fileId), ("$d", direction), ("$at", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$a", account), ("$n", applied), ("$s", skipped));

    // ------------------------------------------------------------------ import

    /// <summary>
    /// Opens a sync file and applies its changes through <see cref="SyncApplier"/>, as the signed-in account in
    /// <paramref name="context"/> (its <see cref="SyncContext.LocalAccessLevel"/> decides what is allowed).
    /// </summary>
    /// <exception cref="SyncFileException">Wrong password, damaged file, another practice, already applied, a run in progress.</exception>
    public static async Task<SyncFileImport> ImportAsync(SyncContext context, byte[] file, string password, CancellationToken cancel = default)
    {
        if (!IsStaff(context.LocalAccessLevel)) throw new SyncFileException("Only staff accounts apply sync files.");
        JsonObject envelope;
        try
        {
            envelope = JsonNode.Parse(SyncFileCrypto.Open(file, password)) as JsonObject ?? throw new InvalidDataException();
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new SyncFileException("The password is wrong, or the file was changed after it was made.");
        }
        catch (CryptographicException)
        {
            throw new SyncFileException("The password is wrong, or the file was changed after it was made.");
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            throw new SyncFileException(e is InvalidDataException { Message.Length: > 0 } ? e.Message : "This is not a readable Olympus sync file.");
        }

        var fileId = envelope["fileId"]?.GetValue<string>();
        var serviceId = envelope["serviceId"]?.GetValue<string>();
        if (envelope["format"]?.GetValue<int>() != Format || string.IsNullOrEmpty(fileId) || fileId.Length > 64 || string.IsNullOrEmpty(serviceId))
            throw new SyncFileException("This sync file's format is not one this version reads.");
        if ((envelope["catalogue"]?.GetValue<int>() ?? int.MaxValue) > SyncSchema.Version)
            throw new SyncFileException("This sync file was made by a newer Olympus. Update this computer first.");
        if (envelope["accessLevel"]?.GetValue<int>() is not { } madeBy || !IsStaff(madeBy))
            throw new SyncFileException("This sync file was not made by a staff account.");
        if (AppSync.Scheduler.Running) throw new SyncFileException("A sync run is in progress. Try again when it has finished.");

        using (var connection = Db.Open(context.ConnectionString))
        {
            var mine = SyncStore.GetState(connection, SyncEngine.ServiceIdKey);
            if (string.IsNullOrEmpty(mine)) throw new SyncFileException("This computer has not joined a sync service, so it cannot tell whether the file is for its practice.");
            if (!string.Equals(mine, serviceId, StringComparison.OrdinalIgnoreCase)) throw new SyncFileException("This sync file is for another practice's sync service.");
            if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncFileReceipts WHERE FileId = $f", ("$f", fileId)) > 0)
                throw new SyncFileException("This sync file was already applied (or made) on this computer.");
        }

        var list = envelope["changes"] as JsonArray ?? throw new SyncFileException("This sync file has no list of changes.");
        if (list.Count > MaxChanges) throw new SyncFileException("This sync file holds more changes than one file may.");
        var notes = new List<string>();
        var accepted = new List<PulledChange>();
        var refused = 0;
        var keptNewer = 0;
        using (var connection = Db.Open(context.ConnectionString))
        using (var transaction = connection.BeginTransaction())
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            foreach (var node in list)
            {
                if (node is not JsonObject c || c["table"]?.GetValue<string>() is not { } tableName || c["uid"]?.GetValue<string>() is not { Length: > 0 } uid
                    || c["row"] is not JsonObject row)
                {
                    refused++;
                    continue;
                }

                var table = SyncSchema.Find(tableName);
                var local = table is { IsRecord: true } ? translator.Read(table, uid) : null;
                if (Allows(table, uid, context.LocalAccessLevel, local) is { } why)
                {
                    refused++;
                    if (notes.Count < 20) notes.Add($"{tableName}: {why}");
                    continue;
                }

                // A record this computer already holds at a newer service version than the file's change was made on: the service
                // would call that a conflict, so the newer version stays (§6.3).
                var baseSeq = c["baseSeq"]?.GetValue<long>() ?? 0;
                var heldSeq = Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u", r => r.GetInt64(0), ("$t", table!.Name), ("$u", uid)).FirstOrDefault();
                if (heldSeq > baseSeq)
                {
                    keptNewer++;
                    continue;
                }

                var changedAt = DateTimeOffset.TryParse(c["changedAt"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : DateTimeOffset.UtcNow;
                accepted.Add(new PulledChange(table.Name, uid, baseSeq, SyncOp.Upsert, changedAt, envelope["account"]?.GetValue<string>(),
                    (JsonObject)row.DeepClone(), c["children"] is JsonObject kids ? (JsonObject)kids.DeepClone() : null));
            }
        }

        var applier = new SyncApplier(context) { Waiting = [] };
        await applier.ApplyAsync(accepted, cancel).ConfigureAwait(false);
        applier.SettlePulled();
        var keptLocal = applier.Waiting.Count;

        using (var connection = Db.Open(context.ConnectionString))
        using (var transaction = Db.BeginWrite(connection))
        {
            Receipt(transaction, fileId, "Applied", context.Account, applier.Applied, refused + keptNewer + keptLocal);
            transaction.Commit();
        }

        AppSync.NotifyStatusChanged();
        return new SyncFileImport(fileId, applier.Applied, keptNewer + keptLocal, refused, notes);
    }
}
