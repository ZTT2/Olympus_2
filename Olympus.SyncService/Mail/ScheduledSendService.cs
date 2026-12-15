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
/// the pass began is kept. A message is posted (under a random Uid, so nobody can claim it beforehand) and its row marked Sent in the
/// same transaction: both happen or neither does. An email is first checked for a mail server and room in the hour's limits for all its
/// addresses; if there is none it stays Queued (and is marked Failed 7 days after its time). Otherwise it is marked <c>Sending</c> (a state
/// no push can change), sent (once per address, by the row's Uid), then marked Sent or Failed only if the row is still the one marked
/// Sending. A row found in Sending at the start of a pass was left by a stop: it is marked Failed with a line saying some addresses may
/// have received it, and is never sent again.
/// </para>
/// A pass reads only the Uid, state and time of each row in SQL and loads one row at a time. A change to Queued or Sending writes no history, and
/// no history, conflict or deleted copy of a row keeps the file's bytes (its name, size and checksum stay).
/// The sender's account is read again at send time: a disabled, ended, non-staff or reset (temporary password) account sends nothing.
/// The sender's name is the display name of its live Users row, never the login name. Text over <see cref="ClientWrites.MaxBodyLength"/>
/// is refused, never cut. An email goes only where <see cref="MailBridge.RecipientRule"/> allows, within a per-account hourly limit and a share of
/// the hourly total of its own.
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

    /// <summary>A test's hook: called for an email after its row was marked Sending and before the mail goes out.</summary>
    public Func<string, Task>? BeforeSend { get; set; }

    /// <summary>Sends every queued item whose time has come; returns how many were sent or failed in this pass.</summary>
    public async Task<int> RunDueAsync(CancellationToken cancel, DateTimeOffset? at = null)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var now = at ?? time.GetUtcNow();
            var finished = 0;
            var stubs = rows.LiveStubs(Table, "State", "SendAt");
            foreach (var stub in stubs.Where(s => s[0] == Sending))
            {
                WriteState(stub.Uid, stub.Seq, Failed, "It was interrupted while sending. Some addresses may have received it: check the mail log. It is not sent again.", now);
                finished++;
            }

            foreach (var stub in stubs.Where(s => s[0] == Queued && IsDue(s[1], now)))
            {
                if (BeforeJudge is not null) await BeforeJudge(stub.Uid).ConfigureAwait(false);
                finished += await SendOneAsync(stub.Uid, now, cancel).ConfigureAwait(false);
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
        foreach (var stub in rows.LiveStubs(Table, "State").Where(s => s.OwnerUid == userUid && s[0] == Queued).ToList())
            WriteState(stub.Uid, stub.Seq, Cancelled, "Cancelled: an administrator reset the password of this account.", now);
    }

    private async Task<int> SendOneAsync(string uid, DateTimeOffset now, CancellationToken cancel)
    {
        string owner;
        string account;
        string name;
        string subject;
        string body;
        List<string> addresses = [];
        MailAttachment? attachment = null;
        // One transaction: judge the row again, then (a message) post and mark it Sent, or (an email) mark it Sending.
        using (var w = rows.BeginWrite())
        {
            if (w.Find(uid) is not { Deleted: false } stored) return 0;
            var row = Row(stored);
            if (State(stored) != Queued || !IsDue(Text(row, "SendAt"), now)) return 0;
            owner = stored.OwnerUid ?? "";
            if (accounts.FindByUserUid(owner) is not { } sender || !sender.CanSignIn(now) || !AccessLevel.IsStaff(sender.AccessLevel))
                return Commit(w, stored, row, Failed, "The sender's account can no longer send.", now);
            if (sender.PasswordChangeRequired) return 0;   // held: an account with a temporary password sends nothing (its queue is cancelled at the reset)
            account = sender.Username;
            name = DisplayNameOf(w, owner, sender.Username);
            var kind = Text(row, "Kind") ?? "";
            body = Text(row, "Body") ?? "";
            subject = (Text(row, "Subject") ?? "Message from Olympus").ReplaceLineEndings(" ");
            if (body.Trim().Length == 0) return Commit(w, stored, row, Failed, "There is nothing to send.", now);
            if (body.Length > ClientWrites.MaxBodyLength) return Commit(w, stored, row, Failed, $"The text is over {ClientWrites.MaxBodyLength} characters. It was not sent.", now);
            switch (kind)
            {
                case KindMessage:
                    if (SyncPayload.LinkUid(row, "ConversationID") is not { } conversationUid || w.Find(conversationUid) is not { Table: "Conversations", Deleted: false })
                        return Commit(w, stored, row, Failed, "The conversation is gone.", now);
                    if (ArchivedSites.Is(w.Find, w.Find(conversationUid)!.SiteUid))
                        return Commit(w, stored, row, Failed, "The site is archived. The message was not sent.", now);
                    // A random Uid: the post and the Sent mark are one transaction, so a stop can never post it twice, and no one can claim the Uid first.
                    var posted = SyncUid.New();
                    PostMessage(w, posted, conversationUid, body, owner, name, now);
                    return CommitThenQueue(w, stored, row, posted, now);
                case KindEmail:
                    addresses = (Text(row, "Recipients") ?? "").Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Where(MailBridge.IsAddress).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecipients).ToList();
                    if (addresses.Count == 0) return Commit(w, stored, row, Failed, "There is no valid address to send to.", now);
                    if (addresses.Select(RecipientProblem).FirstOrDefault(p => p is not null) is { } refused)
                        return Commit(w, stored, row, Failed, refused, now);
                    if (ScheduledAttachments.NameOf(row) is { } fileName)
                    {
                        if (ScheduledAttachments.DataOf(row) is not { } data)
                        {
                            // Held: the file is not there (yet). A row that waited a day for it fails, so the email never goes without its file.
                            return Waited(row, now) >= ScheduledAttachments.WaitForFile
                                ? Commit(w, stored, row, Failed, "The file never arrived within 24 hours. The email was not sent.", now)
                                : 0;
                        }

                        if (ScheduledAttachments.Check(fileName, ScheduledAttachments.SizeOf(row), ScheduledAttachments.HashOf(row), data) is { } bad)
                            return Commit(w, stored, row, Failed, bad + " The email was not sent.", now);
                        attachment = new MailAttachment(Path.GetFileName(fileName.Trim()), ScheduledAttachments.ContentType(fileName)!, data);
                    }

                    // Before the row is marked Sending: a server and room in every limit for all addresses. Otherwise it stays Queued, touched not at all.
                    switch (mail.RoomFor(account, uid, addresses))
                    {
                        case ScheduledRoom.NeverFits:
                            return Commit(w, stored, row, Failed, $"Too many addresses for one hour ({addresses.Count}). It was not sent.", now);
                        case ScheduledRoom.NoServer or ScheduledRoom.NoRoomNow:
                            return Waited(row, now) >= ScheduledAttachments.WaitForMail
                                ? Commit(w, stored, row, Failed, "No mail server could send it within 7 days. The email was not sent.", now)
                                : 0;
                    }

                    Mark(w, stored, row, Sending, null, now);
                    w.Commit();
                    break;
                default:
                    return Commit(w, stored, row, Failed, "Unknown kind of send.", now);
            }
        }

        // The email goes out outside the transaction; the row says Sending, which no push can change.
        if (BeforeSend is not null) await BeforeSend(uid).ConfigureAwait(false);
        var outcome = await mail.SendScheduledAsync(account, name, uid, addresses, subject, body, cancel, attachment).ConfigureAwait(false);
        if (outcome == ScheduledMailOutcome.Waiting)
        {
            Requeue(uid, now);
            return 0;
        }

        if (rows.Find(uid) is not { Deleted: false } current || State(current) != Sending) return 0;
        WriteState(uid, current.Seq, outcome == ScheduledMailOutcome.Sent ? Sent : Failed, outcome == ScheduledMailOutcome.Sent ? null : "The email could not be sent.", now);
        return 1;
    }

    /// <summary>
    /// A limit or the server stopped the mail after the row was marked Sending (a race): back to Queued for the next pass, but only if the row is still the
    /// one marked Sending, the account may still send (a reset or a suspension cancels it) and the 7 days are not over.
    /// </summary>
    private void Requeue(string uid, DateTimeOffset now)
    {
        using var w = rows.BeginWrite();
        if (w.Find(uid) is not { Deleted: false } stored || State(stored) != Sending) return;
        var row = Row(stored);
        if (accounts.FindByUserUid(stored.OwnerUid ?? "") is not { } sender || !sender.CanSignIn(now) || !AccessLevel.IsStaff(sender.AccessLevel) || sender.PasswordChangeRequired)
            Mark(w, stored, row, Cancelled, "Cancelled: the account can no longer send.", now);
        else if (Waited(row, now) >= ScheduledAttachments.WaitForMail)
            Mark(w, stored, row, Failed, "No mail server could send it within 7 days. The email was not sent.", now);
        else
            Mark(w, stored, row, Queued, null, now);
        w.Commit();
    }

    /// <summary>
    /// Why the address may not receive a scheduled email, or null when it may: the one rule (<see cref="MailBridge.RecipientRule"/>) is the address a
    /// staff account confirmed by a code (an active, not suspended, not ended account), an address or domain on the administrator's list, or a site
    /// contact, of a site in use, whose stored row an administrator last wrote. A site contact a physicist added, or an unconfirmed profile address, is not enough.
    /// </summary>
    private string? RecipientProblem(string address)
    {
        if (MailBridge.IsListed(address, mail.ApprovedRecipients)) return null;
        var now = time.GetUtcNow();
        foreach (var accountUid in mail.AccountsConfirmedFor(address))
            if (accounts.FindByUid(accountUid) is { } confirmed && confirmed.CanSignIn(now) && AccessLevel.IsStaff(confirmed.AccessLevel)) return null;
        foreach (var contact in rows.LiveRows("SiteContacts"))
            if (string.Equals(Text(Row(contact), "Email")?.Trim(), address, StringComparison.OrdinalIgnoreCase)
                && accounts.FindByUsername(contact.ChangedBy) is { } writer && writer.AccessLevel == AccessLevel.Administrator && writer.CanSignIn(now)
                && !ArchivedSites.Is(rows.Find, SyncPayload.LinkUid(Row(contact), "SiteID"))) return null;   // nothing goes out for an archived client (Q75)
        return $"{address} is not allowed. {MailBridge.RecipientRule}";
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

    /// <summary>
    /// Writes the row in its new state. A change that finishes the row (Sent, Failed, Cancelled) keeps the old version in history (without the file's
    /// bytes); a change to Queued or Sending writes none, so a waiting email never grows the history.
    /// </summary>
    private void Mark(IRowWriter w, StoredRow stored, JsonObject row, string state, string? problem, DateTimeOffset now)
    {
        var table = SyncSchema.Find(Table)!;
        var changed = (JsonObject)row.DeepClone();
        changed["State"] = state;
        changed["SentAt"] = state == Sent ? now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) : null;
        changed["Problem"] = problem;
        if (state is not (Queued or Sending) && changed.ContainsKey(ScheduledAttachments.DataColumn)) changed[ScheduledAttachments.DataColumn] = null;   // the file is cleared once the row is finished
        var payload = SyncPayload.Compose(table, changed, null);
        if (state is not (Queued or Sending)) w.AddHistory(stored, "send-later", now);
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

    /// <summary>How long ago the row's time was (zero when it has none or is still to come).</summary>
    private static TimeSpan Waited(JsonObject row, DateTimeOffset now) =>
        DateTimeOffset.TryParse(Text(row, "SendAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) && now > due ? now - due : TimeSpan.Zero;

    private static bool IsDue(string? sendAt, DateTimeOffset now) =>
        DateTimeOffset.TryParse(sendAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) && due <= now;

    private static JsonObject Row(StoredRow stored) => SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());

    private static string? State(StoredRow stored) => Text(Row(stored), "State");

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>How a scheduled email ended: sent, still waiting (no mail server or a limit), or failed.</summary>
public enum ScheduledMailOutcome { Sent, Waiting, Failed }

/// <summary>Whether a scheduled email can go out now: yes; no mail server; no room in an hour's limit yet; or too many addresses ever to fit one hour.</summary>
public enum ScheduledRoom { Yes, NoServer, NoRoomNow, NeverFits }
