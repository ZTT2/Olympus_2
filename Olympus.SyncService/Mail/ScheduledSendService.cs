using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Mail;

/// <summary>
/// Send later on the sync service (Q34). A staff account queues a send in its own <c>ScheduledSends</c> row (private to it, see
/// <see cref="OwnRowsWriteCheck"/>); at the time stored in the row (UTC) the service sends it even when the sender's computer is
/// off: a <c>Message</c> is posted into its conversation as a practice message (the bridge then emails the site's contacts, as for
/// any practice message), an <c>Email</c> goes to its typed addresses.
/// <para>
/// Each row is judged again just before it is sent, inside one write transaction, so a cancel, a move or a delete that arrived since
/// the pass began is kept. A message is posted and its row marked Sent in the same transaction, under a Uid derived from the row's
/// Uid, so a stop at any point can never post it twice. An email is first marked <c>Sending</c> (a state no push can change), then
/// sent (once per address, by the row's Uid), then marked Sent or Failed only if the row is still the one marked Sending. A row found
/// in Sending at the start of a pass was left by a stop: it is marked Failed with a line saying some addresses may have received it,
/// and is never sent again.
/// </para>
/// The sender's account is read again at send time: a disabled, ended, non-staff or reset (temporary password) account sends nothing.
/// The sender's name is the display name of its live Users row, never the login name. Text over <see cref="ClientWrites.MaxBodyLength"/>
/// is refused, never cut. An email goes only to staff addresses, site contacts and the administrator's approved list, within a
/// per-account hourly limit and a share of the hourly limit of its own.
/// </summary>
public sealed class ScheduledSendService(IRowStore rows, AccountStore accounts, MailBridgeService mail, TimeProvider time, ILogger<ScheduledSendService> log)
{
    public const string Table = "ScheduledSends", Queued = "Queued", Sending = "Sending", Sent = "Sent", Failed = "Failed", Cancelled = "Cancelled";
    public const string KindMessage = "Message", KindEmail = "Email";

    /// <summary>The ChangedBy of a row the service marks sent or failed.</summary>
    public const string ChangedBy = "Send later";

    /// <summary>Most addresses one scheduled email goes to.</summary>
    public const int MaxRecipients = 25;

    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>A test's hook: called for each due row after the pass read its list and before the row is judged again.</summary>
    public Func<string, Task>? BeforeJudge { get; set; }

    /// <summary>Sends every queued item whose time has come; returns how many were sent or failed in this pass.</summary>
    public async Task<int> RunDueAsync(CancellationToken cancel, DateTimeOffset? at = null)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var now = at ?? time.GetUtcNow();
            var finished = 0;
            foreach (var stored in rows.LiveRows(Table).Where(r => State(r) == Sending))
            {
                WriteState(stored.Uid, stored.Seq, Failed, "It was interrupted while sending. Some addresses may have received it: check the mail log. It is not sent again.", now);
                finished++;
            }

            foreach (var uid in rows.LiveRows(Table).Where(r => State(r) == Queued && IsDue(Row(r), now)).Select(r => r.Uid).ToList())
            {
                if (BeforeJudge is not null) await BeforeJudge(uid).ConfigureAwait(false);
                finished += await SendOneAsync(uid, now, cancel).ConfigureAwait(false);
            }

            return finished;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Cancels the queued sends of an account whose password an administrator reset: nothing it queued goes out after a reset.</summary>
    public void CancelQueuedFor(string userUid, DateTimeOffset? at = null)
    {
        var now = at ?? time.GetUtcNow();
        foreach (var stored in rows.LiveRows(Table).Where(r => r.OwnerUid == userUid && State(r) == Queued).ToList())
            WriteState(stored.Uid, stored.Seq, Cancelled, "Cancelled: an administrator reset the password of this account.", now);
    }

