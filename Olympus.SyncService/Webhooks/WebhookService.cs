using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Webhooks;

/// <summary>
/// The webhook passes (B3.30), off unless <see cref="SyncOptions.Webhooks"/> is set. <see cref="QueueEvents"/> reads the row
/// store's changes since its last pass and queues each event once per record (<see cref="WebhookEvents"/>); its first pass starts
/// at the newest change, so turning webhooks on sends nothing about the past. <see cref="SendDueAsync"/> posts what is due, at most
/// <see cref="MaxPerPass"/> a pass, one at a time, each signed with its hook's secret (<see cref="Sign"/>).
/// <para>
/// No retry storm: a delivery is tried at most <see cref="MaxAttempts"/> times (again after 5 minutes, then 30), a hook paused by
/// <see cref="PauseAfterFailures"/> failures in a row gets nothing until an administrator resumes it (the events of that time are
/// dropped, logged and counted on the hook, never sent later), and a hook's queue is capped (<see cref="WebhookStore.MaxWaitingPerHook"/>). A 4xx answer other than 408 and 429 is not tried again.
/// </para>
/// </summary>
public sealed class WebhookService(IRowStore rows, WebhookStore hooks, IWebhookTransport transport, TimeProvider time, IOptions<SyncOptions> options,
    ILogger<WebhookService> log)
{
    public const int MaxAttempts = 3;
    public const int MaxPerPass = 50;
    public const int PauseAfterFailures = 10;
    public const int KeepDays = 30;
    private const int ReadBatch = 500;

    public const string EventHeader = "X-Olympus-Event", DeliveryHeader = "X-Olympus-Delivery", TimestampHeader = "X-Olympus-Timestamp",
        SignatureHeader = "X-Olympus-Signature";

    public bool Enabled => options.Value.Webhooks;

    public async Task RunOnceAsync(CancellationToken cancel)
    {
        if (!Enabled) return;
        QueueEvents();
        await SendDueAsync(cancel).ConfigureAwait(false);
        hooks.Prune(KeepDays);
    }

    /// <summary>Queues the events of the changes since the last pass. Returns how many deliveries were queued.</summary>
    public int QueueEvents()
    {
        if (!Enabled) return 0;
        if (hooks.Cursor() is not { } cursor)
        {
            hooks.SetCursor(rows.CurrentSeq());
            return 0;
        }

        var queued = 0;
        while (true)
        {
            var page = rows.ReadAfter(cursor, ReadBatch, null);
            if (page.Count == 0) break;
            foreach (var row in page)
            {
                if (WebhookEvents.Of(row, rows.Find) is not { } found) continue;
                var (name, data) = found;
                var targets = hooks.HooksFor(name);
                if (targets.Count == 0) continue;
                var at = time.GetUtcNow();
                var (added, dropped) = hooks.Enqueue(row.Uid, name, id => WebhookEvents.Body(id, name, at, data), targets);
                queued += added;
                foreach (var hook in dropped)
                    log.LogWarning("Webhook {Hook} dropped a {Event} event: it is paused or its queue is full.", hook, name);
            }

            cursor = page[^1].Seq;
            hooks.SetCursor(cursor);
            if (page.Count < ReadBatch) break;
        }

        return queued;
    }

    /// <summary>Posts the deliveries that are due. Returns how many were answered with 2xx.</summary>
    public async Task<int> SendDueAsync(CancellationToken cancel)
    {
        if (!Enabled) return 0;
        var sent = 0;
        foreach (var delivery in hooks.Due(MaxPerPass))
        {
            if (hooks.Target(delivery.HookId) is not { } target) continue;
            var (url, secret) = target;
            var stamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            var headers = new Dictionary<string, string>
            {
                [EventHeader] = delivery.Event, [DeliveryHeader] = delivery.Id, [TimestampHeader] = stamp,
                [SignatureHeader] = "sha256=" + Sign(secret, stamp, delivery.Body)
            };
            var status = await transport.PostAsync(url, delivery.Body, headers, cancel).ConfigureAwait(false);
            if (status is >= 200 and < 300)
            {
                hooks.Delivered(delivery, status.Value);
                sent++;
                continue;
            }

            var final = delivery.Attempts + 1 >= MaxAttempts || status is >= 400 and < 500 and not 408 and not 429;
            TimeSpan? retry = final ? null : delivery.Attempts == 0 ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(30);
            if (hooks.Failed(delivery, status, retry, PauseAfterFailures))
                log.LogWarning("Webhook {Hook} was paused after {Count} failed deliveries in a row; an administrator resumes it.", delivery.HookId, PauseAfterFailures);
        }

        return sent;
    }

    /// <summary>
    /// The signature a receiver checks: HMAC-SHA256 with the hook's secret over <c>{timestamp}.{body}</c>, as lower-case hex. The
    /// timestamp (Unix seconds, also in <see cref="TimestampHeader"/>) lets the receiver refuse an old delivery sent again.
    /// </summary>
    public static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + body)));
}

/// <summary>The webhook passes on a timer (<see cref="SyncOptions.WebhookPollSeconds"/>); nothing while webhooks are off.</summary>
public sealed class WebhookJob(WebhookService webhooks, IOptions<SyncOptions> options, ILogger<WebhookJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = options.Value.WebhookPollSeconds;
        if (!options.Value.Webhooks || seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(15, seconds)));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await webhooks.RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning("The webhook pass failed: {Error}; trying again later.", e.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
