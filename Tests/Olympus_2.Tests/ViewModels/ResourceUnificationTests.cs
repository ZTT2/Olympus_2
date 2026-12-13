using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;


namespace Olympus_2.Tests.ViewModels;

/// <summary>The Resources page after the UI/UX unification (RES-01 to RES-10): header, filters, pills, tabs and linked units.</summary>
public class ResourceUnificationTests
{
    [AvaloniaFact]
    public void The_header_Add_follows_the_tab_and_its_category_and_offers_the_others()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        page.SelectedTab = xray;

        Assert.Equal("Add Reference Model", page.AddText);
        Assert.Same(page.AddCommand, page.HeaderAddCommand);
        Assert.Equal(new[] { "Add Reference Model", "Add X-ray Detector", "Add Document" }, page.AddChoices.Select(c => c.Label));
        Assert.True(page.HasAddChoices);

        xray.SelectedView = ResourceViewModel.ResourcesView;
        Assert.Equal("Add Document", page.AddText);

        page.SelectedTab = page.Tabs.Single(t => t.IsGeneral);
        Assert.Equal("Add Document", page.AddText);
        Assert.False(page.HasAddChoices);   // General has only documents: no menu beside Add
    }

    [AvaloniaFact]
    public void A_client_gets_no_Add_in_the_header()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 97, Username = "client.add", FirstName = "Cy", AccessLevel = AccessLevels.Client };
        try
        {
            var page = new ResourceViewModel();
            Assert.Null(page.HeaderAddCommand);
            Assert.Empty(page.AddChoices);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>A timer the test ticks by hand.</summary>
    private sealed class HandTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running { get; private set; }
        public void Start(TimeSpan interval) => Running = true;
        public void Stop() => Running = false;
        public void Fire() => Tick?.Invoke();
    }

    [AvaloniaFact]
    public async Task The_Library_search_waits_for_typing_to_pause_and_keeps_the_last_results_until_then()
    {
        using var db = TestDatabase.Create();
        var ysio = new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio Max" };
        ysio["otherNames"] = "Ysio Max Plus";
        ReferenceDataManager.AddReferenceModel(ysio);
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        var page = new ResourceViewModel();
        var timer = new HandTimer();
        page.Library.StartSearchTimer(timer);

        page.Library.SearchText = "revo";
        Assert.True(timer.Running);
        Assert.Empty(page.Library.Results);   // nothing searched yet: typing has not paused

        await page.Library.RebuildResultsAsync();   // what the timer's tick runs
        Assert.Equal("GE Revolution", Assert.Single(page.Library.Results).Title);

        page.Library.SearchText = "MAX PLUS";   // case is ignored; specification values are searched
        Assert.Equal("GE Revolution", Assert.Single(page.Library.Results).Title);   // the last results stay meanwhile
        await page.Library.RebuildResultsAsync();
        Assert.Equal("Siemens Ysio Max", Assert.Single(page.Library.Results).Title);
    }

    private static Sites AddSite(string name)
    {
        var site = new Sites { Name = name, FacilityName = name, AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = name[..3].ToUpperInvariant() };
        Assert.True(EquipmentManager.AddSite(site));
        return site;
    }

    [AvaloniaFact]
    public void Linked_units_are_grouped_by_site_and_a_model_has_the_same_tabs_in_both_views()
    {
        using var db = TestDatabase.Create();
        var model = new ReferenceModel { Modality = ModalityGroup.CT, Make = "Siemens", Model = "SOMATOM go.Up" };
        model.Id = ReferenceDataManager.AddReferenceModel(model);
        var cedar = AddSite("Cedar Ridge Imaging");
        var birch = AddSite("Birch Valley Clinic");
        foreach (var (site, serial, status) in new[] { (cedar, "CT-1", (string?)null), (cedar, "CT-2", UnitServiceStatus.Retired), (birch, "CT-3", null) })
            Assert.True(EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "SOMATOM go.Up", SerialNumber = serial,
                ReferenceModelID = model.Id, ServiceStatus = status
            }));
        var page = new ResourceViewModel();
        var ct = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        page.Open(ct, ct.Models.Single());
        var article = ct.Article!;

        Assert.Equal(new[] { "Birch Valley Clinic", "Cedar Ridge Imaging" }, article.LinkedSites.Select(s => s.SiteName));
        var cedarGroup = article.LinkedSites[1];
        Assert.Equal("2 units", cedarGroup.CountText);
        Assert.Single(cedarGroup.Units, u => u.Pill?.Label == "Retired");
        Assert.Equal(3, article.LinkedUnitCount);

        Assert.Equal(new[] { "Specifications", "Performance averages", "Protocols", "Linked units", "Software versions" }, article.ModelTabs);
        Assert.Contains("Linked units", article.Outline);
        Assert.Equal(ModalityResourcesViewModel.LinkedUnitsTab, ResourceArticleViewModel.TabIndexOf("Linked units"));
        Assert.Equal(1, ct.EntryCount);
    }

    [AvaloniaFact]
    public void The_Library_tree_is_one_flat_list_of_the_rows_that_show()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.CT, SubType = "ACR Manual", Title = "ACR CT QC Manual", Url = "https://acr.org" });
        var page = new ResourceViewModel();
        var library = page.Library;

        // Only the first tab is open at first: every tab is a row, and the open tab's headings and entries follow it.
        Assert.Equal(page.Tabs.Count, library.TreeRows.OfType<LibraryCategory>().Count());
        Assert.DoesNotContain(library.TreeRows, r => r is LibraryLeaf { Title: "ACR CT QC Manual" });

        var ct = library.Categories.Single(c => c.Name == ModalityGroup.CT);
        ct.Pick.Execute(null);
        var rows = library.TreeRows.ToList();
        var at = rows.IndexOf(ct);
        Assert.IsType<LibraryGroupHeading>(rows[at + 1]);
        Assert.Contains(rows.Skip(at), r => r is LibraryLeaf { Title: "ACR CT QC Manual" });
        Assert.Contains(rows.Skip(at), r => r is LibraryGroupHeading { Label: "Documents" });
    }

    [AvaloniaFact]
    public async Task The_viewer_renders_the_pages_either_side_ahead_and_jumps_to_a_typed_page()
    {
        var path = Path.Combine(TestEnvironment.Root, $"prefetch {Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, DocumentViewerTests.Pdf(5));
        using var viewer = new DocumentViewerViewModel(new ShadUI.DialogManager(), "Five pages", path);
        await viewer.LoadAsync();
        Assert.Equal("of 5", viewer.PageCountText);

        await WaitFor(() => viewer.PrefetchedPages.Contains(2));
        Assert.Equal("Page 2 ready", viewer.ReadyText);

        await viewer.NextPageCommand.ExecuteAsync(null);   // page 2 was ready: it shows, and pages 1 and 3 are kept ready
        Assert.Equal(2, viewer.PageNumber);
        await WaitFor(() => viewer.PrefetchedPages.SequenceEqual(new[] { 1, 3 }));
        Assert.Equal("Pages 1 and 3 ready", viewer.ReadyText);

        viewer.PageEntry = "5";
        await viewer.GoToEnteredPageCommand.ExecuteAsync(null);
        Assert.Equal(5, viewer.PageNumber);
        await WaitFor(() => viewer.PrefetchedPages.SequenceEqual(new[] { 4 }));   // pages far from 5 were let go

        viewer.PageEntry = "99";   // out of range: the box shows the page again
        await viewer.GoToEnteredPageCommand.ExecuteAsync(null);
        Assert.Equal("5", viewer.PageEntry);

        static async Task WaitFor(Func<bool> done)
        {
            for (var i = 0; i < 200 && !done(); i++)
            {
                await Task.Delay(25);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            Assert.True(done());
        }
    }

    [Fact]
    public void Completeness_reads_as_a_pill_with_a_word()
    {
        Assert.Equal(("Specs empty", "Neutral"), Pill(ModelSpecStatus.Fill(0, 14)));
        Assert.Equal(("Partly filled 6/14", "Warn"), Pill(ModelSpecStatus.Fill(6, 14)));
        Assert.Equal(("Complete", "Ok"), Pill(ModelSpecStatus.Fill(14, 14)));
        Assert.Null(ModelSpecStatus.Fill(0, 0));

        var unconfirmed = new ReferenceModel { Modality = ModalityGroup.CT, Make = "Siemens", Model = "SOMATOM Perspective",
            Notes = "Name not yet confirmed on a real unit." };
        Assert.Equal(("Name unconfirmed", "Warn"), Pill(ModelSpecStatus.TablePill(unconfirmed)));
        Assert.True(ModelSpecStatus.NeedsSpecs(unconfirmed));

        static (string, string) Pill(EntryChip? chip) => (chip!.Label, chip.Tone);
    }

    [AvaloniaFact]
    public void Needs_specs_narrows_both_views_to_the_models_that_need_work_and_counts_them()
    {
        using var db = TestDatabase.Create();
        var full = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" };
        foreach (var field in ReferenceModelSchema.FieldsFor(full.Modality, full.UnitType).Where(f => f.IsCore)) full[field.Key] = "1";
        ReferenceDataManager.AddReferenceModel(full);
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "Siemens", Model = "SOMATOM go.Up" });
        var page = new ResourceViewModel();
        var ct = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        page.SelectedTab = ct;

        Assert.Equal(1, page.Library.NeedsSpecsCount);
        Assert.Equal("Specifications", ct.ModelSource.Columns[^1].Header?.ToString());

        page.Library.NeedsSpecs = true;
        Assert.True(page.Library.HasModelFilter);
        Assert.Equal(1, ct.ModelSource.Rows.Count);
        Assert.Equal("Siemens SOMATOM go.Up", ((ReferenceModel)ct.ModelSource.Rows[0].Model!).DisplayName);
        Assert.Contains("1 of 2", ct.Summary);

        page.Library.ClearFiltersCommand.Execute(null);
        Assert.False(page.Library.NeedsSpecs);
        Assert.Equal(2, ct.ModelSource.Rows.Count);
    }

    [Fact]
    public void The_search_text_of_a_document_holds_its_title_publisher_report_number_and_description()
    {
        var text = ResourceLibraryViewModel.SearchableText(new ResourceItem
        {
            Title = "AAPM Report 270", Publisher = "AAPM", Description = "Display quality assurance", Year = "2019", SubType = "AAPM Report"
        });
        Assert.Contains("Report 270", text);
        Assert.Contains("Display quality", text);
        Assert.DoesNotContain("270AAPM", text);   // fields stay apart
    }
}
