using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Library's tree files a tab's reference models under manufacturer and product line nodes, and its Manufacturer and
/// Product Line filters narrow the tree, the overview and the search.
/// </summary>
public class ResourceLibraryFilterTests
{
    private static void Seed()
    {
        void Add(string make, string model) =>
            ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = make, Model = model });
        Add("GE HealthCare", "Revolution Apex");
        Add("GE HealthCare", "Revolution CT");
        Add("GE Healthcare", "Revolution EVO");
        Add("GE HealthCare", "Optima CT660");
        Add("Siemens Healthineers", "SOMATOM Force");
        Add("Siemens Healthineers", "SOMATOM Drive");
        Add("Canon Medical Systems", "Aquilion ONE");
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "GE HealthCare", Model = "Definium 656" });
    }

    private static (ResourceViewModel Page, ResourceLibraryViewModel Library, LibraryCategory Ct) OpenCt()
    {
        var page = new ResourceViewModel();
        var ct = page.Library.Categories.Single(c => c.Name == ModalityGroup.CT);
        ct.Pick.Execute(null);
        return (page, page.Library, ct);
    }

    private static string[] Labels(LibraryCategory category) => category.Groups.Single(g => g.Label == "Reference models").Rows
        .Select(r => r switch { LibraryBranch b => $"[{b.Label} {b.Count}]", LibraryLeaf l => l.Title, _ => "?" }).ToArray();

    [AvaloniaFact]
    public void The_tree_files_models_under_closed_manufacturer_nodes_that_open_to_product_lines()
    {
        using var db = TestDatabase.Create();
        Seed();
        var (_, library, ct) = OpenCt();

        // Manufacturers by brand ("GE HealthCare" and "GE Healthcare" are one), closed.
        Assert.Equal(new[] { "[Canon 1]", "[GE 4]", "[Siemens 2]" }, Labels(ct));
        Assert.Equal(7, ct.Groups.Single().Leaves.Count);   // every model has a leaf, shown or not

        ct.Groups.Single().Rows.OfType<LibraryBranch>().Single(b => b.Label == "GE").Toggle.Execute(null);
        // A line of two or more models is a node; a lone model is a row, without the make.
        Assert.Equal(new[] { "[Canon 1]", "[GE 4]", "Optima CT660", "[Revolution 3]", "[Siemens 2]" }, Labels(ct));

        ct.Groups.Single().Rows.OfType<LibraryBranch>().Single(b => b.Label == "Revolution").Toggle.Execute(null);
        Assert.Contains("Apex", Labels(ct));   // under its line, without the line's name
        var apex = ct.Groups.Single().Leaves.Single(l => l.Title == "Apex");
        Assert.Equal("GE HealthCare Revolution Apex", apex.FullName);
        Assert.Equal(2, apex.Depth);
    }

    [AvaloniaFact]
    public void Opening_a_model_opens_the_nodes_above_it()
    {
        using var db = TestDatabase.Create();
        Seed();
        var (_, library, ct) = OpenCt();

        library.SearchText = "somatom force";
        library.Results.Single().Open.Execute(null);

        Assert.Contains("Force", Labels(ct));
        Assert.True(ct.Groups.Single().Leaves.Single(l => l.Title == "Force").IsCurrent);
    }

    [AvaloniaFact]
    public void The_filters_narrow_the_tree_the_overview_and_the_search_and_clear_together()
    {
        using var db = TestDatabase.Create();
        Seed();
        var (_, library, ct) = OpenCt();

        Assert.True(library.ShowModelFilters);
        Assert.False(library.HasModelFilter);
        Assert.Equal(new[] { "All manufacturers", "Canon (1)", "GE (4)", "Siemens (2)" }, library.ManufacturerOptions.Select(o => o.Label));
        // With no manufacturer chosen the lines say their manufacturer; lone models make no line.
        Assert.Equal(new[] { "All product lines", "GE Revolution (3)", "Siemens SOMATOM (2)" }, library.ProductLineOptions.Select(o => o.Label));

        library.SelectedManufacturer = library.ManufacturerOptions.Single(o => o.Manufacturer == "GE");
        Assert.True(library.HasModelFilter);
        Assert.Equal(new[] { "All product lines", "Revolution (3)" }, library.ProductLineOptions.Select(o => o.Label));
        Assert.Equal(4, ct.Count);
        Assert.Equal(new[] { "GE" }, library.Overview.Single().Sections.Select(s => s.Heading));
        Assert.Equal("4 of 7", library.Overview.Single().CountText);
        Assert.Contains(library.Overview.Single().Entries, e => e.Title == "Revolution Apex");   // the section says the make

        library.SelectedProductLine = library.ProductLineOptions.Single(o => o.LineKey == "REVOLUTION");
        Assert.Equal(3, ct.Count);
        Assert.Equal(new[] { "[GE 3]", "[Revolution 3]", "Apex", "CT", "EVO" }, Labels(ct));   // a single node is open

        library.SearchText = "a";
        Assert.All(library.Results.Where(r => r.IsModel), r => Assert.Contains("Revolution", r.Title));
        Assert.EndsWith("· models filtered", library.ResultCountText);
        library.SearchText = string.Empty;

        // A new manufacturer drops a line it doesn't make.
        library.SelectedManufacturer = library.ManufacturerOptions.Single(o => o.Manufacturer == "Siemens");
        Assert.True(library.SelectedProductLine!.IsAll);
        Assert.Equal(2, ct.Count);

        library.ClearFiltersCommand.Execute(null);
        Assert.False(library.HasModelFilter);
        Assert.Equal(7, ct.Count);
        Assert.Equal("7", library.Overview.Single().CountText);
        Assert.Equal(new[] { "Canon", "GE", "Siemens" }, library.Overview.Single().Sections.Select(s => s.Heading));
    }

    [AvaloniaFact]
    public void A_filter_the_new_tab_does_not_have_goes_back_to_All()
    {
        using var db = TestDatabase.Create();
        Seed();
        var (page, library, _) = OpenCt();

        library.SelectedManufacturer = library.ManufacturerOptions.Single(o => o.Manufacturer == "Canon");
        page.Library.Categories.Single(c => c.Name == ModalityGroup.XRay).Pick.Execute(null);

        Assert.False(library.HasModelFilter);
        Assert.Equal(new[] { "All manufacturers", "GE (1)" }, library.ManufacturerOptions.Select(o => o.Label));
        Assert.Equal(1, library.Overview.Single(g => g.Heading == "Reference models").Count);
    }
}
