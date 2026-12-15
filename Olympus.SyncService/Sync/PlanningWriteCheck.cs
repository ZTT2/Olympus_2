using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the planning tables (QoL B2): <c>TimeOff</c> and <c>TimeOffNotes</c> (leave and its
/// note, Q14) and <c>WorkCover</c> (cover for a colleague, Q16). A physicist writes and deletes only rows of its own account; an
/// administrator anybody's. A row never moves to another account. Leave can be marked for any account of the practice, never a client
/// account; cover is between two different staff accounts and is set by the person who is away or an administrator, so nobody can
/// make itself the cover of a colleague. Cover gives no access right here: no other check reads it. A client or trainee account
/// writes none of these. Whatever can't be read (an account, a date, the time off a note belongs to) is a refusal.
/// </summary>
public static class PlanningWriteCheck
{
    public const string TimeOff = "TimeOff", TimeOffNotes = "TimeOffNotes", WorkCover = "WorkCover";

    /// <summary>The longest note of a time off.</summary>
    public const int MaxNoteLength = 500;

    public static bool Covers(string table) => Is(table, TimeOff) || Is(table, TimeOffNotes) || Is(table, WorkCover);

    private static bool Is(string table, string name) => string.Equals(table, name, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, string table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me || rows is null) return false;
        var administrator = account.AccessLevel == AccessLevel.Administrator;
        // Sending back what the service holds changes nothing.
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload))
            return administrator || stored.OwnerUid == me || (!Is(table, TimeOffNotes));
        var row = SyncPayload.Row(merged);
        var owner = SyncPayload.LinkUid(row, Is(table, WorkCover) ? "AwayUserID" : "UserID");
        if (owner is null || (owner != me && !administrator)) return false;
        if (stored is not null && stored.OwnerUid != owner) return false;
        if (LevelOf(rows, owner) is not { } level || level == AccessLevel.Client) return false;
        if (Is(table, TimeOffNotes))
            return Text(row, "Body") is { Length: > 0 and <= MaxNoteLength }
                   && SyncPayload.LinkUid(row, "TimeOffID") is { } parent && rows.FindHead(parent) is { Deleted: false } leave
                   && Is(leave.Table, TimeOff) && leave.OwnerUid == owner;
        if (!DaysInOrder(row)) return false;
        if (Is(table, TimeOff)) return true;
        return AccessLevel.IsStaff(level) && SyncPayload.LinkUid(row, "CoverUserID") is { } cover && cover != owner
               && LevelOf(rows, cover) is { } coverLevel && AccessLevel.IsStaff(coverLevel);
    }

    /// <summary>Its own row, or an administrator's delete (which also takes the rows of an account it deletes along).</summary>
    public static bool MayDelete(Account account, StoredRow stored) =>
        account.AccessLevel == AccessLevel.Administrator
        || (AccessLevel.IsStaff(account.AccessLevel) && account.UserUid is { } me && stored.OwnerUid == me);

    private static string? LevelOf(IRowWriter rows, string userUid) =>
        // The link is the pushing account's own text: the (much larger) payload is read only when it names a live account.
        rows.FindHead(userUid) is { Deleted: false, Table: "Users" } && rows.Find(userUid) is { } user
            ? AccessLevel.FromPayload(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())["AccessLevel"])
            : null;

    private static bool DaysInOrder(JsonObject row) =>
        Day(row, "FromDate") is { } from && Day(row, "ToDate") is { } to && from <= to;

    private static DateOnly? Day(JsonObject row, string column) =>
        DateOnly.TryParseExact(Text(row, column), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
