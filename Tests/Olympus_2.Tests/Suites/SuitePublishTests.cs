using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>Publishing a suite draft (validation, warnings, change note, number, hash, audit) and importing / exporting suite files.</summary>
public sealed class SuitePublishTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuitePublishTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    // The seed may already have published version 1 of the CT suite, so numbers are computed from the highest existing one.
    private int SuiteId => SuiteManager.GetSuiteByModality("CT")!.Id;

    private int Highest() => SuiteManager.GetVersions(SuiteId).Max(v => v.VersionNumber ?? 0);

    private static SuiteTest T(string id, string max = "5") => new()
    {
        Id = id, Name = id.ToUpperInvariant(), Section = "Alpha", Formula = "{x}",
        Inputs = new() { new SuiteInput { Id = "x", Label = "X" } },
        Limits = new SuiteLimits { Min = "1", Max = max },
        Walkthrough = new Olympus_2.Models.Testing.TestWalkthrough { Steps = { Olympus_2.Models.Testing.WalkthroughStep.From("Do it.") } }
    };

    private static SuiteDefinition Def(string maxOfA = "5") => new() { Tests = { T("a", maxOfA), T("b") } };

    private static OverrideLayer Layer(string make, string? model, params OverrideOp[] ops)
    {
        var l = new OverrideLayer { Make = make, Model = model };
        l.Ops.AddRange(ops);
        return l;
    }

    private SuiteVersion SavedDraft(SuiteDefinition definition, int? copyFrom = null)
    {
        var draft = SuiteManager.CreateDraft(SuiteId, copyFrom);
        SuiteManager.SaveDraft(draft.Id, definition);
        return draft;
    }

    private int PublishedVersion(SuiteDefinition definition)
    {
        var draft = SavedDraft(definition);
        Assert.True(SuiteManager.Publish(draft.Id, "Setup", Array.Empty<string>()).Published);
        return draft.Id;
    }

    private string? AuditValue(int versionId, string action) =>
        Text(_db, $"SELECT NewValue FROM AuditLog WHERE Entity = 'TestSuiteVersion' AND EntityID = '{versionId}' AND Action = '{action}'");

    private long AuditCount(int versionId, string action) =>
        Scalar(_db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'TestSuiteVersion' AND EntityID = '{versionId}' AND Action = '{action}'");

    /// <summary>A base change to test "a" plus a patch layer (W504) and/or a replace layer (W505) over it, based on a published version.</summary>
    private SuiteVersion DraftWithBaseChange(bool patch, bool replace)
    {
        var published = PublishedVersion(Def());
        var def = Def("4");
        def.Tests[0].Name = "Changed";
        if (patch)
            def.Overrides.Add(Layer("Siemens", null,
                new OverrideOp { Op = OverrideOp.Patch, Id = "a", Set = JsonNode.Parse("{\"limits\":{\"max\":\"6\"},\"name\":\"Same\"}")!.AsObject() }));
        if (replace)
            def.Overrides.Add(Layer("Siemens", "Ysio", new OverrideOp { Op = OverrideOp.Replace, Id = "a", Test = T("a", "9") }));
        return SavedDraft(def, published);
    }

    [Fact]
    public void Publishing_numbers_versions_one_above_the_highest_and_records_who_and_why()
    {
        var before = Highest();
        var first = SavedDraft(Def());
        var result = SuiteManager.Publish(first.Id, " First release ", Array.Empty<string>());
        Assert.True(result.Published);
        Assert.Equal(before + 1, result.VersionNumber);
        var stored = SuiteManager.GetVersion(first.Id)!;
        Assert.Equal(SuiteStates.Published, stored.State);
        Assert.Equal(before + 1, stored.VersionNumber);
        Assert.Equal("First release", stored.ChangeNote);
        Assert.Equal("Admin", stored.PublishedBy);
        Assert.NotNull(stored.PublishedDate);

        var second = SavedDraft(Def("6"), first.Id);
        var next = SuiteManager.Publish(second.Id, "Wider limit", Array.Empty<string>());
        Assert.True(next.Published);
        Assert.Equal(before + 2, next.VersionNumber);
        Assert.Null(SuiteManager.GetDraft(SuiteId));
    }

    [Fact]
    public void The_content_hash_is_the_hash_of_the_canonical_stored_text()
    {
        var id = PublishedVersion(Def());
        var stored = SuiteManager.GetVersion(id)!;
        Assert.Equal(SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(stored.Definition)), stored.ContentHash);
        Assert.True(SuiteManager.IsHashValid(id));
    }

    [Fact]
    public void The_hash_does_not_change_when_the_stored_text_differs_only_by_whitespace()
    {
        var id = PublishedVersion(Def());
        var stored = SuiteManager.GetVersion(id)!;
        var spaced = JsonNode.Parse(stored.Definition)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        Assert.NotEqual(stored.Definition, spaced);
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE TestSuiteVersions SET Definition = $d WHERE ID = $id", ("$d", spaced), ("$id", id));
        Assert.Equal(stored.ContentHash, SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(spaced)));
        Assert.True(SuiteManager.IsHashValid(id));
    }

    [Fact]
    public void The_audit_entry_holds_the_change_summary_against_the_previous_version()
    {
        var first = SavedDraft(Def());
        var firstResult = SuiteManager.Publish(first.Id, "One", Array.Empty<string>());
        Assert.Equal(1, AuditCount(first.Id, "Published"));
        Assert.Equal(firstResult.DiffSummary, AuditValue(first.Id, "Published"));

        var second = SavedDraft(Def("6"), first.Id);
        var result = SuiteManager.Publish(second.Id, "Two", Array.Empty<string>());
        Assert.Equal("1 changed (limits 1)", result.DiffSummary);
        Assert.Equal("1 changed (limits 1)", AuditValue(second.Id, "Published"));
    }

    [Fact]
    public void A_step_that_names_a_missing_picture_blocks_publishing_with_S410_until_the_file_exists()
    {
        var name = "publishtest" + Guid.NewGuid().ToString("N") + ".png";
        var stored = "TestSuites/images/" + name;
        var definition = Def();
        definition.Tests[0].Walkthrough.Steps.Add(new Olympus_2.Models.Testing.WalkthroughStep { Text = "Look", Image = stored });
        var draft = SavedDraft(definition);

        var blocked = SuiteManager.Publish(draft.Id, "With picture", Array.Empty<string>());

        Assert.False(blocked.Published);
        Assert.Contains(blocked.Problems, p => p.Code == "S410" && p.Message.Contains(name));

        var folder = Path.Combine(GlobalConfig.assetsRoot, "TestSuites", "images");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        try
        {
            File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
            Assert.True(SuiteManager.Publish(draft.Id, "With picture", Array.Empty<string>()).Published);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void An_error_blocks_publishing_and_nothing_is_written()
    {
        var draft = SavedDraft(new SuiteDefinition { Tests = { T("a"), T("a") } });
        var result = SuiteManager.Publish(draft.Id, "Duplicate ids", Array.Empty<string>());
        Assert.False(result.Published);
        Assert.Null(result.VersionNumber);
        Assert.Null(result.DiffSummary);
        Assert.Contains(result.Problems, p => p.Code == "S403" && p.IsError);
        var stored = SuiteManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Draft, stored.State);
        Assert.Null(stored.VersionNumber);
        Assert.Null(stored.ContentHash);
        Assert.Null(stored.ChangeNote);
        Assert.Equal(0, AuditCount(draft.Id, "Published"));
    }

    [Fact]
    public void An_unacknowledged_W504_blocks_and_acknowledging_it_publishes_and_is_audited()
    {
        var draft = DraftWithBaseChange(patch: true, replace: false);
        var blocked = SuiteManager.Publish(draft.Id, "Change", Array.Empty<string>());
        Assert.False(blocked.Published);
        Assert.NotEmpty(blocked.Problems);
        Assert.All(blocked.Problems, p => Assert.Equal("W504", p.Code));
        Assert.Equal(SuiteStates.Draft, SuiteManager.GetVersion(draft.Id)!.State);
        Assert.Equal(0, AuditCount(draft.Id, "Published"));

        var published = SuiteManager.Publish(draft.Id, "Change", new[] { "w504" });
        Assert.True(published.Published);
        Assert.EndsWith("; acknowledged: W504", published.DiffSummary);
        Assert.Equal(published.DiffSummary, AuditValue(draft.Id, "Published"));
    }

    [Fact]
    public void An_unacknowledged_W505_blocks_and_acknowledging_it_publishes_and_is_audited()
    {
        var draft = DraftWithBaseChange(patch: false, replace: true);
        var blocked = SuiteManager.Publish(draft.Id, "Change", Array.Empty<string>());
        Assert.False(blocked.Published);
        Assert.Equal("W505", Assert.Single(blocked.Problems).Code);
        Assert.Equal(SuiteStates.Draft, SuiteManager.GetVersion(draft.Id)!.State);

        var published = SuiteManager.Publish(draft.Id, "Change", new[] { "W505" });
        Assert.True(published.Published);
        Assert.EndsWith("; acknowledged: W505", published.DiffSummary);
        Assert.Equal(published.DiffSummary, AuditValue(draft.Id, "Published"));
    }

    [Fact]
    public void Every_warning_must_be_acknowledged_and_the_audit_lists_all_of_them()
    {
        var draft = DraftWithBaseChange(patch: true, replace: true);
        Assert.False(SuiteManager.Publish(draft.Id, "Change", new[] { "W504" }).Published);
        Assert.False(SuiteManager.Publish(draft.Id, "Change", new[] { "W505" }).Published);
        var published = SuiteManager.Publish(draft.Id, "Change", new[] { "W504", "W505" });
        Assert.True(published.Published);
        Assert.EndsWith("; acknowledged: W504, W505", published.DiffSummary);
        Assert.EndsWith("; acknowledged: W504, W505", AuditValue(draft.Id, "Published"));
    }

    [Fact]
    public void A_blank_change_note_is_refused()
    {
        var draft = SavedDraft(Def());
        var ex = Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Publish(draft.Id, "   ", Array.Empty<string>()));
        Assert.Contains("A change note is required", ex.Message);
        Assert.Equal(SuiteStates.Draft, SuiteManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void A_published_version_is_immutable_and_cannot_be_published_again()
    {
        var id = PublishedVersion(Def());
        var before = SuiteManager.GetVersion(id)!.Definition;
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.SaveDraft(id, Def("9")));
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Publish(id, "Again", Array.Empty<string>()));
        Assert.Equal(before, SuiteManager.GetVersion(id)!.Definition);
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Publish(987654, "Missing", Array.Empty<string>()));
    }

    [Fact]
    public void Only_an_administrator_can_publish_or_import()
    {
        var draft = SavedDraft(Def());
        var read = SuiteJson.Read(SuiteJson.Export(SuiteManager.GetSuiteByModality("CT")!, SuiteManager.GetVersion(draft.Id)!, "x"));
        GlobalConfig.currentUser = UserManager.GetUser(UserManager.AddUser(
            new User { Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "phys-pass"))!;
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.Publish(draft.Id, "Nope", Array.Empty<string>()));
        Assert.Throws<UnauthorizedAccessException>(() => SuiteManager.ImportDraft(read, null, true));
        Assert.Equal(SuiteStates.Draft, SuiteManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void Importing_a_file_creates_a_draft_with_the_files_definition_and_audits_it()
    {
        var published = PublishedVersion(Def());
        var read = SuiteJson.Read(SuiteManager.ExportVersion(published));
        Assert.True(read.Ok);

        var draft = SuiteManager.ImportDraft(read, null, replaceExistingDraft: false);
        var stored = SuiteManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Draft, stored.State);
        Assert.Equal(SuiteId, stored.SuiteId);
        Assert.Equal("Imported from file", stored.Source);
        Assert.Equal(SuiteJson.CanonicalOfStored(SuiteManager.GetVersion(published)!.Definition), SuiteJson.CanonicalOfStored(stored.Definition));
        Assert.Equal(stored.Id, SuiteManager.GetDraft(SuiteId)!.Id);
        Assert.Equal(1, AuditCount(draft.Id, "Imported"));
    }

    [Fact]
    public void Importing_over_an_existing_draft_is_refused_unless_it_is_replaced()
    {
        var published = PublishedVersion(Def());
        var read = SuiteJson.Read(SuiteManager.ExportVersion(published));
        var existing = SavedDraft(Def("7"));

        var ex = Assert.Throws<SuiteLifecycleException>(() => SuiteManager.ImportDraft(read, "From the vendor", replaceExistingDraft: false));
        Assert.Contains("already has a draft", ex.Message);
        Assert.NotNull(SuiteManager.GetVersion(existing.Id));

        var replaced = SuiteManager.ImportDraft(read, "From the vendor", replaceExistingDraft: true);
        Assert.Null(SuiteManager.GetVersion(existing.Id));
        Assert.Equal(replaced.Id, SuiteManager.GetDraft(SuiteId)!.Id);
        Assert.Equal("From the vendor", SuiteManager.GetVersion(replaced.Id)!.Source);
    }

    [Fact]
    public void Importing_a_legacy_protocol_creates_a_draft()
    {
        var legacy = "{\"unitType\":\"" + Modalities.CT + "\",\"name\":\"Old CT\",\"version\":2,\"tests\":[" +
                     "{\"id\":\"t\",\"name\":\"T\",\"method\":\"value\",\"inputs\":[{\"id\":\"a\",\"label\":\"A\"}]}]}";
        var read = SuiteJson.Read(legacy);
        Assert.True(read.IsLegacyProtocol);
        var draft = SuiteManager.ImportDraft(read, null, replaceExistingDraft: false);
        var stored = SuiteManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Draft, stored.State);
        Assert.Equal("Imported legacy protocol", stored.Source);
        Assert.Equal("{a}", Assert.Single(SuiteDefinition.FromJson(stored.Definition).Tests).Formula);
    }

    [Fact]
    public void A_file_that_could_not_be_read_cannot_be_imported()
    {
        var read = SuiteJson.Read("{\"format\":\"olympus-test-suite\"}");
        Assert.False(read.Ok);
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.ImportDraft(read, null, true));
    }

    [Fact]
    public void Exporting_a_published_version_and_importing_it_back_gives_an_identical_definition()
    {
        var definition = Def();
        definition.Overrides.Add(Layer("Siemens", null, new OverrideOp { Op = OverrideOp.Remove, Id = "b" }));
        var published = PublishedVersion(definition);
        var original = SuiteDefinition.FromJson(SuiteManager.GetVersion(published)!.Definition);

        var read = SuiteJson.Read(SuiteManager.ExportVersion(published));
        Assert.True(read.Ok);
        Assert.True(read.HashMatches);
        var imported = SuiteManager.ImportDraft(read, null, replaceExistingDraft: true);

        var back = SuiteDefinition.FromJson(SuiteManager.GetVersion(imported.Id)!.Definition);
        Assert.True(SuiteDiff.Compare(original, back).IsEmpty);
        Assert.Equal(SuiteJson.Canonical(original), SuiteJson.Canonical(back));
    }
}
