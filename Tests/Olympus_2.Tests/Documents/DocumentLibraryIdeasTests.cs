using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Documents;
using Olympus_2.Models.Records;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Documents;

/// <summary>RES.03 tags and collections, RES.11 page notes, RES.17 field pack, CBT.18 sections kept on this computer.</summary>
public class DocumentLibraryIdeasTests
{
    private static ResourceItem AddDocument(string title, string modality = ModalityGroup.CT)
    {
        var item = new ResourceItem { Modality = modality, SubType = ResourceSubTypes.For(modality)[0], Title = title, Url = "https://example.org/doc" };
        ReferenceDataManager.AddResource(item);
        return ReferenceDataManager.GetResource(item.Id)!;
    }

    [Fact]
    public void A_collection_keeps_its_documents_in_order_and_its_name_unique()
    {
        using var db = TestDatabase.Create();
        var a = AddDocument("ACR CT Manual");
        var b = AddDocument("Phantom guide");
        var c = AddDocument("Site checklist");

        var id = DocumentCollections.Create("Annual ACR packet");
        Assert.Throws<InvalidOperationException>(() => DocumentCollections.Create(" annual acr PACKET "));
        Assert.Throws<InvalidOperationException>(() => DocumentCollections.Create("  "));
        Assert.True(DocumentCollections.Add(id, a.Id!.Value));
        Assert.True(DocumentCollections.Add(id, b.Id!.Value));
        Assert.True(DocumentCollections.Add(id, c.Id!.Value));
        Assert.False(DocumentCollections.Add(id, a.Id!.Value));

        Assert.True(DocumentCollections.Move(id, c.Id!.Value, -2));
        Assert.False(DocumentCollections.Move(id, c.Id!.Value, -1));   // already first
        DocumentCollections.Remove(id, a.Id!.Value);
        var collection = DocumentCollections.Get(id)!;
        Assert.Equal(new[] { c.Id!.Value, b.Id!.Value }, collection.ResourceIds);
        Assert.Equal("Annual ACR packet · 2 documents", collection.Display);
        Assert.Equal(new[] { "Site checklist", "Phantom guide" },
            DocumentCollections.Resolve(collection, ReferenceDataManager.GetResources()).Select(d => d.Title));

        DocumentCollections.Rename(id, "Mammography inspection");
        ReferenceDataManager.DeleteResource(b);   // a deleted document leaves its collections
        Assert.Equal(new[] { c.Id!.Value }, DocumentCollections.Get(id)!.ResourceIds);
        Assert.Equal("Mammography inspection", DocumentCollections.Get(id)!.Name);

        DocumentCollections.Delete(id);
        Assert.Empty(DocumentCollections.All());
        Assert.NotNull(ReferenceDataManager.GetResource(c.Id));   // the documents stay
    }

    [Fact]
    public void Document_tags_are_kept_audited_and_listed_for_the_chips()
    {
        using var db = TestDatabase.Create();
        var a = AddDocument("ACR CT Manual");
        var b = AddDocument("Phantom guide");
        Assert.True(DocumentTags.Set(a.Id!.Value, RecordTags.ParseInput("ACR, ct, ACR")));
        Assert.False(DocumentTags.Set(a.Id!.Value, new[] { "ACR", "ct" }));
        DocumentTags.Set(b.Id!.Value, new[] { "Phantoms" });

        var all = DocumentTags.All();
        Assert.Equal(new[] { "ACR", "ct" }, all[a.Id!.Value]);
        Assert.Equal(new[] { "ACR", "ct", "Phantoms" }, DocumentTags.Names(all));
    }

    [Fact]
    public void A_note_keeps_its_page_and_passage_in_the_comment_text()
    {
        var text = DocumentNotes.Format(12, "  slice   thickness\n tolerance ", "Check this first");
        Assert.Equal("[p12]\n> slice thickness tolerance\nCheck this first", text);
        var note = DocumentNotes.Parse(new RecordComment(1, "Resource", 5, CommentKind.Comment, 1, "Dana", DateTime.Now, text));
        Assert.Equal(12, note.Page);
        Assert.Equal("slice thickness tolerance", note.Quote);
        Assert.Equal("Check this first", note.Text);

        var whole = DocumentNotes.Parse(new RecordComment(2, "Resource", 5, CommentKind.Private, 1, "Dana", DateTime.Now, "Plain note"));
        Assert.Null(whole.Page);
        Assert.False(whole.HasQuote);
        Assert.Equal("Whole document", whole.PageText);
        Assert.EndsWith("· Private", whole.Byline);
    }

    [Fact]
    public void A_private_note_is_seen_only_by_its_author_and_a_shared_one_by_everyone()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var dana = TestUsers.AddAccount("dana", AccessLevels.Physicist);
        var doc = AddDocument("ACR CT Manual");

        DocumentNotes.Add(doc.Id!.Value, 4, null, "My own reminder", shared: false, dana);
        DocumentNotes.Add(doc.Id!.Value, 2, "CTDI tolerance", "Applies to every scanner", shared: true, dana);

        Assert.Equal(new int?[] { 2, 4 }, DocumentNotes.Of(doc.Id!.Value, dana.UserId).Select(n => n.Page));
        var seenByAdmin = Assert.Single(DocumentNotes.Of(doc.Id!.Value, admin.UserId));
        Assert.Equal("CTDI tolerance", seenByAdmin.Quote);

