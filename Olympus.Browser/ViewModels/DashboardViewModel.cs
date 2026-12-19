using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>One site card of the dashboard, with the units that need attention first.</summary>
public sealed record SiteCard(string Name, string UnitCount, int Overdue, int DueSoon, IReadOnlyList<UnitRow> Units, IRelayCommand ShowUnits)
{
    public bool HasOverdue => Overdue > 0;
    public bool HasDueSoon => DueSoon > 0;
    public bool NeedsNothing => Overdue == 0 && DueSoon == 0;
    public string OverdueText => ClientText.Format("Dashboard.OverdueCount", Overdue);
    public string DueSoonText => ClientText.Format("Dashboard.DueSoonCount", DueSoon);
}

/// <summary>The start page: a card per site with its overdue and due-soon counts and its most urgent units.</summary>
public sealed partial class DashboardViewModel(ClientSession session, Action<string> openUnit, Action<string> showSiteUnits) : PageViewModel
{
    /// <summary>The most units a card lists; "Show all units" has the rest.</summary>
    public const int MaxRows = 5;

    public override BrowserPage BrowserPage => BrowserPage.Dashboard;
    public override string Title => ClientText.Get("Dashboard.Title");
    public override string Lead => ClientText.Get("Dashboard.Lead");
    public override string EmptyText => ClientText.Get("Dashboard.Empty");

    [ObservableProperty]
    public partial IReadOnlyList<SiteCard> Sites { get; private set; } = [];

    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    /// <summary>This week's on-call physicist (B3.03), empty when the practice has none entered.</summary>
    [ObservableProperty]
    public partial string OnCallText { get; private set; } = "";

    public bool HasOnCall => OnCallText.Length > 0;

    partial void OnOnCallTextChanged(string value) => OnPropertyChanged(nameof(HasOnCall));

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var dashboard = await session.DashboardAsync();
        if (!isCurrent()) return false;
        ClientText.Use(dashboard.Language);   // the account's language (B3.10); a change makes the window build its views again (App)
        Sites = dashboard.Sites.Select(s => new SiteCard(s.SiteName, ClientText.Count(s.UnitCount, "Count.Unit", "Count.Units"), s.Overdue, s.DueSoon,
            s.Units.Where(u => UnitDueState.IsOverdue(u.State) || u.State == UnitDueState.DueSoon).Take(MaxRows)
                .Select(u => new UnitRow(u.Label, PageFormat.Join(u.Modality, u.Room), UnitStatusWord.Of(u.State, u.NextDue, dashboard.Today),
                    new RelayCommand(() => openUnit(u.UnitUid)))).ToList(),
            new RelayCommand(() => showSiteUnits(s.SiteName)))).ToList();
        OnCallText = ClientOnCall.ForDay(dashboard.OnCall, DateOnly.FromDateTime(DateTime.Today)) is { Count: > 0 } onCall ? "On call this week: " + string.Join("; ", onCall.Select(o => o.Text)) : "";
        var (overdue, dueSoon) = (dashboard.Sites.Sum(s => s.Overdue), dashboard.Sites.Sum(s => s.DueSoon));
        Summary = overdue + dueSoon == 0
            ? ClientText.Get("Dashboard.NothingDue")
            : ClientText.Format("Dashboard.Summary", ClientText.Count(overdue, "Count.UnitIs", "Count.UnitsAre"),
                ClientText.Count(dueSoon, "Count.UnitIs", "Count.UnitsAre"));
        return dashboard.Sites.Count > 0;
    }
}
