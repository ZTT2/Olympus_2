using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a problem report (Q23): a staff account adds one in its own name, within the limits of
/// <see cref="ProblemReportRules"/>; nobody changes it afterwards, but an administrator marks it done or open again. Its sender or an
/// administrator deletes it. A trainee or client account writes and reads none. Only the sender and administrators pull it (the schema's
/// private rows).
/// </summary>
public static class ProblemReportWriteCheck
{
    private static readonly string[] DoneColumns = ["DoneAt", "DoneBy"];

    public static bool Covers(string table) => string.Equals(table, ProblemReportRules.Table, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me || rows is null) return false;
        var row = SyncPayload.Row(merged);
        if (stored is not null)
        {
            // A report that was deleted does not come back with other text.
            if (stored.Deleted || storedPayload is null) return false;
            if (SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return account.AccessLevel == AccessLevel.Administrator || stored.OwnerUid == me;
            return account.AccessLevel == AccessLevel.Administrator && SameButDone(row, SyncPayload.Row(storedPayload));
        }
        if (SyncPayload.LinkUid(row, "UserID") != me || DoneColumns.Any(c => row[c] is not null)) return false;
        if (row[ProblemReportRules.PictureColumn] is { } node && PictureOf(node) is null) return false;
        if (!IsTextOrNull(row, "Page") || Text(row, "Page")?.Length > ProblemReportRules.MaxPageLength || !IsTime(Text(row, "CreatedAt"))) return false;
        if (!IsTextOrNull(row, "Details") || !IsTextOrNull(row, ProblemReportRules.LogColumn)) return false;
        if (ProblemReportRules.Problem(Text(row, "Body"), Text(row, "Details"), Text(row, ProblemReportRules.LogColumn), PictureOf(row[ProblemReportRules.PictureColumn])) is not null) return false;
        return rows.ChildStubs(me, ProblemReportRules.Table, "DoneAt").Count(r => r.Uid != uid && r[0] is null) < ProblemReportRules.MaxOpenPerAccount;
    }

    /// <summary>Its sender or an administrator (who also deletes an account with its reports).</summary>
    public static bool MayDelete(Account account, StoredRow stored) =>
        account.AccessLevel == AccessLevel.Administrator
        || (AccessLevel.IsStaff(account.AccessLevel) && account.UserUid is { } me && stored.OwnerUid == me);

    private static bool SameButDone(JsonObject row, JsonObject stored)
    {
        var (a, b) = (row.DeepClone().AsObject(), stored.DeepClone().AsObject());
        foreach (var column in DoneColumns)
        {
            a.Remove(column);
            b.Remove(column);
        }
        return SyncPayload.Canonical(a) == SyncPayload.Canonical(b);
    }

    private static byte[]? PictureOf(JsonNode? node)
    {
        if (node is not JsonObject { Count: 1 } o || o["blob"] is not JsonValue v || !v.TryGetValue<string>(out var text)) return null;
        var bytes = new byte[text.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(text, bytes, out var written) ? bytes[..written] : null;
    }

    private static bool IsTime(string? text) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    private static bool IsTextOrNull(JsonObject row, string column) => row[column] is null || Text(row, column) is not null;

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
