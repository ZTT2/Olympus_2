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
/// any practice message), an <c>Email</c> goes to its typed addresses. The sender's account is checked again at send time: a
/// disabled, ended or non-staff account sends nothing, and the row is marked Failed with the reason. Each row sends once: its
/// State leaves Queued in the same pass, and an email is logged once per address by the row's Uid. No mail server set: an Email
/// stays queued, a Message is still posted.
/// </summary>
public sealed class ScheduledSendService(IRowStore rows, AccountStore accounts, MailBridgeService mail, TimeProvider time, ILogger<ScheduledSendService> log)
{
    public const string Table = "ScheduledSends", Queued = "Queued", Sent = "Sent", Failed = "Failed";
    public const string KindMessage = "Message", KindEmail = "Email";

    /// <summary>The ChangedBy of a row the service marks sent or failed.</summary>
    public const string ChangedBy = "Send later";

    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Sends every queued item whose time has come; returns how many were sent or failed in this pass.</summary>
    public async Task<int> RunDueAsync(CancellationToken cancel, DateTimeOffset? at = null)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var now = at ?? time.GetUtcNow();
            var finished = 0;
            foreach (var stored in rows.LiveRows(Table))
            {
                var row = SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());
                if (Text(row, "State") != Queued || !DateTimeOffset.TryParse(Text(row, "SendAt"), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) || due > now) continue;
                var (state, problem) = await SendAsync(stored, row, now, cancel).ConfigureAwait(false);
                if (state is null) continue;   // not yet (no mail server, hourly limit): the next pass tries again
                Finish(stored, row, state, problem, now);
                finished++;
            }

            return finished;
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task<(string? State, string? Problem)> SendAsync(StoredRow stored, JsonObject row, DateTimeOffset now, CancellationToken cancel)
    {
        // The sender's access is read again now, not when the item was queued.
        if (stored.OwnerUid is not { } owner || accounts.FindByUserUid(owner) is not { } sender || !sender.CanSignIn(now) || !AccessLevel.IsStaff(sender.AccessLevel))
            return (Failed, "The sender's account can no longer send.");
        var body = Text(row, "Body") ?? "";
        if (body.Trim().Length == 0) return (Failed, "There is nothing to send.");
        if (body.Length > MaxBodyLength) return (Failed, "The text is too long to send.");
        switch (Text(row, "Kind"))
        {
            case KindMessage:
                if (SyncPayload.LinkUid(row, "ConversationID") is not { } conversation
                    || rows.Find(conversation) is not { Table: "Conversations", Deleted: false })
                    return (Failed, "The conversation is gone.");
                var message = PostMessage(conversation, body, owner, sender.Username, now);
                mail.QueueSent([message]);
                return (Sent, null);
            case KindEmail:
                var addresses = (Text(row, "Recipients") ?? "").Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(MailBridge.IsAddress).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecipients).ToList();
                if (addresses.Count == 0) return (Failed, "There is no valid address to send to.");
                var outcome = await mail.SendScheduledAsync(sender.Username, stored.Uid, addresses, (Text(row, "Subject") ?? "Message from Olympus").ReplaceLineEndings(" "),
                    body, cancel).ConfigureAwait(false);
                return outcome switch
                {
                    ScheduledMailOutcome.Sent => (Sent, null),
                    ScheduledMailOutcome.Waiting => (null, null),
                    _ => (Failed, "The email could not be sent.")
                };
            default:
                return (Failed, "Unknown kind of send.");
        }
    }

    /// <summary>Most addresses one scheduled email goes to.</summary>
    public const int MaxRecipients = 25;

    /// <summary>The longest text one scheduled send carries.</summary>
    public const int MaxBodyLength = 50000;

    private string PostMessage(string conversationUid, string body, string ownerUid, string senderName, DateTimeOffset now)
    {
        var table = SyncSchema.Find("Messages")!;
        var uid = SyncUid.New();
        var row = new JsonObject
        {
            ["ConversationID"] = new JsonObject { ["uid"] = conversationUid },
            ["Side"] = ClientWrites.PracticeSide,
            ["Body"] = body.Length <= ClientWrites.MaxNoteLength ? body : body[..ClientWrites.MaxNoteLength],
            ["SentByUserID"] = new JsonObject { ["uid"] = ownerUid },
            ["SentByName"] = senderName.Length <= 200 ? senderName : senderName[..200],
            ["SentDate"] = time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ["UnitID"] = null,
            ["TestSessionID"] = null,
            ["ReportDeliveryID"] = null,
            ["TestIssueID"] = null,
            ["Notice"] = null,
            ["Via"] = null
        };
        var payload = SyncPayload.Compose(table, row, null);
        using var w = rows.BeginWrite();
        var stored = new StoredRow(table.Name, uid, w.AllocateSeq(), RowDerivation.SiteUid(w, table, uid, row), RowDerivation.ParentUid(table, row),
            AccessRules.OwnerOf(table, uid, row), RowDerivation.VisibleVia(table, row), RowDerivation.NaturalKey(table, row),
            RowDerivation.ClientVisible(w, table, row), false, null, SyncPayload.Hash(payload), SyncPayload.Canonical(payload), now, now, ChangedBy, "send-later");
        w.Put(stored, null);
        w.Commit();
        return uid;
    }

    /// <summary>Writes the new State (and when, and why it failed) into the row, as a push of the service would.</summary>
    private void Finish(StoredRow stored, JsonObject row, string state, string? problem, DateTimeOffset now)
    {
        var table = SyncSchema.Find(Table)!;
        var changed = (JsonObject)row.DeepClone();
        changed["State"] = state;
        changed["SentAt"] = state == Sent ? now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) : null;
        changed["Problem"] = problem;
        var payload = SyncPayload.Compose(table, changed, null);
        using var w = rows.BeginWrite();
        w.AddHistory(stored, "send-later", now);
        w.Put(stored with { Seq = w.AllocateSeq(), PayloadHash = SyncPayload.Hash(payload), Payload = SyncPayload.Canonical(payload), ChangedAt = now, DeviceChangedAt = now,
            ChangedBy = ChangedBy, DeviceUid = "send-later" }, null);
        w.Commit();
        if (state == Failed) log.LogInformation("A scheduled send was not sent: {Reason}.", problem);
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>How a scheduled email ended: sent, still waiting (no mail server or the hourly limit), or failed.</summary>
public enum ScheduledMailOutcome { Sent, Waiting, Failed }
