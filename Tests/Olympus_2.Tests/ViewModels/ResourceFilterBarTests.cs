using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>RES-02: the one filter bar both Resources views share is a face on the page's own filters, copied both ways.</summary>
public class ResourceFilterBarTests
{
    private static void Seed()
    {
        foreach (var (make, model) in new[] { ("GE HealthCare", "Definium 656"), ("Siemens Healthineers", "Ysio Max") })
            ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = make, Model = model });
    }

    [AvaloniaFact]
    public void The_Kind_chip_is_the_Library_scope_both_ways()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var kind = page.Filters.Chip(ResourceViewModel.KindKey);
        Assert.NotNull(kind);

        kind.Choose(ResourceViewModel.ComponentsView);
        Assert.Equal(LibraryScope.Components, page.Library.Scope);

        page.Library.Scope = LibraryScope.ReferenceModels;
        Assert.Equal(ResourceViewModel.ModelsView, page.Filters.ValueOf(ResourceViewModel.KindKey));
    }

    [AvaloniaFact]
    public void The_search_feeds_the_Library_and_every_table()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();

        page.IsLibraryView = true;
        page.Filters.SearchText = "ysio";
        Assert.Equal("ysio", page.Library.SearchText);
        // The Library lists its own results; its tables stay unfiltered so the open entry is not filtered away.
        Assert.All(page.Tabs, t => Assert.Equal(string.Empty, t.FilterText));
        page.IsSimpleView = true;   // the Simple view's tables take the same search
        Assert.All(page.Tabs, t => Assert.Equal("ysio", t.FilterText));
        page.IsLibraryView = true;

        page.Library.SearchText = string.Empty;
        Assert.Equal(string.Empty, page.Filters.SearchText);
    }

    [AvaloniaFact]
    public void The_view_switch_and_the_Type_chip_follow_the_view()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        Assert.Equal(ResourceViewModel.LibraryMode, page.Filters.ViewMode);
        Assert.Null(page.Filters.Chip(ResourceViewModel.TypeKey));

        page.Filters.ViewMode = ResourceViewModel.SimpleMode;
        Assert.True(page.IsSimpleView);

        page.IsLibraryView = true;
        Assert.Equal(ResourceViewModel.LibraryMode, page.Filters.ViewMode);
    }

    [AvaloniaFact]
    public void The_Manufacturer_chip_is_the_Library_manufacturer_and_the_count_ends_the_bar()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var chip = page.Filters.Chip(ResourceViewModel.ManufacturerKey);
        Assert.NotNull(chip);

        chip.Choose(chip.Options.First(o => o.StartsWith("Siemens", System.StringComparison.Ordinal)));
        Assert.Equal("Siemens", page.Library.SelectedManufacturer?.Manufacturer);
        Assert.False(string.IsNullOrEmpty(page.Filters.ResultText));

        page.Filters.ClearAll();
        Assert.True(page.Library.SelectedManufacturer is null or { IsAll: true });
    }
}
