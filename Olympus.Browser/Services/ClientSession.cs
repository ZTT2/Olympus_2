using System;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Services;

/// <summary>
/// One sign-in: its tokens, held in memory only (a reload or a closed tab forgets them), and the client endpoints. When the access
/// token has expired the session gets a new one once and repeats the request; when the service refuses that too, the sign-in is
/// over: <see cref="Expired"/> is raised and every call throws <see cref="SessionOverException"/>.
/// </summary>
public sealed class ClientSession
{
    private readonly ClientApi _api;
    private TokenAnswer _tokens;
    private Task<bool>? _refreshing;

    internal ClientSession(ClientApi api, string accountName, TokenAnswer tokens) => (_api, AccountName, _tokens) = (api, accountName, tokens);

    /// <summary>The username the person signed in with.</summary>
    public string AccountName { get; }

    public bool IsOver { get; private set; }

    /// <summary>The service no longer takes this sign-in. Raised once, and never for <see cref="SignOutAsync"/>.</summary>
    public event EventHandler? Expired;

    private static string WithToday(string path) => $"{path}?{ClientDate.QueryName}={ClientApi.Today}";

    public Task<ClientDashboardResponse> DashboardAsync() => GetAsync(WithToday("/client/dashboard"), WireJson.Default.ClientDashboardResponse);

    public Task<ClientUnitsResponse> UnitsAsync() => GetAsync(WithToday("/client/units"), WireJson.Default.ClientUnitsResponse);

    public Task<ClientUnitDetail> UnitAsync(string uid) =>
        GetAsync(WithToday($"/client/units/{Uri.EscapeDataString(uid)}"), WireJson.Default.ClientUnitDetail);

    /// <summary>The experimental Room View of a unit (B3.35).</summary>
    public Task<ClientRoomResponse> RoomAsync(string uid) => GetAsync(ClientRoom.Path(uid), WireJson.Default.ClientRoomResponse);

    public Task<ClientConversationsResponse> ConversationsAsync() => GetAsync("/client/conversations", WireJson.Default.ClientConversationsResponse);

    public Task<ClientConversationDetail> ConversationAsync(string uid) =>
        GetAsync($"/client/conversations/{Uri.EscapeDataString(uid)}", WireJson.Default.ClientConversationDetail);

    public Task<ClientWriteAnswer> SendMessageAsync(string conversationUid, string body) =>
        RequestAsync(() => ClientApi.Post($"/client/conversations/{Uri.EscapeDataString(conversationUid)}/messages",
            new ClientSendMessage(body, ClientApi.Now), WireJson.Default.ClientSendMessage), WireJson.Default.ClientWriteAnswer);

    public Task<ClientWriteAnswer> MarkReadAsync(string conversationUid) =>
        RequestAsync(() => ClientApi.Post($"/client/conversations/{Uri.EscapeDataString(conversationUid)}/read",
            new ClientMarkRead(ClientApi.Now), WireJson.Default.ClientMarkRead), WireJson.Default.ClientWriteAnswer);

    /// <summary>
    /// Ends the sign-in here at once, then tells the service (<c>POST /auth/logout</c>) so its tokens stop working there too. A service
    /// that cannot be reached is not an error: the tokens are gone from this page anyway.
    /// </summary>
    public async Task SignOutAsync()
    {
        if (IsOver) return;
        IsOver = true;
        try
        {
            using var first = await LogoutAsync();
            if (first.StatusCode == HttpStatusCode.Unauthorized && await RefreshAsync(_tokens.AccessToken))
                (await LogoutAsync()).Dispose();
        }
        catch (ClientProblemException)
        {
        }
        finally
        {
            _tokens = new TokenAnswer("", "");
        }
    }

    private Task<HttpResponseMessage> LogoutAsync() => _api.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/auth/logout"), _tokens.AccessToken);

    private Task<T> GetAsync<T>(string path, JsonTypeInfo<T> type) where T : class =>
        RequestAsync(() => new HttpRequestMessage(HttpMethod.Get, path), type);

    private async Task<T> RequestAsync<T>(Func<HttpRequestMessage> request, JsonTypeInfo<T> type) where T : class
    {
        if (IsOver) throw new SessionOverException();
        var used = _tokens.AccessToken;
        var response = await _api.SendAsync(request(), used);
        // A 401 is decided before the service does anything, so a write may be repeated safely.
        if (response.StatusCode == HttpStatusCode.Unauthorized && !IsOver)
        {
            response.Dispose();
            if (!await RefreshAsync(used)) throw Over();
            if (IsOver) throw new SessionOverException();   // signed out while the refresh ran: do not repeat a write
            response = await _api.SendAsync(request(), _tokens.AccessToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                throw Over();
            }
        }
        using (response)
        {
            if (IsOver) throw new SessionOverException();
            if (!response.IsSuccessStatusCode) throw new ClientProblemException(PageText.Refused((int)response.StatusCode));
            return await ClientApi.ReadAsync(response, type);
        }
    }

    /// <summary>
    /// Gets new tokens, once for all the requests that found <paramref name="used"/> expired (a refresh token works once). False: the
    /// service refused; a service that cannot answer throws <see cref="ClientProblemException"/> and the sign-in stays.
    /// </summary>
    private async Task<bool> RefreshAsync(string used)
    {
        if (_tokens.AccessToken != used) return true;
        var refreshing = _refreshing ??= NewTokensAsync();
        try
        {
            return await refreshing;
        }
        finally
        {
            if (_refreshing == refreshing) _refreshing = null;
        }
    }

    private async Task<bool> NewTokensAsync()
    {
        using var response = await _api.SendAsync(ClientApi.Post("/auth/refresh", new RefreshBody(_tokens.RefreshToken), WireJson.Default.RefreshBody));
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest) return false;
        if (!response.IsSuccessStatusCode) throw new ClientProblemException(PageText.Refused((int)response.StatusCode));
        _tokens = await ClientApi.ReadAsync(response, WireJson.Default.TokenAnswer);
        return true;
    }

    private SessionOverException Over()
    {
        if (!IsOver)
        {
            IsOver = true;
            _tokens = new TokenAnswer("", "");
            Expired?.Invoke(this, EventArgs.Empty);
        }
        return new SessionOverException();
    }
}
