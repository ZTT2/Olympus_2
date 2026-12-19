using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Who may push what (design §10.2, D18): administrators everything; physicists everything except other accounts and, on
/// their own <c>Users</c> record, only the columns everyone may push (not the username, the access level, client sites or
/// release pins); client accounts only their own <c>Users</c> record (as a physicist) and the rows they own of a table client
/// accounts may push. The password never travels (Q20). The practice settings in <see cref="AdministratorTables"/>, and taking
/// a locked record back to an unlocked state, are administrators' only (D297), as they are on the desktop. A client account
/// may also write what <see cref="ClientWrites"/> allows (D305), within its own sites (<see cref="ClientWriteCheck"/>). A trainee
/// account with a supervisor may also write test sessions and its own review requests (<see cref="TraineeWrites"/>, D306), never a
/// signature and never a delete (<see cref="TraineeWriteCheck"/>). Peer review rows (<c>TestReviews</c>) are only added, under
/// <see cref="ReviewWrites"/> (<see cref="ReviewWriteCheck"/>), an administrator's too, and deleted only with their test session.
/// A test session a trainee started or asked about is deleted by an administrator only. The Messages tables (D309) are written by staff only in their own name
/// (<see cref="StaffMessageCheck"/>) and deleted by a physicist only with the record they belong to. The training bench's sign-offs,
/// drill results and flashcard boxes (D318) are written under <see cref="TrainingWrites"/> (<see cref="TrainingWriteCheck"/>): a
/// trainee writes its own drill results and flashcards; a sign-off is added only and deleted by an administrator only. Comments
/// and private notes on any record (<see cref="RecordCommentWriteCheck"/>) and the CBT library's saved items and text versions
/// (<see cref="CbtWriteCheck"/>) are written under their own rules (D321): a trainee writes and deletes only its own CBT questions, private
/// notes and saved items (D338). Staff write visit answers and requested
/// documents (D325) only as <see cref="StaffSiteAnswerCheck"/> allows: never in a site's name. A physicist's permission overrides
/// (ADM.16, <see cref="PermissionCheck"/>) may take away signing or amending a test session, deleting one, and deciding a peer review. An account's preferences are its own
/// (<see cref="AccountPreferencesWriteCheck"/>), and a suite publish needs a second administrator's approval when the practice asks (<see cref="SuiteApprovalCheck"/>, SUI.13).
/// The recycled image guard's fingerprints and note (B4.13) are kept as <see cref="RecycledImageWriteCheck"/> says.
/// Imported past results (Q37) are added in the account's own name and never changed (<see cref="PastResultWriteCheck"/>; a delete is judged in <c>PushService</c>).
/// </summary>
public static class AccessRules
{
    private static readonly string[] AdministratorChildren = ["ClientSites", "UserReleasePins"];

    /// <summary>
    /// The administrator-only <c>Users</c> columns added after the first synced release: a stored record from before one lacks
    /// its key, and its owner's re-push may send the column's default. Never the username or the access level.
    /// </summary>
    private static readonly string[] LaterUserColumns = ["SeniorReviewer", "CanEnterDailyQc", "SuspendedDate", "ActiveUntil", "SupervisorID", PermissionOverrides.Column, ClientAreas.Column];