    private async Task<int> SendOneAsync(string uid, DateTimeOffset now, CancellationToken cancel)
    {
        string kind;
        string owner;
        string account;
        string name;
        string subject;
        string body;
        List<string> addresses = [];
        MailAttachment? attachment = null;
        string posted;
        // One transaction: judge the row again, then (a message) post and mark it Sent, or (an email) mark it Sending.
        using (var w = rows.BeginWrite())
        {
            if (w.Find(uid) is not { Deleted: false } stored) return 0;
            var row = Row(stored);
            if (State(stored) != Queued || !IsDue(row, now)) return 0;
            owner = stored.OwnerUid ?? "";
            if (accounts.FindByUserUid(owner) is not { } sender || !sender.CanSignIn(now) || !AccessLevel.IsStaff(sender.AccessLevel))
                return Commit(w, stored, row, Failed, "The sender's account can no longer send.", now);
            if (sender.PasswordChangeRequired) return 0;   // held: an account with a temporary password sends nothing (its queue is cancelled at the reset)
            account = sender.Username;
            name = DisplayNameOf(w, owner, sender.Username);
            kind = Text(row, "Kind") ?? "";
            body = Text(row, "Body") ?? "";
            subject = (Text(row, "Subject") ?? "Message from Olympus").ReplaceLineEndings(" ");
            if (body.Trim().Length == 0) return Commit(w, stored, row, Failed, "There is nothing to send.", now);
            if (body.Length > ClientWrites.MaxBodyLength) return Commit(w, stored, row, Failed, $"The text is over {ClientWrites.MaxBodyLength} characters. It was not sent.", now);
            switch (kind)
            {
                case KindMessage:
                    if (SyncPayload.LinkUid(row, "ConversationID") is not { } conversationUid || w.Find(conversationUid) is not { Table: "Conversations", Deleted: false })
                        return Commit(w, stored, row, Failed, "The conversation is gone.", now);
                    posted = SyncUid.Deterministic("Messages", "send-later:" + uid);
                    if (w.Find(posted) is null) PostMessage(w, posted, conversationUid, body, owner, name, now);
                    return CommitThenQueue(w, stored, row, posted, now);
                case KindEmail:
                    addresses = (Text(row, "Recipients") ?? "").Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Where(MailBridge.IsAddress).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecipients).ToList();
                    if (addresses.Count == 0) return Commit(w, stored, row, Failed, "There is no valid address to send to.", now);
                    if (addresses.FirstOrDefault(a => !AllowedRecipient(a)) is { } refused)
                        return Commit(w, stored, row, Failed, $"{refused} is not a staff address, a site contact or an address an administrator approved.", now);
                    if (ScheduledAttachments.NameOf(row) is { } fileName)
                    {
                        if (ScheduledAttachments.DataOf(row) is not { } data)
                        {
                            // Held: the file is not there (yet). A row that waited a day for it fails, so the email never goes without its file.
                            return DateTimeOffset.TryParse(Text(row, "SendAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) && now - due >= ScheduledAttachments.WaitForFile
                                ? Commit(w, stored, row, Failed, "The file never arrived within 24 hours. The email was not sent.", now)
                                : 0;
                        }

                        if (ScheduledAttachments.Check(fileName, ScheduledAttachments.SizeOf(row), ScheduledAttachments.HashOf(row), data) is { } bad)
                            return Commit(w, stored, row, Failed, bad + " The email was not sent.", now);
                        attachment = new MailAttachment(Path.GetFileName(fileName.Trim()), ScheduledAttachments.ContentType(fileName)!, data);
                    }

                    Mark(w, stored, row, Sending, null, now);
                    w.Commit();
                    break;
                default:
                    return Commit(w, stored, row, Failed, "Unknown kind of send.", now);
            }
        }

        // The email goes out outside the transaction; the row says Sending, which no push can change.
        var outcome = await mail.SendScheduledAsync(account, name, uid, addresses, subject, body, cancel, attachment).ConfigureAwait(false);
        if (outcome == ScheduledMailOutcome.Waiting)
        {
            // No mail server or a limit: back to Queued for the next pass, only if the row is still the one marked Sending.
            if (rows.Find(uid) is { Deleted: false } waiting && State(waiting) == Sending) WriteState(uid, waiting.Seq, Queued, null, now);
            return 0;
        }

        if (rows.Find(uid) is not { Deleted: false } current || State(current) != Sending) return 0;
        WriteState(uid, current.Seq, outcome == ScheduledMailOutcome.Sent ? Sent : Failed, outcome == ScheduledMailOutcome.Sent ? null : "The email could not be sent.", now);
        return 1;
    }

    /// <summary>True when the address is a staff account's, a site contact's, or on the administrator's approved list.</summary>
    private bool AllowedRecipient(string address)
    {
        if (MailBridge.IsListed(address, mail.ApprovedRecipients)) return true;
        foreach (var user in rows.LiveRows("Users"))
            if (string.Equals(Text(Row(user), "EMail")?.Trim(), address, StringComparison.OrdinalIgnoreCase) && AccessLevel.IsStaff(AccessLevel.FromPayload(Row(user)["AccessLevel"]))) return true;
        foreach (var contact in rows.LiveRows("SiteContacts"))
            if (string.Equals(Text(Row(contact), "Email")?.Trim(), address, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The display name of the owner's live Users row ("First Last"), falling back to the login name.</summary>
    private static string DisplayNameOf(IRowWriter w, string userUid, string username)
    {
        var name = w.Find(userUid) is { Deleted: false } user ? ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())) : username;
        return name.Length <= 200 ? name : name[..200];
    }

    private void PostMessage(IRowWriter w, string uid, string conversationUid, string body, string ownerUid, string senderName, DateTimeOffset now)
    {
        var table = SyncSchema.Find("Messages")!;
        var row = new JsonObject
        {
            ["ConversationID"] = new JsonObject { ["uid"] = conversationUid },
            ["Side"] = ClientWrites.PracticeSide,
            ["Body"] = body,
            ["SentByUserID"] = new JsonObject { ["uid"] = ownerUid },
            ["SentByName"] = senderName,
            ["SentDate"] = time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ["UnitID"] = null,
            ["TestSessionID"] = null,
            ["ReportDeliveryID"] = null,
            ["TestIssueID"] = null,
            ["Notice"] = null,
            ["Via"] = null
        };
        var payload = SyncPayload.Compose(table, row, null);
        var stored = new StoredRow(table.Name, uid, w.AllocateSeq(), RowDerivation.SiteUid(w, table, uid, row), RowDerivation.ParentUid(table, row),
            AccessRules.OwnerOf(table, uid, row), RowDerivation.VisibleVia(table, row), RowDerivation.NaturalKey(table, row),
            RowDerivation.ClientVisible(w, table, row), false, null, SyncPayload.Hash(payload), SyncPayload.Canonical(payload), now, now, ChangedBy, "send-later");
        w.Put(stored, null);
    }

    /// <summary>Marks the row (in the open transaction) as <paramref name="state"/> and commits.</summary>
    private int Commit(IRowWriter w, StoredRow stored, JsonObject row, string state, string? problem, DateTimeOffset now)
    {
        Mark(w, stored, row, state, problem, now);
        w.Commit();
        if (state == Failed) log.LogInformation("A scheduled send was not sent: {Reason}.", problem);
        return 1;
    }

    /// <summary>The message is already put: marks the row Sent, commits, then asks the bridge to email the site's contacts (its own catch).</summary>
    private int CommitThenQueue(IRowWriter w, StoredRow stored, JsonObject row, string messageUid, DateTimeOffset now)
    {
        Mark(w, stored, row, Sent, null, now);
        w.Commit();
        try
        {
            mail.QueueSent([messageUid]);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("A scheduled message was posted but the bridge could not queue its email: {Error}.", e.GetType().Name);
        }

        return 1;
    }

    private void Mark(IRowWriter w, StoredRow stored, JsonObject row, string state, string? problem, DateTimeOffset now)
    {
        var table = SyncSchema.Find(Table)!;
        var changed = (JsonObject)row.DeepClone();
        changed["State"] = state;
        changed["SentAt"] = state == Sent ? now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) : null;
        changed["Problem"] = problem;
        if (state is not (Queued or Sending) && changed.ContainsKey(ScheduledAttachments.DataColumn)) changed[ScheduledAttachments.DataColumn] = null;   // the file is cleared once the row is finished
        var payload = SyncPayload.Compose(table, changed, null);
        w.AddHistory(stored, "send-later", now);
        w.Put(stored with { Seq = w.AllocateSeq(), PayloadHash = SyncPayload.Hash(payload), Payload = SyncPayload.Canonical(payload), ChangedAt = now, DeviceChangedAt = now,
            ChangedBy = ChangedBy, DeviceUid = "send-later" }, null);
    }

    /// <summary>Writes a new state, only when the stored row is still the one with <paramref name="expectedSeq"/> (a row that changed since is left alone).</summary>
    private void WriteState(string uid, long expectedSeq, string state, string? problem, DateTimeOffset now)
    {
        using var w = rows.BeginWrite();
        if (w.Find(uid) is not { Deleted: false } stored || stored.Seq != expectedSeq) return;
        Mark(w, stored, Row(stored), state, problem, now);
        w.Commit();
    }

    private static bool IsDue(JsonObject row, DateTimeOffset now) =>
        DateTimeOffset.TryParse(Text(row, "SendAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) && due <= now;

    private static JsonObject Row(StoredRow stored) => SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());

    private static string? State(StoredRow stored) => Text(Row(stored), "State");

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>How a scheduled email ended: sent, still waiting (no mail server or a limit), or failed.</summary>
public enum ScheduledMailOutcome { Sent, Waiting, Failed }
