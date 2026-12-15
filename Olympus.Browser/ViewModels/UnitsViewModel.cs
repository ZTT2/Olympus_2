using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;

namespace Olympus.Browser.ViewModels;

/// <summary>One unit in a list; pressing it opens the unit.</summary>
public sealed record UnitRow(string Title, string Details, UnitStatusWord Status, IRelayCommand Open);

/// <summary>The units of one site.</summary>
public sealed record UnitGroup(string SiteName, string Count, IReadOnlyList<UnitRow> Units);

/// <summary>Every unit of the account's sites, grouped by site, most urgent first, with a search box.</summary>
public sealed partial class UnitsViewModel(ClientSession session, Action<string> openUnit) : PageViewModel
{
    private sealed record Entry(string SiteUid, string SiteName, string Words, UnitRow Row);

    private IReadOnlyList<Entry> _units = [];

    public override BrowserPage BrowserPage => BrowserPage.Units;
    public override string Title => "Units";
    public override string EmptyText => "Your sites have no units yet. Ask your physicist.";

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatch))]
    public partial IReadOnlyList<UnitGroup> Groups { get; private set; } = [];

    public bool HasNoMatch => Groups.Count == 0;

    partial void OnSearchTextChanged(string value) => Filter();

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var units = await session.UnitsAsync();
        if (!isCurrent()) return false;
        _units = units.Units.Select(u =>
        {
            var row = new UnitRow(u.Label, PageFormat.Join(u.Modality, u.Room, u.SerialNumber is { } serial ? $"Serial {serial}" : null),
                UnitStatusWord.Of(u.State, u.NextDue, units.Today), new RelayCommand(() => openUnit(u.UnitUid)));
            return new Entry(u.SiteUid, u.SiteName, string.Join(' ', u.SiteName, u.Label, u.Modality, u.Room, u.SerialNumber, row.Status.Word), row);
        }).ToList();
        Filter();
        return _units.Count > 0;
    }

    /// <summary>Keeps the units whose site, name, modality, room, serial number or status holds every word typed.</summary>
    private void Filter()
    {
        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Groups = _units.Where(u => words.All(w => u.Words.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(u => (u.SiteUid, u.SiteName))
            .Select(g => new UnitGroup(g.Key.SiteName, PageFormat.Count(g.Count(), "unit", "units"), g.Select(u => u.Row).ToList())).ToList();
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = "";
}
