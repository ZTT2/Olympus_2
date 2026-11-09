using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A failed read on the Equipment Manager and the Client Report Viewer keeps what is on screen and shows the load
/// error banner; the lists that hang off a site or a unit never show another parent's rows. The Add Site / Edit Site
/// dialog gives one plain message when a save fails and passes a client's refusal on.
/// </summary>
public class EquipmentManagerLoadFailureTests
{
    private static void SignInAsAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static void SelectSite(EquipmentManagerViewModel page, string name) =>
        page.Source.RowSelection!.SelectedIndex = new IndexPath(page.SiteList.ToList().FindIndex(s => s.Name == name));

    private static int AddContact(int siteId, string name) =>
        SiteContacts.Save(new SiteContact { SiteId = siteId, Name = name, IsPrimary = true });

    // ------------------------------------------------------------------ the sites and units

    [AvaloniaFact]
    public void Equipment_Manager_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            db.AddSiteAndUnit("Beta Clinic", "SN-B");
            var page = new EquipmentManagerViewModel();
            Assert.Equal(2, page.SiteList.Count);
            Assert.Equal(2, page.UnitList.Count);
            Assert.False(page.Loading.HasError);

            db.RenameTable("Units", "Units_x");
            page.LoadSourceCommand.Execute(null);

            Assert.Equal(2, page.SiteList.Count);
            Assert.Equal(2, page.UnitList.Count);
            Assert.Equal(2, page.Source.Rows.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("Units_x", "Units");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(2, page.SiteList.Count);
            Assert.Equal(2, page.UnitList.Count);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the contacts of the selected site

    [AvaloniaFact]
    public void Equipment_Manager_clears_the_contacts_when_another_site_fails_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            var (beta, _) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
            AddContact(alpha.SiteID!.Value, "Ana Ruiz");
            AddContact(beta.SiteID!.Value, "Ben Okoye");
            var page = new EquipmentManagerViewModel();
            SelectSite(page, "Alpha Clinic");
            Assert.Equal("Ana Ruiz", page.PrimaryContact?.Name);

            db.RenameTable("SiteContacts", "SiteContacts_x");
            SelectSite(page, "Beta Clinic");

            Assert.Empty(page.Contacts);
            Assert.Null(page.PrimaryContact);
            Assert.True(page.Loading.HasError);

            db.RenameTable("SiteContacts_x", "SiteContacts");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal("Ben Okoye", page.PrimaryContact?.Name);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Equipment_Manager_drops_a_failed_load_when_its_site_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            AddContact(alpha.SiteID!.Value, "Ana Ruiz");
            var page = new EquipmentManagerViewModel();

            db.RenameTable("SiteContacts", "SiteContacts_x");
            SelectSite(page, "Alpha Clinic");
            Assert.True(page.Loading.HasError);

            page.Source.RowSelection!.Clear();
            Assert.False(page.Loading.HasError);

            db.RenameTable("SiteContacts_x", "SiteContacts");
            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.Contacts);   // the dropped load did not come back for a site nobody has selected
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the designs of the selected unit

