using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Spike;

/// <summary>One site card: name, counts and its most urgent units as text lines.</summary>
public sealed record SiteCard(string Name, string Counts, string Units, bool HasOverdue);

/// <summary>One line of the units list.</summary>
public sealed record UnitLine(string Uid, string Text);

/// <summary>One line of the conversations list.</summary>
public sealed record ConversationLine(string Uid, string Text);

public sealed partial class MainViewModel : ObservableObject
{
    private DashboardClient? _client;

    public ObservableCollection<SiteCard> Sites { get; } = [];

    public ObservableCollection<UnitLine> Units { get; } = [];

    [ObservableProperty]
    public partial UnitLine? SelectedUnit { get; set; }

    [ObservableProperty]
    public partial string UnitDetail { get; set; } = "Pick a unit to see its details and tests.";

    async partial void OnSelectedUnitChanged(UnitLine? value)
    {
        if (value is null || _client is null) return;
        try
        {
            UnitDetail = "Loading…";
            var unit = await _client.UnitAsync(value.Uid);
            var tests = unit.Tests.Count == 0 ? "No completed tests."
                : string.Join(Environment.NewLine, unit.Tests.Select(t => $"{t.TestDate:d MMM yyyy} · {t.TestType ?? "Test"} · {t.OverallResult ?? "no result"}"));
            UnitDetail = string.Join(Environment.NewLine,
                $"{unit.Unit.Label} ({unit.Unit.Modality}) at {unit.Unit.SiteName}",
                $"Serial {unit.Unit.SerialNumber ?? "—"} · Room {unit.Unit.Room ?? "—"} · Department {unit.Department ?? "—"}",
                $"Interval: {(unit.IntervalMonths is { } m ? $"{m} months" : "not scheduled")} · {StateText(unit.Unit.State, unit.Unit.NextDue)}",
                "",
                "Completed tests (GET /client/units/{uid}):",
                tests);
        }
        catch (Exception e)
        {
            UnitDetail = e.Message;
        }
    }

    public ObservableCollection<ConversationLine> Conversations { get; } = [];

    [ObservableProperty]
    public partial ConversationLine? SelectedConversation { get; set; }

    [ObservableProperty]
    public partial string ConversationText { get; set; } = "Pick a conversation to read it.";

    [ObservableProperty]
    public partial string Reply { get; set; } = "";

    [ObservableProperty]
    public partial string MessagesStatus { get; set; } = "";

    async partial void OnSelectedConversationChanged(ConversationLine? value)
    {
        if (value is null || _client is null || _reloading) return;
        await ShowConversationAsync(value.Uid, markRead: true);
    }

    /// <summary>Shows the conversation; opening it marks its messages read (POST …/read), as the desktop app does.</summary>
    private async Task ShowConversationAsync(string uid, bool markRead)
    {
        try
        {
            ConversationText = "Loading…";
            var detail = await _client!.ConversationAsync(uid);
            ConversationText = string.Join(Environment.NewLine, new[] { $"{detail.Conversation.Subject} · {detail.Conversation.SiteName}", "" }
                .Concat(detail.Messages.Select(m =>
                    $"{(m.Mine ? "You" : m.SentByName ?? m.Side)} · {m.SentDate}{(m.ReadByMe ? "" : " · new")}{(m.ReadBy.Count > 0 ? $" · read by {string.Join(", ", m.ReadBy)}" : "")}{Environment.NewLine}{m.Body}{Environment.NewLine}")));
            if (markRead && detail.Conversation.Unread > 0)
            {
                var marked = await _client.MarkReadAsync(uid);
                MessagesStatus = $"Marked {marked.Marked} message(s) read.";
                await LoadConversationsAsync(uid);
            }
        }
        catch (Exception e)
        {
            ConversationText = e.Message;
        }
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (_client is null || SelectedConversation is not { } conversation || string.IsNullOrWhiteSpace(Reply)) return;
        try
        {
            MessagesStatus = "Sending…";
            await _client.SendAsync(conversation.Uid, Reply);
            Reply = "";
            MessagesStatus = "Sent (POST /client/conversations/{uid}/messages, through the push checks).";
            await LoadConversationsAsync(conversation.Uid);
            await ShowConversationAsync(conversation.Uid, markRead: false);
        }
        catch (Exception e)
        {
            MessagesStatus = e.Message;
        }
    }

