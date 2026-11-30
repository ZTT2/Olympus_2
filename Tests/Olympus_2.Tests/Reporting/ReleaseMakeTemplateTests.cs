using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Views.Designer;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Make templates (D141): a release item names a template version for the units of one make, matched by brand. Storage, the
/// <c>ReleaseItemTemplates</c> table, resolution for a unit, the publish check against the make's layer (R603), retire, diff, the
/// release bundle round trip and the Releases tab's add and remove.
/// </summary>
public sealed class ReleaseMakeTemplateTests : IDisposable
{
    private readonly TestDatabase _db;
    private int _counter;

    public ReleaseMakeTemplateTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A published CT suite version: the base test "kvp" (section Tube), and a GE layer that adds "mtf" (section Image).</summary>
    private int NewCtVersion()
    {
        var definition = new SuiteDefinition { Tests = new List<SuiteTest> { new() { Id = "kvp", Name = "kVp", Section = "Tube" } } };
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "GE", Ops = { new OverrideOp { Op = OverrideOp.Add, Test = new SuiteTest { Id = "mtf", Name = "MTF", Section = "Image" } } }
        });
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = SuiteManager.GetSuiteByModality("CT")!.Id, State = SuiteStates.Published, VersionNumber = 100 + ++_counter, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    /// <summary>A published CT template version whose layout has a formula block naming the test.</summary>
    private int Template(string testId, string scope = "CT")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "formula", Id = "b1", Props = new JsonObject { ["testId"] = testId } });
        var template = ReportTemplateManager.CreateTemplate("Layout " + ++_counter, scope, null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    private static ReleaseItem Item(int versionId, int? templateVersionId, params (string Make, int Template)[] makes) => new()
    {
        Modality = "CT", SuiteVersionId = versionId, TemplateVersionID = templateVersionId,
        MakeTemplates = makes.Select(m => new ReleaseMakeTemplate(m.Make, m.Template)).ToList()
    };

    private Release Draft(params ReleaseItem[] items)
    {
        var draft = ReleaseManager.CreateDraftRelease("Release " + ++_counter, null, null);
        ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        return draft;
    }

    private Release Published(params ReleaseItem[] items)
    {
        var draft = Draft(items);
        var result = ReleaseManager.PublishRelease(draft.Id);
        Assert.True(result.Published, string.Join("\n", result.Problems));
        return ReleaseManager.GetRelease(draft.Id)!;
    }

    private static Units Unit(string? make) => new() { Modality = "CT", Make = make, Model = "Any" };

    // ------------------------------------------------------------------ schema and storage

    [Fact]
    public void The_table_is_created_with_the_suite_tables_and_comes_back_on_a_database_without_it()
    {
        Assert.True(HasTable(_db, "ReleaseItemTemplates"));
        using (var c = _db.Open())
        {
            Assert.Equal(new[] { "ReleaseID", "Modality", "Make", "TemplateVersionID" },
                Db.Query(c, "PRAGMA table_info(ReleaseItemTemplates)", r => r.GetString(1)).ToArray());
            Db.Execute(c, "DROP TABLE ReleaseItemTemplates");
        }

        DatabaseSchema.EnsureCreated(includeSuites: true);   // the next start of a database from before make templates

        Assert.True(HasTable(_db, "ReleaseItemTemplates"));
        Assert.All(ReleaseManager.GetReleases(), r => Assert.All(ReleaseManager.GetItems(r.Id), i => Assert.Empty(i.MakeTemplates)));
    }

    [Fact]
    public void Make_templates_are_saved_loaded_copied_and_deleted_with_their_draft()
    {
        var (a, b) = (Template("kvp"), Template("kvp"));
        var draft = Draft(Item(NewCtVersion(), null, ("GE", a), (" Siemens ", b)));

        var stored = Assert.Single(ReleaseManager.GetItems(draft.Id)).MakeTemplates;
        Assert.Equal(new[] { new ReleaseMakeTemplate("GE", a), new ReleaseMakeTemplate("Siemens", b) }, stored.ToArray());   // the make is trimmed

        var copy = ReleaseManager.CreateDraftRelease("Copy", null, draft.Id);
        Assert.Equal(stored, Assert.Single(ReleaseManager.GetItems(copy.Id)).MakeTemplates);

        ReleaseManager.DeleteDraftRelease(draft.Id);
        Assert.Equal(2, Scalar(_db, "SELECT COUNT(*) FROM ReleaseItemTemplates"));   // only the copy's
    }

    [Fact]
    public void A_make_is_refused_when_blank_or_when_the_item_already_has_a_template_for_its_brand()
    {
        var version = NewCtVersion();
        var template = Template("kvp");
        var draft = ReleaseManager.CreateDraftRelease("Refused", null, null);

        var twice = Assert.Throws<SuiteLifecycleException>(() =>
            ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, draft.ReportTemplate, new[] { Item(version, null, ("GE", template), ("GE HealthCare", template)) }));
        var blank = Assert.Throws<SuiteLifecycleException>(() =>
            ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, draft.ReportTemplate, new[] { Item(version, null, ("  ", template)) }));

        Assert.Contains("two templates", twice.Message);
        Assert.Contains("needs the make", blank.Message);
        Assert.Empty(ReleaseManager.GetItems(draft.Id));
    }

    // ------------------------------------------------------------------ resolution

    [Fact]
    public void A_unit_gets_the_make_template_of_its_brand_and_any_other_make_the_default()
    {
        var (fallback, ge) = (Template("kvp"), Template("mtf"));
        ReleaseManager.SetPracticeDefault(Published(Item(NewCtVersion(), fallback, ("GE", ge))).Id, true);

        Assert.Equal(ge, ReleaseManager.ResolveFor((int?)null, Unit("GE HealthCare")).Assignment!.TemplateVersionID);
        Assert.Equal(ge, ReleaseManager.ResolveFor((int?)null, Unit("GE Medical Systems")).Assignment!.TemplateVersionID);
        Assert.Equal(fallback, ReleaseManager.ResolveFor((int?)null, Unit("Fujifilm")).Assignment!.TemplateVersionID);
        Assert.Equal(fallback, ReleaseManager.ResolveFor((int?)null, Unit(null)).Assignment!.TemplateVersionID);
    }

    [Fact]
    public void A_unit_of_another_make_gets_Standard_when_the_item_has_no_default_template()
    {
        var ge = Template("mtf");
        ReleaseManager.SetPracticeDefault(Published(Item(NewCtVersion(), null, ("GE", ge))).Id, true);

        Assert.Null(ReleaseManager.ResolveFor((int?)null, Unit("Canon")).Assignment!.TemplateVersionID);
        Assert.Equal(ge, ReleaseManager.ResolveFor((int?)null, Unit("ge")).Assignment!.TemplateVersionID);
    }

    [Fact]
    public void The_stamped_template_version_reaches_the_test_session()
    {
        var ge = Template("mtf");
        ReleaseManager.SetPracticeDefault(Published(Item(NewCtVersion(), null, ("GE", ge))).Id, true);
        var session = new Olympus_2.Models.Testing.TestSession();

        Olympus_2.Models.Testing.TestSessionFactory.Stamp(session, ReleaseManager.ResolveFor((int?)null, Unit("GE HealthCare")).Assignment!);

        Assert.Equal(ge, session.TemplateVersionID);
    }

    // ------------------------------------------------------------------ publish check, audit, retire, diff

    [Fact]
    public void A_make_template_is_checked_against_the_suite_with_that_makes_layer()
    {
        var version = NewCtVersion();
        var mtf = Template("mtf");   // names a test only the GE layer has

        var asGe = ReleaseManager.PublishRelease(Draft(Item(version, null, ("GE HealthCare", mtf))).Id);
        var asDefault = ReleaseManager.PublishRelease(Draft(Item(version, mtf)).Id);
        var asSiemens = ReleaseManager.PublishRelease(Draft(Item(version, null, ("Siemens", mtf))).Id);   // no Siemens layer: the base suite

        Assert.True(asGe.Published, string.Join("\n", asGe.Problems));
        Assert.False(asDefault.Published);
        Assert.Contains("R603", Assert.Single(asDefault.Problems));
        Assert.False(asSiemens.Published);
        var problem = Assert.Single(asSiemens.Problems);
        Assert.Contains("R603", problem);
        Assert.Contains("for Siemens", problem);
    }

    [Fact]
    public void A_retired_or_missing_make_template_refuses_the_publish()
    {
        var retired = Template("kvp");
        ReportTemplateManager.Retire(retired);

        var result = ReleaseManager.PublishRelease(Draft(Item(NewCtVersion(), null, ("GE", retired), ("Siemens", 987654))).Id);

        Assert.False(result.Published);
        Assert.Contains(result.Problems, p => p.Contains("for GE", StringComparison.Ordinal) && p.Contains("retired", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.Contains("for Siemens", StringComparison.Ordinal) && p.Contains("no longer exists", StringComparison.Ordinal));
    }

    [Fact]
    public void Publishing_audits_the_make_templates_and_a_template_version_in_one_cannot_be_retired()
    {
        var ge = Template("mtf");
        var release = Published(Item(NewCtVersion(), null, ("GE", ge)));

        var entry = AuditTrail.For("Release", release.Id.ToString()).Single(e => e.Action == "Published");
        Assert.Contains("CT GE units use test report template", entry.NewValue);
        Assert.Throws<TemplateLifecycleException>(() => ReportTemplateManager.Retire(ge));
    }

    [Fact]
    public void The_release_diff_lists_a_make_template_added_changed_or_removed()
    {
        var version = NewCtVersion();
        var (a, b) = (Template("mtf"), Template("mtf"));
        var before = new[] { Item(version, null, ("GE", a), ("Canon", a)) };
        var after = new[] { Item(version, null, ("GE HealthCare", b), ("Siemens", a)) };

        var changes = ReleaseDiff.CompareTemplates(before, after);

        Assert.Equal(new[]
        {
            new ReleaseTemplateChange("CT", a, null, "Canon"), new ReleaseTemplateChange("CT", a, b, "GE HealthCare"), new ReleaseTemplateChange("CT", null, a, "Siemens")
        }, changes.ToArray());
        Assert.Empty(ReleaseDiff.CompareTemplates(before, before));
    }

    // ------------------------------------------------------------------ release bundle

    [Fact]
    public void A_bundle_carries_the_make_templates_and_rebuilds_them_on_another_computer()
    {
        static ReportLayout Text(string text)
        {
            var layout = new ReportLayout();
            layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
            return layout;
        }

        static int PublishedText(string name, string text)
        {
            var template = ReportTemplateManager.CreateTemplate(name, "Any", null);
            var draft = ReportTemplateManager.CreateDraft(template.Id, null);
            ReportTemplateManager.SaveDraft(draft.Id, Text(text));
            Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
            return draft.Id;
        }

        var ctVersion = SuiteManager.GetLatestPublished(SuiteManager.GetSuiteByModality("CT")!.Id)!.Id;
        var release = Draft(Item(ctVersion, PublishedText("Clinic", "All"), ("GE", PublishedText("Clinic GE", "GE units"))));
        var bundle = ReleaseBundle.Export(release.Id);
        using (var zip = new ZipArchive(new MemoryStream(bundle), ZipArchiveMode.Read))
        {
            var json = JsonNode.Parse(Encoding.UTF8.GetString(ReadAll(zip.GetEntry(ReleaseBundle.JsonEntryName)!)))!;
            Assert.Equal(2, json["schemaVersion"]!.GetValue<int>());
            Assert.Equal("GE", json["items"]![0]!["makeTemplates"]![0]!["make"]!.GetValue<string>());
        }

        // Another computer: a fresh database, the same seeded CT suite version, none of the templates.
        GlobalConfig.currentUser = null;
        using var other = TestDatabase.Create(includeSuites: true);
        other.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var read = ReleaseBundle.Read(bundle);
        Assert.True(read.Ok, string.Join("; ", read.Errors));
        Assert.Equal("GE", Assert.Single(Assert.Single(read.Items).MakeTemplateList).Make);

        var result = ReleaseBundle.Import(read);
        Assert.Equal(2, result.ImportedDrafts);
        var status = Assert.Single(ReleaseBundle.Status(read));
        Assert.False(status.Ready);
        Assert.Contains("GE: Clinic GE: imported as a draft", status.TemplateText);
        foreach (var name in new[] { "Clinic", "Clinic GE" })
            Assert.True(ReportTemplateManager.Publish(ReportTemplateManager.GetVersions(ReportTemplateManager.GetTemplateByName(name)!.Id).Single().Id, "From the bundle").Published);

        var created = ReleaseBundle.CreateRelease(read);

        var item = Assert.Single(ReleaseManager.GetItems(created.Id));
        var makeTemplate = Assert.Single(item.MakeTemplates);
        Assert.Equal("GE", makeTemplate.Make);
        Assert.Equal(ReportTemplateManager.GetVersions(ReportTemplateManager.GetTemplateByName("Clinic GE")!.Id).Single().Id, makeTemplate.TemplateVersionID);
    }

    [Fact]
    public void A_bundle_without_make_templates_stays_schema_1_and_a_make_template_twice_is_refused()
    {
        var ctVersion = SuiteManager.GetLatestPublished(SuiteManager.GetSuiteByModality("CT")!.Id)!.Id;
        var bundle = ReleaseBundle.Export(Draft(Item(ctVersion, null)).Id);
        using (var zip = new ZipArchive(new MemoryStream(bundle), ZipArchiveMode.Read))
            Assert.Equal(1, JsonNode.Parse(Encoding.UTF8.GetString(ReadAll(zip.GetEntry(ReleaseBundle.JsonEntryName)!)))!["schemaVersion"]!.GetValue<int>());

        var withMakes = ReleaseBundle.Export(Draft(Item(ctVersion, null, ("GE", Template("kvp")))).Id);
        var edited = EditJson(withMakes, json =>
        {
            var makes = json["items"]![0]!["makeTemplates"]!.AsArray();
            var copy = makes[0]!.DeepClone().AsObject();
            copy["make"] = "GE HealthCare";
            makes.Add(copy);
        });

        var read = ReleaseBundle.Read(edited);

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.StartsWith("items[0].makeTemplates[1].make:", StringComparison.Ordinal));
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static byte[] EditJson(byte[] bundle, Action<JsonObject> edit)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(bundle), ZipArchiveMode.Read))
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var entry in source.Entries)
            {
                var bytes = ReadAll(entry);
                if (entry.FullName == ReleaseBundle.JsonEntryName)
                {
                    var json = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(bytes))!;
                    edit(json);
                    bytes = Encoding.UTF8.GetBytes(json.ToJsonString());
                }

                using var target = zip.CreateEntry(entry.FullName).Open();
                target.Write(bytes, 0, bytes.Length);
            }

        return output.ToArray();
    }

    // ------------------------------------------------------------------ the Releases tab

    [AvaloniaFact]
    public void The_releases_tab_adds_saves_and_removes_a_make_template()
    {
        var version = NewCtVersion();
        var ge = Template("mtf");
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        var releaseId = vm.SelectedRelease!.Release.Id;
        var row = vm.Items.Single(i => i.Modality == "CT");
        row.SelectedOption = row.Options[0];
        Assert.False(row.CanAddMakeTemplate);                                    // no suite version ("None")
        row.SelectedOption = row.Options.Single(o => o.VersionId == version);
        Assert.Equal(new[] { "GE" }, row.MakeOptions);                           // the suite version's make layers
        Assert.True(row.CanAddMakeTemplate);
        Assert.DoesNotContain(row.MakeTemplateOptions, o => o.VersionId is null);  // Standard is the default's choice only

        row.AddMakeTemplateCommand.Execute(null);
        var added = Assert.Single(row.MakeTemplates);
        Assert.Equal("GE", added.Make);
        added.SelectedTemplate = row.MakeTemplateOptions.Single(o => o.VersionId == ge);
        vm.SaveDraftCommand.Execute(null);

        Assert.Equal(new ReleaseMakeTemplate("GE", ge), Assert.Single(ReleaseManager.GetItems(releaseId).Single(i => i.Modality == "CT").MakeTemplates));
        var reloaded = vm.Items.Single(i => i.Modality == "CT");
        var shown = Assert.Single(reloaded.MakeTemplates);
        Assert.Equal(ge, shown.SelectedTemplate.VersionId);
        Assert.True(reloaded.HasMakeTemplates);

        reloaded.RemoveMakeTemplateCommand.Execute(shown);
        Assert.False(reloaded.HasMakeTemplates);
        vm.SaveDraftCommand.Execute(null);
        Assert.Empty(ReleaseManager.GetItems(releaseId).Single(i => i.Modality == "CT").MakeTemplates);
    }

    [AvaloniaFact]
    public void The_pane_draws_a_make_template_row_under_the_default_template()
    {
        var ge = Template("mtf");
        var draft = Draft(Item(NewCtVersion(), null, ("GE", ge)));
        var vm = new ReleasesViewModel();
        vm.SelectedRelease = vm.Releases.Single(r => r.Release.Id == draft.Id);
        var pane = new ReleasesPane { DataContext = vm };
        var window = TestWindows.Show(pane, 1400, 800);

        var make = Assert.Single(pane.GetVisualDescendants().OfType<AutoCompleteBox>());
        Assert.Equal("GE", make.Text);
        Assert.True(make.Bounds.Width > 0, $"make box bounds {make.Bounds}");
        Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Templates for specific makes" && t.IsEffectivelyVisible);
        Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Add Make Template" && t.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void A_published_release_shows_its_make_templates_read_only()
    {
        var ge = Template("mtf");
        var release = Published(Item(NewCtVersion(), null, ("GE", ge)));
        var vm = new ReleasesViewModel();
        vm.SelectedRelease = vm.Releases.Single(r => r.Release.Id == release.Id);

        var row = vm.Items.Single(i => i.Modality == "CT");

        Assert.Equal(ge, Assert.Single(row.MakeTemplates).SelectedTemplate.VersionId);
        Assert.False(row.CanAddMakeTemplate);
        Assert.False(row.RemoveMakeTemplateCommand.CanExecute(row.MakeTemplates[0]));
    }
}
