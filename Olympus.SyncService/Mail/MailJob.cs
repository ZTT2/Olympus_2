using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Mail;

/// <summary>
/// The email bridge on a timer (D330): every <see cref="SyncOptions.MailPollSeconds"/> it emails the queued practice
/// messages and reads the reply mailbox. Does nothing while no mail server is set. A pass that fails is logged (the error's
/// type, never a setting) and tried again at the next tick.
/// </summary>
public sealed class MailJob(MailBridgeService bridge, ScheduledSendService scheduled, IOptions<SyncOptions> options, ILogger<MailJob> log) : BackgroundService
{
    public async Task RunOnceAsync(CancellationToken cancel)
    {
        try
        {
            await bridge.SendPendingAsync(cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Sending queued email failed: {Error}; trying again later.", e.GetType().Name);
        }

        try
        {
            await scheduled.RunDueAsync(cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Sending the scheduled items failed: {Error}; trying again later.", e.GetType().Name);
        }

        try
        {
            await bridge.ReceiveAsync(cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Reading the reply mailbox failed: {Error}; trying again later.", e.GetType().Name);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = options.Value.MailPollSeconds;
        if (seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(15, seconds)));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false)) await RunOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