    private static (EquipmentManagerViewModel Page, int FirstDesign, int SecondDesign) PageWithTwoUnitsAndADesignEach(TestDatabase db)
    {
        var (site, first) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "Acme", Model = "M2", SerialNumber = "SN-B" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-B");
        int Design(Units u, string name) => ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = u.id, Name = name, Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0]
        });
        var firstDesign = Design(first, "First room");
        var secondDesign = Design(second, "Second room");
        var page = new EquipmentManagerViewModel();
        SelectSite(page, "Alpha Clinic");
        return (page, firstDesign, secondDesign);
    }

    private static void SelectUnit(EquipmentManagerViewModel page, string serial) =>
        page.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(   // every unit here belongs to the one selected site
            page.UnitList.ToList().FindIndex(u => u.SerialNumber == serial));

    [AvaloniaFact]
    public void Equipment_Manager_clears_the_shielding_designs_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (page, _, _) = PageWithTwoUnitsAndADesignEach(db);
            SelectUnit(page, "SN-A");
            Assert.Equal("First room", Assert.Single(page.Designs).Name);

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            SelectUnit(page, "SN-B");

            Assert.Empty(page.Designs);
            Assert.Equal(0, page.DesignCount);
            Assert.True(page.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal("Second room", Assert.Single(page.Designs).Name);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Equipment_Manager_drops_a_failed_load_when_its_unit_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (page, _, _) = PageWithTwoUnitsAndADesignEach(db);

            db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
            SelectUnit(page, "SN-A");
            Assert.True(page.Loading.HasError);

            page.SourceUnit.RowSelection!.Clear();
            Assert.False(page.Loading.HasError);

            db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.Designs);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Equipment_Manager_view_shows_the_load_error_banner_only_after_a_failed_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            var page = new EquipmentManagerViewModel();
            var window = new Window { Width = 2200, Height = 1300, Content = new EquipmentManagerView { DataContext = page } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var banner = window.GetVisualDescendants().OfType<LoadErrorBanner>().Single();
            var callout = banner.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("Callout"));
            Assert.False(callout.IsVisible);
            Assert.Equal(0, banner.DesiredSize.Height);   // and it takes no room from the page

            db.RenameTable("Units", "Units_x");
            page.LoadSourceCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(callout.IsVisible);
            Assert.NotNull(page.Loading.Error);
            Assert.Contains(callout.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == page.Loading.Error);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the Client Report Viewer

    [AvaloniaFact]
    public void Client_Report_Viewer_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            db.AddSiteAndUnit("Beta Clinic", "SN-B");
            var page = new ClientReportViewerViewModel();
            Assert.Equal(2, page.SiteList.Count);
            Assert.False(page.Loading.HasError);

            db.RenameTable("Units", "Units_x");
            page.ReloadCommand.Execute(null);

            Assert.Equal(2, page.SiteList.Count);
            Assert.Equal(2, page.UnitList.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("Units_x", "Units");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(2, page.SiteList.Count);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>A client account assigned the first two of three sites, signed in. The caller signs out.</summary>
    private static (int Alpha, int Beta, int Gamma) SignInAsClientWithTwoOfThreeSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        db.AddSiteAndUnit("Beta Clinic", "SN-B");
        db.AddSiteAndUnit("Gamma Clinic", "SN-G");
        var ids = EquipmentManager.GetSites().ToDictionary(s => s.Name!, s => s.SiteID!.Value);
        GlobalConfig.currentUser = null;   // accounts are created with nobody signed in
        var id = UserManager.AddUser(new User { Username = "client", FirstName = "client", AccessLevel = AccessLevels.Client }, "test-pass");
        var client = UserManager.GetUser(id)!;
        ClientAccess.SetSites(client.UserId, new[] { ids["Alpha Clinic"], ids["Beta Clinic"] });
        GlobalConfig.currentUser = client;
        return (ids["Alpha Clinic"], ids["Beta Clinic"], ids["Gamma Clinic"]);
    }

    [AvaloniaFact]
    public void Client_Report_Viewer_shows_a_client_only_its_own_sites_after_a_failed_first_load_and_a_failed_reload()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (alpha, beta, gamma) = SignInAsClientWithTwoOfThreeSites(db);

            db.RenameTable("Sites", "Sites_x");
            var page = new ClientReportViewerViewModel();
            var scopeRaised = 0;
            page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ClientReportViewerViewModel.ScopeText)) scopeRaised++; };

            Assert.Empty(page.SiteList);          // fails closed: nothing is shown
            Assert.True(page.Loading.HasError);

            db.RenameTable("Sites_x", "Sites");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal(new[] { alpha, beta }.OrderBy(i => i), page.SiteList.Select(s => s.SiteID!.Value).OrderBy(i => i));
            Assert.DoesNotContain(page.SiteList, s => s.SiteID == gamma);
            Assert.True(scopeRaised > 0, "ScopeText must be raised when Retry shows the sites.");
            Assert.Equal("Showing the 2 sites assigned to your account.", page.ScopeText);

            // A failed reload keeps the client's own two sites (and no other).
            db.RenameTable("Sites", "Sites_x");
            page.ReloadCommand.Execute(null);
            Assert.True(page.Loading.HasError);
            Assert.Equal(2, page.SiteList.Count);
            Assert.DoesNotContain(page.SiteList, s => s.SiteID == gamma);
            Assert.Equal(2, page.UnitList.Count);

            db.RenameTable("Sites_x", "Sites");
            page.Loading.RetryCommand.Execute(null);
            Assert.Equal(2, page.SiteList.Count);
            Assert.DoesNotContain(page.SiteList, s => s.SiteID == gamma);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Client_Report_Viewer_clears_the_dose_reports_when_another_site_fails_to_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            var (beta, _) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
            Olympus_2.Models.Dosimetry.DoseReports.Save(new Olympus_2.Models.Dosimetry.DoseReport { SiteId = alpha.SiteID!.Value, PatientMrn = "MRN-A" });
            Olympus_2.Models.Dosimetry.DoseReports.Save(new Olympus_2.Models.Dosimetry.DoseReport { SiteId = beta.SiteID!.Value, PatientMrn = "MRN-B" });
            var page = new ClientReportViewerViewModel();
            SelectSite(page, "Alpha Clinic");
            Assert.Equal("MRN-A", Assert.Single(page.DoseReports).Report.PatientMrn);

            db.RenameTable("DoseReports", "DoseReports_x");
            SelectSite(page, "Beta Clinic");

            Assert.Empty(page.DoseReports);
            Assert.Null(page.SelectedDoseReport);
            Assert.True(page.Loading.HasError);

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal("MRN-B", Assert.Single(page.DoseReports).Report.PatientMrn);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Client_Report_Viewer_drops_a_failed_load_when_its_site_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (alpha, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            Olympus_2.Models.Dosimetry.DoseReports.Save(new Olympus_2.Models.Dosimetry.DoseReport { SiteId = alpha.SiteID!.Value, PatientMrn = "MRN-A" });
            var page = new ClientReportViewerViewModel();

            db.RenameTable("DoseReports", "DoseReports_x");
            SelectSite(page, "Alpha Clinic");
            Assert.True(page.Loading.HasError);

            page.Source.RowSelection!.Clear();
            Assert.False(page.Loading.HasError);

            db.RenameTable("DoseReports_x", "DoseReports");
            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.DoseReports);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Client_Report_Viewer_view_shows_the_load_error_banner_only_after_a_failed_load()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            var page = new ClientReportViewerViewModel();
            var window = new Window { Width = 2200, Height = 1300, Content = new ClientReportViewerView { DataContext = page } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var banner = window.GetVisualDescendants().OfType<LoadErrorBanner>().Single();
            var callout = banner.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("Callout"));
            Assert.False(callout.IsVisible);
            Assert.Equal(0, banner.DesiredSize.Height);

            db.RenameTable("Units", "Units_x");
            page.ReloadCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(callout.IsVisible);
            Assert.Contains(callout.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == page.Loading.Error);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ the Add Site / Edit Site dialog

    private static void FillRequired(SiteEditorViewModel editor, string name)
    {
        editor.FacilityName = "Test Health";
        editor.Name = name;
        editor.Al1 = "1 Main St";
        editor.City = "Anchorage";
        editor.State = "Alaska";
        editor.Zip = "99501";
        editor.Shortcode = "TH";
    }

    [AvaloniaFact]
    public void The_site_editor_adds_a_site_after_checking_the_required_fields()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var editor = new SiteEditorViewModel(new DialogManager(), null);
            Assert.True(editor.IsNew);
            Assert.Equal("Add Site", editor.DialogTitle);
            Assert.Equal("Add Site", editor.SaveText);

            editor.SaveCommand.Execute(null);
            Assert.Equal("Required: Parent Facility, Site Name, Address Line 1, City, State, ZIP, Shortcode", editor.ValidationMessage);
            Assert.Empty(EquipmentManager.GetSites());

            FillRequired(editor, "  New Clinic ");
            editor.SaveCommand.Execute(null);

            Assert.Null(editor.ValidationMessage);
            var saved = Assert.Single(EquipmentManager.GetSites());
            Assert.Equal("New Clinic", saved.Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_site_editor_edits_the_site_it_is_given()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
            var editor = new SiteEditorViewModel(new DialogManager(), site);
            Assert.False(editor.IsNew);
            Assert.Equal("Edit Site", editor.DialogTitle);
            Assert.Equal("Save Changes", editor.SaveText);
            Assert.Equal("Alpha Clinic", editor.Name);

            editor.Name = "Alpha Imaging";
            editor.Owner = "Dr. Rao";
            editor.SaveCommand.Execute(null);

            Assert.Null(editor.ValidationMessage);
            var saved = EquipmentManager.GetSites().Single();
            Assert.Equal("Alpha Imaging", saved.Name);
            Assert.Equal("Dr. Rao", saved.Owner);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_site_editor_gives_one_plain_message_when_the_save_fails()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var editor = new SiteEditorViewModel(new DialogManager(), null);
            FillRequired(editor, "New Clinic");

            db.RenameTable("Sites", "Sites_x");
            editor.SaveCommand.Execute(null);

            Assert.Equal("Could not save the site.", editor.ValidationMessage);   // not the database's own text
            db.RenameTable("Sites_x", "Sites");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_site_editor_passes_a_clients_refusal_on_to_the_user()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = null;
        var id = UserManager.AddUser(new User { Username = "client", FirstName = "client", AccessLevel = AccessLevels.Client }, "test-pass");
        GlobalConfig.currentUser = UserManager.GetUser(id);
        try
        {
            var editor = new SiteEditorViewModel(new DialogManager(), null);
            FillRequired(editor, "New Clinic");
            var expected = Assert.Throws<UnauthorizedAccessException>(() => EquipmentManager.AddSite(new Sites
            {
                Name = "x", FacilityName = "x", AddressLine1 = "x", City = "x", State = "Alaska", ZIP = "x", Shortcode = "x"
            })).Message;

            editor.SaveCommand.Execute(null);

            Assert.Equal(expected, editor.ValidationMessage);
            GlobalConfig.currentUser = null;
            Assert.Empty(EquipmentManager.GetSites());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
