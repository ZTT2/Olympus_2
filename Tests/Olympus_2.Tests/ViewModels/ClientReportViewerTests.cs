using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

public class ClientReportViewerTests
{
    /// <summary>Three sites with one unit each (and a second unit at North), returning the site IDs.</summary>
    private static (int North, int South, int East) SeedSites()
    {
        var equipment = new EquipmentManager();
        foreach (var name in new[] { "North Clinic", "South Hospital", "East Imaging" })
            equipment.AddSite(NewSite(name));
        var sites = equipment.GetSites().ToDictionary(s => s.Name!, s => s.SiteID!.Value);
        var serial = 0;
        foreach (var (site, modality) in new[]
                 {
                     ("North Clinic", Modalities.XRayRoom), ("North Clinic", Modalities.CT),
                     ("South Hospital", Modalities.MammoRoom), ("East Imaging", Modalities.MRI)
                 })
            equipment.AddUnit(new Units
            {
                SiteID = sites[site], Modality = modality, Make = "Acme", Model = $"M{++serial}", SerialNumber = $"SN-{serial}"
            });
        return (sites["North Clinic"], sites["South Hospital"], sites["East Imaging"]);
    }

    /// <summary>A site with every required field filled in.</summary>
    private static Sites NewSite(string name) => new()
    {
        Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska",
        ZIP = "99501", Shortcode = name[..2].ToUpperInvariant()
    };

    private static ReferenceModel XRayModel(string make, string model) =>
        new() { Modality = ModalityGroup.XRay, Make = make, Model = model, UnitType = Modalities.XRayRoom };

    // Test set-up: accounts are created with nobody signed in (only administrators may add accounts).
    private static User AddAccount(string username, int level)
    {
        var signedIn = GlobalConfig.currentUser;
        GlobalConfig.currentUser = null;
        try
        {
            var users = new UserManager();
            var id = users.AddUser(new User { Username = username, FirstName = username, AccessLevel = level }, "test-pass");
            return users.GetUser(id)!;
        }
        finally
        {
            GlobalConfig.currentUser = signedIn;
        }
    }

