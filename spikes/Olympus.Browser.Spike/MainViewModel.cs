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

    [ObservableProperty]
    public partial string ServiceUrl { get; set; } = "http://127.0.0.1:5090";

    [ObservableProperty]
    public partial string Username { get; set; } = "client";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; set; } = "Sign in to load your sites from the sync service.";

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
            var units = await client.UnitsAsync();
            Units.Clear();
            foreach (var unit in units.Units)
                Units.Add(new UnitLine(unit.UnitUid, $"{unit.SiteName} · {unit.Label} ({unit.Modality}) — {StateText(unit.State, unit.NextDue)}"));
            _client = client;
            Status = $"{dashboard.Sites.Count} site(s), {units.Units.Count} unit(s); due states for {dashboard.Today:d MMM yyyy} (browser date {DashboardClient.Today}).";
        }
        catch (Exception e)
        {
            Status = e.Message;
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
