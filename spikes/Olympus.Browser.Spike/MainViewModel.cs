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

public sealed partial class MainViewModel : ObservableObject
{
    public ObservableCollection<SiteCard> Sites { get; } = [];

    public ObservableCollection<string> Messages { get; } =
    [
        "Physicist: Mammo 1 report is ready for your review.",
        "Client: Please book the DR Room A survey for January.",
    ];

    [ObservableProperty]
    public partial string ServiceUrl { get; set; } = "http://127.0.0.1:5090";

    [ObservableProperty]
    public partial string Username { get; set; } = "client";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; set; } = "Sign in to load your sites from the sync service.";

    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            Status = "Signing in…";
            var client = new DashboardClient(new Uri(ServiceUrl));
            await client.SignInAsync(Username, Password);
            Status = "Loading dashboard…";
            var dashboard = await client.DashboardAsync();
            Sites.Clear();
            foreach (var site in dashboard.Sites) Sites.Add(Card(site));
            Status = $"{dashboard.Sites.Count} site(s) on {dashboard.Today:d MMM yyyy}, from GET /client/dashboard.";
        }
        catch (Exception e)
        {
            Status = e.Message;
        }
    }

    private static SiteCard Card(ClientDashboardSite site) => new(site.SiteName,
        $"{site.UnitCount} units · {site.Overdue} overdue · {site.DueSoon} due in 30 days",
        string.Join(Environment.NewLine, site.Units.Select(u => $"{u.Label} ({u.Modality}) — {StateText(u)}")),
        site.Overdue > 0);

    private static string StateText(ClientDashboardUnit unit) => unit.State switch
    {
        UnitDueState.NeverTested => "never tested",
        UnitDueState.Overdue => $"overdue since {unit.NextDue:d MMM yyyy}",
        UnitDueState.DueSoon => $"due {unit.NextDue:d MMM yyyy}",
        UnitDueState.UpToDate => $"next due {unit.NextDue:d MMM yyyy}",
        UnitDueState.NotScheduled => "not scheduled",
        _ => unit.State
    };

    [RelayCommand]
    private void Send()
    {
        if (string.IsNullOrWhiteSpace(Draft))
        {
            return;
        }

        Messages.Add($"You: {Draft.Trim()}");
        Draft = "";
    }
}
