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
/// The Resources page's two views (Library and Simple) share one selection; the Library searches every modality, shows a
/// tab's overview and the selected entry's reading view with its linked units.
/// </summary>
public class ResourceLibraryTests
{
    private static (ReferenceModel Ysio, ResourceItem Ncrp) Seed()
    {
        var ysio = new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio Max", UnitType = Modalities.XRayRoom };
        ysio.Id = ReferenceDataManager.AddReferenceModel(ysio);
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Carestream", Model = "DRX-Revolution" });
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        var ncrp = new ResourceItem
        {
            Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "NCRP 147", Publisher = "NCRP", Year = "2004",
            Description = "Structural shielding design", Url = "https://ncrponline.org"
        };
        ReferenceDataManager.AddResource(ncrp);
        return (ysio, ncrp);
    }

    private static T Item<T>(ModalityResourcesViewModel tab, System.Func<T, bool> match) where T : class =>
        typeof(T) == typeof(ReferenceModel) ? (tab.Models.Cast<T>().Single(match)) : tab.Resources.Cast<T>().Single(match);

    [AvaloniaFact]
    public void The_Library_is_the_default_view_with_one_tree_node_per_tab_and_the_tab_overview()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var library = page.Library;

        Assert.True(page.IsLibraryView);
        Assert.False(page.IsSimpleView);
        Assert.Equal(page.Tabs.Select(t => t.Name), library.Categories.Select(c => c.Name));
        var xray = library.Categories.Single(c => c.Name == ModalityGroup.XRay);
        Assert.Equal(3, xray.Count);   // two models and one document
        Assert.False(xray.IsExpanded);   // the tree starts folded, the selected tab too
        Assert.True(xray.IsCurrent);
        Assert.Empty(xray.Groups);
        xray.Pick.Execute(null);   // its overview is shown already: a click opens the node
        Assert.True(xray.IsExpanded);
        Assert.Equal(new[] { "Reference models", "Documents" }, xray.Groups.Select(g => g.Label));
        Assert.Empty(library.Categories.Single(c => c.Name == ModalityGroup.CT).Groups);   // built only when opened

        Assert.True(library.ShowOverview);
        Assert.False(library.ShowArticle);
        Assert.Equal(new[] { "Reference models", "Documents" }, library.Overview.Select(g => g.Heading));
        Assert.Contains("X-Ray", page.HeaderSummary);
        Assert.Contains("2 reference models", page.HeaderSummary);

        // A scope chip narrows the tree, the counts and the overview.
        library.Scopes.Single(s => s.Scope == LibraryScope.Documents).IsChecked = true;
        Assert.Equal(LibraryScope.Documents, library.Scope);
        Assert.Equal(1, xray.Count);
        Assert.Equal(new[] { "Documents" }, library.Overview.Select(g => g.Heading));
        Assert.Equal(0, library.Categories.Single(c => c.Name == ModalityGroup.CT).Count);

        // Under a scope with nothing to show, the overview says so and offers that category's create button.
        page.SelectedTab = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        Assert.True(library.OverviewIsEmpty);
        Assert.Equal("No documents are filed under CT yet.", library.OverviewLede);
        Assert.True(library.CanCreateFirst);
        Assert.Equal("Add Document", library.OverviewCreateText);
        library.Scopes.Single(s => s.Scope == LibraryScope.Components).IsChecked = true;
        Assert.False(library.CanCreateFirst);   // CT has no component catalogue