    /// <param name="rows">The push's writer, for a client write's sites and links (D305); without it a client write is refused.</param>
    /// <param name="now">The push's time, for a client write's dates (D305); the current time when not given.</param>
    public static bool CanUpsert(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload,
        IRowWriter? rows = null, DateTimeOffset? now = null)
    {
        var isReview = string.Equals(table.Name, ReviewWrites.Table, StringComparison.OrdinalIgnoreCase);
        // B3.10: an account's language is empty or one the client pages have, whoever writes it.
        if (table.Name == "Users" && !ClientLanguages.IsValidValue(SyncPayload.Row(merged)[ClientLanguages.Column])) return false;
        // D385: a fetal dose request names its patient only while the practice allows it, keeps its request and asker, and keeps an answered
        // letter unless it is answered again; from any account, administrators included (FetalDoseWriteCheck).
        if (FetalDoseWriteCheck.Covers(table.Name) && !FetalDoseWriteCheck.Allows(account, merged, stored, storedPayload, rows)) return false;
        // B3.09: a patient dose page has a code as made, no other live page's, and content the page can show.
        if (string.Equals(table.Name, DoseExplainerPages.Table, StringComparison.OrdinalIgnoreCase) && !IsSoundDosePage(uid, SyncPayload.Row(merged), rows))
            return false;
        // A service engineer's answer and its file (Q91): added by the service only, decided once by staff.
        if (EngineerFixWriteCheck.Concerns(table, merged, storedPayload)) return EngineerFixWriteCheck.Allows(account, table, merged, stored, storedPayload, rows);
        // Imported past results (Q37): an import, its tests and its file, administrators too.
        if (PastResultWriteCheck.Concerns(table, merged, storedPayload))
            return PastResultWriteCheck.Allows(account, table, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow);
        // Messages (D309): staff, administrators too, write only in their own name.
        if (AccessLevel.IsStaff(account.AccessLevel) && StaffMessageCheck.Covers(table.Name))
            return StaffMessageCheck.Allows(account, table, merged, stored, storedPayload, rows);
        // A site's visit answers and the documents asked of it (D325): staff, administrators too, never in a site's name.
        if (AccessLevel.IsStaff(account.AccessLevel) && StaffSiteAnswerCheck.Covers(table.Name))
            return StaffSiteAnswerCheck.Allows(account, table, uid, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow);
        // A site's down marks and visit ratings (Q76, Q48): staff, administrators too, only answer a mark, in their own name.
        if (AccessLevel.IsStaff(account.AccessLevel) && SiteReportWriteCheck.Covers(table.Name))
            return SiteReportWriteCheck.AllowsStaff(account, table, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow);
        // The training bench's per-account rows (D318): sign-offs, drill results and flashcard boxes, row by row for everyone.
        if (TrainingWrites.Covers(table.Name)) return TrainingWriteCheck.Allows(account, table, merged, stored, storedPayload, rows);
        // Comments and private notes on any record (D321): staff, administrators too, in their own name; only the author edits; a
        // trainee its own questions and private notes on CBT items (D338).
        if (RecordCommentWriteCheck.Covers(table.Name)) return RecordCommentWriteCheck.Allows(account, merged, stored, storedPayload, rows, now);
        // The CBT library's saved items and text versions (D321): own saved items only, a trainee's too (D338); a text version is added only.
        if (CbtWriteCheck.Covers(table.Name)) return CbtWriteCheck.Allows(account, table, merged, stored, storedPayload);
        // An account's own reminders, watches and queued sends (QoL B1): only its own rows, administrators included.
        if (OwnRowsWriteCheck.Covers(table.Name)) return OwnRowsWriteCheck.Allows(account, table.Name, uid, merged, stored, storedPayload, rows);
        // An account's own preferences (SET.17, SET.09): only its own row, administrators included; a trainee's too.
        if (AccountPreferencesWriteCheck.Covers(table.Name)) return AccountPreferencesWriteCheck.Allows(account, merged, stored, storedPayload);
        // Compliance and people (Q41 to Q46, Q95 to Q98): staff only; credentials are their account's own, a badge result is the site's primary physicist's.
        if (ComplianceWriteCheck.Covers(table.Name)) return ComplianceWriteCheck.Allows(account, table.Name, uid, merged, stored, storedPayload, rows);
        // Leave, its note and cover for a colleague (Q14, Q16): an account's own rows, or an administrator's; never in another's name.
        if (PlanningWriteCheck.Covers(table.Name)) return PlanningWriteCheck.Allows(account, table.Name, merged, stored, storedPayload, rows);
        // A problem report (Q23): a staff account's own, never changed afterwards but for an administrator's done mark.
        if (ProblemReportWriteCheck.Covers(table.Name)) return ProblemReportWriteCheck.Allows(account, uid, merged, stored, storedPayload, rows);
        // The picture of a site group (D378): staff, one small PNG.
        if (SiteGroupImageCheck.Covers(table.Name)) return SiteGroupImageCheck.Allows(account, merged, stored, storedPayload);
        // Agreements and money (QoL D3): administrators only, but a visit's own expenses, work outside an agreement and replacement plans.
        if (MoneyWriteCheck.Covers(table.Name)) return MoneyWriteCheck.Allows(account, table.Name, merged, stored, storedPayload, rows);
        // The recycled image guard (B4.13): fingerprints never change, and a signed series' note is never cleared; administrators too.
        if (RecycledImageWriteCheck.Covers(table.Name) && !RecycledImageWriteCheck.Allows(merged, storedPayload, rows)) return false;
        // A suite published while the practice asks for a second administrator (SUI.13): a current approval by another administrator.
        if (SuiteApprovalCheck.Covers(table.Name) && !SuiteApprovalCheck.Allows(account, merged, storedPayload, rows)) return false;
        // Q69: whoever takes a colleague's test session over, or gives it back, is named among its holders; administrators too.
        if (string.Equals(table.Name, DraftHolders.Table, StringComparison.OrdinalIgnoreCase) && storedPayload is not null && rows is not null
            && ReviewWriteCheck.TakesOverUnnamed(account, merged, storedPayload, rows)) return false;
        // An administrator's review rows are checked like anyone's (D326): a request only in its own name, a
        // self-approval only under the reviewer rule Self-approval, a decision only on a request asked of it and, under Senior
        // reviewers, only as a senior reviewer.
        if (account.AccessLevel == AccessLevel.Administrator)
            return !isReview || (rows is not null && ReviewWriteCheck.Allows(account, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow));
        if (table.Name == "Users") return IsOwnProfileEdit(account, table, uid, merged, stored, storedPayload);
        // Administrator-only settings (D297): another account may only send back what the service already holds (an
        // installation's copy of a built-in seed), which changes nothing.
        if (AdministratorTables.Covers(table, uid))
            return stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload);
        if (AdministratorTables.Unlocks(table, merged, storedPayload)) return false;
        // Peer review rows (D306): added only, by the rules of ReviewWrites; a trainee's also by its own rules below.
        if (isReview && (account.AccessLevel is not (AccessLevel.Physicist or AccessLevel.Trainee) || rows is null
                         || !ReviewWriteCheck.Allows(account, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow)))
            return false;
        // The account that started a test session is set once (D306): nobody but an administrator changes it, so a trainee's
        // session can't be taken over to self-approve it (D326).
        if (string.Equals(table.Name, "TestSessions", StringComparison.OrdinalIgnoreCase) && storedPayload is not null
            && SyncPayload.Canonical(SyncPayload.Row(merged)[TraineeWrites.CreatorColumn]) != SyncPayload.Canonical(SyncPayload.Row(storedPayload)[TraineeWrites.CreatorColumn]))
            return false;
        // ADM.16: a physicist whose synced permission overrides take Sign Tests away neither signs a test session nor changes a
        // signed one (an amendment).
        if (string.Equals(table.Name, "TestSessions", StringComparison.OrdinalIgnoreCase) && account.AccessLevel == AccessLevel.Physicist
            && PermissionCheck.Signs(merged, storedPayload) && (rows is null || PermissionCheck.Denies(rows, account.UserUid, PermissionOverrides.SignTests)))
            return false;
        if (AccessLevel.IsStaff(account.AccessLevel)) return true;
        // A supervised trainee's testing (D306): test sessions without a signature, and its own review requests.
        if (TraineeWrites.Covers(table.Name))
            return account.AccessLevel == AccessLevel.Trainee && rows is not null && TraineeWriteCheck.Allows(account, table, merged, storedPayload, rows);
        // The client writes of D305: only under a rule, within the account's own sites; never anything else of these tables.
        if (ClientWrites.Covers(table.Name))
            return account.AccessLevel == AccessLevel.Client && rows is not null
                   && ClientWriteCheck.Allows(account, table, uid, merged, stored, storedPayload, rows, now ?? DateTimeOffset.UtcNow);
        return OwnsRow(account, table, OwnerOf(table, uid, SyncPayload.Row(merged)), stored);
    }

    /// <param name="deletedWith">The Uids the same delete group removes: a review row goes only with its test session (D306).</param>
    /// <param name="rows">The push's writer: whether a comment's record or a CBT text is deleted on the service (D321).</param>
    public static bool CanDelete(Account account, TableDef table, StoredRow? stored, IReadOnlySet<string>? deletedWith = null,
        IRowWriter? rows = null)
    {
        // A record under an active legal hold is deleted by nobody, administrators included (B3.28).
        if (stored is { Deleted: false } && rows is not null && LegalHoldCheck.Holds(rows, stored)) return false;
        if (stored is { Deleted: false } && EngineerFixWriteCheck.Concerns(stored)) return EngineerFixWriteCheck.MayDelete(account);
        // A comment goes with its author, an administrator or its record; a CBT text version only with its text, administrators
        // included; a saved CBT item with its account, an administrator or its item (D321).
        if (RecordCommentWriteCheck.Covers(table.Name) && stored is { Deleted: false })
            return RecordCommentWriteCheck.MayDelete(account, stored, rows, deletedWith);
        if (CbtWriteCheck.Covers(table.Name) && stored is { Deleted: false })
            return CbtWriteCheck.MayDelete(account, table, stored, rows, deletedWith);
        if (OwnRowsWriteCheck.Covers(table.Name) && stored is { Deleted: false })
            return OwnRowsWriteCheck.MayDelete(account, stored, rows, deletedWith);
        if (AccountPreferencesWriteCheck.Covers(table.Name) && stored is { Deleted: false })
            return AccountPreferencesWriteCheck.MayDelete(account, stored, rows, deletedWith);
        if (PlanningWriteCheck.Covers(table.Name) && stored is { Deleted: false }) return PlanningWriteCheck.MayDelete(account, stored);
        if (ProblemReportWriteCheck.Covers(table.Name) && stored is { Deleted: false }) return ProblemReportWriteCheck.MayDelete(account, stored);
        if (ComplianceWriteCheck.Covers(table.Name) && stored is { Deleted: false }) return ComplianceWriteCheck.MayDelete(account, table.Name, stored, rows);
        if (MoneyWriteCheck.Covers(table.Name) && stored is { Deleted: false }) return MoneyWriteCheck.MayDelete(account, table.Name, stored, deletedWith);
        // A site's down mark or visit rating is never deleted on its own, only with its unit or site (Q76, Q48); administrators too.
        if (SiteReportWriteCheck.Covers(table.Name) && stored is { Deleted: false })
            return AccessLevel.IsStaff(account.AccessLevel) && stored.ParentUid is { } above && deletedWith?.Contains(above) == true;
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (table.Name == "Users") return false;
        if (AdministratorTables.Covers(table, stored?.Uid ?? "")) return false;
        // A locked record (an Approved or Archived shielding design) is never deleted from another account's computer: the
        // desktop refuses it (D127), and delete-then-recreate would get round the unlock rule above (D297).
        if (table.Lock is not null && stored is { Deleted: false } && ConflictResolver.IsLocked(table, JsonNode.Parse(stored.Payload)!.AsObject()))
            return false;
        // A peer review row is never deleted on its own, only with its test session (a staff account's delete of the session).
        if (string.Equals(table.Name, ReviewWrites.Table, StringComparison.OrdinalIgnoreCase) && stored is { Deleted: false })
            return AccessLevel.IsStaff(account.AccessLevel) && stored.ParentUid is { } session && deletedWith?.Contains(session) == true;
        // A conversation, a message, a receipt or a file is deleted by a physicist only with the record it belongs to (its site's
        // delete takes its conversations along), never on its own (D309): nobody deletes a sent message.
        if (StaffMessageCheck.Covers(table.Name) && stored is { Deleted: false })
            return AccessLevel.IsStaff(account.AccessLevel) && stored.ParentUid is { } parent && deletedWith?.Contains(parent) == true;
        // A competency sign-off is deleted by an administrator only (its account's delete takes it along, D318).
        if (string.Equals(table.Name, TrainingWrites.SignOffs, StringComparison.OrdinalIgnoreCase) && stored is { Deleted: false }) return false;
        // A test session a trainee started or asked about is deleted by an administrator only (D326): a physicist can't
        // remove a trainee's work, or its review trail, from the record.
        if (string.Equals(table.Name, "TestSessions", StringComparison.OrdinalIgnoreCase) && stored is { Deleted: false }
            && (rows is null || ReviewWriteCheck.TraineeTouched(rows, stored)))
            return false;
        // ADM.16: a physicist whose synced permission overrides take Delete Tests away deletes no test session (a unit's delete
        // that takes its sessions along included).
        if (string.Equals(table.Name, "TestSessions", StringComparison.OrdinalIgnoreCase) && stored is { Deleted: false }
            && account.AccessLevel == AccessLevel.Physicist && (rows is null || PermissionCheck.Denies(rows, account.UserUid, PermissionOverrides.DeleteTests)))
            return false;
        if (AccessLevel.IsStaff(account.AccessLevel)) return true;
        if (ClientWrites.Covers(table.Name)) return false;   // a client account never deletes what it may write (D305)
        if (TraineeWrites.Covers(table.Name)) return false;  // nor a trainee what it may write (D306)
        return OwnsRow(account, table, stored?.OwnerUid ?? account.UserUid, stored);
    }

    /// <summary>The account a row belongs to (<see cref="TableDef.Owner"/>): the row itself for <c>Users</c>, else its owner link.</summary>
    public static string? OwnerOf(TableDef table, string uid, JsonObject row) =>
        table.Owner switch
        {
            null => null,
            SyncSchema.UidColumn => uid,
            var column => SyncPayload.LinkUid(row, column)
        };

    private static bool OwnsRow(Account account, TableDef table, string? owner, StoredRow? stored) =>
        table is { ClientCanPush: true, HasOwner: true } && account.UserUid is { } me && owner == me && (stored is null || stored.OwnerUid == me);

    /// <summary>A patient dose page's code is one as made and no other live page's; its content is one the page can show (B3.09).</summary>
    private static bool IsSoundDosePage(string uid, JsonObject row, IRowWriter? rows)
    {
        var code = row["Code"] is JsonValue c && c.TryGetValue<string>(out var s) ? s : null;
        if (!DoseExplainerPages.IsCode(code) || rows is null) return false;
        if (DoseExplainerPages.Read(row["Content"] is JsonValue v && v.TryGetValue<string>(out var json) ? json : null) is null) return false;
        return rows.LiveNaming(DoseExplainerPages.Table, null, "Code", [code!]).All(other => other == uid);
    }

    private static bool IsOwnProfileEdit(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (stored is null || storedPayload is null || stored.Deleted || account.UserUid != uid) return false;
        var now = SyncPayload.Row(merged);
        var before = SyncPayload.Row(storedPayload);
        foreach (var column in table.Columns.Where(c => c.Push == PushLevel.AdministratorOnly))
            if (SyncPayload.Canonical(now[column.Name]) != SyncPayload.Canonical(before[column.Name])
                && !(LaterUserColumns.Contains(column.Name) && !before.ContainsKey(column.Name) && IsColumnDefault(now[column.Name]))) return false;
        var kidsNow = SyncPayload.Children(merged);
        var kidsBefore = SyncPayload.Children(storedPayload);
        return AdministratorChildren.All(child =>
            SyncPayload.Canonical(kidsNow?[child]) == SyncPayload.Canonical(kidsBefore?[child]));
    }

    /// <summary>
    /// A value an administrator-only column has before anyone set it (null, empty, 0 or false): a stored Users record from before
    /// the column existed (D326's <c>SeniorReviewer</c>) lacks the key, and its owner's re-push sends the default.
    /// </summary>
    private static bool IsColumnDefault(JsonNode? value) => value switch
    {
        null => true,
        JsonValue v when v.TryGetValue<bool>(out var b) => !b,
        JsonValue v when v.TryGetValue<string>(out var s) => string.IsNullOrEmpty(s),
        JsonValue v when v.TryGetValue<long>(out var l) => l == 0,
        JsonValue v when v.TryGetValue<double>(out var d) => d == 0,
        _ => false
    };
}
