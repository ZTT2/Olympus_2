using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the per-account tables of the QoL notices (B1): <c>Reminders</c> (Remind me, Q8),
/// <c>Watches</c> (Watch, Q22) and <c>ScheduledSends</c> (Send later, Q34). Every row belongs to one staff account (its
/// <c>UserID</c>); only that account adds, changes or deletes it, administrators included, and no client or trainee account
/// writes any. A row never moves to another account. Sending back the stored row unchanged is no change. The tables are pulled
/// only by their owner (the schema's private rows), so a row of another account is never seen either.
/// </summary>
public static class OwnRowsWriteCheck
{
    public const string Reminders = "Reminders", Watches = "Watches", ScheduledSends = "ScheduledSends", LoneWorkerCheckIns = "LoneWorkerCheckIns";
    public const string UserColumn = "UserID";

    public static bool Covers(string table) =>
        string.Equals(table, Reminders, StringComparison.OrdinalIgnoreCase) || string.Equals(table, Watches, StringComparison.OrdinalIgnoreCase)
        || string.Equals(table, ScheduledSends, StringComparison.OrdinalIgnoreCase) || string.Equals(table, LoneWorkerCheckIns, StringComparison.OrdinalIgnoreCase);

    private static bool MayWrite(Account account) => AccessLevel.IsStaff(account.AccessLevel);

    public static bool Allows(Account account, string table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows = null)
    {
        if (!MayWrite(account) || account.UserUid is not { } me) return false;
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload))
            return stored.OwnerUid == me;
        // A deleted buddy's account is emptied from the check-ins that named it, by an administrator's computer, the only account that deletes users (B3.02): the only change anyone but the owner may make.
        if (string.Equals(table, LoneWorkerCheckIns, StringComparison.OrdinalIgnoreCase) && account.AccessLevel == AccessLevel.Administrator && stored is { Deleted: false } && stored.OwnerUid != me && storedPayload is not null
            && SyncPayload.LinkUid(SyncPayload.Row(merged), "BuddyUserID") is null && SyncPayload.LinkUid(SyncPayload.Row(storedPayload), "BuddyUserID") is not null)
        {
            var (a, b) = ((JsonObject)merged.DeepClone(), (JsonObject)storedPayload.DeepClone());
            SyncPayload.Row(a)["BuddyUserID"] = null;
            SyncPayload.Row(b)["BuddyUserID"] = null;
            return SyncPayload.Canonical(a) == SyncPayload.Canonical(b);
        }

        if (SyncPayload.LinkUid(SyncPayload.Row(merged), UserColumn) != me) return false;
        if (stored is not null && stored.OwnerUid != me) return false;
        if (string.Equals(table, LoneWorkerCheckIns, StringComparison.OrdinalIgnoreCase)) return CheckInAllowed(me, merged, storedPayload);
        return !string.Equals(table, ScheduledSends, StringComparison.OrdinalIgnoreCase) || SendAllowed(me, uid, merged, stored, storedPayload, rows);
    }

    /// <summary>A lone-worker check-in (B3.02): State is Active or Out, the buddy is someone else, and a row that is Out never changes again.</summary>
    private static bool CheckInAllowed(string me, JsonObject merged, JsonObject? storedPayload)
    {
        var row = SyncPayload.Row(merged);
        if (Text(row, "State") is not ("Active" or "Out")) return false;
        if (SyncPayload.LinkUid(row, "BuddyUserID") == me) return false;
        return storedPayload is null || Text(SyncPayload.Row(storedPayload), "State") != "Out";
    }

    /// <summary>
    /// The extra rules of a queued send. A push may only queue a send (State Queued, no SentAt, no Problem) or cancel a queued one: only the
    /// service sets Sending, Sent and Failed, and a row in any of those states (or Cancelled) never changes again, so a stale push can
    /// not send an item twice. The text is capped, and an account keeps at most <see cref="MailBridge.MaxQueuedEmailsPerAccount"/> emails queued.
    /// </summary>
    private static bool SendAllowed(string me, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        var row = SyncPayload.Row(merged);
        var state = Text(row, "State");
        if (stored is { Deleted: false } && storedPayload is not null && Text(SyncPayload.Row(storedPayload), "State") != "Queued") return false;
        if (Text(row, "Body") is { Length: > ClientWrites.MaxBodyLength }) return false;
        if (AttachmentProblem(row, state) is not null) return false;
        if (state == "Cancelled") return stored is { Deleted: false };
        if (state != "Queued" || Text(row, "SentAt") is not null || Text(row, "Problem") is not null) return false;
        if (Text(row, "Kind") != "Email" || rows is null) return true;
        // Read in SQL (Kind, State and the file size only): no row of the account is loaded whole.
        var queued = rows.ChildStubs(me, ScheduledSends, "Kind", "State", ScheduledAttachments.SizeColumn).Where(r => r.Uid != uid && r[0] == "Email" && r[1] == "Queued").ToList();
        var bytes = queued.Sum(r => long.TryParse(r[2], System.Globalization.CultureInfo.InvariantCulture, out var size) ? size : 0) + (ScheduledAttachments.SizeOf(row) ?? 0);
        return queued.Count < MailBridge.MaxQueuedEmailsPerAccount && bytes <= ScheduledAttachments.MaxQueuedBytesPerAccount;
    }

    /// <summary>Why the row's file is refused: a file only on an Email, a plain .pdf or .csv name, a sound file of its size and checksum, and no file left in a Cancelled row.</summary>
    public static string? AttachmentProblem(JsonObject row, string? state)
    {
        var name = ScheduledAttachments.NameOf(row);
        var data = ScheduledAttachments.DataOf(row);
        if (row[ScheduledAttachments.DataColumn] is not null && data is null) return "The file is not a file value.";
        if (name is null) return data is null && row[ScheduledAttachments.SizeColumn] is null && row[ScheduledAttachments.HashColumn] is null ? null : "A file needs a name.";
        if (Text(row, "Kind") != "Email") return "Only an email carries a file.";
        if (ScheduledAttachments.CheckName(name) is { } bad) return bad;
        if (state == "Cancelled") return data is null ? null : "A cancelled send keeps no file.";
        return data is null ? null : ScheduledAttachments.Check(name, ScheduledAttachments.SizeOf(row), ScheduledAttachments.HashOf(row), data);
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>A queued send that goes with its deleted account is marked Cancelled (with no file) so it can never go out.</summary>
    public static StoredRow CancelledWithAccount(StoredRow row)
    {
        if (!string.Equals(row.Table, ScheduledSends, StringComparison.OrdinalIgnoreCase) || JsonNode.Parse(row.Payload) is not JsonObject payload
            || SyncPayload.Row(payload) is not { } fields || Text(fields, "State") is not ("Queued" or "Sending")) return row;
        fields["State"] = "Cancelled";
        fields["Problem"] = "Cancelled: its account was deleted.";
        if (fields.ContainsKey(ScheduledAttachments.DataColumn)) fields[ScheduledAttachments.DataColumn] = null;
        return row with { Payload = SyncPayload.Canonical(payload), PayloadHash = SyncPayload.Hash(payload) };
    }

    /// <summary>True when <paramref name="account"/> may delete the stored row: its own, or with its account.</summary>
    public static bool MayDelete(Account account, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (stored.OwnerUid is { } owner && (deletedWith?.Contains(owner) == true || rows?.Find(owner) is { Deleted: true })) return AccessLevel.IsStaff(account.AccessLevel);
        return MayWrite(account) && account.UserUid is { } me && stored.OwnerUid == me;
    }
}
