using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>One practice API token on the card.</summary>
public sealed record ApiTokenRow(PracticeApiToken Token)
{
    public string Title => Token.Name;

    /// <summary>"Reads sites, due · made 12 Dec 2026 · expires 12 Dec 2027 · last used 18 Dec 2026", "Revoked 13 Dec 2026" or "Expired 12 Dec 2027".</summary>
    public string Detail => Token.RevokedAt is { } revoked
        ? $"Revoked {Day(revoked)}"
        : IsExpired ? $"Expired {Day(Token.ExpiresAt!.Value)}"
        : $"Reads {string.Join(", ", Token.Scopes)} · made {Day(Token.CreatedAt)}" + (Token.ExpiresAt is { } until ? $" · expires {Day(until)}" : "") +
          (Token.LastUsedAt is { } used ? $" · last used {Day(used)}" : " · not used yet");

    private bool IsExpired => Token.ExpiresAt is { } until && until <= DateTimeOffset.UtcNow;

    public bool CanRevoke => Token.RevokedAt is null && !IsExpired;

    private static string Day(DateTimeOffset at) => at.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}

/// <summary>A choice of how long a new practice API token works.</summary>
public sealed record ApiTokenLife(int Days, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One webhook on the card.</summary>
public sealed record WebhookRow(PracticeWebhook Hook)
{
    public string Title => $"{Hook.Name} · {Hook.Url}";

    public string Detail => $"On {string.Join(", ", Hook.Events)}" + (Hook.Waiting > 0 ? $" · {Hook.Waiting} waiting" : "") +
                            (Hook.Dropped > 0 ? $" · {Hook.Dropped} {(Hook.Dropped == 1 ? "event" : "events")} dropped" : "") +
                            (Hook.Stopped ? " · stopped: the administrator who added it no longer has access; add it again" : "") +
                            (Hook.PausedAt is not null ? $" · paused after {Hook.Failures} failed deliveries; events while paused are dropped, not sent later" : "");

    public bool IsPaused => Hook.PausedAt is not null;
}

/// <summary>
/// Admin › Multi-user Sync › Practice API (B3.30), administrators only: the read-only API tokens a practice system reads sites, units, due
/// dates and last results with, and the webhooks the sync service posts a signed test or an opened follow-up to. A new token's or hook's secret
/// is shown once, here, and never kept on this computer. Webhooks work only when the server's operator turned them on.
/// </summary>
public sealed partial class MultiUserSyncViewModel
{
    private const string ApiTitle = "Practice API";

    public ObservableCollection<ApiTokenRow> ApiTokens { get; } = [];
    public ObservableCollection<WebhookRow> Webhooks { get; } = [];

    [ObservableProperty] private string _apiTokenName = string.Empty;
    [ObservableProperty] private bool _apiReadsSites = true;
    [ObservableProperty] private bool _apiReadsUnits = true;
    [ObservableProperty] private bool _apiReadsDue = true;
    [ObservableProperty] private bool _apiReadsResults;

    /// <summary>How long a new token works: the choices, and the one picked (a year unless changed).</summary>
    public IReadOnlyList<ApiTokenLife> ApiTokenLives { get; } = [new(90, "90 days"), new(365, "1 year"), new(730, "2 years")];

    [ObservableProperty] private ApiTokenLife? _apiTokenLife;
    [ObservableProperty] private string _webhookName = string.Empty;
    [ObservableProperty] private string _webhookUrl = string.Empty;
    [ObservableProperty] private bool _webhookOnSigned = true;
    [ObservableProperty] private bool _webhookOnFollowUp = true;
    [ObservableProperty] private bool _webhooksEnabled;

    /// <summary>The secret just made, shown once with what it is; empty otherwise.</summary>
    [ObservableProperty] private string _newSecret = string.Empty;

    [ObservableProperty] private string _newSecretText = string.Empty;
    [ObservableProperty] private string _apiProblem = string.Empty;

    /// <summary>The Practice API card's load (tests wait on it).</summary>
    internal Task ApiRefresh { get; private set; } = Task.CompletedTask;

    public bool HasNewSecret => NewSecret.Length > 0;

    partial void OnNewSecretChanged(string value) => OnPropertyChanged(nameof(HasNewSecret));

    private void LoadApiIfShown()
    {
        if (ShowsMailServer) ApiRefresh = RefreshApiAsync();
    }

    private SyncClient? ApiClient() =>
        AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is { } context ? new SyncClient(context) : null;

    [RelayCommand]
    private Task RefreshApi() => RefreshApiAsync();

    private async Task RefreshApiAsync()
    {
        if (ApiClient() is not { } client) return;
        IReadOnlyList<PracticeApiToken> tokens = [];
        PracticeWebhooks? hooks = null;
        ApiProblem = await CallServiceAsync(async () =>
        {
            tokens = await client.ApiTokensAsync(CancellationToken.None);
            hooks = await client.WebhooksAsync(CancellationToken.None);
        }, "practice API") ?? string.Empty;
        ApiTokens.Clear();
        foreach (var token in tokens) ApiTokens.Add(new ApiTokenRow(token));
        Webhooks.Clear();
        foreach (var hook in hooks?.Hooks ?? []) Webhooks.Add(new WebhookRow(hook));
        WebhooksEnabled = hooks?.Enabled == true;
    }

    [RelayCommand]
    private async Task IssueApiToken()
    {
        var scopes = new[] { (ApiReadsSites, "sites"), (ApiReadsUnits, "units"), (ApiReadsDue, "due"), (ApiReadsResults, "results") }
            .Where(s => s.Item1).Select(s => s.Item2).ToList();
        if (ApiTokenName.Trim().Length == 0 || scopes.Count == 0)
        {
            ApiProblem = "Name the token and tick at least one thing it may read.";
            return;
        }

        if (ApiClient() is not { } client) return;
        var secret = string.Empty;
        ApiProblem = await CallServiceAsync(async () => secret = await client.IssueApiTokenAsync(ApiTokenName.Trim(), scopes, (ApiTokenLife ?? ApiTokenLives[1]).Days,
            CancellationToken.None), "issue token")
                     ?? string.Empty;
        if (ApiProblem.Length > 0) return;
        ShowSecret(secret, $"The token for {ApiTokenName.Trim()}. Copy it now: it is not shown again. The practice system sends it as \"Authorization: Bearer …\".");
        ApiTokenName = string.Empty;
        await RefreshApiAsync();
    }

    [RelayCommand]
    private void RevokeApiToken(ApiTokenRow? row)
    {
        if (row is null) return;
        _confirm("Revoke this token?", $"{row.Title} stops working at once. A system that uses it can no longer read anything.", "Revoke",
            () => ApiRefresh = RunApiAsync(c => c.RevokeApiTokenAsync(row.Token.Id, CancellationToken.None), "revoke token", "The token is revoked."));
    }

    [RelayCommand]
    private async Task AddWebhook()
    {
        var events = new[] { (WebhookOnSigned, "test.signed"), (WebhookOnFollowUp, "follow_up.opened") }.Where(e => e.Item1).Select(e => e.Item2).ToList();
        if (WebhookName.Trim().Length == 0 || WebhookUrl.Trim().Length == 0 || events.Count == 0)
        {
            ApiProblem = "Name the webhook, enter its https address and tick at least one event.";
            return;
        }

        if (ApiClient() is not { } client) return;
        var secret = string.Empty;
        ApiProblem = await CallServiceAsync(async () => secret = await client.AddWebhookAsync(WebhookName.Trim(), WebhookUrl.Trim(), events, CancellationToken.None),
            "add webhook") ?? string.Empty;
        if (ApiProblem.Length > 0) return;
        ShowSecret(secret, $"The signing secret of {WebhookName.Trim()}. Copy it now: it is not shown again. Each post carries X-Olympus-Signature: " +
                           "sha256= and the HMAC-SHA256 of \"timestamp.body\" with this secret.");
        WebhookName = WebhookUrl = string.Empty;
        await RefreshApiAsync();
    }

    [RelayCommand]
    private void RemoveWebhook(WebhookRow? row)
    {
        if (row is null) return;
        _confirm("Remove this webhook?", $"{row.Hook.Name} gets nothing more, and what waits for it is dropped.", "Remove",
            () => ApiRefresh = RunApiAsync(c => c.RemoveWebhookAsync(row.Hook.Id, CancellationToken.None), "remove webhook", "The webhook is removed."));
    }

    [RelayCommand]
    private Task ResumeWebhook(WebhookRow? row) =>
        row is null ? Task.CompletedTask : RunApiAsync(c => c.ResumeWebhookAsync(row.Hook.Id, CancellationToken.None), "resume webhook", "The webhook is sending again.");

    [RelayCommand]
    private void HideSecret()
    {
        NewSecret = string.Empty;
        NewSecretText = string.Empty;
    }

    private void ShowSecret(string secret, string text)
    {
        NewSecret = secret;
        NewSecretText = text;
    }

    private async Task RunApiAsync(Func<SyncClient, Task> call, string what, string done)
    {
        if (ApiClient() is not { } client) return;
        ApiProblem = await CallServiceAsync(() => call(client), what) ?? string.Empty;
        if (ApiProblem.Length == 0) NotifyUser(ApiTitle, done);
        await RefreshApiAsync();
    }
}
