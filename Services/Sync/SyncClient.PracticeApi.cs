using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Sync;

/// <summary>A practice API token as the service lists it (B3.30): never its secret.</summary>
public sealed record PracticeApiToken(string Id, string Name, IReadOnlyList<string> Scopes, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt, DateTimeOffset? ExpiresAt = null);

/// <summary>
/// A webhook as the service lists it (B3.30): never its secret, and its address as https://host/… only. <see cref="Dropped"/>: events it did
/// not get (paused or queue full); <see cref="Stopped"/>: the administrator who added it lost access, so it gets nothing.
/// </summary>
public sealed record PracticeWebhook(string Id, string Name, string Url, IReadOnlyList<string> Events, DateTimeOffset CreatedAt, int Failures,
    DateTimeOffset? PausedAt, int Waiting, int Dropped = 0, bool Stopped = false);

/// <summary>The webhooks and whether the service sends them at all.</summary>
public sealed record PracticeWebhooks(bool Enabled, IReadOnlyList<PracticeWebhook> Hooks);

/// <summary>
/// The practice API and webhook calls (B3.30), administrators only. A new token's or hook's secret comes back once, in the answer that
/// made it; the app shows it and keeps nothing.
/// </summary>
public sealed partial class SyncClient
{
    public Task<IReadOnlyList<PracticeApiToken>> ApiTokensAsync(CancellationToken cancel) =>
        SendAsync<IReadOnlyList<PracticeApiToken>>(() => new HttpRequestMessage(HttpMethod.Get, "/admin/api-tokens"), cancel);

    /// <summary>Issues a token; returns its secret, which is shown once.</summary>
    public async Task<string> IssueApiTokenAsync(string name, IReadOnlyList<string> scopes, int expiresInDays, CancellationToken cancel) =>
        (await SendAsync<IssuedSecret>(() => new HttpRequestMessage(HttpMethod.Post, "/admin/api-tokens")
            { Content = JsonContent.Create(new { name, scopes, expiresInDays }, options: Json) }, cancel).ConfigureAwait(false)).Token ?? "";

    public Task RevokeApiTokenAsync(string id, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/admin/api-tokens/" + Uri.EscapeDataString(id)), cancel);

    public Task<PracticeWebhooks> WebhooksAsync(CancellationToken cancel) =>
        SendAsync<PracticeWebhooks>(() => new HttpRequestMessage(HttpMethod.Get, "/admin/webhooks"), cancel);

    /// <summary>Adds a webhook; returns its signing secret, which is shown once.</summary>
    public async Task<string> AddWebhookAsync(string name, string url, IReadOnlyList<string> events, CancellationToken cancel) =>
        (await SendAsync<IssuedSecret>(() => new HttpRequestMessage(HttpMethod.Post, "/admin/webhooks")
            { Content = JsonContent.Create(new { name, url, events }, options: Json) }, cancel).ConfigureAwait(false)).Secret ?? "";

    public Task ResumeWebhookAsync(string id, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"/admin/webhooks/{Uri.EscapeDataString(id)}/resume"), cancel);

    public Task RemoveWebhookAsync(string id, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/admin/webhooks/" + Uri.EscapeDataString(id)), cancel);

    private sealed record IssuedSecret(string? Id, string? Token, string? Secret);
}
