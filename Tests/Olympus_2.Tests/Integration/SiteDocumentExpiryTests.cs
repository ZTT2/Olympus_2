using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>A site document's expiry date: the state and its texts, storage and audit, the Documents list and the workspace link.</summary>
public class SiteDocumentExpiryTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private static string SourceFile(string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-site-doc-expiry-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "certificate");
        return path;
    }

    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    [Theory]
    [InlineData(null, DocumentExpiryState.None, "—")]
    [InlineData(-1, DocumentExpiryState.Expired, "Expired")]
    [InlineData(-400, DocumentExpiryState.Expired, "Expired")]
    [InlineData(0, DocumentExpiryState.ExpiresSoon, "Expires today")]
    [InlineData(1, DocumentExpiryState.ExpiresSoon, "Expires tomorrow")]
    [InlineData(12, DocumentExpiryState.ExpiresSoon, "Expires in 12 days")]
    [InlineData(60, DocumentExpiryState.ExpiresSoon, "Expires in 60 days")]
    [InlineData(61, DocumentExpiryState.Current, "2027-02-07")]
    public void The_state_and_its_text_follow_the_days_left(int? daysLeft, DocumentExpiryState state, string text)
    {
        DateTime? expiry = daysLeft is { } d ? Today.AddDays(d) : null;
        Assert.Equal(state, SiteDocumentExpiry.StateOf(expiry, Today.AddHours(15)));   // the time of day does not count
        Assert.Equal(text, SiteDocumentExpiry.Text(expiry, Today));
        Assert.Equal(state is DocumentExpiryState.Expired or DocumentExpiryState.ExpiresSoon, SiteDocumentExpiry.NeedsAttention(expiry, Today));
    }

    [Fact]
    public void The_expiry_date_is_saved_loaded_audited_and_cleared()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Registration.pdf");
        try
        {
            var id = SiteDocumentManager.Add(new SiteDocument
            {
                SiteId = site.SiteID!.Value, Title = "Registration", ExpiryDate = new DateTime(2027, 6, 30, 14, 0, 0)
            }, source);
            Assert.Equal(new DateTime(2027, 6, 30), SiteDocumentManager.Get(id)!.ExpiryDate);
            Assert.Equal(new DateTime(2027, 6, 30), Assert.Single(SiteDocumentManager.ForSite(site.SiteID!.Value)).ExpiryDate);

            var stored = SiteDocumentManager.Get(id)!;
            stored.ExpiryDate = new DateTime(2028, 6, 30);
            SiteDocumentManager.Update(stored);
            Assert.Equal(new DateTime(2028, 6, 30), SiteDocumentManager.Get(id)!.ExpiryDate);
            Assert.Contains(AuditTrail.For("SiteDocument", id.ToString()),
                e => e.Field == "ExpiryDate" && e.OldValue == "2027-06-30" && e.NewValue == "2028-06-30");

            stored.ExpiryDate = null;
            SiteDocumentManager.Update(stored);
            Assert.Null(SiteDocumentManager.Get(id)!.ExpiryDate);

            // The column is added idempotently: creating the tables again keeps the rows and the column.
            SiteDocumentManager.CreateTables();
            Assert.NotNull(SiteDocumentManager.Get(id));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [Fact]
    public void The_expiring_list_holds_expired_and_soon_documents_of_every_site_soonest_first()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Certificate.pdf");
        var today = DateTime.Today;
        try
        {
            void Add(string title, DateTime? expiry) =>
                SiteDocumentManager.Add(new SiteDocument { SiteId = site.SiteID!.Value, Title = title, ExpiryDate = expiry }, source);
            Add("No expiry", null);
            Add("Far off", today.AddDays(61));
            Add("Soon", today.AddDays(20));
            Add("Expired", today.AddDays(-5));
            Add("Today", today);

            var expiring = SiteDocumentManager.GetExpiring(today);
            Assert.Equal(new[] { "Expired", "Today", "Soon" }, expiring.Select(d => d.Document.Title));
            Assert.All(expiring, d => Assert.Equal(site.Name, d.SiteName));
            Assert.True(expiring[0].IsExpired);
            Assert.Equal("Expires in 20 days", expiring[2].StateText);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }

    [Fact]
    public void The_Expires_cell_is_a_status_chip_only_when_the_document_needs_attention()
    {
        var expired = SiteWorkspaceViewModel.ExpiryCell(new SiteDocument { ExpiryDate = Today.AddDays(-1) }, Today);
        Assert.Equal((StatusBadgeCell.Fail, "Expired"), (expired.BadgeKind, expired.Text));
        var soon = SiteWorkspaceViewModel.ExpiryCell(new SiteDocument { ExpiryDate = Today.AddDays(30) }, Today);
        Assert.Equal((StatusBadgeCell.Warning, "Expires in 30 days"), (soon.BadgeKind, soon.Text));
        var later = SiteWorkspaceViewModel.ExpiryCell(new SiteDocument { ExpiryDate = Today.AddYears(1) }, Today);
        Assert.True(later.IsText);
        Assert.Equal("2027-12-08", later.Text);
        Assert.Equal("—", SiteWorkspaceViewModel.ExpiryCell(new SiteDocument(), Today).Text);
    }

    [AvaloniaFact]
    public void The_editor_saves_Expires_on_and_the_workspace_opens_on_the_document_in_the_Documents_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _) = db.AddSiteAndUnit();
        var source = SourceFile("Accreditation.pdf");
        SignIn();
        try
        {
            var editor = new SiteDocumentEditorViewModel(new DialogManager(), site);
            Assert.Null(editor.ExpiryDate);                                   // optional, empty by default
            editor.UseFile(source);
            editor.ExpiryDate = DateTime.Today.AddDays(-2);
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ValidationMessage);
            var saved = editor.Result!;
            Assert.Equal(DateTime.Today.AddDays(-2), SiteDocumentManager.Get(saved.Id!.Value)!.ExpiryDate);
            Assert.Equal(DateTime.Today.AddDays(-2), new SiteDocumentEditorViewModel(new DialogManager(), site, saved).ExpiryDate);

            // A fresh page and a page already on the site both land on the document's row of the Documents tab.
            var key = SiteWorkspaceViewModel.DocumentKey(saved);
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, null, WorkspaceTabKind.Documents, key);
            Assert.Equal(WorkspaceTabKind.Documents, page.SelectedTab?.Kind);
            Assert.Equal(key, page.SelectedRow?.Key);
            Assert.Contains(page.SelectedRow!.Cells, c => c is { Text: "Expired", BadgeKind: StatusBadgeCell.Fail });
            Assert.Contains(page.Detail!.Facts, f => f.Label == "Expires on" && f.IsAlert);

            page.GoTo(WorkspaceTabKind.Overview);
            page.Show(site.SiteID!.Value, null, WorkspaceTabKind.Documents, key);
            Assert.Equal(WorkspaceTabKind.Documents, page.SelectedTab?.Kind);
            Assert.Equal(key, page.SelectedRow?.Key);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Directory.Delete(Path.GetDirectoryName(source)!, recursive: true);
        }
    }
}
