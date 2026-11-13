using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Test report template files (Stage D spec 7.3): exporting through <see cref="ExportEnvelope"/>, reading strictly with JSON paths,
/// importing as a draft (the template created when the name is new), pictures, and the Templates pane's Import and Export commands.
/// </summary>
public sealed class TemplateExchangeTests : IDisposable
{
    private const string Folder = "ReportTemplates/images/";
    private readonly TestDatabase _db;

    public TemplateExchangeTests()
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

    // ------------------------------------------------------------------ helpers

    private static byte[] Fake(byte seed) => new byte[] { 137, 80, 78, 71, seed, 1, 2, 3 };

    /// <summary>A layout with a text block and, inside a two column block, a picture and a second text.</summary>
    private static ReportLayout LayoutWithPicture(string picture)
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Hello" } });
        layout.Body.Add(new ReportBlock
        {
            Type = "columns", Id = "b2", Props = new JsonObject { ["widths"] = new JsonArray(1, 1) },
            Children = new List<List<ReportBlock>>
            {
                new() { new ReportBlock { Type = "image", Id = "b3", Props = new JsonObject { ["image"] = picture } } },
                new() { new ReportBlock { Type = "text", Id = "b4", Props = new JsonObject { ["text"] = "Side" } } }
            }
        });
        return layout;
    }

    private static ReportLayout PlainLayout(string text = "Hello")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        return layout;
    }

    private static string HashOf(ReportLayout layout) => LayoutJson.ComputeHash(LayoutJson.Canonical(layout));

    private static (ReportTemplate Template, ReportTemplateVersion Version) Parts(ReportLayout layout, string name = "Clinic", string scope = "Any") =>
        (new ReportTemplate { Name = name, Scope = scope, Description = "For clinics" },
            new ReportTemplateVersion
            {
                VersionNumber = 2, State = SuiteStates.Published, Layout = LayoutJson.Write(layout), ChangeNote = "Wider margins",
                ContentHash = HashOf(layout), PublishedDate = new DateTime(2026, 5, 1, 10, 0, 0, DateTimeKind.Utc)
            });

    private static byte[] ExportBytes(ReportLayout layout, Dictionary<string, byte[]>? pictures = null, string name = "Clinic", string scope = "Any") =>
        ExportBytes(layout, pictures, out _, out _, name, scope);

    private static byte[] ExportBytes(ReportLayout layout, Dictionary<string, byte[]>? pictures, out bool isZip,
        out IReadOnlyList<string> missing, string name = "Clinic", string scope = "Any")
    {
        var (template, version) = Parts(layout, name, scope);
        return TemplateExchange.Export(template, version, "Admin", p => pictures?.GetValueOrDefault(p), out isZip, out missing);
    }

    /// <summary>Exports a plain layout, lets the caller change the file's JSON, and reads the result.</summary>
    private static TemplateFileRead ReadEdited(Action<JsonObject> edit)
    {
        var json = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(ExportBytes(PlainLayout())))!;
        edit(json);
        return TemplateExchange.Read(Encoding.UTF8.GetBytes(json.ToJsonString()));
    }

    private static string Describe(TemplateFileRead r) => string.Join("; ", r.Errors.Select(e => e.Path + " " + e.Message));

    private ReportTemplateVersion PublishedTemplate(string name, ReportLayout layout, string scope = "Any")
    {
        var template = ReportTemplateManager.CreateTemplate(name, scope, null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        return ReportTemplateManager.GetVersion(draft.Id)!;
    }

    private long AuditCount(int versionId, string action) =>
        SuiteTestHelpers.Scalar(_db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ReportTemplateVersion' AND EntityID = '{versionId}' AND Action = '{action}'");

    // ------------------------------------------------------------------ export and read

    [Fact]
    public void An_exported_template_reads_back_with_its_name_scope_layout_and_hash()
    {
        var layout = PlainLayout("Round trip");
        var bytes = ExportBytes(layout, null, out var isZip, out var missing, "Clinic CT", "CT");

        var read = TemplateExchange.Read(bytes);

        Assert.False(isZip);
        Assert.Empty(missing);
        Assert.True(read.Ok, Describe(read));
        Assert.Equal("Clinic CT", read.Name);
        Assert.Equal("CT", read.Scope);
        Assert.Equal("For clinics", read.Description);
        Assert.Equal(2, read.VersionNumber);
        Assert.Equal("Wider margins", read.ChangeNote);
        Assert.Equal(1, read.SchemaVersion);
        Assert.Equal(HashOf(layout), read.ContentHash);
        Assert.Equal(HashOf(layout), HashOf(read.Layout!));
        Assert.Empty(read.Images);
        Assert.Equal("Clinic.olympus-template.json", TemplateExchange.SuggestedFileName("Clinic", false));
        Assert.Equal("Clinic.olympus-template.zip", TemplateExchange.SuggestedFileName("Clinic", true));
    }

    [Fact]
    public void Pictures_named_in_columns_travel_with_the_file_and_a_missing_one_is_listed()
    {
        var kept = Folder + "kept.png";
        var layout = LayoutWithPicture(kept);
        layout.Footer.Add(new ReportBlock { Type = "image", Id = "b5", Props = new JsonObject { ["image"] = Folder + "gone.png" } });
        Assert.Equal(new[] { Folder + "gone.png", kept }, TemplateExchange.ImagesOf(layout).OrderBy(p => p, StringComparer.Ordinal).ToArray());

        var bytes = ExportBytes(layout, new Dictionary<string, byte[]> { [kept] = Fake(1), [Folder + "unused.png"] = Fake(9) }, out var isZip, out var missing);
        var read = TemplateExchange.Read(bytes);

        Assert.False(isZip);
        Assert.Equal(new[] { Folder + "gone.png" }, missing);
        Assert.True(read.Ok, Describe(read));
        Assert.Equal(new[] { kept }, read.Images.Keys.ToArray());
        Assert.Equal(Fake(1), read.Images[kept]);
    }

    [Fact]
    public void A_file_over_20_MB_is_a_zip_and_still_reads_back_with_its_picture()
    {
        var picture = Folder + "big.png";
        var big = new byte[17 * 1024 * 1024];
        new Random(7).NextBytes(big);

        var bytes = ExportBytes(LayoutWithPicture(picture), new Dictionary<string, byte[]> { [picture] = big }, out var isZip, out _);
        var read = TemplateExchange.Read(bytes);

        Assert.True(isZip);
        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            Assert.Contains(zip.Entries, e => e.FullName == TemplateExchange.JsonEntryName);
        Assert.True(read.Ok, Describe(read));
        Assert.Equal(big, read.Images[picture]);
    }

    [Fact]
    public void PrepareImages_points_blocks_at_the_stored_names_and_clears_a_picture_the_file_lacks()
    {
        var layout = LayoutWithPicture(Folder + "old.png");
        layout.Footer.Add(new ReportBlock { Type = "image", Id = "b5", Props = new JsonObject { ["image"] = Folder + "gone.png" } });
        var stored = new List<byte[]>();

        var result = TemplateExchange.PrepareImages(layout, new Dictionary<string, byte[]> { [Folder + "old.png"] = Fake(4) },
            bytes => { stored.Add(bytes); return Folder + "new.png"; });

        Assert.True(result.Ok);
        Assert.Single(stored);
        Assert.Equal(Folder + "new.png", layout.Body[1].Children![0][0].Str("image"));
        Assert.False(layout.Footer[0].Props.ContainsKey("image"));
        Assert.Single(result.Warnings);
        Assert.Contains("b5", result.Warnings[0]);
        Assert.Contains("gone.png", result.Warnings[0]);
    }

    [Fact]
    public void A_picture_that_cannot_be_stored_is_an_error()
    {
        var layout = LayoutWithPicture(Folder + "bad.png");

        var result = TemplateExchange.PrepareImages(layout, new Dictionary<string, byte[]> { [Folder + "bad.png"] = Fake(5) }, _ => null);

        Assert.False(result.Ok);
        Assert.Contains("bad.png", result.Errors[0]);
    }

    // ------------------------------------------------------------------ strict reading (Review Focus 5)

    [Fact]
    public void An_unknown_property_is_refused_with_its_path()
    {
        var read = ReadEdited(j => j["colour"] = "red");
        Assert.False(read.Ok);
        Assert.Null(read.Layout);
        Assert.Contains(read.Errors, e => e.Path == "colour");

        read = ReadEdited(j => ((JsonObject)j["template"]!)["owner"] = "x");
        Assert.Contains(read.Errors, e => e.Path == "template.owner");

        read = ReadEdited(j => ((JsonObject)j["version"]!)["extra"] = 1);
        Assert.Contains(read.Errors, e => e.Path == "version.extra");
    }

    [Fact]
    public void An_unknown_block_type_is_refused_with_the_json_path_of_the_block()
    {
        var read = ReadEdited(j => ((JsonObject)((JsonArray)((JsonObject)j["layout"]!)["body"]!)[0]!)["type"] = "hologram");

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path.StartsWith("layout.body[0]", StringComparison.Ordinal) && e.Message.Contains("R601"));
    }

    [Fact]
    public void An_unknown_property_inside_a_block_is_refused_with_its_path()
    {
        var read = ReadEdited(j => ((JsonObject)((JsonObject)((JsonArray)((JsonObject)j["layout"]!)["body"]!)[0]!)["props"]!)["sparkle"] = true);

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path.StartsWith("layout.body[0]", StringComparison.Ordinal) && e.Path.EndsWith("sparkle", StringComparison.Ordinal));
    }

    [Fact]
    public void A_file_from_a_newer_olympus_is_refused()
    {
        var read = ReadEdited(j => j["schemaVersion"] = 2);

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path == "schemaVersion" && e.Message.Contains("newer Olympus"));
    }

    [Fact]
    public void A_layout_edited_after_export_fails_the_content_hash()
    {
        var read = ReadEdited(j => ((JsonObject)((JsonObject)((JsonArray)((JsonObject)j["layout"]!)["body"]!)[0]!)["props"]!)["text"] = "Edited by hand");

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path == "version.contentHash");
    }

    [Fact]
    public void A_wrong_format_scope_or_missing_part_is_refused()
    {
        Assert.Contains(ReadEdited(j => j["format"] = "olympus-test-suite").Errors, e => e.Path == "format");
        Assert.Contains(ReadEdited(j => ((JsonObject)j["template"]!)["scope"] = "Bakery").Errors, e => e.Path == "template.scope");
        Assert.Contains(ReadEdited(j => ((JsonObject)j["template"]!)["name"] = "  ").Errors, e => e.Path == "template.name");
        Assert.Contains(ReadEdited(j => j.Remove("layout")).Errors, e => e.Path == "layout");
        Assert.Contains(ReadEdited(j => j.Remove("template")).Errors, e => e.Path == "template");
    }

    [Fact]
    public void A_file_without_its_content_hash_is_refused_because_a_hand_edit_could_not_be_told()
    {
        var read = ReadEdited(j => ((JsonObject)j["version"]!).Remove("contentHash"));

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path == "version.contentHash");
        Assert.Contains(ReadEdited(j => j.Remove("version")).Errors, e => e.Path == "version");
    }

    [Fact]
    public void An_absurd_schema_number_is_refused_and_does_not_throw()
    {
        var read = TemplateExchange.Read(Encoding.UTF8.GetBytes("{\"format\":\"olympus-report-template\",\"schemaVersion\":1e999}"));

        Assert.False(read.Ok);
    }

    [Fact]
    public void Text_that_is_not_a_template_file_is_refused_without_throwing()
    {
        Assert.Contains(TemplateExchange.Read(Encoding.UTF8.GetBytes("not json at all")).Errors, e => e.Path is "$" or "");
        Assert.False(TemplateExchange.Read(Encoding.UTF8.GetBytes("[1,2]")).Ok);
        Assert.Contains(TemplateExchange.Read(new byte[] { (byte)'P', (byte)'K', 1, 2, 3 }).Errors, e => e.Path == "file");
        Assert.False(TemplateExchange.Read(Array.Empty<byte>()).Ok);
    }

    [Fact]
    public void A_zip_without_the_template_entry_is_refused()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("other.json");

        var read = TemplateExchange.Read(stream.ToArray());

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.Path == "file" && e.Message.Contains(TemplateExchange.JsonEntryName));
    }

    // ------------------------------------------------------------------ the manager

    [Fact]
    public void Import_creates_the_template_when_the_name_is_new_and_a_draft_that_is_audited()
    {
        var read = TemplateExchange.Read(ExportBytes(PlainLayout("Imported"), null, "Brand New", "CT"));

        var draft = ReportTemplateManager.ImportDraft(read, "Imported from Brand-New.olympus-template.json", false);

        var template = ReportTemplateManager.GetTemplate(draft.TemplateId)!;
        Assert.Equal("Brand New", template.Name);
        Assert.Equal("CT", template.Scope);
        Assert.Equal("For clinics", template.Description);
        Assert.Equal(SuiteStates.Draft, draft.State);
        Assert.Null(draft.VersionNumber);
        Assert.Equal("Imported from Brand-New.olympus-template.json", draft.Source);
        Assert.Equal(HashOf(PlainLayout("Imported")), HashOf(LayoutJson.Read(ReportTemplateManager.GetVersion(draft.Id)!.Layout).Layout!));
        Assert.Equal(1, AuditCount(draft.Id, "Imported"));
    }

    [Fact]
    public void Import_into_an_existing_template_keeps_its_published_versions_and_refuses_over_a_draft_unless_replacing()
    {
        var published = PublishedTemplate("Existing", PlainLayout("Published"));
        var first = ReportTemplateManager.ImportDraft(TemplateExchange.Read(ExportBytes(PlainLayout("One"), null, "existing")), null, false);
        Assert.Equal(published.TemplateId, first.TemplateId);
        Assert.Equal("Imported from file", first.Source);

        var second = TemplateExchange.Read(ExportBytes(PlainLayout("Two"), null, "Existing"));
        var refused = Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.ImportDraft(second, null, false));
        Assert.Contains("already has a draft", refused.Message);
        Assert.Contains("One", ReportTemplateManager.GetVersion(first.Id)!.Layout);

        var replaced = ReportTemplateManager.ImportDraft(second, null, true);
        Assert.Null(ReportTemplateManager.GetVersion(first.Id));
        Assert.Contains("Two", ReportTemplateManager.GetVersion(replaced.Id)!.Layout);
        Assert.Single(ReportTemplateManager.GetVersions(published.TemplateId), v => v.State == SuiteStates.Published);
    }

    [Fact]
    public void Import_refuses_a_template_whose_scope_differs_from_the_file()
    {
        ReportTemplateManager.CreateTemplate("Scoped", "CT", null);

        var ex = Assert.Throws<TemplateLifecycleException>(() =>
            ReportTemplateManager.ImportDraft(TemplateExchange.Read(ExportBytes(PlainLayout(), null, "Scoped", "MRI")), null, false));

        Assert.Contains("CT", ex.Message);
        Assert.Empty(ReportTemplateManager.GetVersions(ReportTemplateManager.GetTemplateByName("Scoped")!.Id));
    }

    [Fact]
    public void Importing_a_refused_file_stores_nothing()
    {
        var read = ReadEdited(j => j["colour"] = "red");

        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.ImportDraft(read, null, false));

        Assert.Null(ReportTemplateManager.GetTemplateByName("Clinic"));
    }

    [Fact]
    public void Only_an_administrator_can_import()
    {
        var read = TemplateExchange.Read(ExportBytes(PlainLayout(), null, "Nope"));
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

        Assert.ThrowsAny<UnauthorizedAccessException>(() => ReportTemplateManager.ImportDraft(read, null, false));
        Assert.ThrowsAny<UnauthorizedAccessException>(() => ReportTemplateManager.StoreImportedImages(read.Layout!, read.Images));

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        Assert.Null(ReportTemplateManager.GetTemplateByName("Nope"));
    }

    [Fact]
    public void A_published_version_exports_and_imports_as_a_draft_with_the_same_content_hash()
    {
        var published = PublishedTemplate("Share Me", PlainLayout("Shared"));

        var bytes = ReportTemplateManager.ExportVersionFile(published.Id, out var isZip, out var missing);
        var read = TemplateExchange.Read(bytes);

        Assert.False(isZip);
        Assert.Empty(missing);
        Assert.True(read.Ok, Describe(read));
        Assert.Equal(published.ContentHash, read.ContentHash);
        Assert.Equal(published.ContentHash, HashOf(read.Layout!));
    }

    // ------------------------------------------------------------------ the Templates pane

    private string TempFile(string name) => Path.Combine(Path.GetDirectoryName(_db.Path)!, Guid.NewGuid().ToString("N") + "-" + name);

    private TemplateListViewModel NewList(bool confirm = true) =>
        new() { Confirm = (_, _) => Task.FromResult(confirm) };

    [Fact]
    public async Task Export_writes_the_selected_version_to_the_chosen_file()
    {
        var published = PublishedTemplate("Exported", PlainLayout("Out"));
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == published.TemplateId);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == published.Id);
        var path = TempFile("out.olympus-template.json");
        string? suggested = null;
        vm.PickSavePath = name => { suggested = name; return Task.FromResult<string?>(path); };

        Assert.True(vm.CanExport);
        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal("Exported-Version-1.olympus-template.json", suggested);
        Assert.True(TemplateExchange.Read(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Ok);
        Assert.StartsWith("Exported to", vm.Message);
        File.Delete(path);
    }

    [Fact]
    public async Task Import_makes_the_draft_selects_it_and_reports_it()
    {
        var path = TempFile("in.olympus-template.json");
        await File.WriteAllBytesAsync(path, ExportBytes(PlainLayout("Incoming"), null, "Incoming Template"), TestContext.Current.CancellationToken);
        var vm = NewList();
        vm.PickOpenPath = () => Task.FromResult<string?>(path);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.StartsWith("Imported as a draft", vm.Message);
        Assert.Equal("Incoming Template", vm.SelectedTemplate!.Name);
        Assert.Equal("Draft", vm.SelectedVersion!.Label);
        Assert.StartsWith("Imported from ", vm.SelectedVersion.Version.Source);
        File.Delete(path);
    }

    [Fact]
    public async Task Import_of_a_hand_edited_file_shows_the_path_and_stores_nothing()
    {
        var json = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(ExportBytes(PlainLayout(), null, "Tampered")))!;
        json["colour"] = "red";
        var path = TempFile("bad.olympus-template.json");
        await File.WriteAllTextAsync(path, json.ToJsonString(), TestContext.Current.CancellationToken);
        var vm = NewList();
        vm.PickOpenPath = () => Task.FromResult<string?>(path);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.StartsWith("Nothing was imported.", vm.Message);
        Assert.Contains("colour", vm.Message);
        Assert.Null(ReportTemplateManager.GetTemplateByName("Tampered"));
        File.Delete(path);
    }

    [Fact]
    public async Task Import_asks_before_replacing_a_draft_and_keeps_it_when_declined()
    {
        var existing = ReportTemplateManager.CreateTemplate("Has Draft", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(existing.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, PlainLayout("Mine"));
        var path = TempFile("replace.olympus-template.json");
        await File.WriteAllBytesAsync(path, ExportBytes(PlainLayout("Theirs"), null, "Has Draft"), TestContext.Current.CancellationToken);
        string? asked = null;
        var vm = new TemplateListViewModel() { Confirm = (q, _) => { asked = q; return Task.FromResult(false); } };
        vm.PickOpenPath = () => Task.FromResult<string?>(path);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Contains("already has a draft", asked);
        Assert.Contains("Mine", ReportTemplateManager.GetVersion(draft.Id)!.Layout);

        vm.Confirm = (_, _) => Task.FromResult(true);
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Null(ReportTemplateManager.GetVersion(draft.Id));
        Assert.Contains("Theirs", ReportTemplateManager.GetVersions(existing.Id).Single().Layout);
        File.Delete(path);
    }
}
