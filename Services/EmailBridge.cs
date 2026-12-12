using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services;

/// <summary>
/// What the app asks of the email bridge (MSG.20, SET.03, D-NEW-W6MAIL). The sync service sends and reads the email; this
/// computer never talks to a mail server. Every call answers null (or an empty status) when this installation is not
/// connected to a sync service; a problem comes back as the sentence to show.
/// </summary>
public interface IEmailBridge
{
    /// <summary>Whether the service sends and reads email; null when there is no sync service or it can't be reached.</summary>
    Task<MailStatus?> StatusAsync(CancellationToken cancel = default);

    /// <summary>Emails a notice to the signed-in account's own address; null when sent (or already sent).</summary>
    Task<string?> SendNoticeAsync(NoticeMailRequest notice, CancellationToken cancel = default);

    Task<(IReadOnlyList<HeldMailItem> Items, string? Problem)> HeldAsync(CancellationToken cancel = default);

    /// <summary>Posts a held email; <see cref="HeldPostResult.NeedsConfirm"/> when the service wants the user to agree first (then call again with <paramref name="confirm"/>).</summary>
    Task<HeldPostResult> PostHeldAsync(long id, string? conversationUid, bool confirm, CancellationToken cancel = default);

    /// <summary>The address notices go to and whether it is confirmed; null with the sentence to show when it could not be read.</summary>
    Task<(NoticeAddress? Address, string? Problem)> NoticeAddressAsync(CancellationToken cancel = default);

    /// <summary>Emails a confirmation code to the profile address; null when sent.</summary>
    Task<string?> SendAddressCodeAsync(CancellationToken cancel = default);

    /// <summary>Confirms the profile address with the code; null when confirmed.</summary>
    Task<string?> ConfirmAddressAsync(string code, CancellationToken cancel = default);

    Task<string?> DiscardHeldAsync(long id, CancellationToken cancel = default);
}

/// <summary>What posting a held email gave: the sentence to show when it failed, or that the user must agree first.</summary>
public sealed record HeldPostResult(string? Problem, bool NeedsConfirm = false)
{
    public static HeldPostResult Done { get; } = new(Problem: null);
}

/// <summary>The app's email bridge: <see cref="Current"/> goes through the sync service; tests set their own.</summary>
public static class EmailBridge
{
    public static IEmailBridge Current { get; set; } = new SyncEmailBridge();

    /// <summary>
    /// The fallback when the sync service has no mail server (D-NEW-W6MAIL): a <c>mailto:</c> draft for the mail app with the
    /// recipients and the subject only, which the user sees in the draft. The message text never goes in the link. Null when no
    /// address is valid.
    /// </summary>
    public static Uri? Mailto(IEnumerable<string?> addresses, string subject)
    {
        var to = addresses.Select(a => a?.Trim()).Where(MailBridge.IsAddress).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (to.Count == 0) return null;
        // The first address in the path, the others in a "to" field (RFC 6068): a list in the path is not a valid URI.
        static string Escape(string address) => Uri.EscapeDataString(address).Replace("%40", "@", StringComparison.Ordinal);
        var fields = new List<string>();
        if (to.Count > 1) fields.Add("to=" + string.Join(",", to.Skip(1).Select(a => Escape(a!))));
        var plain = subject.ReplaceLineEndings(" ").Trim();
        if (plain.Length > 0) fields.Add("subject=" + Uri.EscapeDataString(plain));
        var text = "mailto:" + Escape(to[0]!) + (fields.Count > 0 ? "?" + string.Join("&", fields) : "");
        return Uri.TryCreate(text, UriKind.Absolute, out var link) ? link : null;
    }
}

/// <summary>
/// <see cref="IEmailBridge"/> over the signed-in account's sync connection. The status is kept for five minutes so the pages
/// that ask (Messages, Settings, the notification centre) do not each call the service.
/// </summary>
public sealed class SyncEmailBridge : IEmailBridge
{
    private static readonly TimeSpan StatusLife = TimeSpan.FromMinutes(5);
    private (string User, MailStatus? Status, DateTime At)? _status;