    private static string TempFile(string extension, string text = "%PDF-1.4 sample")
    {
        var path = Path.Combine(TestEnvironment.Root, $"report {Guid.NewGuid():N}{extension}");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Clients_see_only_their_assigned_sites()
    {
        using var db = TestDatabase.Create();
        var (north, south, east) = SeedSites();
        var client = AddAccount("client", AccessLevels.Client);
        var physicist = AddAccount("phys", AccessLevels.Physicist);
        var access = new ClientAccess();

        Assert.Empty(ClientAccess.VisibleSiteIds(client)!);           // nothing assigned yet
        access.SetSites(client.UserId, new[] { north, south, north });
        Assert.Equal(new[] { north, south }.OrderBy(i => i), access.GetSiteIds(client.UserId).OrderBy(i => i));
        Assert.Equal(new HashSet<int> { north, south }, ClientAccess.VisibleSiteIds(client));
        Assert.Null(ClientAccess.VisibleSiteIds(physicist));            // everyone else sees every site
        Assert.Empty(ClientAccess.VisibleSiteIds(null)!);
        Assert.Equal(2, access.CountSitesByUser()[client.UserId!.Value]);

        access.SetSites(client.UserId, new[] { east });                 // replaces the list
        Assert.Equal(new HashSet<int> { east }, access.GetSiteIds(client.UserId));

        var equipment = new EquipmentManager();
        foreach (var u in equipment.GetUnits().Where(u => u.SiteID == east)) equipment.DeleteUnit(u.id);
        equipment.DeleteSite(east);                         // a deleted site is forgotten
        Assert.Empty(access.GetSiteIds(client.UserId));

        access.SetSites(client.UserId, new[] { north });
        new UserManager().DeleteUser(client.UserId, signedInUserId: null);
        Assert.Empty(access.GetSiteIds(client.UserId));                  // and so is a deleted account
    }

    [Fact]
    public void Client_accounts_cannot_change_anything()
    {
        using var db = TestDatabase.Create();
        var (north, south, _) = SeedSites();
        var client = AddAccount("client", AccessLevels.Client);
        var equipment = new EquipmentManager();
        var unit = equipment.GetUnits().First(u => u.SiteID == north);
        var site = equipment.GetSites().First(s => s.SiteID == north);
        var report = TempFile(".pdf");

        GlobalConfig.currentUser = client;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => equipment.AddSite(new Sites { Name = "New" }));
            Assert.Throws<UnauthorizedAccessException>(() => equipment.EditSite(site));
            Assert.Throws<UnauthorizedAccessException>(() => equipment.DeleteSite(south));
            Assert.Throws<UnauthorizedAccessException>(() => equipment.AddUnit(new Units { SiteID = north, SerialNumber = "X" }));
            Assert.Throws<UnauthorizedAccessException>(() => equipment.EditUnit(unit));
            Assert.Throws<UnauthorizedAccessException>(() => equipment.DeleteUnit(unit.id));
            Assert.Throws<UnauthorizedAccessException>(() =>
                new ShieldingManager().AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "D" }));
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingVerificationManager.Save(
                new ShieldingVerification { DesignId = 1, UnitId = unit.id ?? 0 }));
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingVerificationManager.Sign(1, "Client", null, DateTime.Today));
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingVerificationManager.Delete(1));
            Assert.Throws<UnauthorizedAccessException>(() =>
                new UnitReportManager().AddReport(new UnitReport { UnitID = unit.id, Title = "R" }, report));
            Assert.Throws<UnauthorizedAccessException>(() => new ClientAccess().SetSites(client.UserId, new[] { south }));
            Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.Save("Practice", Array.Empty<string>()));
            Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.SetLogo("logo.png"));
            Assert.Throws<UnauthorizedAccessException>(PracticeBrandManager.RemoveLogo);

            var reference = new ReferenceDataManager();                   // reference models and resources
            Assert.Throws<UnauthorizedAccessException>(() => reference.AddReferenceModel(XRayModel("Client", "Model")));
            Assert.Throws<UnauthorizedAccessException>(() => reference.UpdateReferenceModel(new ReferenceModel { Id = 1 }));
            Assert.Throws<UnauthorizedAccessException>(() => reference.DeleteReferenceModel(1));
            Assert.Throws<UnauthorizedAccessException>(() => reference.AddResource(new ResourceItem { Title = "R" }));
            Assert.Throws<UnauthorizedAccessException>(() => reference.UpdateResource(new ResourceItem { Id = 1, Title = "R" }));
            Assert.Throws<UnauthorizedAccessException>(() => reference.DeleteResource(new ResourceItem { Id = 1 }));
            Assert.Throws<UnauthorizedAccessException>(() => ReferenceDataManager.CopyIntoLibrary(report, ModalityGroup.XRay));
            Assert.False(ClientAccess.CanEdit(client));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(3, equipment.GetSites().Count);                     // nothing changed
        Assert.Equal(4, equipment.GetUnits().Count);

        GlobalConfig.currentUser = AddAccount("phys", AccessLevels.Physicist);
        try
        {
            Assert.True(ClientAccess.CanEdit(GlobalConfig.currentUser));
            equipment.AddSite(NewSite("Physicist site"));                // physicists still can
            Assert.Equal(4, equipment.GetSites().Count);
            new ReferenceDataManager().AddReferenceModel(XRayModel("Physicist", "Model"));
            Assert.Single(new ReferenceDataManager().GetReferenceModels(), m => m.Make == "Physicist");
            Assert.DoesNotContain(new ReferenceDataManager().GetReferenceModels(), m => m.Make == "Client");
            Assert.Throws<UnauthorizedAccessException>(() => new ClientAccess().SetSites(client.UserId, new[] { south })); // admins only
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Empty_states_follow_the_site_and_unit_lists()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();

        var equipment = new EquipmentManager();
        var page = new EquipmentManagerViewModel();
        Assert.True(page.HasNoSites);
        Assert.False(page.HasSites);

        var changes = new List<string?>();
        page.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        equipment.AddSite(NewSite("Lonely Clinic"));
        page.SiteList.Add(equipment.GetSites().Single());
        Assert.Contains(nameof(EquipmentManagerViewModel.HasNoSites), changes);
        Assert.True(page.HasSites);
        Assert.False(page.HasNoSites);

        // A selected site with no units shows the "no units" empty state.
        page.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.True(page.SiteHasNoUnits);

        page.SiteList.Clear();
        Assert.True(page.HasNoSites);
    }

    [AvaloniaFact]
    public void The_viewer_is_read_only_and_limited_to_the_clients_sites()
    {
        using var db = TestDatabase.Create();
        var (north, south, east) = SeedSites();
        var client = AddAccount("client", AccessLevels.Client);
        new ClientAccess().SetSites(client.UserId, new[] { north, south });
        GlobalConfig.currentUser = client;

        var vm = new ClientReportViewerViewModel();
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CanEdit);
        Assert.True(vm.IsClient);
        Assert.Equal(new[] { north, south }.OrderBy(i => i), vm.SiteList.Select(s => s.SiteID!.Value).OrderBy(i => i));
        Assert.DoesNotContain(vm.UnitList, u => u.SiteID == east);
        Assert.Equal(3, vm.UnitList.Count);
        Assert.Equal("Showing the 2 sites assigned to your account.", vm.ScopeText);

        // Selecting a site shows its units and counts, as on the Equipment Manager page.
        var northIndex = vm.SiteList.ToList().FindIndex(s => s.SiteID == north);
        vm.Source.RowSelection!.SelectedIndex = new IndexPath(northIndex);
        Assert.True(vm.FacilitySelected);
        Assert.False(vm.SiteHasNoUnits);
        Assert.Equal("North Clinic", vm.SiteName);
        Assert.Equal(2, vm.TotalUnitCount);
        Assert.Equal(1, vm.CTCount);

        // The editing commands do nothing here (and the data classes would refuse anyway).
        vm.AddNewSiteCommand.Execute(null);
        vm.EditSelectedSiteCommand.Execute(null);
        vm.DeleteSelectedSiteCommand.Execute(null);
        vm.AddNewUnitCommand.Execute(null);
        vm.AddReportCommand.Execute(null);
        GlobalConfig.currentUser = null;
        Assert.Equal(3, new EquipmentManager().GetSites().Count);

        // A client with no sites sees an explanation; a physicist sees every site.
        var nobody = AddAccount("nobody", AccessLevels.Client);
        GlobalConfig.currentUser = nobody;
        var empty = new ClientReportViewerViewModel();
        Assert.True(empty.HasNoSites);
        Assert.Empty(empty.UnitList);
        Assert.Contains("No sites have been assigned", empty.ScopeText);

        GlobalConfig.currentUser = AddAccount("phys", AccessLevels.Physicist);
        var all = new ClientReportViewerViewModel();
        Assert.True(all.IsReadOnly);
        Assert.False(all.IsClient);
        Assert.Equal(3, all.SiteList.Count);
        Assert.Contains("every site", all.ScopeText);

        // Assignments made after the page opened show up on reload.
        GlobalConfig.currentUser = null;
        new ClientAccess().SetSites(nobody.UserId, new[] { east });
        GlobalConfig.currentUser = nobody;
        empty.ReloadCommand.Execute(null);
        Assert.True(empty.HasSites);
        Assert.Equal("Showing the site assigned to your account.", empty.ScopeText);
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void Reports_and_shielding_designs_are_listed_for_the_selected_unit()
    {
        using var db = TestDatabase.Create();
        var (north, _, _) = SeedSites();
        var unit = new EquipmentManager().GetUnits().First(u => u.SiteID == north && u.Modality == Modalities.CT);
        new ShieldingManager().AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "CT room", Revision = 2, Status = "Approved", DesignType = "New Installation" });

        // A physicist attaches a report on the Equipment Manager page.
        var file = TempFile(".pdf");
        var editor = new UnitReportEditorViewModel(new DialogManager(), unit);
        try { editor.SaveCommand.Execute(null); } catch (Exception) { /* dialog not shown */ }
        Assert.Equal("Choose the report file.", editor.ValidationMessage);
        editor.UseFile(file);
        Assert.StartsWith("report ", editor.Title);
        editor.Title = "2026 annual survey";
        editor.ReportDate = "06/31/2026";
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Contains("year-month-day", editor.ValidationMessage);
        editor.ReportDate = "2026-03-14";
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }

        var saved = Assert.Single(new UnitReportManager().GetReports(unit.id));
        Assert.Equal("2026 annual survey", saved.Title);
        Assert.Equal(new DateTime(2026, 3, 14), saved.ReportDate);
        Assert.StartsWith($"Reports/{unit.id}/", saved.FilePath);
        Assert.NotNull(saved.ResolvedFile);
        Assert.Equal("PDF", saved.FileType);
        Assert.True(File.Exists(file));                                  // the original stays where it was
        Assert.Equal(1, new UnitReportManager().CountReportsByUnit()[unit.id!.Value]);

        // The client assigned to the site sees both, read-only.
        var client = AddAccount("client", AccessLevels.Client);
        new ClientAccess().SetSites(client.UserId, new[] { north });
        GlobalConfig.currentUser = client;
        var vm = new ClientReportViewerViewModel();
        vm.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        var units = Enumerable.Range(0, vm.SourceUnit.Rows.Count).Select(i => (Units)vm.SourceUnit.Rows[i].Model!).ToList();
        vm.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(units.FindIndex(u => u.id == unit.id));
        Assert.Equal(1, vm.ReportCount);
        Assert.Equal(1, vm.DesignCount);
        Assert.False(vm.ShowNoReports);
        vm.ReportSource.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.True(vm.HasSelectedReport);
        Assert.False(vm.CanDeleteReport);                                // view only
        vm.DeleteReportCommand.Execute(null);
        vm.DesignSource.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.Contains("Approved", vm.SelectedDesignSummary);
        Assert.Throws<UnauthorizedAccessException>(() => new UnitReportManager().DeleteReport(saved));
        GlobalConfig.currentUser = null;
        Assert.Single(new UnitReportManager().GetReports(unit.id));

        // The other unit at the site has none.
        vm.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(units.FindIndex(u => u.id != unit.id));
        Assert.True(vm.ShowNoReports);
        Assert.True(vm.ShowNoDesigns);

        // Deleting a report removes its copy; deleting a unit removes its reports.
        var resolved = saved.ResolvedFile!;
        new UnitReportManager().DeleteReport(saved);
        Assert.False(File.Exists(resolved));
        var second = new UnitReport { UnitID = unit.id, Title = "Acceptance", ReportType = "Acceptance test" };
        new UnitReportManager().AddReport(second, TempFile(".docx"));
        new EquipmentManager().DeleteUnit(unit.id);
        Assert.Empty(new UnitReportManager().GetReports(unit.id));
        Assert.False(File.Exists(GlobalConfig.ResolveAssetPath(second.FilePath) ?? "missing"));
    }

    [AvaloniaFact]
    public void Administrators_assign_sites_in_the_account_editor()
    {
        using var db = TestDatabase.Create();
        var (north, south, east) = SeedSites();

        var editor = new UserEditorViewModel(new DialogManager(), null)
        {
            Username = "clinic.manager", FirstName = "Casey", Password = "secret-1", ConfirmPassword = "secret-1"
        };
        Assert.False(editor.IsClient);                                    // new accounts default to physicist
        Assert.Equal(3, editor.SiteChoices.Count);
        editor.AccessLevelName = "Client";
        Assert.True(editor.IsClient);
        editor.SiteChoices.Single(c => c.SiteId == south).IsSelected = true;
        editor.SiteChoices.Single(c => c.SiteId == east).IsSelected = true;
        try { editor.SaveCommand.Execute(null); } catch (Exception) { /* dialog not shown */ }
        Assert.Null(editor.ValidationMessage);
        var saved = editor.Result!;
        Assert.Equal(new HashSet<int> { south, east }, new ClientAccess().GetSiteIds(saved.UserId));

        // Editing starts from the saved ticks.
        var edit = new UserEditorViewModel(new DialogManager(), saved);
        Assert.True(edit.IsClient);
        Assert.Equal(new[] { south, east }.OrderBy(i => i), edit.SiteChoices.Where(c => c.IsSelected).Select(c => c.SiteId).OrderBy(i => i));
        edit.SelectAllSitesCommand.Execute(null);
        Assert.All(edit.SiteChoices, c => Assert.True(c.IsSelected));
        edit.SelectNoSitesCommand.Execute(null);
        Assert.All(edit.SiteChoices, c => Assert.False(c.IsSelected));
        edit.SiteChoices.Single(c => c.SiteId == north).IsSelected = true;
        try { edit.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Equal(new HashSet<int> { north }, new ClientAccess().GetSiteIds(saved.UserId));

        // Making the account a physicist clears its site list (physicists see every site).
        var promote = new UserEditorViewModel(new DialogManager(), new UserManager().GetUser(saved.UserId)) { AccessLevelName = "Physicist" };
        try { promote.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Empty(new ClientAccess().GetSiteIds(saved.UserId));
    }

    [AvaloniaFact]
    public void The_viewer_and_the_equipment_manager_render()
    {
        using var db = TestDatabase.Create();
        var (north, _, _) = SeedSites();
        var client = AddAccount("client", AccessLevels.Client);
        new ClientAccess().SetSites(client.UserId, new[] { north });
        GlobalConfig.currentUser = client;
        try
        {
            var viewer = new ClientReportViewerViewModel();
            var window = new Window { Width = 2200, Height = 1300, Content = new ClientReportViewerView { DataContext = viewer } };
            window.Show();
            viewer.Source.RowSelection!.SelectedIndex = new IndexPath(0);
            viewer.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(0);
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
            // No add, edit or delete buttons anywhere on the page.
            var tips = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
                .Select(b => Avalonia.Controls.ToolTip.GetTip(b) as string ?? string.Empty).ToList();
            Assert.DoesNotContain(tips, t => t.StartsWith("Add", StringComparison.Ordinal) ||
                                             t.StartsWith("Edit", StringComparison.Ordinal) ||
                                             t.StartsWith("Delete", StringComparison.Ordinal));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        var manager = new EquipmentManagerViewModel();
        var managerWindow = new Window { Width = 2200, Height = 1300, Content = new EquipmentManagerView { DataContext = manager } };
        managerWindow.Show();
        manager.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        manager.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(0);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(managerWindow.CaptureRenderedFrame());
        Assert.False(manager.IsReadOnly);
        managerWindow.Close();

        var editor = new UserEditorViewModel(new DialogManager(), null) { AccessLevelName = "Client" };
        var editorWindow = new Window { Width = 1200, Height = 1000, Content = new UserEditorView { DataContext = editor } };
        editorWindow.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(editorWindow.CaptureRenderedFrame());
        editorWindow.Close();
    }
}
