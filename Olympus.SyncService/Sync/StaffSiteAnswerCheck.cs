using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a staff account's write to the tables a site answers in (D-NEW-W6CW): staff, administrators too,
/// never write in a site's (or another person's) name. A visit answer (BRD.17) is a client account's only: staff never add or
/// change one. A requested document (MSG.04) is added with nothing provided and the account's display name as who asked;
/// a change keeps its conversation and who asked, and leaves the provided columns as they were, clears them all (Ask Again) or
/// sets them in the account's own name with a file on its own message in that conversation that answers no other item. On
/// accept, the service sets the name columns and the provided date (its own time). Deletes follow <see cref="AccessRules.CanDelete"/>.
/// </summary>
public static class StaffSiteAnswerCheck
{
    private static readonly string[] Provided = ["AttachmentID", "ProvidedByUserID", "ProvidedByName", "ProvidedDate"];

    /// <summary>True for <c>VisitAnswers</c> and <c>RequestedDocuments</c>.</summary>
    public static bool Covers(string table) =>
        string.Equals(table, "VisitAnswers", StringComparison.OrdinalIgnoreCase) || string.Equals(table, "RequestedDocuments", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the staff account may write <paramref name="merged"/> over <paramref name="stored"/> at <paramref name="now"/>.</summary>
    public static bool Allows(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload,
        IRowWriter? rows, DateTimeOffset now)
    {
        if (account.UserUid is not { } me || rows is null) return false;
        // The same record sent back unchanged (a restore's resend) changes nothing.
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        if (string.Equals(table.Name, "VisitAnswers", StringComparison.OrdinalIgnoreCase)) return false;   // a site's answer only

        var row = SyncPayload.Row(merged);
        if (rows.Find(me) is not { Deleted: false } user) return false;
        var name = ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()));

        if (stored is null || storedPayload is null)
        {
            if (Provided.Any(c => row[c] is not null)) return false;
            row["RequestedByName"] = name;
            return true;
        }

        var before = SyncPayload.Row(storedPayload);
        if (!Same(row, before, "ConversationID") || !Same(row, before, "RequestedByName")) return false;
        if (Provided.All(c => Same(row, before, c))) return true;            // the list item edited, not its answer
        if (Provided.All(c => row[c] is null)) return true;                  // Ask Again
        if (SyncPayload.LinkUid(row, "ProvidedByUserID") != me || !ClientWriteCheck.IsFreshOwnFile(rows, uid, row, me)) return false;
        row["ProvidedByName"] = name;
        row["ProvidedDate"] = ClientWrites.Stamp(now);
        return true;
    }

    private static bool Same(JsonObject row, JsonObject before, string column) =>
        SyncPayload.Canonical(row[column]) == SyncPayload.Canonical(before[column]);
}