        var client = TestUsers.AddAccount("client", AccessLevels.Client);
        Assert.Throws<UnauthorizedAccessException>(() => DocumentNotes.Add(doc.Id!.Value, 1, null, "x", true, client));
        Assert.Throws<InvalidOperationException>(() => DocumentNotes.Add(doc.Id!.Value, 1, " ", " ", true, dana));
    }

    [Fact]
    public void A_field_pack_takes_the_units_models_and_the_documents_that_name_them()
    {
        var model = new ReferenceModel { Id = 7, Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" };
        var other = new ReferenceModel { Id = 8, Modality = ModalityGroup.CT, Make = "Siemens", Model = "go.Up" };
        var manual = new ResourceItem { Id = 1, Modality = ModalityGroup.CT, Title = "Revolution user manual", FilePath = "Resources/CT/rev.pdf" };
        var cited = new ResourceItem { Id = 2, Modality = ModalityGroup.General, Title = "Spec sheet", Uid = "u2", Url = "https://example.org/spec" };
        var unrelated = new ResourceItem { Id = 3, Modality = ModalityGroup.MRI, Title = "Revolution in MRI" };
        model.Values["specSource"] = "doc:u2#p3";
        var units = new[]
        {
            new Units { id = 1, Make = "GE", Model = "Revolution", Room = "CT 1", ReferenceModelID = 7 },
            new Units { id = 2, Make = "GE", Model = "Revolution", Room = "CT 2", ReferenceModelID = 7 },
            new Units { id = 3, Make = "Old", Model = "Box", Room = "X 1" }
        };

        var plan = FieldPack.Plan(units, new[] { model, other }, new[] { manual, cited, unrelated });
        var packModel = Assert.Single(plan.Models);
        Assert.Equal(2, packModel.Units.Count);
        Assert.Equal(new[] { "Revolution user manual", "Spec sheet" }, packModel.Documents.Select(d => d.Title));
        Assert.Equal(new[] { "X 1 · Old Box" }, plan.UnlinkedUnits);
        Assert.Equal(new[] { manual }, plan.Files);
        Assert.Equal("1 reference model · 2 documents", plan.Summary);
    }

    [Fact]
    public void Copy_to_folder_writes_an_index_a_model_page_and_the_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "olympus-fieldpack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "rev manual.pdf");
            File.WriteAllText(source, "pdf");
            var model = new ReferenceModel { Id = 7, Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution", Notes = "Use <care>" };
            var manual = new ResourceItem { Id = 1, Modality = ModalityGroup.CT, Title = "Revolution manual", FilePath = "x.pdf" };
            var missing = new ResourceItem { Id = 2, Modality = ModalityGroup.CT, Title = "Revolution service", FilePath = "y.pdf" };
            var plan = FieldPack.Plan(new[] { new Units { id = 1, Make = "GE", Model = "Revolution", ReferenceModelID = 7 } },
                new[] { model }, new[] { manual, missing });

            var export = FieldPack.Export(plan, root, "North: Clinic", new DateTime(2026, 12, 12), d => d.Id == 1 ? source : null);

            Assert.Equal("North_ Clinic field pack 2026-12-12", Path.GetFileName(export.Folder));
            Assert.Equal(1, export.Documents);
            Assert.Contains("Not on this computer: Revolution service", Assert.Single(export.Problems));
            Assert.True(File.Exists(Path.Combine(export.Folder, "Documents", "rev manual.pdf")));
            var page = File.ReadAllText(Path.Combine(export.Folder, "GE Revolution.html"));
            Assert.Contains("Use &lt;care&gt;", page);
            Assert.Contains("href=\"Documents/rev manual.pdf\"", page);
            Assert.Contains("GE Revolution.html", File.ReadAllText(Path.Combine(export.Folder, "index.html")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_kept_section_counts_the_files_at_any_depth()
    {
        Assert.Equal(new HashSet<int> { 3, 12 }, CbtKeep.Parse("12, 3,x,,-1"));
        Assert.Equal("3,12", CbtKeep.Format(new[] { 12, 3 }));

        var all = new List<CbtNode>
        {
            new(1, CbtLibraries.Physics, null, CbtKinds.Section, "CT"),
            new(2, CbtLibraries.Physics, 1, CbtKinds.Section, "Dose"),
            new(3, CbtLibraries.Physics, 2, CbtKinds.Video, "Talk", FilePath: "Cbt/nowhere-" + Guid.NewGuid().ToString("N") + ".mp4"),
            new(4, CbtLibraries.Physics, 1, CbtKinds.Text, "Notes"),
            new(5, CbtLibraries.Physics, 4, CbtKinds.Attachment, "Slides", FilePath: "Cbt/missing-too.pdf"),
            new(6, CbtLibraries.Physics, null, CbtKinds.Section, "MR")
        };
        Assert.Equal(new[] { 3, 5 }, CbtKeep.FilesUnder(all, 1).Select(n => n.Id).OrderBy(i => i));
        var state = CbtKeep.StateOf(all, 1);
        Assert.Equal(2, state.Files);
        Assert.False(state.IsReady);
        Assert.True(CbtKeep.StateOf(all, 6).IsReady);   // nothing to download
        Assert.Equal(2, CbtKeep.KeptFiles(all, new HashSet<int> { 1, 2, 99 }).Count);
    }
}
