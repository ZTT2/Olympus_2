using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Look;

namespace Olympus.Browser.ViewModels;

/// <summary>One unit in a list; pressing it opens the unit.</summary>
public sealed record UnitRow(string Title, string Details, UnitStatusWord Status, IRelayCommand Open);

/// <summary>The units of one site.</summary>
public sealed record UnitGroup(string SiteName, string Count, IReadOnlyList<UnitRow> Units);

/// <summary>Every unit of the account's sites, grouped by site, most urgent first, with a search box and filter chips.</summary>
public sealed partial class UnitsViewModel(ClientSession session, Action<string> openUnit) : PageViewModel
{
    private sealed record Entry(string SiteUid, string SiteName, string Words, UnitRow Row);

    private IReadOnlyList<Entry> _units = [];

    public override BrowserPage BrowserPage => BrowserPage.Units;
    public override string Title => ClientText.Get("Units.Title");
    public override string Lead => ClientText.Get("Units.Lead");
    public override string EmptyText => ClientText.Get("Units.Empty");

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>The word the phone's keyboard is still composing in the search box; it filters already.</summary>
    [ObservableProperty]
    public partial string ComposingText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatch))]
    public partial IReadOnlyList<UnitGroup> Groups { get; private set; } = [];

    public bool HasNoMatch => Groups.Count == 0;

    /// <summary>The filter chips: with one or both on, only the units in those states show.</summary>
    [ObservableProperty]
    public partial bool OnlyOverdue { get; set; }

    [ObservableProperty]
    public partial bool OnlyDueSoon { get; set; }

    [ObservableProperty]
    public partial int OverdueCount { get; private set; }

    [ObservableProperty]
    public partial int DueSoonCount { get; private set; }

    partial void OnSearchTextChanged(string value) => Filter();
    partial void OnComposingTextChanged(string value) => Filter();
    partial void OnOnlyOverdueChanged(bool value) => Filter();
    partial void OnOnlyDueSoonChanged(bool value) => Filter();

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var units = await session.UnitsAsync();
        if (!isCurrent()) return false;
        _units = units.Units.Select(u =>
        {
            var row = new UnitRow(u.Label, PageFormat.Join(u.Modality, u.Room, u.SerialNumber is { } serial ? ClientText.Format("Units.Serial", serial) : null),
                UnitStatusWord.Of(u.State, u.NextDue, units.Today), new RelayCommand(() => openUnit(u.UnitUid)));
            return new Entry(u.SiteUid, u.SiteName, string.Join(' ', u.SiteName, u.Label, u.Modality, u.Room, u.SerialNumber, row.Status.Word), row);
        }).ToList();
        (OverdueCount, DueSoonCount) = (_units.Count(u => u.Row.Status.IsBad), _units.Count(u => u.Row.Status.IsWarn));
        Filter();
        return _units.Count > 0;
    }

    /// <summary>Keeps the units whose site, name, modality, room, serial number or status holds every word typed.</summary>
    private void Filter()
    {
        var words = (SearchText + ComposingText).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Groups = _units.Where(u => (!OnlyOverdue && !OnlyDueSoon) || (OnlyOverdue && u.Row.Status.IsBad) || (OnlyDueSoon && u.Row.Status.IsWarn))
            .Where(u => words.All(w => u.Words.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(u => (u.SiteUid, u.SiteName))
            .Select(g => new UnitGroup(g.Key.SiteName, ClientText.Count(g.Count(), "Count.Unit", "Count.Units"), g.Select(u => u.Row).ToList())).ToList();
    }

    [RelayCommand]
    private void ClearFilters() => (SearchText, OnlyOverdue, OnlyDueSoon) = ("", false, false);
}
