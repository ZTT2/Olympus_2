using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Pins what the four lazily read unit tabs (Reports, Shielding Designs, Components, Service Log) do when the page
/// selects a unit, reads it, selects another unit and selects none: the rows, the count, the selection, whether the tab
/// has read, and the property notifications in the order they are raised (WP-65 moved the shared steps into one base).
/// </summary>
public class UnitTabBaseTests
{
    private static readonly Action<string, string, bool> NoToast = (_, _, _) => { };

    /// <summary>The property names <paramref name="vm"/> raises while <paramref name="act"/> runs, in order.</summary>
    private static List<string> Raised(INotifyPropertyChanged vm, Action act)
    {
        var names = new List<string>();
        PropertyChangedEventHandler handler = (_, e) => names.Add(e.PropertyName ?? "");
        vm.PropertyChanged += handler;
        try { act(); }
        finally { vm.PropertyChanged -= handler; }
        return names;
    }

    private static (Units A, Units B, Units Pet) ThreeUnits(TestDatabase db)
    {
        var (site, a) = db.AddSiteAndUnit();
        var b = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "Siemens", "Ysio", "SN-2", null);
        var pet = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.NMPET, "GE", "Discovery", "SN-PET", null);
        return (a, b, pet);
    }

    [AvaloniaFact]
    public void The_service_log_tab_reads_only_when_asked_and_drops_another_units_rows()
    {
        using var db = TestDatabase.Create();
        var (a, b, _) = ThreeUnits(db);
        ServiceCalls.Add(a.id!.Value, DateTime.Today, null, "Philips", "Tube");
        var tab = new UnitServiceLogViewModel(new DialogManager(), readOnly: false, NoToast);

        Assert.Equal(new[] { "UnitSelected", "ShowNoCalls" }, Raised(tab, () => tab.SetUnit(a)));
        Assert.True(tab.UnitSelected);
        Assert.False(tab.IsLoaded);
        Assert.Empty(tab.Calls);

        Assert.Equal(new[] { "CallCount", "ShowNoCalls" }, Raised(tab, tab.EnsureLoaded));
        Assert.True(tab.IsLoaded);
        Assert.Single(tab.Calls);
        Assert.Equal(1, tab.CallCount);
        Assert.False(tab.ShowNoCalls);

        // Selected again: the rows stay, but the tab reads again when shown.
        tab.SelectedCall = tab.Calls[0];
        Assert.Empty(Raised(tab, () => tab.SetUnit(a)));
        Assert.False(tab.IsLoaded);
        Assert.Single(tab.Calls);
        Assert.Same(tab.Calls[0], tab.SelectedCall);
        Assert.Equal(new[] { "SelectedCall", "HasSelectedCall", "CanChangeCall" }, Raised(tab, tab.EnsureLoaded));
        Assert.True(tab.IsLoaded);
        Assert.Null(tab.SelectedCall);

        // Another unit: its rows go at once, before anything is read.
        tab.SelectedCall = tab.Calls[0];
        Assert.Equal(new[] { "CallCount", "ShowNoCalls", "SelectedCall", "HasSelectedCall", "CanChangeCall" },
            Raised(tab, () => tab.SetUnit(b)));
        Assert.Empty(tab.Calls);
        Assert.False(tab.IsLoaded);
        Assert.True(tab.ShowNoCalls);

        // Load = select and read now.
        Assert.Equal(new[] { "CallCount", "ShowNoCalls" }, Raised(tab, () => tab.Load(a)));
        Assert.True(tab.IsLoaded);

        // EnsureLoaded after a read reads nothing more.
        ServiceCalls.Add(a.id!.Value, DateTime.Today, null, "GE", "Second");
        tab.EnsureLoaded();
        Assert.Single(tab.Calls);

        Assert.Equal(new[] { "UnitSelected", "ShowNoCalls", "CallCount", "ShowNoCalls" }, Raised(tab, () => tab.SetUnit(null)));
        Assert.False(tab.UnitSelected);
        Assert.Empty(tab.Calls);
        Assert.False(tab.ShowNoCalls);

        // No unit: nothing to read.
        tab.EnsureLoaded();
        Assert.False(tab.IsLoaded);
    }

    [AvaloniaFact]
    public void The_reports_tab_follows_the_selected_unit()
    {
        using var db = TestDatabase.Create();
        var (a, b, _) = ThreeUnits(db);
        var tab = new UnitReportsViewModel(new DialogManager(), readOnly: false, NoToast);

        Assert.Equal(new[] { "UnitSelected", "ShowNoReports" }, Raised(tab, () => tab.SetUnit(a)));
        Assert.True(tab.ShowNoReports);
        Assert.False(tab.IsLoaded);
        Assert.Empty(Raised(tab, tab.EnsureLoaded));
        Assert.True(tab.IsLoaded);
        Assert.Empty(Raised(tab, () => tab.SetUnit(b)));
        Assert.False(tab.IsLoaded);
        Assert.Empty(Raised(tab, () => tab.Load(b)));
        Assert.True(tab.IsLoaded);
        Assert.Equal(new[] { "UnitSelected", "ShowNoReports" }, Raised(tab, () => tab.SetUnit(null)));
        Assert.False(tab.ShowNoReports);
        tab.EnsureLoaded();
        Assert.False(tab.IsLoaded);
    }

    [AvaloniaFact]
    public void The_shielding_designs_tab_follows_the_selected_unit()
    {
        using var db = TestDatabase.Create();
        var (a, b, _) = ThreeUnits(db);
        var tab = new UnitDesignsViewModel(new DialogManager(), readOnly: true, NoToast, () => null);

        Assert.Equal(new[] { "UnitSelected", "ShowNoDesigns" }, Raised(tab, () => tab.SetUnit(a)));
        Assert.True(tab.ShowNoDesigns);
        Assert.Empty(Raised(tab, tab.EnsureLoaded));
        Assert.True(tab.IsLoaded);
        Assert.Empty(Raised(tab, () => tab.SetUnit(b)));
        Assert.False(tab.IsLoaded);
        Assert.Empty(Raised(tab, () => tab.Load(b)));
        Assert.True(tab.IsLoaded);
        Assert.Equal(new[] { "UnitSelected", "ShowNoDesigns" }, Raised(tab, () => tab.SetUnit(null)));
        Assert.False(tab.ShowNoDesigns);
    }

    [AvaloniaFact]
    public void The_components_tab_works_out_its_catalogue_before_dropping_the_rows_and_reads_nothing_without_one()
    {
        using var db = TestDatabase.Create();
        var (a, _, pet) = ThreeUnits(db);
        var tab = new UnitComponentsViewModel(new DialogManager(), readOnly: false, NoToast);
        string[] kindNames = { "Kind", "KindPlural", "KindSingular", "AddText", "ToolbarHint", "EmptyText", "EmptyHint" };

        Assert.Equal(new[] { "UnitSelected", "ShowNone", "IsAvailable" }.Concat(kindNames), Raised(tab, () => tab.SetUnit(a)));
        Assert.Equal(ReferenceComponentKind.XrayDetector, tab.Kind);
        Assert.True(tab.IsAvailable);
        Assert.False(tab.IsLoaded);
        tab.EnsureLoaded();
        Assert.True(tab.IsLoaded);
        Assert.Empty(tab.Components);

        // A PET scanner has no catalogue: the tab is hidden and nothing is read.
        Assert.Equal(new[] { "IsAvailable" }.Concat(kindNames), Raised(tab, () => tab.SetUnit(pet)));
        Assert.Null(tab.Kind);
        Assert.False(tab.IsAvailable);
        Assert.False(tab.ShowNone);
        tab.Load(pet);
        Assert.False(tab.IsLoaded);

        Assert.Equal(new[] { "UnitSelected", "ShowNone" }.Concat(kindNames), Raised(tab, () => tab.SetUnit(null)));
        Assert.False(tab.UnitSelected);
    }
}
