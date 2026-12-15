using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Site documents (the site documents decision): storage, audit, access, the site delete rule and the workspace tab.</summary>
public class SiteDocumentTests
{
    private static string SourceFile(string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-site-doc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "certificate");
        return path;
    }

    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    [Fact]
    public void A_document_is_copied_audited_edited_and_deleted_with_its_file()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Registration 2026.pdf");
        try
        {
            var document = new SiteDocument
            {
                SiteId = site.SiteID!.Value, Title = " State registration ", DocumentType = SiteDocumentTypes.All[0],
                DocumentDate = new DateTime(2026, 3, 31)
            };
            var id = SiteDocumentManager.Add(document, source);

            var stored = Assert.Single(SiteDocumentManager.ForSite(site.SiteID!.Value));
            Assert.Equal(id, stored.Id);
            Assert.Equal("State registration", stored.Title);
            Assert.Equal("PDF", stored.FileType);
            Assert.StartsWith("SiteDocuments/", stored.FilePath!.Replace('\\', '/'), StringComparison.Ordinal);
            var file = stored.ResolvedFile;
            Assert.NotNull(file);
            Assert.True(File.Exists(file));
            Assert.Contains(AuditTrail.For("SiteDocument", id.ToString()), e => e.Action == AuditTrail.Created);

            stored.Title = "State registration certificate";
            stored.Notes = "Renews every 2 years.";
            SiteDocumentManager.Update(stored);
            Assert.Equal("Renews every 2 years.", SiteDocumentManager.Get(id)!.Notes);
            Assert.Contains(AuditTrail.For("SiteDocument", id.ToString()), e => e.Field == "Title" && e.NewValue == "State registration certificate");

            SiteDocumentManager.Delete(stored);
            Assert.Empty(SiteDocumentManager.ForSite(site.SiteID!.Value));
            Assert.False(File.Exists(file));
            Assert.Contains(AuditTrail.For("SiteDocument", id.ToString()), e => e.Action == AuditTrail.Deleted);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [Fact]
    public void Deleting_a_document_keeps_a_file_another_document_names()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Certificate.pdf");
        try
        {
            var first = new SiteDocument { SiteId = site.SiteID!.Value, Title = "Certificate" };
            SiteDocumentManager.Add(first, source);
            var second = new SiteDocument { SiteId = site.SiteID!.Value, Title = "Certificate (copy)" };
            SiteDocumentManager.Add(second, source);
            Assert.NotEqual(first.FilePath, second.FilePath);   // a second add never takes the first one's name

            // As a pull can leave it: two rows naming one file.
            Db.Execute("UPDATE SiteDocuments SET FilePath = (SELECT FilePath FROM SiteDocuments WHERE ID = " + first.Id + ") WHERE ID = " + second.Id);
            var file = SiteDocumentManager.Get(first.Id!.Value)!.ResolvedFile!;
            SiteDocumentManager.Delete(SiteDocumentManager.Get(second.Id!.Value)!);
            Assert.True(File.Exists(file));
            SiteDocumentManager.Delete(SiteDocumentManager.Get(first.Id!.Value)!);
            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [Fact]
    public void A_blank_title_is_refused_and_a_site_with_documents_is_not_deleted()
    {
        using var db = TestDatabase.Create();
        EquipmentManager.AddSite(new Sites
        {
            Name = "Empty Site", FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "ES"
        });
        var site = EquipmentManager.GetSites().Single(s => s.Name == "Empty Site");
        var source = SourceFile("Letter.docx");
        try
        {
            var blank = new SiteDocument { SiteId = site.SiteID!.Value, Title = " " };
            Assert.Equal("Enter a title for the document.", Assert.Throws<ArgumentException>(() => SiteDocumentManager.Add(blank, source)).Message);

            SiteDocumentManager.Add(new SiteDocument { SiteId = site.SiteID!.Value, Title = "Letter", DocumentType = "Correspondence" }, source);
            var refused = Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteSite(site.SiteID));
            Assert.Contains("1 site document", refused.Message);
            Assert.NotNull(EquipmentManager.GetSite(site.SiteID!.Value));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [Fact]
    public void A_client_account_cannot_add_a_document()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Summary.pdf");
        GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.ThrowsAny<Exception>(() => SiteDocumentManager.Add(new SiteDocument { SiteId = site.SiteID!.Value, Title = "Summary" }, source));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }

        Assert.Empty(SiteDocumentManager.ForSite(site.SiteID!.Value));
    }

    [AvaloniaFact]
    public void The_workspace_adds_a_document_on_its_Documents_tab_and_opens_it_in_the_details_pane()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Accreditation.pdf");
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value);
            page.GoTo(WorkspaceTabKind.Documents);
            Assert.True(page.HasNoRows);
            Assert.Equal("Add Document…", page.ListAction?.Label);

            // The dialog the tab's action opens, driven as the user would.
            var editor = new SiteDocumentEditorViewModel(new DialogManager(), site);
            editor.UseFile(source);
            editor.DocumentType = "Accreditation certificate";
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ValidationMessage);

            page.ReloadAllCommand.Execute(null);
            page.GoTo(WorkspaceTabKind.Documents);
            var row = Assert.Single(page.Rows);
            Assert.Equal("Accreditation", row.Title);
            Assert.Equal(1, page.Tabs.Single(t => t.Kind == WorkspaceTabKind.Documents).Count);
            page.SelectedRow = row;
            Assert.Equal(new[] { "Open Document", "Edit Document…", "Remind Me…", "Delete…" }, page.Detail!.Actions.Select(a => a.Label));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [AvaloniaFact]
    public void A_units_Documents_tab_attaches_reports_with_Add_Report()
    {
        // EQM-04: the Equipment Manager's unit Reports tab moved here.
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id, WorkspaceTabKind.Reports);
            Assert.Equal("Add Report…", page.ListAction?.Label);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
