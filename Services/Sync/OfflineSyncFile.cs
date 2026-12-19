using System;
using System.Collections.Frozen;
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
using Olympus_2.Models.Audit;

namespace Olympus_2.Services.Sync;

/// <summary>A refusal with a message for the person: wrong password, another practice, a file already applied, and so on.</summary>
public sealed class SyncFileException(string message) : Exception(message);

/// <summary>What <see cref="OfflineSyncFile.Export"/> made.</summary>
public sealed record SyncFileExport(string FileId, int Changes, byte[] Bytes);

/// <summary>What <see cref="OfflineSyncFile.ImportAsync"/> did: records applied, records left as they were here, and why.</summary>
public sealed record SyncFileImport(string FileId, int Applied, int KeptHere, int Refused, IReadOnlyList<string> Notes, int Signed = 0)
{
    public string Summary =>
        $"Applied {Applied} {(Applied == 1 ? "change" : "changes")} as your own edits; the sync service checks them at the next sync" +
        (KeptHere > 0 ? $"; kept this computer's version of {KeptHere} (newer here, or a change of its own waits for the sync service to judge)" : string.Empty) +
        (Signed > 0 ? $"; left out {Signed} signed or approved {(Signed == 1 ? "record" : "records")} (signatures never travel in a file)" : string.Empty) +
        (Refused > 0 ? $"; refused {Refused} (not allowed for this account or this kind of record)" : string.Empty) + ".";
}

