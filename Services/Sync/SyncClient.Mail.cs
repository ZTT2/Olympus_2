using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The email bridge's calls (MSG.20, SET.03, D-NEW-W6MAIL): the sync service sends and reads the email; the app only asks. The
/// mail server's passwords go to the service once, when an administrator saves them, and never come back.
/// </summary>
public sealed partial class SyncClient
{
    /// <summary>Whether the service sends and reads email (<c>GET /mail/status</c>; staff accounts).</summary>
    public Task<MailStatus> MailStatusAsync(CancellationToken cancel) =>
        SendAsync<MailStatus>(() => new HttpRequestMessage(HttpMethod.Get, "/mail/status"), cancel);

    /// <summary>The mail server settings without passwords (<c>GET /admin/mail</c>; administrators).</summary>
    public Task<MailServerSettings> MailSettingsAsync(CancellationToken cancel) =>
        SendAsync<MailServerSettings>(() => new HttpRequestMessage(HttpMethod.Get, "/admin/mail"), cancel);

    /// <summary>Saves the mail server settings (<c>PUT /admin/mail</c>; administrators). A null password keeps the stored one.</summary>
    public Task<MailServerSettings> SaveMailSettingsAsync(MailServerUpdate update, CancellationToken cancel) =>
        SendAsync<MailServerSettings>(() => new HttpRequestMessage(HttpMethod.Put, "/admin/mail") { Content = JsonContent.Create(update, options: Json) }, cancel);

    /// <summary>Removes the mail server settings: the service stops sending and reading email.</summary>
    public Task ClearMailSettingsAsync(CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/admin/mail"), cancel);

    /// <summary>Sends a test email to <paramref name="to"/> (administrators).</summary>
    public Task SendTestMailAsync(string to, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "/admin/mail/test") { Content = JsonContent.Create(new MailTestRequest(to), options: Json) }, cancel);

    /// <summary>The newest lines of the mail log (administrators).</summary>
    public Task<IReadOnlyList<MailLogItem>> MailLogAsync(int limit, CancellationToken cancel) =>
        SendAsync<IReadOnlyList<MailLogItem>>(() => new HttpRequestMessage(HttpMethod.Get,
            "/admin/mail/log?limit=" + limit.ToString(CultureInfo.InvariantCulture)), cancel);

    /// <summary>Emails a notice to the signed-in account's own address (SET.03).</summary>
    public Task SendNoticeMailAsync(NoticeMailRequest notice, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "/mail/notice") { Content = JsonContent.Create(notice, options: Json) }, cancel);

    /// <summary>The emails the service held for staff (MSG.20).</summary>
    public Task<IReadOnlyList<HeldMailItem>> HeldMailAsync(CancellationToken cancel) =>
        SendAsync<IReadOnlyList<HeldMailItem>>(() => new HttpRequestMessage(HttpMethod.Get, "/mail/held"), cancel);

    /// <summary>Posts a held email into a conversation (null: the one its reply code names); <paramref name="confirm"/> after the user agreed.</summary>
    public Task PostHeldMailAsync(long id, string? conversationUid, bool confirm, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"/mail/held/{id.ToString(CultureInfo.InvariantCulture)}/post")
            { Content = JsonContent.Create(new HeldMailPost(conversationUid, confirm), options: Json) }, cancel);

    /// <summary>The address notices go to and whether the account confirmed it (SET.03).</summary>
    public Task<NoticeAddress> NoticeAddressAsync(CancellationToken cancel) =>
        SendAsync<NoticeAddress>(() => new HttpRequestMessage(HttpMethod.Get, "/mail/notice/address"), cancel);

    /// <summary>Asks the service to email a confirmation code to the account's profile address.</summary>
    public Task SendAddressCodeAsync(CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "/mail/notice/address/code"), cancel);

    /// <summary>Confirms the profile address with the code from that email.</summary>
    public Task ConfirmAddressAsync(string code, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "/mail/notice/address/confirm")
            { Content = JsonContent.Create(new NoticeAddressConfirm(code), options: Json) }, cancel);

    public Task DiscardHeldMailAsync(long id, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/mail/held/" + id.ToString(CultureInfo.InvariantCulture)), cancel);
}
