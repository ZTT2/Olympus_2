using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The service's check on what a service engineer answered through an expiring link (Q91, <see cref="EngineerFixes"/>) and on its file. Only
/// <see cref="Links.LinkService"/> adds them. A staff account, an administrator too, decides an answer once (New to Accepted or Dismissed, in
/// its own name) and changes nothing else of it; nobody changes its file. Only an administrator deletes one, as it is evidence of what came
/// from outside. An app from before the table gets neither the answers nor their files.
/// </summary>
public static class EngineerFixWriteCheck
{
    private const string Files = "RecordAttachments", FileMark = "\"" + EngineerFixes.Table + "\"";

    /// <summary>True for an answer, or a file that is on one or would come to be on one.</summary>
    public static bool Concerns(TableDef table, JsonObject merged, JsonObject? storedPayload) =>
        EngineerFixes.Covers(table.Name) || (IsFile(table.Name) && (IsOnFix(SyncPayload.Row(merged)) || (storedPayload is not null && IsOnFix(SyncPayload.Row(storedPayload)))));

    /// <summary>True for a stored answer or a file on one.</summary>
    public static bool Concerns(StoredRow row) =>
        EngineerFixes.Covers(row.Table)
        || (IsFile(row.Table) && row.Payload.Contains(FileMark, StringComparison.OrdinalIgnoreCase) && IsOnFix(SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject())));

    public static bool IsTooNew(StoredRow row, int? catalogueVersion) => !(catalogueVersion >= EngineerFixes.FirstCatalogue) && Concerns(row);

    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || stored is not { Deleted: false } || storedPayload is null) return false;
        if (SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        if (!EngineerFixes.Covers(table.Name) || rows is null || account.UserUid is not { } me || rows.Find(me) is not { Deleted: false } user) return false;
        var (row, before) = (SyncPayload.Row(merged), SyncPayload.Row(storedPayload));
        if (Text(before, "State") != EngineerFixes.New || Text(row, "State") is not (EngineerFixes.Accepted or EngineerFixes.Dismissed)) return false;
        foreach (var column in row.Select(c => c.Key).Union(before.Select(c => c.Key)).Except(EngineerFixes.DecisionColumns, StringComparer.Ordinal))
            if (SyncPayload.Canonical(row[column]) != SyncPayload.Canonical(before[column])) return false;
        var name = ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()));
        return Text(row, "DecidedBy") == name && ClientWrites.ParseDate(Text(row, "DecidedDate")) is not null
               && Text(row, "DecisionNote") is not { Length: > EngineerFixes.MaxNoteLength }
               && (Text(row, "ServiceCallUid") is not { } call || SyncUid.IsValid(call));
    }

    /// <summary>The payload of a file on an answer without the file's bytes; every other payload as it is.</summary>
    public static string WithoutData(string payload)
    {
        if (!payload.Contains(FileMark, StringComparison.OrdinalIgnoreCase)) return payload;
        var root = JsonNode.Parse(payload)!.AsObject();
        var row = SyncPayload.Row(root);
        if (!IsOnFix(row) || row["Data"] is null) return payload;
        row["Data"] = null;
        return SyncPayload.Canonical(root);
    }

    public static bool MayDelete(Account account) => account.AccessLevel == AccessLevel.Administrator;

    private static bool IsFile(string table) => string.Equals(table, Files, StringComparison.OrdinalIgnoreCase);
    private static bool IsOnFix(JsonObject file) => EngineerFixes.Covers(Text(file, "EntityTable"));
    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