/// <summary>
/// What a sync file would do, shown to the person before anything is written (B5.25). The maker is what the file says: nothing in the
/// file is verified, so it is shown as a claim.
/// </summary>
public sealed record SyncFilePreview(string FileId, string? ClaimedMaker, int? ClaimedLevel, string? Device, DateTimeOffset? ExportedAt,
    IReadOnlyDictionary<string, int> Applies, int KeptHere, int Refused, int Signed, IReadOnlyList<string> Notes, int UnknownTables = 0)
{
    public int Total => Applies.Values.Sum();

    /// <summary>A catalogue table name as words ("TestSessions" becomes "test sessions"); only names from the catalogue ever get here.</summary>
    internal static string DisplayName(string table) =>
        System.Text.RegularExpressions.Regex.Replace(table, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

    public string Text
    {
        get
        {
            var made = $"The file says it was made by {ClaimedMaker ?? "someone"}" + (Device is { Length: > 0 } ? $" on {Device}" : string.Empty) +
                       (ExportedAt is { } at ? $" at {at.LocalDateTime:yyyy-MM-dd HH:mm}" : string.Empty) + " (not verified).";
            var per = Applies.Count == 0 ? "nothing" : string.Join(", ", Applies.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{DisplayName(p.Key)} {p.Value}"));
            return $"{made} It would change {Total} {(Total == 1 ? "record" : "records")}: {per}. " +
                   $"Kept as they are here: {KeptHere}. Left out because signed or approved: {Signed}. Refused: {Refused}" + (UnknownTables > 0 ? $" (of them {UnknownTables} for an unknown table)" : string.Empty) + ". " +
                   "The changes are made as your own edits under your account and go to the sync service at the next sync, which checks them again.";
        }
    }
}

/// <summary>
/// B5.25: sync by file for sites that never reach the sync service. <see cref="Export"/> writes this computer's pending sync changes
/// (those in the outbox since the last export, or all of them) into one file locked with a password
/// (<see cref="SyncFileCrypto"/>: PBKDF2-SHA256 and AES-256-GCM). A file is UNVERIFIED input: the password only shows the file was
/// not changed after it was made, not who made it, so <see cref="ImportAsync"/> treats applying one exactly like the importing account
/// making those edits by hand. <see cref="PreviewAsync"/> shows what would change (counts per table, the maker as the file claims,
/// what is left out) and the person confirms; then the changes are written as ordinary tracked local edits under the importer's
/// account (the triggers queue them in the outbox with the record's own base version), one audit entry per record names the file and
/// the claimed maker, and the sync service checks access and conflicts for them at the next sync as it does for any edit. Nothing from
/// a file is marked as accepted by the service, and the file's own account and access level decide nothing. The importer's access
/// decides what is allowed (<see cref="Allows"/>): only staff accounts export or import; accounts, own-account rows, prices, the audit
/// trail and administrator-only settings never travel (the last only between administrators); a signed, approved or locked record is
/// never changed and a signed or approved incoming record is left out; file-path columns never travel (they are removed on export and
/// import), and nothing from <c>SyncAttachments</c>. A change not newer than the record's last change here, or dated more than five minutes ahead of this clock, changes nothing (these freshness checks only protect against honest files: a forged file can say anything about itself, which is why only plain record tables are allowed and each change is checked again by the service). Only the tables in an explicit allowlist can change; a record that is imported, signed or approved never does; owner columns are never set from a file; a record's child rows are never deleted by a file. The whole file
/// is applied in one transaction that starts by writing its receipt (<c>SyncFileReceipts</c>), with the sync scheduler held, so a file
/// interrupted midway is not applied at all and a file is never applied twice. The file names the sync service it belongs to (the
/// <c>ServiceId</c> both computers joined): a file for another practice is refused.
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
    /// The only record tables a file may change: plain records whose hand-edit path enforces no rule of its own beyond the access check
    /// (no approval, review, import, numbering, money, account or publishing step). Everything else, the append-only tables, the
    /// administrator-only settings and anything added to the catalogue later, is refused until someone checks it and lists it here.
    /// </summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> Allowed = new[]
    {
        "Sites", "HealthSystems", "SiteContacts", "SiteTestRules", "Units", "UnitComponents", "ServiceCalls", "TestIssues", "TestInstruments",
        "InstrumentKits", "InstrumentCalibrations", "InstrumentLogEntries", "CheckSourceReadings", "LeadApronItems", "LeadApronChecks", "TestSessions"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Columns that say whose a record is or what it came from: a file never sets them (a new record gets the importer's, as by hand).</summary>
    private static readonly string[] OwnerColumns = ["CreatedByUserID", "DraftHolders", "ImportID", "ImportedByUserID", "ImportedDate", "ImportedBy", "OriginalDateText", "ComparedImports"];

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
        if (!Allowed.Contains(table.Name) || AdministratorTables.Covers(table, uid)) return "this kind of record has rules of its own that a file cannot follow";
        if (localRow is not null && ConflictResolver.IsLocked(table, localRow)) return "the record is signed here";
        if (table.Name == "TestSessions" && localRow is not null && SyncPayload.Row(localRow)["Status"] is JsonValue st && st.TryGetValue<string>(out var status)
            && status is "Imported" or "Signed") return "the test is signed or imported here";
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
                var row = (JsonObject)SyncPayload.Row(payload).DeepClone();
                var kids = SyncPayload.Children(payload)?.DeepClone() as JsonObject;
                StripPaths(table!, row, kids);   // file paths never travel in a file
                changes.Add(new JsonObject
                {
                    ["table"] = table!.Name, ["uid"] = p.Uid, ["baseSeq"] = p.Base,
                    ["changedAt"] = DateTimeOffset.TryParse(p.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at.ToString("O", CultureInfo.InvariantCulture) : p.At,
                    ["row"] = row, ["children"] = kids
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

    /// <summary>
    /// Removes the file-path columns (<see cref="ColumnKind.Path"/>, <see cref="ColumnKind.JsonPaths"/>) from a record's row and its
    /// children, in place; returns how many values it removed. A path in a file would be placed under this computer's Assets folder
    /// by the translator, so a forged one could point outside it: paths never travel by file, on export or on import.
    /// </summary>
    internal static int StripPaths(TableDef table, JsonObject? row, JsonObject? children)
    {
        var removed = 0;
        void Strip(TableDef t, JsonObject? o)
        {
            if (o is null) return;
            foreach (var column in t.Columns.Where(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths))
                if (o.Remove(column.Name)) removed++;
        }

        Strip(table, row);
        if (children is not null)
            foreach (var child in SyncSchema.ChildrenOf(table.Name))
                if (children[child.Name] is JsonArray rows)
                    foreach (var childRow in rows) Strip(child, childRow as JsonObject);
        return removed;
    }

    private static readonly System.Text.RegularExpressions.Regex SignedColumn = new(@"^(Signed|Approved|Locked|Signature)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>True when the incoming record is signed, approved or locked: by its table's lock rule, or a value in a column named for it.</summary>
    internal static bool IsSigned(TableDef table, JsonObject row, JsonObject? children)
    {
        if (ConflictResolver.IsLocked(table, SyncPayload.Compose(table, (JsonObject)row.DeepClone(), (JsonObject?)children?.DeepClone()))) return true;
        foreach (var column in table.Columns.Where(c => SignedColumn.IsMatch(c.Name)))
        {
            if (row[column.Name] is not JsonValue value) continue;
            if (value.TryGetValue<string>(out var text) ? text.Length > 0
                : value.TryGetValue<bool>(out var flag) ? flag
                : !value.TryGetValue<long>(out var number) || number != 0) return true;
        }

        return false;
    }

    // ------------------------------------------------------------------ import

    private sealed record Opened(JsonObject Envelope, string FileId, JsonArray Changes);

    /// <summary>Opens and checks a file (password, format, practice, receipt) without changing anything.</summary>
    private static Opened Open(SyncContext context, byte[] file, string password)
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

        string? fileId, serviceId;
        try
        {
            fileId = envelope["fileId"]?.GetValue<string>();
            serviceId = envelope["serviceId"]?.GetValue<string>();
            if (envelope["format"]?.GetValue<int>() != Format || string.IsNullOrEmpty(fileId) || fileId.Length > 64 || string.IsNullOrEmpty(serviceId))
                throw new SyncFileException("This sync file's format is not one this version reads.");
            if ((envelope["catalogue"]?.GetValue<int>() ?? int.MaxValue) > SyncSchema.Version)
                throw new SyncFileException("This sync file was made by a newer Olympus. Update this computer first.");
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new SyncFileException("This is not a readable Olympus sync file.");
        }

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
        return new Opened(envelope, fileId!, list);
    }

    private sealed record Accepted(TableDef Table, string Uid, JsonObject Row, JsonObject? Children, JsonObject? Before);

    private sealed class Plan
    {
        public List<Accepted> Accepted { get; } = [];
        public Dictionary<string, int> PerTable { get; } = new(StringComparer.Ordinal);
        public List<string> Notes { get; } = [];
        public int Refused { get; set; }
        public int KeptHere { get; set; }
        public int Signed { get; set; }
        public int Unknown { get; set; }

        public void Refuse(string note)
        {
            Refused++;
            if (Notes.Count < 20) Notes.Add(note);
        }
    }

    /// <summary>
    /// Sorts the file's changes the way applying them would, without writing: which would be applied, kept as they are here, left out
    /// as signed, or refused. Everything in a change is treated as unverified.
    /// </summary>
    private static Plan Classify(SqliteTransaction transaction, SyncContext context, JsonArray list)
    {
        var plan = new Plan();
        var translator = new SyncTranslator(transaction, context.AssetsRoot);
        foreach (var node in list)
        {
            if (node is not JsonObject c || c["table"] is not JsonValue { } tv || !tv.TryGetValue<string>(out var tableName)
                || c["uid"] is not JsonValue uv || !uv.TryGetValue<string>(out var uid) || !SyncUid.IsValid(uid)
                || c["row"] is not JsonObject incoming)
            {
                plan.Refused++;
                continue;
            }

            var table = SyncSchema.Find(tableName);
            if (table is null) plan.Unknown++;
            tableName = table?.Name ?? "unknown table";   // only catalogue names are ever shown
            var local = table is { IsRecord: true } && translator.Exists(table.Name) ? translator.Read(table, uid) : null;
            if (Allows(table, uid, context.LocalAccessLevel, local) is { } why)
            {
                plan.Refuse($"{tableName}: {why}");
                continue;
            }

            if (!translator.Exists(table!.Name))
            {
                plan.Refuse($"{tableName}: this computer has no such table");
                continue;
            }

            var row = (JsonObject)incoming.DeepClone();
            var kids = c["children"] is JsonObject k ? (JsonObject)k.DeepClone() : null;
            StripPaths(table!, row, kids);
            foreach (var column in OwnerColumns) row.Remove(column);
            if (table!.Name == "TestSessions")
            {
                static string? Of(JsonObject? o, string key) => o?[key] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
                if (Of(row, "Status") is "Signed")
                {
                    plan.Signed++;
                    continue;
                }

                if (Of(row, "Status") is "Imported" || Of(local is null ? null : SyncPayload.Row(local), "Status") is "Imported")
                {
                    plan.Refuse("test sessions: a signed or imported test is never changed by a file");
                    continue;
                }

                if (local is not null && row["Physicist"] is not null && Of(row, "Physicist") != Of(SyncPayload.Row(local), "Physicist"))
                {
                    plan.Refuse("test sessions: a file does not move a test to another physicist");
                    continue;
                }
            }

            KeepLocalChildren(table, kids, local);
            if (IsSigned(table!, row, kids))
            {
                plan.Signed++;
                continue;
            }

            // A record with a change of its own waiting here, or deleted here and not yet sent, keeps this computer's version.
            if (SyncApplier.HasPendingChange(transaction, table!.Name, uid))
            {
                plan.KeptHere++;
                continue;
            }

            // A record this computer already holds at a newer service version than the file's change was made on: the service would
            // call that a conflict, so the newer version stays (§6.3).
            long baseSeq;
            try
            {
                baseSeq = c["baseSeq"]?.GetValue<long>() ?? 0;
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException)
            {
                plan.Refuse($"{tableName}: the version in the file is not a number");
                continue;
            }

            var state = Db.Query(transaction, "SELECT Seq, UpdatedAt FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
                r => (Seq: r.GetInt64(0), At: r.IsDBNull(1) ? null : r.GetString(1)), ("$t", table.Name), ("$u", uid)).FirstOrDefault();
            if (state.Seq > baseSeq)
            {
                plan.KeptHere++;
                continue;
            }

            // The file's change must be newer than this record's last change here, whatever the file says about itself.
            if (!DateTimeOffset.TryParse(c["changedAt"] is JsonValue cv && cv.TryGetValue<string>(out var changed) ? changed : null, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var changedAt))
            {
                plan.Refuse($"{tableName}: the file does not say when the change was made");
                continue;
            }

            if (changedAt > DateTimeOffset.UtcNow.AddMinutes(5))
            {
                plan.Refuse($"{tableName}: the change is dated in the future");
                continue;
            }

            if (state.At is not null && DateTimeOffset.TryParse(state.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var last) && changedAt <= last)
            {
                plan.KeptHere++;
                continue;
            }

            plan.Accepted.Add(new Accepted(table, uid, row, kids, local));
            plan.PerTable[table.Name] = plan.PerTable.GetValueOrDefault(table.Name) + 1;
        }

        return plan;
    }

    /// <summary>
    /// Opens a sync file and says what it would do, changing nothing: the person confirms this before <see cref="ImportAsync"/>.
    /// The maker and access level in it are shown as claims; nothing else uses them.
    /// </summary>
    /// <exception cref="SyncFileException">Wrong password, damaged file, another practice, already applied.</exception>
    public static Task<SyncFilePreview> PreviewAsync(SyncContext context, byte[] file, string password, CancellationToken cancel = default) =>
        Task.Run(() =>
        {
            var opened = Open(context, file, password);
            using var connection = Db.Open(context.ConnectionString);
            using var transaction = connection.BeginTransaction();
            var plan = Classify(transaction, context, opened.Changes);
            return PreviewOf(opened, plan);
        }, cancel);

    /// <summary>A name taken from a file, for people to read: control characters removed, at most 80 characters.</summary>
    internal static string? Shown(string? text)
    {
        if (text is null) return null;
        var clean = new string(text.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return clean.Length > 80 ? clean[..80] + "…" : clean;
    }

    /// <summary>
    /// A file's child rows are never allowed to delete this computer's: tables with file paths keep their local rows (the file's list
    /// is ignored), and any other list that is empty, or lacks a row held here, is ignored too. A list holding every local row may add and update.
    /// </summary>
    internal static void KeepLocalChildren(TableDef table, JsonObject? children, JsonObject? local)
    {
        if (children is null) return;
        var held = local is null ? null : SyncPayload.Children(local);
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (children[child.Name] is not JsonArray incoming) continue;
            var localRows = held?[child.Name] as JsonArray;
            var uids = incoming.OfType<JsonObject>().Select(r => r[SyncSchema.UidColumn] is JsonValue v && v.TryGetValue<string>(out var u) ? u : null).ToHashSet(StringComparer.Ordinal);
            var keepsAll = localRows is null || localRows.Count == 0
                           || localRows.OfType<JsonObject>().All(r => r[SyncSchema.UidColumn] is JsonValue v && v.TryGetValue<string>(out var u) && uids.Contains(u));
            if (child.Columns.Any(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths) && !(localRows is null || localRows.Count == 0) || !keepsAll || (incoming.Count == 0 && localRows is { Count: > 0 }))
                children.Remove(child.Name);
        }
    }

    private static SyncFilePreview PreviewOf(Opened opened, Plan plan)
    {
        string? Text(string key) => opened.Envelope[key] is JsonValue v && v.TryGetValue<string>(out var s) ? Shown(s) : null;
        int? level = opened.Envelope["accessLevel"] is JsonValue l && l.TryGetValue<int>(out var n) ? n : null;
        DateTimeOffset? at = DateTimeOffset.TryParse(Text("exportedAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : null;
        return new SyncFilePreview(opened.FileId, Text("account"), level, Text("device"), at, new Dictionary<string, int>(plan.PerTable), plan.KeptHere, plan.Refused, plan.Signed, plan.Notes, plan.Unknown);
    }

    /// <summary>Tests: called after each record of an import is written, with how many are written so far.</summary>
    internal static Action<int>? AfterEachRecord { get; set; }

    /// <summary>
    /// Applies a sync file as the signed-in account in <paramref name="context"/> making the same edits by hand: tracked local edits
    /// (queued in the outbox with the record's own base version, under this account), one audit entry per record, nothing marked as
    /// accepted by the service. <paramref name="confirmed"/> is the preview the person saw for this file. All of it happens in one
    /// transaction that begins with the file's receipt, with the sync scheduler held.
    /// </summary>
    /// <exception cref="SyncFileException">Wrong password, damaged file, another practice, already applied, a run in progress, not the file that was previewed.</exception>
    public static async Task<SyncFileImport> ImportAsync(SyncContext context, byte[] file, string password, SyncFilePreview confirmed, CancellationToken cancel = default)
    {
        var opened = Open(context, file, password);
        if (!string.Equals(confirmed.FileId, opened.FileId, StringComparison.Ordinal)) throw new SyncFileException("This is not the file that was shown. Open it again.");
        using var hold = AppSync.Scheduler.TryHold() ?? throw new SyncFileException("A sync run is in progress. Try again when it has finished.");
        var result = await Task.Run(() => Apply(context, opened, cancel), cancel).ConfigureAwait(false);
        AppSync.NotifyStatusChanged();
        return result;
    }

    private static SyncFileImport Apply(SyncContext context, Opened opened, CancellationToken cancel)
    {
        var claimed = opened.Envelope["account"] is JsonValue v && v.TryGetValue<string>(out var maker) ? Shown(maker) : null;
        var importer = context.Account ?? "(unknown)";
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        try
        {
            // The receipt first, in the same write lock: a file is applied once, whatever else happens.
            try
            {
                Receipt(transaction, opened.FileId, "Applied", context.Account, 0, 0);
            }
            catch (SqliteException e) when (e.SqliteErrorCode == 19)
            {
                throw new SyncFileException("This sync file was already applied (or made) on this computer.");
            }

            var plan = Classify(transaction, context, opened.Changes);
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            var tables = new HashSet<string>(StringComparer.Ordinal);
            var uids = new HashSet<string>(StringComparer.Ordinal);
            var applied = 0;
            foreach (var change in plan.Accepted)
            {
                cancel.ThrowIfCancellationRequested();
                Db.Execute(transaction, "SAVEPOINT file_change");
                try
                {
                    if (WriteOne(transaction, translator, change, importer, opened.FileId, claimed))
                    {
                        Db.Execute(transaction, "RELEASE file_change");
                        applied++;
                        tables.Add(change.Table.Name);
                        uids.Add(change.Uid);
                        AfterEachRecord?.Invoke(applied);
                        continue;
                    }

                    plan.Refuse($"{change.Table.Name}: a record it belongs to is not here");
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException
                                               or SqliteException { SqliteErrorCode: 19 })
                {
                    context.Log.Warn($"A sync file change could not be written: {change.Table.Name} {change.Uid}", e);
                    plan.Refuse($"{change.Table.Name}: the values in the file do not fit");
                }

                Db.Execute(transaction, "ROLLBACK TO file_change");
                Db.Execute(transaction, "RELEASE file_change");
                translator.Unresolved.Clear();
            }

            Db.Execute(transaction, "UPDATE SyncFileReceipts SET Applied = $n, Skipped = $s WHERE FileId = $f",
                ("$n", applied), ("$s", plan.Refused + plan.KeptHere + plan.Signed), ("$f", opened.FileId));
            transaction.Commit();
            if (uids.Count > 0) context.Notifier.RecordsChanged(tables, uids);
            return new SyncFileImport(opened.FileId, applied, plan.KeptHere, plan.Refused, plan.Notes, plan.Signed);
        }
        catch
        {
            transaction.Rollback();   // nothing of the file stays, and neither does its receipt: it can be applied again
            throw;
        }
    }

    private static string? Display(JsonNode? node) => node is null ? null : node is JsonValue v && v.TryGetValue<string>(out var text) ? text : node.ToJsonString();

    /// <summary>Writes one record as the importer's own tracked edit; false when a record it needs is not here (nothing is written).</summary>
    private static bool WriteOne(SqliteTransaction transaction, SyncTranslator translator, Accepted change, string importer, string fileId, string? claimed)
    {
        var table = change.Table;
        var unitBefore = SyncApplier.CountedUnit(transaction, table, change.Uid);
        // No SyncApplying row: the triggers queue the record in the outbox under the signed-in account, with the base version this
        // computer holds, as for a save from the app. Seq and AcceptedHash are not touched: the service has not accepted anything.
        if (translator.Write(table, change.Uid, change.Row, change.Children, out var localId) == WriteOutcome.MissingParent) return false;
        SyncApplier.RecordUnresolved(transaction, translator, table, change.Uid);
        Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", change.Uid));
        SyncApplier.ResolveLinksTo(transaction, table, change.Uid, localId);
        SyncApplier.RecomputeDerived(transaction, table, localId);
        SyncApplier.RecomputeUnits(transaction, unitBefore, SyncApplier.CountedUnit(transaction, table, change.Uid));
        Db.Execute(transaction, "UPDATE SyncOutbox SET Account = $a WHERE TableName = $t AND RowUid = $u", ("$a", importer), ("$t", table.Name), ("$u", change.Uid));
        var entityId = Convert.ToString(localId, CultureInfo.InvariantCulture) ?? change.Uid;
        AuditTrail.Record(transaction, table.Name, entityId, AuditTrail.SyncFileApplied,
            "Sync file", null, $"{fileId}; the file says it was made by {claimed ?? "someone"} (not verified)", user: importer);
        // As a hand edit is audited: a new record is Created, an old one gets an entry for each field that really changed.
        if (change.Before is null) AuditTrail.Record(transaction, table.Name, entityId, AuditTrail.Created, user: importer);
        else if (translator.Read(table, change.Uid) is { } after)
        {
            var was = SyncPayload.Row(change.Before);
            var now = SyncPayload.Row(after);
            AuditTrail.RecordChanges(transaction, table.Name, entityId,
                change.Row.Select(p => p.Key).Where(k => now.ContainsKey(k)).Select(k => (k, Display(was[k]), Display(now[k]))), user: importer);
        }

        return true;
    }
}
