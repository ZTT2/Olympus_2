using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a client account's write to a table of <see cref="ClientWrites"/> (D305). Allowed only when a
/// rule covers it (<see cref="ClientWrites.ColumnProblem"/>: columns, states and the account's own link), the record's site
/// is one of the account's sites, every link the client set points at a live record of that same site (or at the account
/// itself), every required link (and the link the record's site comes through) points at a live record, so a client write
/// never brings back a deleted record (§8.4's "an edit beats a delete" is for staff), an update is of a record the account can
/// see (the pull's own rule), the values pass <see cref="ClientWrites.ValueProblem"/>, a QC record's check belongs to its
/// unit, every record a client links to is one it can see, a file goes on the account's own message (D309), a retest names a
/// follow-up of its own unit, a requested document's file is on the account's own message in the item's conversation and answers no other item (MSG.04), a visit answer names its visit's current start (BRD.17), a fetal dose row names the account's own fetal dose request once (B3.08), the account stays within its daily limits (<see cref="ClientWrites.DailyLimits"/>), and a
/// technologist-only rule meets a technologist's account. Anything else is refused (<c>forbidden</c>), as a
/// non-administrator's change to an administrator-only table is (D297). On accept, a rule's name column is set to the
/// account's display name (it is never the client's free text), and a rule's stamp column to the service's own time.
/// </summary>
public static class ClientWriteCheck
{
    /// <summary>
    /// True when the client account may write <paramref name="merged"/> over <paramref name="stored"/> at <paramref name="now"/>.
    /// When true, the rule's name column of <paramref name="merged"/> holds the account's display name.
    /// </summary>
    public static bool Allows(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload,
        IRowWriter rows, DateTimeOffset now)
    {
        if (account.UserUid is not { } me) return false;
        if (stored is { Deleted: true }) return false;   // a deleted record never comes back from a client
        // Only a record the account can see (as the pull decides): never one hidden from its sites' view.
        if (stored is not null && !stored.ClientVisible && (stored.OwnerUid is null || stored.OwnerUid != me)) return false;
        var kind = stored is null ? ClientWriteKind.Insert : ClientWriteKind.Update;
        if (ClientWrites.Find(table.Name, kind) is not { } rule) return false;

        // No aggregate children on these tables: a client never sends any.
        if (SyncPayload.Children(merged) is { Count: > 0 } kids && kids.Any(k => k.Value is JsonArray { Count: > 0 })) return false;

        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (ClientWrites.ColumnProblem(rule, row, before, me) is not null) return false;
        if (ClientWrites.ValueProblem(rule, row, now) is not null) return false;

        if (rows.Find(me) is not { Deleted: false } user) return false;
        var userRow = SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject());
        if (rule.TechnologistOnly && !ClientWrites.IsTechnologist(userRow)) return false;

        // An account with an area (Q77) writes only on records inside it, and leaves them there.
        if (ClientAreaFilter.Of(user, me, rows.FindHead, rows.Find) is { } area && ((stored is not null && !area.Allows(stored)) || !area.Allows(table.Name, merged)))
            return false;

        var sites = ClientScopes.SitesOf(user, rows.Find);
        var site = stored?.SiteUid ?? RowDerivation.SiteUid(rows, table, uid, row);
        if (site is null || !sites.Contains(site)) return false;
        if (ArchivedSites.Is(rows.Find, site)) return false;   // an archived client (Q75) is read only until it is restored

        foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.Link && rule.Allows(c.Name)))
        {
            if (SyncPayload.LinkUid(row, column.Name) is not { } target) continue;
            if (string.Equals(column.Target, "Users", StringComparison.OrdinalIgnoreCase))
            {
                if (target != me) return false;
                continue;
            }
            if (rows.Find(target) is not { Deleted: false } linked || !string.Equals(linked.Table, column.Target, StringComparison.OrdinalIgnoreCase))
                return false;
            if (linked.SiteUid != site) return false;
            // Only a record the account can see (the pull's rule, D309): never a follow-up the site was not told about, an unsigned
            // test or another record the client does not get.
            if (!linked.ClientVisible && linked.OwnerUid != me) return false;
        }

        // A file goes only on the account's own message (D309).
        if (rule.OwnLink is { } ownLink
            && (SyncPayload.LinkUid(row, ownLink.Link) is not { } ownedUid || rows.Find(ownedUid) is not { Deleted: false } owned
                || SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(owned.Payload)!.AsObject()), ownLink.Column) != me))
            return false;

        // Every required link, and the link the site comes through, points at a live record: the push would otherwise bring
        // a deleted parent and its ancestors back on the client's behalf.
        foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.Link && (!c.Optional || SiteLinks(table).Contains(c.Name))))
        {
            if (SyncPayload.LinkUid(row, column.Name) is not { } target)
            {
                if (!column.Optional) return false;
                continue;
            }
            if (SyncSchema.Find(column.Target!) is not { IsRecord: true }) continue;
            if (rows.Find(target) is not { Deleted: false }) return false;
        }

        // A retest request names a follow-up of its own unit only (as the app checks, D309).
        if (string.Equals(table.Name, "ClientRequests", StringComparison.OrdinalIgnoreCase)
            && SyncPayload.LinkUid(row, "TestIssueID") is { } issueUid
            && (UnitOfIssue(rows, issueUid) is not { } issueUnit || !SameRecord(rows, issueUnit, SyncPayload.LinkUid(row, "UnitID"))))
            return false;

        // A requested document is sent as a file on the account's own message in the item's own conversation, and one file answers
        // one item only (MSG.04).
        if (string.Equals(table.Name, "RequestedDocuments", StringComparison.OrdinalIgnoreCase)
            && !IsFreshOwnFile(rows, uid, row, me))
            return false;

        // A visit answer names the start of the visit it answers: an answer to a visit since moved is not shown (BRD.17).
        if (string.Equals(table.Name, "VisitAnswers", StringComparison.OrdinalIgnoreCase) && !AnswersCurrentVisit(rows, row))
            return false;

        // The patient of a fetal dose request goes on the account's own request of that kind, once (B3.08).
        if (string.Equals(table.Name, FetalDoseWrites.Table, StringComparison.OrdinalIgnoreCase) && !IsOwnFetalRequest(rows, uid, row))
            return false;

        // A visit rating is for a visit with an acknowledged report, and changes for 7 days (Q48).
        if (string.Equals(table.Name, SiteReportWriteCheck.Ratings, StringComparison.OrdinalIgnoreCase) && !SiteReportWriteCheck.AllowsRating(row, before, rows, now))
            return false;

        // A client adds only so many messages, receipts and files a day (D309): a runaway or hostile computer can't fill the service.
        if (kind == ClientWriteKind.Insert && ClientWrites.DailyLimits.TryGetValue(table.Name, out var limit))
        {
            var (added, bytes) = rows.AddedBy(table.Name, account.Username, now.AddDays(-1));
            var size = SyncPayload.LargestBlobBytes(row, null);
            if (added + 1 > limit.Rows || bytes + size > limit.Bytes) return false;
            // Written in the push's transaction: a change rolled back takes its entry with it.
            rows.LogClientWrite(table.Name, account.Username, size, now);
        }

        if (rule.SameParent is { } same
            && (SyncPayload.LinkUid(row, same.Link) is not { } child || !SameRecord(rows, rows.Find(child)?.ParentUid, SyncPayload.LinkUid(row, same.Parent))))
            return false;

        if (rule.NameColumn is { } name) row[name] = ClientWrites.DisplayName(userRow);
        if (rule.StampColumn is { } stamp) row[stamp] = ClientWrites.Stamp(now);
        return true;
    }

    /// <summary>
    /// True when the fetal dose row names an open or acknowledged fetal dose request (the account's own: <see cref="ClientWriteRule.OwnLink"/>)
    /// that no other live row names yet (B3.08): a declined, withdrawn or answered request takes no patient.
    /// </summary>
    private static bool IsOwnFetalRequest(IRowWriter rows, string uid, JsonObject row)
    {
        if (SyncPayload.LinkUid(row, "RequestID") is not { } requestUid || rows.Find(requestUid) is not { Deleted: false, Table: "ClientRequests" } request) return false;
        var fields = SyncPayload.Row(JsonNode.Parse(request.Payload)!.AsObject());
        if (fields["Kind"] is not JsonValue kind || !kind.TryGetValue<string>(out var k) || !FetalDoseWrites.IsFetalDose(k)) return false;
        if (fields["Status"] is not JsonValue status || !status.TryGetValue<string>(out var s) || s is not (ClientWrites.Open or ClientWrites.Acknowledged)) return false;
        return rows.LiveNaming(FetalDoseWrites.Table, null, "RequestID", [requestUid]).All(other => other == uid);
    }

    /// <summary>True when both name one record, or records merged into one (Q72): a computer names the kept unit, the test its own.</summary>
    private static bool SameRecord(IRowWriter rows, string? a, string? b) =>
        a == b || a is not null && b is not null && MergedRecords.Resolve(rows.Find, a) == MergedRecords.Resolve(rows.Find, b);

    /// <summary>The unit of a follow-up's test session (TestIssues.SessionID → TestSessions.UnitID), or null.</summary>
    private static string? UnitOfIssue(IRowWriter rows, string issueUid)
    {
        if (rows.Find(issueUid) is not { Deleted: false, Table: "TestIssues" } issue) return null;
        if (SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(issue.Payload)!.AsObject()), "SessionID") is not { } sessionUid) return null;
        if (rows.Find(sessionUid) is not { Deleted: false, Table: "TestSessions" } session) return null;
        return SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(session.Payload)!.AsObject()), "UnitID");
    }

    /// <summary>
    /// True when the item's <c>AttachmentID</c> names a live file on a live message of the item's own conversation sent by
    /// <paramref name="me"/>, and no other live requested document names the same file (one file answers one item, MSG.04).
    /// </summary>
    internal static bool IsFreshOwnFile(IRowWriter rows, string itemUid, JsonObject row, string me)
    {
        if (SyncPayload.LinkUid(row, "AttachmentID") is not { } fileUid) return false;
        var conversationUid = SyncPayload.LinkUid(row, "ConversationID");
        if (!IsOwnFileIn(rows, fileUid, conversationUid, me)) return false;
        return !rows.Children(conversationUid!).Any(other =>
            other is { Deleted: false, Table: "RequestedDocuments" } && other.Uid != itemUid
            && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(other.Payload)!.AsObject()), "AttachmentID") == fileUid);
    }

    /// <summary>True when the answer's <c>VisitDate</c> is the start (<c>StartAt</c>) of its live task as the service holds it.</summary>
    private static bool AnswersCurrentVisit(IRowWriter rows, JsonObject row)
    {
        if (SyncPayload.LinkUid(row, "TaskID") is not { } taskUid || rows.Find(taskUid) is not { Deleted: false, Table: "CalendarTasks" } task) return false;
        var start = SyncPayload.Row(JsonNode.Parse(task.Payload)!.AsObject())["StartAt"];
        return ClientWrites.ParseDate(Text(row["VisitDate"])) is { } answered && ClientWrites.ParseDate(Text(start)) is { } current && answered == current;
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>True when the file is on a live message of <paramref name="conversationUid"/> sent by <paramref name="me"/>.</summary>
    internal static bool IsOwnFileIn(IRowWriter rows, string fileUid, string? conversationUid, string me)
    {
        if (conversationUid is null || rows.Find(fileUid) is not { Deleted: false, Table: "MessageAttachments" } file) return false;
        if (SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(file.Payload)!.AsObject()), "MessageID") is not { } messageUid) return false;
        if (rows.Find(messageUid) is not { Deleted: false, Table: "Messages" } message) return false;
        var sent = SyncPayload.Row(JsonNode.Parse(message.Payload)!.AsObject());
        return SyncPayload.LinkUid(sent, "ConversationID") == conversationUid && SyncPayload.LinkUid(sent, "SentByUserID") == me;
    }

    /// <summary>The link columns a table's site path starts with (<c>SessionID</c> of <c>SessionID&gt;TestSessions.UnitID&gt;…</c>).</summary>
    private static HashSet<string> SiteLinks(TableDef table) =>
        (table.SitePath ?? "").Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(a => a.Split('.')[0].Split('>')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
