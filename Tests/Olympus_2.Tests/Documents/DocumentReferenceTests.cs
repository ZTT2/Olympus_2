using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Documents;

/// <summary>Shared block #23: document page references, citations and the Used by list; the Library shelf (RES.01).</summary>
public class DocumentReferenceTests
{
    private static ResourceItem AddDocument(string title)
    {
        var item = new ResourceItem { Modality = ModalityGroup.CT, SubType = ResourceSubTypes.For(ModalityGroup.CT)[0], Title = title, Url = "https://example.org/doc" };
        ReferenceDataManager.AddResource(item);
        return ReferenceDataManager.GetResource(item.Id)!;
    }

    [Fact]
    public void A_token_round_trips_with_and_without_a_page()
    {
        var withPage = new DocumentReference("abc123", 14);
        Assert.Equal("doc:abc123#p14", withPage.Token);
        Assert.Equal(withPage, DocumentReference.Parse(withPage.Token));
        Assert.Equal(new DocumentReference("abc123"), DocumentReference.Parse("doc:abc123"));
        Assert.Null(DocumentReference.Parse("ACR CT Manual p. 14"));
        Assert.Null(DocumentReference.Parse("doc:abc#p0"));
        Assert.Null(DocumentReference.Parse("doc:"));
    }

    [Fact]
    public void Readable_turns_a_token_into_title_and_page_and_keeps_free_text()
    {
        var doc = new ResourceItem { Uid = "u1", Title = "ACR CT Manual 2022" };
        Assert.Equal("ACR CT Manual 2022 · p. 31", DocumentReference.Readable("doc:u1#p31", new[] { doc }));
        Assert.Equal("AAPM TG-233", DocumentReference.Readable(" AAPM TG-233 ", new[] { doc }));
        Assert.Equal(string.Empty, DocumentReference.Readable(null, new[] { doc }));
        Assert.Equal("Missing document", DocumentReference.Readable("doc:gone", new[] { doc }));
    }

    [Fact]
    public void A_saved_document_has_a_Uid_and_a_reference_describes_and_finds_it()
    {
        using var db = TestDatabase.Create();
        var doc = AddDocument("ACR CT Manual");
        Assert.False(string.IsNullOrWhiteSpace(doc.Uid));

        var reference = DocumentReference.For(doc, 14)!;
        Assert.Equal("Reference: ACR CT Manual · p. 14", reference.Citation(reference.Find()));
        Assert.Equal("Missing document", new DocumentReference("nope").Describe(null));
    }

    [Fact]
    public void A_citation_shows_in_Used_by_and_goes_with_the_document()
    {
        using var db = TestDatabase.Create();
        var doc = AddDocument("AAPM Report 233: Performance Evaluation of CT");
        DocumentCitations.Cite(CitationOwnerKinds.QcProcedure, "card-1", "Daily CT QC", DocumentReference.For(doc, 7)!);
        DocumentCitations.Cite(CitationOwnerKinds.QcProcedure, "card-1", "Daily CT QC", DocumentReference.For(doc, 9)!);   // replaces

        var use = Assert.Single(DocumentCitations.UsedBy(doc));
        Assert.Equal(("Daily CT QC", 9), (use.OwnerLabel, use.Page));
        Assert.Equal(new DocumentReference(doc.Uid!, 9), Assert.Single(DocumentCitations.Of(CitationOwnerKinds.QcProcedure, "card-1")));

        ReferenceDataManager.DeleteResource(doc);
        Assert.Empty(DocumentCitations.Of(CitationOwnerKinds.QcProcedure, "card-1"));
    }

    [Fact]
    public void Free_text_references_match_the_title_or_its_short_name_with_the_page()
    {
        var doc = new ResourceItem { Uid = "u1", Title = "AAPM Report 233: Performance Evaluation of CT" };
        Assert.Equal(new DocumentReference("u1", 12), DocumentCitations.Matches(doc, "AAPM Report 233 §4.2, p. 12"));
        Assert.Equal(new DocumentReference("u1"), DocumentCitations.Matches(doc, "see aapm report 233"));
        Assert.Null(DocumentCitations.Matches(doc, "AAPM Report 2330"));
        Assert.Null(DocumentCitations.Matches(doc, "ACR CT Manual"));
        Assert.Equal(new DocumentReference("u1", 3), DocumentCitations.Matches(doc, "doc:u1#p3"));
    }

    [Fact]
    public void Bookmarks_list_by_page()
    {
        using var db = TestDatabase.Create();
        var doc = AddDocument("ACR CT Manual");
        DocumentBookmarks.Add(doc.Id!.Value, 30, "Module 2");
        DocumentBookmarks.Add(doc.Id!.Value, 14, "Module 1");
        Assert.Equal(new[] { "Module 1 · p. 14", "Module 2 · p. 30" }, DocumentBookmarks.Of(doc.Id!.Value).Select(b => b.Display));
    }

