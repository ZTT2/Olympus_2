using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using Xunit;

namespace Olympus_2.Tests.Integration;

/// <summary>Search inside documents (item 44): the local index, the search and its snippet, visibility, and re-reading on change.</summary>
public class DocumentSearchTests(ITestOutputHelper output)
{
    private static string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-doc-search-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Pdf(string folder, string name, string text)
    {
        TestReportService.Configure();
        var path = Path.Combine(folder, name);
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.Content().Text(text).FontSize(11).FontFamily("Lato");
        })).GeneratePdf(path);
        return path;
    }

    private static User Admin() => UserManager.GetUsers().Single(u => u.Username == "Admin");

    private static User AddClient(params int[] siteIds)
    {
        GlobalConfig.currentUser = null;
        var id = UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var client = UserManager.GetUser(id)!;
        ClientAccess.SetSites(client.UserId, siteIds);
        return client;
    }

    private static void Cleanup(string folder)
    {
        SqliteConnection.ClearAllPools();
        try { File.Delete(DocumentIndex.IndexPath); } catch (IOException) { }
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void A_pdf_site_document_is_found_by_its_text_with_its_site_and_a_snippet()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Mercy Hospital");
        var folder = Folder();
        try
        {
            GlobalConfig.currentUser = Admin();
            var source = Pdf(folder, "Leakage.pdf",
                "Annual survey. The tube housing leakage measured 0.42 mGy per hour at one metre, well below the limit. Signed by the physicist.");
            SiteDocumentManager.Add(new SiteDocument { SiteId = site.SiteID!.Value, Title = "Leakage survey", DocumentType = SiteDocumentTypes.All[2] }, source);

            Assert.Equal(1, DocumentIndex.Refresh());
            output.WriteLine($"FTS5: {DocumentIndex.UsesFullText()}");

            var match = Assert.Single(DocumentIndex.Search("housing LEAK", Admin()));
            Assert.Equal("Leakage survey", match.Document.Title);
            Assert.Equal("Mercy Hospital", match.Document.Owner);
            Assert.Equal(site.SiteID, match.Document.SiteId);
            Assert.Contains("tube housing leakage measured", match.Snippet);
            Assert.Empty(DocumentIndex.Search("housing radon", Admin()));

            var hit = Assert.Single(DocumentIndex.Hits("leakage", Admin()));
            Assert.Equal((SearchHit.Document, SearchHit.DocumentsCaption, "Leakage survey"), (hit.Kind, hit.GroupHeader, hit.Title));
            Assert.True(File.Exists(hit.FilePath));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Cleanup(folder);
        }
    }

    [Fact]
    public void Clients_find_only_their_own_sites_documents_and_no_resources()
    {
        using var db = TestDatabase.Create();
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S");
        var folder = Folder();
        var reader = DocumentIndex.ReadText;
        DocumentIndex.ReadText = File.ReadAllText;   // the files below are plain text with a .pdf name
        try
        {
            GlobalConfig.currentUser = Admin();
            string Text(string name, string text)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, text);
                return path;
            }
            SiteDocumentManager.Add(new SiteDocument { SiteId = north.SiteID!.Value, Title = "North registration" }, Text("n.pdf", "registration certificate"));
            SiteDocumentManager.Add(new SiteDocument { SiteId = south.SiteID!.Value, Title = "South registration" }, Text("s.pdf", "registration certificate"));
            UnitReportManager.AddReport(new UnitReport { UnitID = northUnit.id, Title = "North annual" }, Text("r.pdf", "annual registration review"));
            ReferenceDataManager.AddResource(new ResourceItem { Title = "State rules", SubType = "Policy / Procedure", Modality = "General",
                FilePath = Text("rules.pdf", "registration rules of the state") });
            DocumentIndex.Refresh();

            Assert.Equal(4, DocumentIndex.Search("registration", Admin()).Count);
            var report = DocumentIndex.Search("annual", Admin()).Single();
            Assert.Equal("North Clinic · Siemens Ysio (S/N SN-N)", report.Document.Owner);
            Assert.Equal(northUnit.id, report.Document.UnitId);

            var client = AddClient(north.SiteID!.Value);
            Assert.Equal(new[] { "North annual", "North registration" },
                DocumentIndex.Search("registration", client).Select(m => m.Document.Title).Order().ToArray());
            Assert.Empty(DocumentIndex.Search("registration", null));
            Assert.Empty(DocumentIndex.Search("registration", new User { Username = "t", AccessLevel = AccessLevels.Trainee }));
        }
        finally
        {
            DocumentIndex.ReadText = reader;
            GlobalConfig.currentUser = null;
            Cleanup(folder);
        }
    }

    [Fact]
    public void A_changed_file_is_read_again_and_a_deleted_document_is_forgotten()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var folder = Folder();
        var reader = DocumentIndex.ReadText;
        DocumentIndex.ReadText = File.ReadAllText;
        try
        {
            GlobalConfig.currentUser = Admin();
            var source = Path.Combine(folder, "Plan.pdf");
            File.WriteAllText(source, "first draft of the shielding plan");
            var id = SiteDocumentManager.Add(new SiteDocument { SiteId = site.SiteID!.Value, Title = "Plan" }, source);

            Assert.Equal(1, DocumentIndex.Refresh());
            Assert.Equal(0, DocumentIndex.Refresh());   // nothing changed: nothing is read
            Assert.Single(DocumentIndex.Search("draft", Admin()));

            var stored = SiteDocumentManager.Get(id)!;
            File.WriteAllText(stored.ResolvedFile!, "final shielding plan, approved");
            File.SetLastWriteTimeUtc(stored.ResolvedFile!, DateTime.UtcNow.AddMinutes(1));
            stored.Title = "Plan (final)";
            SiteDocumentManager.Update(stored);

            Assert.Equal(1, DocumentIndex.Refresh());
            Assert.Empty(DocumentIndex.Search("draft", Admin()));
            Assert.Equal("Plan (final)", Assert.Single(DocumentIndex.Search("approved", Admin())).Document.Title);

            SiteDocumentManager.Delete(stored);
            DocumentIndex.Refresh();
            Assert.Empty(DocumentIndex.Search("approved", Admin()));
        }
        finally
        {
            DocumentIndex.ReadText = reader;
            GlobalConfig.currentUser = null;
            Cleanup(folder);
        }
    }

    [Fact]
    public void A_snippet_is_cut_at_whole_words_around_the_first_match()
    {
        var body = string.Join(" ", Enumerable.Range(1, 40).Select(i => $"word{i}")) + " leakage " + string.Join(" ", Enumerable.Range(41, 40).Select(i => $"word{i}"));

        var snippet = DocumentIndex.Snippet(body, new[] { "leak" });

        Assert.StartsWith("…word", snippet);
        Assert.EndsWith("…", snippet);
        Assert.Contains(" leakage ", snippet);
        Assert.InRange(snippet.Length, 60, 2 * DocumentIndex.SnippetContext + 12);
        Assert.Equal("short text", DocumentIndex.Snippet("short text", new[] { "zzz" }));
    }

    [Fact]
    public void Punctuation_alone_finds_nothing_and_does_not_fail()
    {
        using var db = TestDatabase.Create();
        DocumentIndex.Refresh(Array.Empty<IndexedDocument>());
        try
        {
            Assert.Empty(DocumentIndex.Search("- / *", Admin()));
            Assert.Empty(DocumentIndex.Search("\"", Admin()));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(DocumentIndex.IndexPath);
        }
    }
}
