using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Library's filters, picked on the page's filter bar, narrow the overview list as well as the tree; the overview files
/// models like the tree; the Simple view's table takes the same filters; the Site filter keeps the models in use at the sites.
/// </summary>
public class ResourceLibraryFilterViewTests
{
    private static (ReferenceModel Ysio, ReferenceModel D656) Seed()
    {
        ReferenceModel Add(string make, string model)
        {
            var m = new ReferenceModel { Modality = ModalityGroup.XRay, Make = make, Model = model };
            m.Id = ReferenceDataManager.AddReferenceModel(m);
            return m;
        }
        var d656 = Add("GE HealthCare", "Definium 656");
        Add("GE HealthCare", "Definium 8000");
        var ysio = Add("Siemens Healthineers", "Ysio Max");
        Add("Carestream", "DRX-Evolution");
        return (ysio, d656);
    }

    private static Sites AddSite(string name)
    {
        var site = new Sites { Name = name, FacilityName = name, AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = name[..3].ToUpperInvariant() };
        Assert.True(EquipmentManager.AddSite(site));
        return site;
    }

    private static void AddUnit(Sites site, ReferenceModel? linked, string make, string model, string serial, string? status = null) =>
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = make, Model = model, SerialNumber = serial,
            ReferenceModelID = linked?.Id, ServiceStatus = status
        }));

    /// <summary>The titles of the overview's entries that show on screen.</summary>
    private static string[] OverviewTitles(Control view) => view.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => t.Classes.Contains("ItemTitle") && t.DataContext is LibraryOverviewEntry && t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty).ToArray();

    /// <summary>Picks <paramref name="option"/> (the first option starting with it) on the filter bar's chip <paramref name="key"/> (RES-02).</summary>
    private static void Pick(ResourceViewModel page, string key, string? option = null)
    {
        var chip = page.Filters.Chip(key);
        Assert.NotNull(chip);
        chip.Choose(option is null ? chip.Options.First() : chip.Options.First(o => o.StartsWith(option, System.StringComparison.Ordinal)));
    }

    [AvaloniaFact]
    public void Picking_a_manufacturer_on_the_filter_bar_narrows_the_overview_on_screen()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var view = new ResourceView { DataContext = page };
        var window = TestWindows.Show(view, 1600, 900);
        try
        {
            Dispatcher.UIThread.RunJobs();
            page.Library.ExpandAllOverviewCommand.Execute(null);   // the overview starts folded
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(4, OverviewTitles(view).Length);

            Pick(page, ResourceViewModel.ManufacturerKey, "GE");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("GE", page.Library.SelectedManufacturer?.Manufacturer);
            Assert.Equal(new[] { "656", "8000" }, OverviewTitles(view));   // under the Definium heading

            Assert.NotNull(view.GetVisualDescendants().OfType<Olympus_2.Controls.FilterBar>().SingleOrDefault(b => b.IsEffectivelyVisible));
            Pick(page, ResourceViewModel.ProductLineKey);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "656", "8000" }, OverviewTitles(view));
            Assert.Equal("GE", page.Library.SelectedManufacturer?.Manufacturer);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_overview_files_models_under_manufacturer_and_product_line_like_the_tree()
    {
        using var db = TestDatabase.Create();
        Seed();
        var library = new ResourceViewModel().Library;

        var models = library.Overview.Single(g => g.Heading == "Reference models");
        Assert.Equal(new[] { "Carestream", "GE", "Siemens" }, models.Sections.Select(s => s.Heading));
        var ge = models.Sections.Single(s => s.Heading == "GE");
        var definium = Assert.Single(ge.Lines);
        Assert.Equal("Definium", definium.Heading);
        Assert.Equal("2", definium.CountText);
        Assert.Equal(new[] { "656", "8000" }, definium.Entries.Select(e => e.Title));
        // A lone model has no line heading and keeps its name (without the make).
        var lone = models.Sections.Single(s => s.Heading == "Siemens").Lines.Single();
        Assert.False(lone.HasHeading);
        Assert.Equal("Ysio Max", lone.Entries.Single().Title);
    }

    [AvaloniaFact]
    public void The_Simple_view_table_takes_the_same_filters_and_its_Clear_Filter_clears_them()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        page.IsSimpleView = true;

        page.Library.SelectedManufacturer = page.Library.ManufacturerOptions.Single(o => o.Manufacturer == "Siemens");
        Assert.Equal("1 of 4 reference models", xray.Summary);
        xray.FilterText = "definium";
        Assert.True(xray.NoMatches);   // the text and the manufacturer together hide every row

        xray.ClearFilterCommand.Execute(null);
        Assert.False(page.Library.HasModelFilter);
        Assert.Equal(string.Empty, xray.FilterText);
        Assert.Equal("4 reference models", xray.Summary);
    }

    [AvaloniaFact]
    public void The_Site_filter_keeps_the_models_in_use_at_the_sites_or_at_one_site()
    {
        using var db = TestDatabase.Create();
        var (ysio, d656) = Seed();
        var cedar = AddSite("Cedar Ridge Regional");
        var birch = AddSite("Birch Valley Clinic");
        AddUnit(cedar, ysio, "Siemens", "Ysio Max", "LINKED");
        AddUnit(birch, null, "GE HealthCare", "Definium 656", "UNLINKED");   // same make and model, no link: counts
        AddUnit(birch, null, "Carestream", "DRX-Evolution", "OLD", UnitServiceStatus.Retired);   // retired: doesn't
        var page = new ResourceViewModel();
        var library = page.Library;
        var xray = library.Categories.Single(c => c.Name == ModalityGroup.XRay);
        xray.Pick.Execute(null);   // the tree starts folded

        Assert.Equal(new[] { "All sites", "In use at my sites (2)", "At Birch Valley Clinic (1)", "At Cedar Ridge Regional (1)" },
            library.SiteOptions.Select(o => o.Label));

        library.SelectedSite = library.SiteOptions.Single(o => o.AnySite);
        Assert.True(library.HasModelFilter);
        Assert.Equal(2, library.Overview.Single(g => g.Heading == "Reference models").Count);
        Assert.Equal("2 of 4", library.Overview.Single(g => g.Heading == "Reference models").CountText);
        Assert.Equal(new[] { "All manufacturers", "GE (1)", "Siemens (1)" }, library.ManufacturerOptions.Select(o => o.Label));
        Assert.StartsWith("X-Ray: 2 of 4 reference models", xray.CountTip);

        library.SelectedSite = library.SiteOptions.Single(o => o.SiteId == birch.SiteID);
        Assert.Equal(d656.Id, ((ReferenceModel)xray.Groups.Single(g => g.Label == "Reference models").Leaves.Single().Item).Id);
        library.SearchText = "ysio";
        Assert.DoesNotContain(library.Results, r => r.IsModel);
        library.SearchText = string.Empty;

        // A manufacturer the site has none of: nothing matches, and the overview says so.
        library.SelectedSite = library.SiteOptions.Single(o => o.SiteId == cedar.SiteID);
        Assert.Equal(new[] { "All manufacturers", "Siemens (1)" }, library.ManufacturerOptions.Select(o => o.Label));

        library.ClearFiltersCommand.Execute(null);
        Assert.False(library.HasModelFilter);
        Assert.Equal(4, library.Overview.Single(g => g.Heading == "Reference models").Count);
    }

    [AvaloniaFact]
    public void The_Site_filter_holds_on_every_tab_and_an_empty_tab_offers_to_clear_it()
    {
        using var db = TestDatabase.Create();
        var (ysio, _) = Seed();
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE HealthCare", Model = "Revolution CT" });
        var cedar = AddSite("Cedar Ridge Regional");
        AddUnit(cedar, ysio, "Siemens", "Ysio Max", "LINKED");
        var page = new ResourceViewModel();
        var library = page.Library;

        library.SelectedSite = library.SiteOptions.Single(o => o.SiteId == cedar.SiteID);
        var ct = library.Categories.Single(c => c.Name == ModalityGroup.CT);
        Assert.Equal(0, ct.Count);
        ct.Pick.Execute(null);

        Assert.Equal(cedar.SiteID, library.SelectedSite!.SiteId);   // kept from tab to tab
        var models = library.Overview.Single(g => g.Heading == "Reference models");
        Assert.True(models.HasEmptyText);
        Assert.Equal(ResourceLibraryViewModel.NoModelsMatch, models.EmptyText);
        Assert.Contains(library.SiteOptions, o => o.Label == "At Cedar Ridge Regional (0)");
    }
}