    [Fact]
    public void A_shared_document_shows_only_to_staff_and_the_site_s_clients_and_goes_with_the_site()
    {
        using var db = TestDatabase.Create();
        var (alphaSite, alphaUnit) = db.AddSiteAndUnit("Alpha", "SN-A");
        var a = alphaSite.SiteID!.Value;
        var b = db.AddSiteAndUnit("Beta", "SN-B").Site.SiteID!.Value;
        var doc = AddDocument("Radiation safety poster");
        TestUsers.SignInAsAdmin(db);
        DocumentShares.SetSites(doc, [a]);
        Assert.Single(DocumentShares.ForSite(a));
        // Only a shared document reaches client computers (the service filters Resources by this flag).
        Assert.Equal(1L, Olympus_2.Data.Db.Query("SELECT SharedWithClients FROM Resources WHERE ID = $id", r => r.GetInt64(0), ("$id", doc.Id!.Value)).Single());
        Assert.Equal("Alpha", Olympus_2.Data.Db.Query("SELECT NewValue FROM AuditLog WHERE Field = 'SharedWithSite' ORDER BY ID DESC LIMIT 1", r => r.GetString(0)).Single());

        var client = TestUsers.AddAccount("client.docs", AccessLevels.Client);
        ClientAccess.SetSites(client.UserId, [b]);
        GlobalConfig.currentUser = client;
        Assert.Empty(DocumentShares.ForSite(a));   // not the client's site
        Assert.Throws<UnauthorizedAccessException>(() => DocumentShares.SetSites(doc, [b]));

        TestUsers.SignInAsAdmin();
        EquipmentManager.DeleteUnit(alphaUnit.id);
        EquipmentManager.DeleteSite(a);
        Assert.Empty(DocumentShares.SitesOf(doc.Id!.Value));
    }

    [Fact]
    public void Health_counts_each_check()
    {
        var today = new DateTime(2026, 12, 11);
        var models = new[] { new ReferenceModel { Make = "A", Model = "1" }, new ReferenceModel { Make = "B", Model = "2" } };
        var documents = new[]
        {
            new ResourceItem { Title = "Due", ReviewDate = today },
            new ResourceItem { Title = "Later", ReviewDate = today.AddDays(30) },
            new ResourceItem { Title = "Replaced", SupersededById = 4 }
        };
        var counts = LibraryHealth.Count(models, documents, m => m.Make == "A" ? 3 : 0, m => m.Make == "B", today);
        Assert.Equal(1, counts[LibraryHealthCheck.NeedsSpecs]);
        Assert.Equal(1, counts[LibraryHealthCheck.NoUnits]);
        Assert.Equal(0, counts[LibraryHealthCheck.MissingFiles]);
        Assert.Equal(2, counts[LibraryHealthCheck.ReviewDue]);
    }

    [Fact]
    public void Review_date_and_replacement_are_stored()
    {
        using var db = TestDatabase.Create();
        var old = AddDocument("ACR CT Manual 2012");
        var current = AddDocument("ACR CT Manual 2017");
        old.ReviewDate = new DateTime(2027, 1, 31);
        old.SupersededById = current.Id;
        ReferenceDataManager.UpdateResource(old);

        var read = ReferenceDataManager.GetResource(old.Id)!;
        Assert.Equal((new DateTime(2027, 1, 31), current.Id), (read.ReviewDate, read.SupersededById));
        ReferenceDataManager.DeleteResource(current);
        Assert.Null(ReferenceDataManager.GetResource(old.Id)!.SupersededById);
    }

    [Fact]
    public void A_typed_value_gets_a_Typed_source_and_a_changed_value_loses_its_document_source()
    {
        var sources = new ReferenceFieldSources();
        sources.Set("maxKvp", new FieldSource(FieldSourceKind.Document, "150", "u1", 4, "Spec sheet"));
        Assert.Equal("Spec sheet p. 4", sources.CurrentFor("maxKvp", "150")!.Label);

        var before = new Dictionary<string, string?> { ["maxKvp"] = "150" };
        var after = new Dictionary<string, string?> { ["maxKvp"] = "140", ["maxMa"] = "" };
        sources.StampTyped(before, after, "Zack", new DateTime(2026, 12, 11));
        Assert.Equal(FieldSourceKind.Typed, sources["maxKvp"]!.Kind);
        Assert.Equal(sources.ToJson(), ReferenceFieldSources.FromJson(sources.ToJson()).ToJson());
    }

    [Fact]
    public void The_shelf_keeps_pins_and_the_last_five_reads_newest_first()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var userId = GlobalConfig.currentUser!.UserId;
        var docs = Enumerable.Range(1, 7).Select(i => AddDocument($"Document {i}")).ToList();

        foreach (var doc in docs) DocumentShelf.RecordRead(doc);
        DocumentShelf.RecordRead(docs[3]);
        var recent = DocumentShelf.Recent(userId);
        Assert.Equal(DocumentShelf.RecentLimit, recent.Count);
        Assert.Equal(docs[3].Id, recent[0]);

        Assert.True(DocumentShelf.TogglePin(docs[0]));
        Assert.True(DocumentShelf.IsPinned(userId, docs[0].Id));
        Assert.False(DocumentShelf.TogglePin(docs[0]));
        Assert.Empty(DocumentShelf.Pinned(userId));
    }
}
