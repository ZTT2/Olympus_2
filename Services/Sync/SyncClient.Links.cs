using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services.Sync;

/// <summary>The expiring link calls (Q87, Q91): staff make, list and revoke links; the service keeps them and decides at each use whether one still works.</summary>
public sealed partial class SyncClient
{
    /// <summary>Makes a link (<c>POST /links</c>). The answer holds the secret, which the service gives only here.</summary>
    public Task<CreatedLink> CreateLinkAsync(CreateLinkRequest request, CancellationToken cancel) =>
        SendAsync<CreatedLink>(() => new HttpRequestMessage(HttpMethod.Post, "/links") { Content = JsonContent.Create(request, options: Json) }, cancel);

    /// <summary>The practice's links: the working ones and those that ended in the last 90 days, newest first.</summary>
    public Task<IReadOnlyList<LinkInfo>> LinksAsync(CancellationToken cancel) =>
        SendAsync<IReadOnlyList<LinkInfo>>(() => new HttpRequestMessage(HttpMethod.Get, "/links"), cancel);

    /// <summary>Ends a link at once.</summary>
    public Task RevokeLinkAsync(string uid, CancellationToken cancel) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, "/links/" + Uri.EscapeDataString(uid)), cancel);
}
