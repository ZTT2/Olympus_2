using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The three list states (empty, no match, filled), the filter placeholder and the guards of the Resources and Dosimetry lists.</summary>
public class ResourceAndDosimetryListTests
{
    private static void SeedResources()
    {
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio Max", UnitType = Modalities.XRayRoom });
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "NCRP 147", Url = "https://ncrponline.org" });
    }

    [AvaloniaFact]
    public void The_filter_placeholder_follows_the_chosen_list()
    {
        using var db = TestDatabase.Create();
        var xray = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.XRay);

        Assert.Equal("Filter by make, model or type", xray.FilterPlaceholder);
        xray.SelectedView = ResourceViewModel.ResourcesView;
        Assert.Equal("Filter by title, publisher, year or type", xray.FilterPlaceholder);
    }

    [AvaloniaFact]
    public void An_empty_resource_list_is_not_a_no_match()
    {
        using var db = TestDatabase.Create();
        var ct = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.CT);

        Assert.True(ct.ShowEmptyList);
        Assert.False(ct.NoMatches);
        ct.FilterText = "zzz";
        Assert.True(ct.ShowEmptyList);
        Assert.False(ct.NoMatches);
    }

    [AvaloniaFact]
    public void A_filter_hiding_every_entry_is_a_no_match_and_clearing_it_restores_the_list()
    {
        using var db = TestDatabase.Create();
        SeedResources();
        var xray = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.XRay);

        Assert.False(xray.ShowEmptyList);
        Assert.False(xray.NoMatches);
        xray.FilterText = "zzz-nothing";
        Assert.False(xray.ShowEmptyList);
        Assert.True(xray.NoMatches);
        xray.ClearFilterCommand.Execute(null);
        Assert.Equal(string.Empty, xray.FilterText);
        Assert.False(xray.NoMatches);

        xray.SelectedView = ResourceViewModel.ResourcesView;
        Assert.False(xray.NoMatches);
        xray.SubTypeFilter = "AAPM Report";   // the only resource is an NCRP report
        Assert.True(xray.NoMatches);
        Assert.False(xray.ShowEmptyList);
        xray.FilterText = "zzz-nothing";
        xray.ClearFilterCommand.Execute(null);
        Assert.Equal(ModalityResourcesViewModel.AllTypes, xray.SubTypeFilter);
        Assert.Equal(string.Empty, xray.FilterText);
        Assert.False(xray.NoMatches);
    }

    [AvaloniaFact]
    public void Viewing_a_web_link_only_resource_opens_no_dialog_and_shows_no_notice()
    {
        using var db = TestDatabase.Create();
        SeedResources();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        xray.SelectedView = ResourceViewModel.ResourcesView;
        var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);

        // Without the CanView guard, View would show "The file could not be found." for this selected web link.
        xray.ResourceSource.RowSelection!.Select(0);
        Assert.True(xray.HasSelectedResource);
        Assert.False(xray.CanView);
        xray.ViewCommand.Execute(null);

        Assert.False(DialogProbe.IsOpen(host));
        Assert.Equal(0, DialogProbe.ToastCount(window));
        window.Close();
    }

    [AvaloniaFact]
    public void Viewing_a_resource_with_a_file_opens_the_viewer_dialog()
    {
        using var db = TestDatabase.Create();
        var path = Path.Combine(TestEnvironment.Root, $"viewable {Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "%PDF-1.4");
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "With file", FilePath = path });
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        xray.SelectedView = ResourceViewModel.ResourcesView;
        var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);

        xray.ResourceSource.RowSelection!.Select(0);
        Assert.True(xray.CanView);
        xray.ViewCommand.Execute(null);

        Assert.True(DialogProbe.IsOpen(host));
        window.Close();
    }

    [AvaloniaFact]
    public void Dosimetry_opens_on_all_sites_with_each_sites_reports()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S1");
        DoseReports.Save(new DoseReport { SiteId = north.SiteID!.Value, PatientMrn = "N-1" });
        DoseReports.Save(new DoseReport { SiteId = south.SiteID!.Value, PatientMrn = "S-1" });
        var page = new DosimetryViewModel();

        Assert.True(page.IsAllSites);
        Assert.Equal(DosimetryViewModel.AllSites, page.SelectedScope?.Label);
        Assert.Equal(new[] { "All sites", "North Clinic", "South Clinic" }, page.ScopeOptions.Select(o => o.Label));
        Assert.Equal(new[] { "North Clinic", "South Clinic" }, page.Items.Select(i => i.SiteName).Order());

        page.SelectedScope = page.ScopeOptions.Single(o => o.Label == "South Clinic");
        Assert.Equal(south.SiteID, page.SelectedSite?.SiteID);
        Assert.Equal("S-1", Assert.Single(page.Items).Report.PatientMrn);

        page.Filters.SearchText = "north";   // the search reads the site too
        Assert.True(page.NoMatches);
        page.SelectedSite = null;
        Assert.Equal(DosimetryViewModel.AllSites, page.SelectedScope?.Label);
        Assert.Equal("N-1", GroupedRows.Items(page.Groups).Single().Report.PatientMrn);
    }

    [AvaloniaFact]
    public void Dosimetry_with_no_sites_shows_neither_empty_nor_no_match_before_loading()
    {
        using var db = TestDatabase.Create();
        var page = new DosimetryViewModel();

        Assert.True(page.IsAllSites);
        Assert.False(page.NoMatches);
        Assert.False(page.NewCommand.CanExecute(null));   // no site to file a report under
    }

    [AvaloniaFact]
    public void Dosimetry_distinguishes_no_reports_from_no_match()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var page = new DosimetryViewModel();

        Assert.True(page.HasNoItems);
        Assert.False(page.NoMatches);
        page.Filters.SearchText = "zzz";
        Assert.True(page.HasNoItems);
        Assert.False(page.NoMatches);
        page.Filters.SearchText = string.Empty;

        DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-100" });
        page.RefreshCommand.Execute(null);
        Assert.False(page.HasNoItems);
        Assert.False(page.NoMatches);
        Assert.False(page.Filters.HasActiveFilters);

        page.Filters.SearchText = "zzz-nothing";
        Assert.True(page.Filters.HasActiveFilters);
        Assert.True(page.NoMatches);
        Assert.False(page.HasNoItems);

        page.Filters.SearchText = "100";
        Assert.False(page.NoMatches);

        page.Filters.SearchText = "zzz-nothing";
        page.ClearFilterCommand.Execute(null);
        Assert.False(page.Filters.HasActiveFilters);
        Assert.False(page.NoMatches);
    }

    [AvaloniaFact]
    public void Dosimetry_groups_reports_by_exam_month_newest_first_with_counts()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var thisMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-1", ExamType = DoseReport.Ct, ExamDate = thisMonth.AddMonths(-2) });
        DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-2", ExamType = DoseReport.Radiography, ExamDate = thisMonth });
        DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-3", ExamType = DoseReport.Ct, ExamDate = thisMonth.AddMonths(-2).AddDays(3) });
        var page = new DosimetryViewModel();

        string Month(DateTime d) => d.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal(new[] { $"{Month(thisMonth)} (1)", $"{Month(thisMonth.AddMonths(-2))} (2)" }, page.Groups.Select(g => g.Label).ToArray());
        Assert.Equal(page.Items.Count, GroupedRows.Items(page.Groups).Count());
    }

    [AvaloniaFact]
    public void Dosimetry_selection_survives_a_reload_and_a_filter()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-1", ExamType = DoseReport.Ct });
        DoseReports.Save(new DoseReport { SiteId = siteId, PatientMrn = "MRN-2", ExamType = DoseReport.Radiography });
        var page = new DosimetryViewModel();
        GroupedRows.Select(page.Source, page.Groups, r => r.Report.PatientMrn == "MRN-2");
        Assert.Equal("MRN-2", page.Selected?.Report.PatientMrn);

        page.RefreshCommand.Execute(null);
        Assert.Equal("MRN-2", page.Selected?.Report.PatientMrn);

        page.Filters.SearchText = "MRN-2";
        Assert.Equal("MRN-2", page.Selected?.Report.PatientMrn);
        Assert.Single(GroupedRows.Items(page.Groups));
    }

    [AvaloniaFact]
    public void Dosimetry_edit_and_delete_open_nothing_without_a_selection_but_open_dialogs_with_one()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-SEL" });
            GlobalConfig.currentUser = new User { UserId = 95, Username = "phys.dose", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
            var page = new DosimetryViewModel();
            var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);
            Assert.True(page.CanEdit);

            page.Selected = null;
            Assert.False(page.HasSelected);
            page.EditCommand.Execute(null);
            page.DeleteCommand.Execute(null);
            Assert.False(DialogProbe.IsOpen(host));
            Assert.Single(DoseReports.ForSites(null));

            page.Selected = page.Items.Single();
            page.EditCommand.Execute(null);
            Assert.True(DialogProbe.IsOpen(host));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
