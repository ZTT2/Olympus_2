using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>What the Dosimetry and Follow-ups pages do when a read fails: keep their rows, show the banner, and retry.</summary>
public class DosimetryAndFollowUpsLoadFailureTests
{
    private static void SignInPhysicist() =>
        GlobalConfig.currentUser = new User { UserId = 95, Username = "phys.fail", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static void SignOut() => GlobalConfig.currentUser = null;

    private static void AddReport(Sites site, string mrn) =>
        DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = mrn });

    private static Sites AddSecondSite()
    {
        EquipmentManager.AddSite(new Sites
        {
            Name = "Second Clinic", FacilityName = "Second Health", AddressLine1 = "2 Main St", City = "Anchorage",
            State = "Alaska", ZIP = "99501", Shortcode = "SC"
        });
        return EquipmentManager.GetSites().Single(s => s.Name == "Second Clinic");
    }

    // ------------------------------------------------------------------ Dosimetry

    [AvaloniaFact]
    public void Dosimetry_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            AddReport(site, "MRN-1");
            SignInPhysicist();
            var page = new DosimetryViewModel();
            Assert.Single(page.Items);
            Assert.False(page.Loading.HasError);

            db.RenameTable("DoseReports", "DoseReports_x");
            page.RefreshCommand.Execute(null);

            Assert.Single(page.Items);
            Assert.True(page.Loading.HasError);

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);

            Assert.Single(page.Items);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public void Dosimetry_cannot_add_a_report_while_the_sites_reports_have_not_loaded()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (first, _) = db.AddSiteAndUnit();
            var second = AddSecondSite();
            SignInPhysicist();
            var page = new DosimetryViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == first.SiteID);
            Assert.True(page.NewCommand.CanExecute(null));

            db.RenameTable("DoseReports", "DoseReports_x");
            page.SelectedSite = page.Sites.Single(s => s.SiteID == second.SiteID);

            Assert.True(page.Loading.HasError);
            Assert.False(page.NewCommand.CanExecute(null));

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);

            Assert.True(page.NewCommand.CanExecute(null));
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public void Dosimetry_retry_keeps_the_report_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            AddReport(site, "MRN-1");
            AddReport(site, "MRN-2");
            SignInPhysicist();
            var page = new DosimetryViewModel();
            page.Selected = page.Items.Single(i => i.Report.PatientMrn == "MRN-1");

            db.RenameTable("DoseReports", "DoseReports_x");
            page.RefreshCommand.Execute(null);
            Assert.True(page.Loading.HasError);
            page.Selected = page.Items.Single(i => i.Report.PatientMrn == "MRN-2");   // the user moves on while the banner shows

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal("MRN-2", page.Selected?.Report.PatientMrn);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public void Dosimetry_clears_the_reports_when_another_site_fails_to_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (first, _) = db.AddSiteAndUnit();
            var second = AddSecondSite();
            AddReport(first, "MRN-1");
            AddReport(second, "MRN-2");
            SignInPhysicist();
            var page = new DosimetryViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == first.SiteID);
            Assert.Equal("MRN-1", page.Items.Single().Report.PatientMrn);

            db.RenameTable("DoseReports", "DoseReports_x");
            page.SelectedSite = page.Sites.Single(s => s.SiteID == second.SiteID);

            Assert.Empty(page.Items);   // the first site's report must not stay under the second site
            Assert.True(page.Loading.HasError);

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal("MRN-2", page.Items.Single().Report.PatientMrn);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public void Dosimetry_drops_a_failed_load_when_its_site_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit("First Site", "SN-1");
            var (other, _) = db.AddSiteAndUnit("Other Site", "SN-2");
            AddReport(site, "MRN-1");
            SignInPhysicist();
            var page = new DosimetryViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            Assert.Single(page.Items);

            db.RenameTable("DoseReports", "DoseReports_x");
            page.RefreshCommand.Execute(null);
            Assert.True(page.Loading.HasError);

            db.RenameTable("DoseReports_x", "DoseReports");
            page.SelectedSite = page.Sites.Single(s => s.SiteID == other.SiteID);
            Assert.Empty(page.Items);
            Assert.False(page.Loading.HasError);     // the other site read well, so there is nothing left to report

            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.Items);                // and Retry does not bring back the reports of a site no longer chosen
        }
        finally
        {
            SignOut();
        }
    }

    // ------------------------------------------------------------------ Follow-ups

    /// <summary>Opens one follow-up (a failed result) on a new unit at a new site.</summary>
    private static TestIssue OpenIssueAt(TestDatabase db, string siteName, string serial)
    {
        var (_, unit) = db.AddSiteAndUnit(siteName, serial);
        TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), scale: 3.0);
        return TestIssues.Get(unit.id!.Value).First();
    }

    [AvaloniaFact]
    public void FollowUps_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            OpenIssueAt(db, "Alpha Hospital", "SN-A");
            SignInPhysicist();
            var page = new FollowUpsViewModel();
            var rows = page.Items.Count;
            Assert.True(rows > 0);
            Assert.False(page.Loading.HasError);

            db.RenameTable("TestIssues", "TestIssues_x");
            page.RefreshCommand.Execute(null);

            Assert.Equal(rows, page.Items.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("TestIssues_x", "TestIssues");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(rows, page.Items.Count);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public void FollowUps_retry_keeps_the_follow_up_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        try
        {
            var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
            var beta = OpenIssueAt(db, "Beta Clinic", "SN-B");
            SignInPhysicist();
            var page = new FollowUpsViewModel();
            page.Selected = page.Items.First(r => r.Issue.Id == alpha.Id);

            db.RenameTable("TestIssues", "TestIssues_x");
            page.RefreshCommand.Execute(null);
            Assert.True(page.Loading.HasError);
            page.Selected = page.Items.First(r => r.Issue.Id == beta.Id);   // the user moves on while the banner shows

            db.RenameTable("TestIssues_x", "TestIssues");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(beta.Id, page.Selected?.Issue.Id);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public async Task FollowUps_clears_the_artifact_records_when_another_follow_up_fails_to_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
            var beta = OpenIssueAt(db, "Beta Clinic", "SN-B");
            var alphaArtifact = await UnitImagesTests.SaveCt(alpha.UnitId, "Ring check", kind: SeriesKinds.Artifact,
                description: "Alpha ring", issueId: alpha.Id);
            var betaArtifact = await UnitImagesTests.SaveCt(beta.UnitId, "Ring check", kind: SeriesKinds.Artifact,
                description: "Beta ring", issueId: beta.Id);
            SignInPhysicist();
            var page = new FollowUpsViewModel();
            page.Selected = page.Items.First(r => r.Issue.Id == alpha.Id);
            Assert.Equal(new[] { alphaArtifact.Id }, page.LinkedArtifacts.Select(s => s.Id));

            db.RenameTable("ImageSeries", "ImageSeries_x");
            page.Selected = page.Items.First(r => r.Issue.Id == beta.Id);

            Assert.Empty(page.LinkedArtifacts);   // the first follow-up's artifact records must not stay under the second
            Assert.True(page.Loading.HasError);

            db.RenameTable("ImageSeries_x", "ImageSeries");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(new[] { betaArtifact.Id }, page.LinkedArtifacts.Select(s => s.Id));
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            SignOut();
        }
    }

    [AvaloniaFact]
    public async Task FollowUps_drops_a_failed_load_when_its_follow_up_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
            var artifact = await UnitImagesTests.SaveCt(alpha.UnitId, "Ring check", kind: SeriesKinds.Artifact,
                description: "Alpha ring", issueId: alpha.Id);
            SignInPhysicist();
            var page = new FollowUpsViewModel();
            page.Selected = page.Items.First(r => r.Issue.Id == alpha.Id);
            Assert.Equal(new[] { artifact.Id }, page.LinkedArtifacts.Select(s => s.Id));

            db.RenameTable("ImageSeries", "ImageSeries_x");
            page.Loading.RetryCommand.Execute(null);   // nothing failed yet: no effect
            page.Selected = null;
            page.Selected = page.Items.First(r => r.Issue.Id == alpha.Id);
            Assert.True(page.Loading.HasError);

            page.Selected = null;
            Assert.Empty(page.LinkedArtifacts);
            Assert.False(page.Loading.HasError);     // nothing is selected, so there is nothing left to report

            db.RenameTable("ImageSeries_x", "ImageSeries");
            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.LinkedArtifacts);      // and Retry does not bring back the records of a follow-up no longer chosen
        }
        finally
        {
            SignOut();
        }
    }
}