    private async Task LoadConversationsAsync(string? keep)
    {
        var list = await _client!.ConversationsAsync();
        _reloading = true;
        try
        {
            Conversations.Clear();
            foreach (var c in list.Conversations)
                Conversations.Add(new ConversationLine(c.ConversationUid,
                    $"{c.SiteName} · {c.Subject}{(c.Unread > 0 ? $" ({c.Unread} new)" : "")}{Environment.NewLine}{c.LastPreview}"));
            SelectedConversation = Conversations.FirstOrDefault(c => c.Uid == keep);
        }
        finally
        {
            _reloading = false;
        }
        MessagesTitle = $"Messages ({list.Unread} unread)";
    }

    private bool _reloading;

    [ObservableProperty]
    public partial string MessagesTitle { get; set; } = "Messages";

    [ObservableProperty]
    public partial string ServiceUrl { get; set; } = DefaultServiceUrl();

    [ObservableProperty]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    /// <summary>The account still has its temporary password: the page shows the two new-password boxes.</summary>
    [ObservableProperty]
    public partial bool NeedsNewPassword { get; set; }

    [ObservableProperty]
    public partial string NewPassword { get; set; } = "";

    [ObservableProperty]
    public partial string RepeatNewPassword { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; set; } = "Sign in to load your sites from the sync service.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
            {
                Status = ClientSignIn.Message(400, null);
                return;
            }
            if (!Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var service))
            {
                Status = "The sync server address is not a web address.";
                return;
            }
            Status = "Signing in…";
            var client = new DashboardClient(service);
            if (NeedsNewPassword)
            {
                if (ClientSignIn.NewPasswordProblem(NewPassword, RepeatNewPassword, Password) is { } problem)
                {
                    Status = problem;
                    return;
                }
                await client.ChangePasswordAsync(Username, Password, NewPassword);
                Password = NewPassword;
                NewPassword = RepeatNewPassword = "";
                NeedsNewPassword = false;
            }
            if (await client.SignInAsync(Username, Password) == ClientSignInOutcome.NewPasswordNeeded)
            {
                NeedsNewPassword = true;
                Status = ClientSignIn.Message(403, ClientSignIn.PasswordChangeRequired) + " Type it twice, then press Sign in again.";
                return;
            }
            Password = "";
            Status = "Loading dashboard…";
            var dashboard = await client.DashboardAsync();
            Sites.Clear();
            foreach (var site in dashboard.Sites) Sites.Add(Card(site));
            var units = await client.UnitsAsync();
            Units.Clear();
            foreach (var unit in units.Units)
                Units.Add(new UnitLine(unit.UnitUid, $"{unit.SiteName} · {unit.Label} ({unit.Modality}) — {StateText(unit.State, unit.NextDue)}"));
            _client = client;
            await LoadConversationsAsync(null);
            Status = $"{dashboard.Sites.Count} site(s), {units.Units.Count} unit(s); due states for {dashboard.Today:d MMM yyyy} (browser date {DashboardClient.Today}).";
        }
        catch (Exception e)
        {
            Status = e.Message;
        }
    }

    /// <summary>
    /// The page's own origin: the sync service serves this page at /app/, so the API is on the same origin and needs no CORS.
    /// <c>?api=</c> on the page's address names another service (a local service while the page is served on its own).
    /// </summary>
    private static string DefaultServiceUrl()
    {
        try
        {
            using var location = System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location");
            var search = location?.GetPropertyAsString("search") ?? "";
            foreach (var part in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                if (part.StartsWith("api=", StringComparison.Ordinal) && Uri.TryCreate(Uri.UnescapeDataString(part[4..]), UriKind.Absolute, out var api))
                    return api.ToString().TrimEnd('/');
            return location?.GetPropertyAsString("origin") ?? "http://127.0.0.1:5090";
        }
        catch (PlatformNotSupportedException)
        {
            return "http://127.0.0.1:5090";
        }
    }
    private static SiteCard Card(ClientDashboardSite site) => new(site.SiteName,
        $"{site.UnitCount} units · {site.Overdue} overdue · {site.DueSoon} due in 30 days",
        string.Join(Environment.NewLine, site.Units.Select(u => $"{u.Label} ({u.Modality}) — {StateText(u.State, u.NextDue)}")),
        site.Overdue > 0);

    private static string StateText(string state, DateOnly? nextDue) => state switch
    {
        UnitDueState.NeverTested => "never tested",
        UnitDueState.Overdue => $"overdue since {nextDue:d MMM yyyy}",
        UnitDueState.DueSoon => $"due {nextDue:d MMM yyyy}",
        UnitDueState.UpToDate => $"next due {nextDue:d MMM yyyy}",
        UnitDueState.NotScheduled => "not scheduled",
        UnitDueState.Retired => "retired",
        _ => state
    };
}