        // Clicking the checked chip keeps it checked.
        var components = library.Scopes.Single(s => s.Scope == LibraryScope.Components);
        components.IsChecked = false;
        Assert.True(components.IsChecked);
    }

    [AvaloniaFact]
    public void Search_finds_entries_in_every_modality_and_opening_a_result_shows_its_reading_view()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var library = page.Library;

        library.SearchText = "revolution";
        Assert.True(library.ShowResults);
        Assert.Equal(2, library.Results.Count);
        Assert.Contains(library.Results, r => r.Path == "CT › Reference models");
        Assert.Equal("2 results for “revolution”", library.ResultCountText);

        library.Results.Single(r => r.Path.StartsWith("CT")).Open.Execute(null);
        Assert.Equal(string.Empty, library.SearchText);
        Assert.Equal(ModalityGroup.CT, page.SelectedTab!.Name);
        Assert.True(library.ShowArticle);
        Assert.Equal("GE Revolution", library.Article!.Title);
        Assert.Equal("Reference models", library.CrumbCategory);
        Assert.True(library.Categories.Single(c => c.Name == ModalityGroup.CT).Groups.Single().Leaves.Single().IsCurrent);

        library.SearchText = "no such thing";
        Assert.True(library.NoResults);
        library.ClearSearchCommand.Execute(null);
        Assert.True(library.ShowArticle);

        // The trail goes back to the tab's overview.
        library.ShowTabOverviewCommand.Execute(null);
        Assert.True(library.ShowOverview);
        Assert.Null(page.SelectedTab.Article);
    }

    [AvaloniaFact]
    public void The_selection_carries_over_between_the_Library_and_the_Simple_view()
    {
        using var db = TestDatabase.Create();
        var (_, _) = Seed();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);

        // A filter that hides the entry is cleared so its row can be selected.
        xray.FilterText = "carestream";
        var ysio = Item<ReferenceModel>(xray, m => m.Make == "Siemens");
        page.Library.Categories.Single(c => c.Name == ModalityGroup.XRay).Pick.Execute(null);   // the tree starts folded
        page.Library.Categories.Single(c => c.Name == ModalityGroup.XRay).Groups[0].Leaves.Single(l => l.Item == ysio).Open.Execute(null);
        Assert.Equal(string.Empty, xray.FilterText);
        Assert.Same(ysio, page.Article!.Item);

        page.IsSimpleView = true;
        Assert.Same(xray, page.SelectedTab);
        Assert.True(xray.IsModelsView);
        Assert.True(xray.HasSelection);
        Assert.Same(ysio, xray.SelectedModel);

        // Pick a document in the Simple view; "Open in Library" reads it there.
        var ncrp = Item<ResourceItem>(xray, r => r.Title == "NCRP 147");
        Assert.True(xray.SelectItem(ncrp));
        Assert.True(xray.IsResourcesView);
        page.ShowInLibraryCommand.Execute(null);
        Assert.True(page.IsLibraryView);
        Assert.True(page.Library.ShowArticle);
        Assert.Same(ncrp, page.Library.Article!.Item);
        Assert.Equal("NCRP Report", page.Library.Article.KindLabel);
        Assert.Equal("Documents", page.Library.CrumbCategory);

        // Closing the detail pane clears the selection: the Library shows the overview again.
        xray.ClearSelectionCommand.Execute(null);
        Assert.False(xray.HasSelection);
        Assert.True(page.Library.ShowOverview);
    }

    [AvaloniaFact]
    public void A_reference_model_lists_its_linked_units_and_its_completeness()
    {
        using var db = TestDatabase.Create();
        var (ysio, _) = Seed();
        var site = new Sites
        {
            Name = "Cedar Ridge Regional", FacilityName = "Cedar Ridge Health", AddressLine1 = "1 Main St", City = "Anchorage",
            State = "Alaska", ZIP = "99501", Shortcode = "CRR"
        };
        Assert.True(EquipmentManager.AddSite(site));
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio Max", Room = "Room 2",
            ReferenceModelID = ysio.Id, SerialNumber = "LINKED"
        }));
        // An unlinked unit of the same make and model counts too (as the performance averages count it).
        Assert.True(EquipmentManager.AddUnit(new Units
            { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "siemens", Model = "Ysio Max ", Room = "Room 5", SerialNumber = "LEGACY" }));

        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        Assert.True(xray.SelectItem(Item<ReferenceModel>(xray, m => m.Make == "Siemens")));
        var article = xray.Article!;

        Assert.Equal(new[] { "Room 2", "Room 5" }, article.LinkedUnits.Select(u => u.Subtitle));
        Assert.All(article.LinkedUnits, u => Assert.Equal("Cedar Ridge Regional", u.Title));
        Assert.Contains(article.Chips, c => c.Label == "2 units use this model" && c.IsNeutral);
        Assert.True(article.HasCompleteness);
        Assert.Equal(0, article.Filled);
        Assert.Contains(article.Chips, c => c.Label == "Specs empty");
        Assert.Equal("Fill Missing Fields", article.EditLabel);
        Assert.Contains("Linked units", article.Outline);

        // A client sees only the units at its own sites; the page (a singleton) reads them again for a new account.
        Assert.Empty(ReferenceUsage.Load(new System.Collections.Generic.HashSet<int>()).UnitsOf(xray.SelectedModel!));
        GlobalConfig.currentUser = new User { UserId = 98, Username = "client.res", FirstName = "Cy", AccessLevel = AccessLevels.Client };
        try
        {
            page.ReloadIfAccountChanged();
            Assert.Empty(xray.Article?.LinkedUnits ?? new System.Collections.Generic.List<EntryLink>());
            Assert.Equal(0, page.Usage.CountOf(xray.Models.Single(m => m.Make == "Siemens")));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Both_views_render_with_a_selection_and_without_one()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var view = new ResourceView { DataContext = page };
        var window = TestWindows.Show(view, 1600, 900);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
            xray.SelectItem(Item<ReferenceModel>(xray, m => m.Make == "Siemens"));
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Classes.Contains("PageTitle") && t.Text == "Siemens Ysio Max" && t.IsEffectivelyVisible);
            Assert.NotNull(window.CaptureRenderedFrame());

            page.IsSimpleView = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("DetailPane") && b.IsEffectivelyVisible);
            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_overview_starts_folded_folds_by_group_and_manufacturer_and_has_its_own_filter_box()
    {
        using var db = TestDatabase.Create();
        Seed();
        var library = new ResourceViewModel().Library;

        var models = library.Overview.Single(g => g.Heading == "Reference models");
        var documents = library.Overview.Single(g => g.Heading == "Documents");
        Assert.False(models.Fold.IsExpanded);   // folded at the start
        Assert.False(documents.Fold.IsExpanded);
        Assert.All(models.Sections, s => Assert.False(s.Fold.IsExpanded));
        Assert.True(library.CanFoldOverview);

        library.ExpandAllOverviewCommand.Execute(null);
        Assert.True(models.Fold.IsExpanded);
        Assert.All(models.Sections, s => Assert.True(s.Fold.IsExpanded));

        // A rebuild (here a scope change and back) keeps what was opened; Collapse All folds everything again.
        library.Scopes.Single(s => s.Scope == LibraryScope.Documents).IsChecked = true;
        library.Scopes.Single(s => s.Scope == LibraryScope.All).IsChecked = true;
        Assert.True(library.Overview.Single(g => g.Heading == "Reference models").Fold.IsExpanded);
        library.CollapseAllOverviewCommand.Execute(null);
        Assert.All(library.Overview, g => Assert.False(g.Fold.IsExpanded));

        // The filter box keeps the matches, opened, and says "n of m".
        library.OverviewFilter = "ysio";
        var filtered = Assert.Single(library.Overview);
        Assert.Equal("Reference models", filtered.Heading);
        Assert.Equal("1 of 2", filtered.CountText);
        Assert.True(filtered.Fold.IsExpanded);
        Assert.True(Assert.Single(filtered.Sections).Fold.IsExpanded);
        Assert.Equal("Ysio Max", Assert.Single(filtered.Entries).Title);

        library.OverviewFilter = "nothing like this";
        Assert.Empty(library.Overview);
        Assert.True(library.OverviewNoMatch);
        Assert.False(library.OverviewIsEmpty);   // not "no reference data yet"
        library.ClearOverviewFilterCommand.Execute(null);
        Assert.Equal(2, library.Overview.Count);
        Assert.False(library.Overview[0].Fold.IsExpanded);   // folded again once the filter is cleared
    }
}