    private static SyncClient? Client() =>
        AppSyncSetup.ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot) is { } context ? new SyncClient(context) : null;

    public async Task<MailStatus?> StatusAsync(CancellationToken cancel = default)
    {
        var user = GlobalConfig.currentUser?.Username ?? "";
        if (_status is { } known && known.User == user && DateTime.UtcNow - known.At < StatusLife) return known.Status;
        if (Client() is not { } client) return null;
        MailStatus? status = null;
        var problem = await CallAsync(async () => status = await client.MailStatusAsync(cancel).ConfigureAwait(false), "status").ConfigureAwait(false);
        _status = (user, problem is null ? status : null, DateTime.UtcNow);
        return _status.Value.Status;
    }

    public async Task<string?> SendNoticeAsync(NoticeMailRequest notice, CancellationToken cancel = default) =>
        Client() is { } client
            ? await CallAsync(() => client.SendNoticeMailAsync(notice, cancel), "notice").ConfigureAwait(false)
            : "This computer is not connected to a sync service.";

    public async Task<(IReadOnlyList<HeldMailItem> Items, string? Problem)> HeldAsync(CancellationToken cancel = default)
    {
        if (Client() is not { } client) return ([], null);
        IReadOnlyList<HeldMailItem> items = [];
        var problem = await CallAsync(async () => items = await client.HeldMailAsync(cancel).ConfigureAwait(false), "held").ConfigureAwait(false);
        return (items, problem);
    }

    public async Task<HeldPostResult> PostHeldAsync(long id, string? conversationUid, bool confirm, CancellationToken cancel = default)
    {
        if (Client() is not { } client) return new HeldPostResult("This computer is not connected to a sync service.");
        try
        {
            await client.PostHeldMailAsync(id, conversationUid, confirm, cancel).ConfigureAwait(false);
            return HeldPostResult.Done;
        }
        catch (SyncRefusedException e) when (e.Code == "confirm_needed")
        {
            return new HeldPostResult(null, NeedsConfirm: true);
        }
        catch (Exception e) when (e is SyncRefusedException or HttpRequestException or TaskCanceledException)
        {
            return new HeldPostResult(await CallAsync(() => Task.FromException(e), "post held").ConfigureAwait(false));
        }
    }

    public async Task<(NoticeAddress? Address, string? Problem)> NoticeAddressAsync(CancellationToken cancel = default)
    {
        if (Client() is not { } client) return (null, "This computer is not connected to a sync service.");
        NoticeAddress? address = null;
        var problem = await CallAsync(async () => address = await client.NoticeAddressAsync(cancel).ConfigureAwait(false), "notice address").ConfigureAwait(false);
        return (address, problem);
    }

    public async Task<string?> SendAddressCodeAsync(CancellationToken cancel = default) =>
        Client() is { } client
            ? await CallAsync(() => client.SendAddressCodeAsync(cancel), "address code").ConfigureAwait(false)
            : "This computer is not connected to a sync service.";

    public async Task<string?> ConfirmAddressAsync(string code, CancellationToken cancel = default) =>
        Client() is { } client
            ? await CallAsync(() => client.ConfirmAddressAsync(code, cancel), "confirm address").ConfigureAwait(false)
            : "This computer is not connected to a sync service.";

    public async Task<string?> DiscardHeldAsync(long id, CancellationToken cancel = default) =>
        Client() is { } client
            ? await CallAsync(() => client.DiscardHeldMailAsync(id, cancel), "discard held").ConfigureAwait(false)
            : "This computer is not connected to a sync service.";

    /// <summary>Null when the call worked, else the sentence to show (the service's refusal in this build's words, or unreachable).</summary>
    internal static async Task<string?> CallAsync(Func<Task> call, string what)
    {
        try
        {
            await call().ConfigureAwait(false);
            return null;
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Email bridge: {what} refused ({e.Code})");
            return e.Message;
        }
        catch (HttpRequestException e)
        {
            LogService.Warn($"Email bridge: {what}: the sync service could not be reached", e);
            return "The sync service could not be reached.";
        }
        catch (TaskCanceledException e)
        {
            LogService.Warn($"Email bridge: {what}: the sync service did not answer in time", e);
            return "The sync service did not answer in time.";
        }
    }
}
