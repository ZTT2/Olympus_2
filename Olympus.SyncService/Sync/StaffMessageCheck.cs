using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a staff account's write to the Messages tables (D309): staff write only in their own name, so
/// nobody writes a message, a read receipt or a file in a site's (or another person's) name. A new conversation names the
/// account as its starter; a new message is a <c>Practice</c> message the account sent; a new receipt is the account's own; a
/// new file goes on the account's own message. A change keeps who started, sent or read it (staff may still assign a
/// conversation), and a message, receipt or file never changes. On accept, the name columns hold the account's display name.
/// The non-administrator delete rule is in <see cref="AccessRules.CanDelete"/>.
/// </summary>
public static class StaffMessageCheck
{
    /// <summary>The Messages tables, each with the column naming who wrote it and the column holding that name.</summary>
    private static readonly Dictionary<string, (string User, string? Name)> Writers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Conversations"] = ("StartedByUserID", "StartedByName"),
        ["Messages"] = ("SentByUserID", "SentByName"),
        ["MessageReads"] = ("UserID", "ReaderName"),
        ["MessageAttachments"] = ("MessageID", null),
    };

    /// <summary>True for the tables of the Messages page (D309).</summary>
    public static bool Covers(string table) => Writers.ContainsKey(table);

    /// <summary>
    /// True when the staff account may write <paramref name="merged"/> over <paramref name="stored"/>. When true for a new record,
    /// its name column holds the account's display name.
    /// </summary>
    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (account.UserUid is not { } me || rows is null) return false;
        var (userColumn, nameColumn) = Writers[table.Name];
        var row = SyncPayload.Row(merged);

        if (stored is not null && storedPayload is not null)
        {
            var before = SyncPayload.Row(storedPayload);
            // A sent message, a receipt or a file never changes; a conversation keeps who started it.
            if (!string.Equals(table.Name, "Conversations", StringComparison.OrdinalIgnoreCase))
                return SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload);
            return SyncPayload.Canonical(row[userColumn]) == SyncPayload.Canonical(before[userColumn])
                   && SyncPayload.Canonical(row[nameColumn!]) == SyncPayload.Canonical(before[nameColumn!]);
        }

        if (string.Equals(table.Name, "MessageAttachments", StringComparison.OrdinalIgnoreCase))
        {
            // A file goes on the account's own message only.
            if (SyncPayload.LinkUid(row, "MessageID") is not { } messageUid || rows.Find(messageUid) is not { Deleted: false, Table: "Messages" } message)
                return false;
            return SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(message.Payload)!.AsObject()), "SentByUserID") == me;
        }

        if (SyncPayload.LinkUid(row, userColumn) != me) return false;
        if (string.Equals(table.Name, "Messages", StringComparison.OrdinalIgnoreCase)
            && (row["Side"] is not JsonValue side || !side.TryGetValue<string>(out var s) || s != ClientWrites.PracticeSide))
            return false;
        // Only the email bridge sets Via (MSG.20): a pushed message marked "by email" would skip the email to the site's contacts.
        if (string.Equals(table.Name, "Messages", StringComparison.OrdinalIgnoreCase) && row["Via"] is JsonValue) return false;
        if (rows.Find(me) is not { Deleted: false } user) return false;
        row[nameColumn!] = ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()));
        return true;
    }
}
