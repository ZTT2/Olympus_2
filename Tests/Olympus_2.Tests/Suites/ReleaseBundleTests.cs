using System.IO.Compression;
using Avalonia.Headless.XUnit;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Release bundles (Stage D spec 7.3): Export Release writes <c>release.json</c> with the suite and template files; Import Release
/// adds each as a draft; Create Release From Bundle needs a published version with the bundle's content hash for every item.
/// </summary>
public sealed class ReleaseBundleTests : IDisposable
{
    public void Dispose() => GlobalConfig.currentUser = null;

    // ------------------------------------------------------------------ helpers

    private static TestDatabase Fresh()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        return db;
    }

    private static ReportLayout Layout(string text = "Clinic text")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        return layout;
    }

    private static ReportTemplateVersion PublishedTemplate(ReportTemplateManager templates, string name, ReportLayout layout, string scope = "Any")
    {
        var template = templates.CreateTemplate(name, scope, null);
        var draft = templates.CreateDraft(template.Id, null);
        templates.SaveDraft(draft.Id, layout);
        Assert.True(templates.Publish(draft.Id, "Setup").Published);
        return templates.GetVersion(draft.Id)!;
    }

    private static SuiteVersion SeededVersion(string modality)
    {
        var suites = new SuiteManager();
        return suites.GetLatestPublished(suites.GetSuiteByModality(modality)!.Id)!;
    }

    /// <summary>A release "Spring 2027" with a CT item on template "Clinic" and an MRI item on Standard; returns it and the template version.</summary>
    private static (Release Release, ReportTemplateVersion Template) SpringRelease()
    {
        var templates = new ReportTemplateManager();
        var releases = new ReleaseManager();
        var template = PublishedTemplate(templates, "Clinic", Layout());
        var release = releases.CreateDraftRelease("Spring 2027", "Tighter limits", null);
        releases.SaveDraftRelease(release.Id, "Spring 2027", "Tighter limits", Release.StandardTemplate, new[]
        {
            new ReleaseItem { Modality = Modalities.CT, SuiteVersionId = SeededVersion(Modalities.CT).Id, TemplateVersionID = template.Id },
            new ReleaseItem { Modality = Modalities.MRI, SuiteVersionId = SeededVersion(Modalities.MRI).Id }
        });
        return (release, template);
    }

    private static byte[] Export(int releaseId) => new ReleaseBundle().Export(releaseId, out _);

    /// <summary>Opens the bundle's zip, lets the caller change <c>release.json</c>, and returns the new bundle bytes.</summary>
    private static byte[] Edited(byte[] bundle, Action<JsonObject> edit, Func<string, byte[], byte[]?>? replaceEntry = null)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(bundle), ZipArchiveMode.Read))
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var entry in source.Entries)
            {
                byte[] bytes;
                using (var s = entry.Open())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    bytes = ms.ToArray();
                }

                if (entry.FullName == ReleaseBundle.JsonEntryName)
                {
                    var json = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(bytes))!;
                    edit(json);
                    bytes = Encoding.UTF8.GetBytes(json.ToJsonString());
                }
                else if (replaceEntry?.Invoke(entry.FullName, bytes) is { } replaced)
                {
                    bytes = replaced;
                }

                using var target = zip.CreateEntry(entry.FullName).Open();
                target.Write(bytes, 0, bytes.Length);
            }

        return output.ToArray();
    }

    private static byte[] WithoutEntry(byte[] bundle, string name)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(bundle), ZipArchiveMode.Read))
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var entry in source.Entries.Where(e => e.FullName != name))
            {
                using var s = entry.Open();
                using var target = zip.CreateEntry(entry.FullName).Open();
                s.CopyTo(target);
            }

        return output.ToArray();
    }

    private static string Describe(ReleaseBundleRead read) => string.Join("; ", read.Errors);

    // ------------------------------------------------------------------ export and read

    [Fact]
    public void Export_writes_release_json_with_the_content_hashes_and_one_file_per_suite_and_template()
    {
        using var db = Fresh();
        var (release, template) = SpringRelease();

        var bytes = Export(release.Id);

        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
        {
            var names = zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.Equal(new[]
            {
                "release.json", "suites/CT.olympus-suite.json", "suites/MRI.olympus-suite.json", "templates/Clinic-v1.olympus-template.json"
            }, names);
        }

        var read = ReleaseBundle.Read(bytes);
        Assert.True(read.Ok, Describe(read));
        Assert.Equal("Spring 2027", read.Name);
        Assert.Equal("Tighter limits", read.Notes);
        Assert.Equal(new[] { Modalities.CT, Modalities.MRI }, read.Items.Select(i => i.Modality).ToArray());
        var ct = read.Items[0];
        Assert.Equal(SeededVersion(Modalities.CT).ContentHash, ct.SuiteHash);
        Assert.Equal(template.ContentHash, ct.TemplateHash);
        Assert.Equal("Clinic", ct.TemplateName);
        Assert.Equal("suites/CT.olympus-suite.json", ct.SuiteFile);
        Assert.Null(read.Items[1].TemplateFile);   // an item on Standard version 1 has no template file
        Assert.Null(read.Items[1].TemplateHash);
        Assert.Equal("Spring-2027.olympus-release.zip", ReleaseBundle.SuggestedFileName("Spring 2027"));
    }

    [Fact]
    public void A_release_with_no_items_or_an_unknown_id_cannot_be_exported()
    {
        using var db = Fresh();
        var empty = new ReleaseManager().CreateDraftRelease("Empty", null, null);

        Assert.Throws<SuiteLifecycleException>(() => Export(empty.Id));
        Assert.Throws<SuiteLifecycleException>(() => Export(99999));
    }

    [Theory]
    [InlineData("colour", "colour")]
    [InlineData("format", "format")]
    [InlineData("schemaVersion", "schemaVersion")]
    [InlineData("release.owner", "release.owner")]
    [InlineData("release.name", "release.name")]
    [InlineData("items.empty", "items")]
    [InlineData("items.unknown", "items[0].extra")]
    [InlineData("items.modality", "items[0].modality")]
    [InlineData("items.twice", "items[1].modality")]
    [InlineData("items.file", "items[0].suite.file")]
    [InlineData("items.hash", "items[0].suite.contentHash")]
    [InlineData("items.templateHash", "items[0].template.contentHash")]
    public void Read_refuses_a_hand_edited_release_json_with_the_json_path(string edit, string expectedPath)
    {
        using var db = Fresh();
        var (release, _) = SpringRelease();
        var bundle = Edited(Export(release.Id), json =>
        {
            var items = (JsonArray)json["items"]!;
            var first = (JsonObject)items[0]!;
            switch (edit)
            {
                case "colour": json["colour"] = "red"; break;
                case "format": json["format"] = "olympus-test-suite"; break;
                case "schemaVersion": json["schemaVersion"] = 9; break;
                case "release.owner": ((JsonObject)json["release"]!)["owner"] = "x"; break;
                case "release.name": ((JsonObject)json["release"]!)["name"] = " "; break;
                case "items.empty": json["items"] = new JsonArray(); break;
                case "items.unknown": first["extra"] = 1; break;
                case "items.modality": first["modality"] = "Bakery"; break;
                case "items.twice": ((JsonObject)items[1]!)["modality"] = first["modality"]!.GetValue<string>(); break;
                case "items.file": ((JsonObject)first["suite"]!)["file"] = "suites/nope.json"; break;
                case "items.hash": ((JsonObject)first["suite"]!)["contentHash"] = "abc"; break;
                case "items.templateHash": ((JsonObject)first["template"]!)["contentHash"] = "xyz"; break;
            }
        });

        var read = ReleaseBundle.Read(bundle);

        Assert.False(read.Ok);
        Assert.Contains(read.Errors, e => e.StartsWith(expectedPath + ":", StringComparison.Ordinal));
    }

    [Fact]
    public void Read_refuses_a_file_that_is_not_a_bundle_without_throwing()
    {
        Assert.Contains("file:", ReleaseBundle.Read(Encoding.UTF8.GetBytes("{}")).Errors[0]);
        Assert.Contains("file:", ReleaseBundle.Read(Array.Empty<byte>()).Errors[0]);
        Assert.Contains("file:", ReleaseBundle.Read(new byte[] { (byte)'P', (byte)'K', 3, 4, 9, 9 }).Errors[0]);

        using var db = Fresh();
        var (release, _) = SpringRelease();
        var noJson = ReleaseBundle.Read(WithoutEntry(Export(release.Id), "release.json"));
        Assert.Contains("release.json", noJson.Errors[0]);

        // The same bundle untouched reads fine.
        Assert.True(ReleaseBundle.Read(Edited(Export(release.Id), _ => { })).Ok);
    }

    // ------------------------------------------------------------------ import, check and create

    [Fact]
    public void A_bundle_rebuilds_the_release_on_another_computer_once_its_template_is_published_there()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        var service = new ReleaseBundle();
        var read = ReleaseBundle.Read(bundle);
        Assert.True(read.Ok, Describe(read));

        // The seeded suites are the same content on both computers; the template is new here.
        var before = service.Status(read);
        Assert.All(before, s => Assert.Equal(BundleSideState.Published, s.Suite));
        Assert.Equal(BundleSideState.Missing, before.Single(s => s.Modality == Modalities.CT).Template);
        Assert.Equal(BundleSideState.Published, before.Single(s => s.Modality == Modalities.MRI).Template);
        Assert.Equal(ReleaseBundle.StandardTemplateText, before.Single(s => s.Modality == Modalities.MRI).TemplateText);
        Assert.Throws<SuiteLifecycleException>(() => service.CreateRelease(read));

        var result = service.Import(read);

        Assert.Equal(1, result.ImportedDrafts);
        Assert.Contains(result.Lines, l => l.StartsWith("CT suite: already here as version", StringComparison.Ordinal));
        Assert.Contains(result.Lines, l => l.StartsWith("Template Clinic: imported as a draft", StringComparison.Ordinal));
        var templates = new ReportTemplateManager();
        var draft = templates.GetVersions(templates.GetTemplateByName("Clinic")!.Id).Single();
        Assert.Equal(SuiteStates.Draft, draft.State);
        var afterImport = service.Status(read);
        Assert.Equal(BundleSideState.DraftImported, afterImport.Single(s => s.Modality == Modalities.CT).Template);
        var notReady = Assert.Throws<SuiteLifecycleException>(() => service.CreateRelease(read));
        Assert.Contains("CT", notReady.Message);
        Assert.DoesNotContain("MRI", notReady.Message);

        Assert.True(templates.Publish(draft.Id, "From the bundle").Published);

        var ready = service.Status(read);
        Assert.All(ready, s => Assert.True(s.Ready));
        var created = service.CreateRelease(read);
        Assert.Equal("Spring 2027", created.Name);
        Assert.Equal(SuiteStates.Draft, created.State);
        Assert.Equal("Tighter limits", created.Notes);
        var items = new ReleaseManager().GetItems(created.Id);
        Assert.Equal(2, items.Count);
        Assert.Equal(draft.Id, items.Single(i => i.Modality == Modalities.CT).TemplateVersionID);
        Assert.Null(items.Single(i => i.Modality == Modalities.MRI).TemplateVersionID);
        Assert.Equal(SeededVersion(Modalities.CT).Id, items.Single(i => i.Modality == Modalities.CT).SuiteVersionId);
        // A second release from the same bundle gets a free name.
        Assert.Equal("Spring 2027 (2)", service.CreateRelease(read).Name);
    }

    [Fact]
    public void Importing_twice_does_not_make_a_second_draft_and_never_replaces_a_draft_with_other_content()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        var service = new ReleaseBundle();
        var read = ReleaseBundle.Read(bundle);
        Assert.Equal(1, service.Import(read).ImportedDrafts);

        var again = service.Import(read);

        Assert.Equal(0, again.ImportedDrafts);
        Assert.Contains(again.Lines, l => l == "Template Clinic: already imported as a draft; publish it.");

        // Another computer's own draft of that template, with other content, is left alone.
        var templates = new ReportTemplateManager();
        var existing = templates.GetTemplateByName("Clinic")!;
        var draft = templates.GetVersions(existing.Id).Single();
        templates.SaveDraft(draft.Id, Layout("Mine"));
        var kept = service.Import(read);
        Assert.Equal(0, kept.ImportedDrafts);
        Assert.Contains(kept.Lines, l => l.StartsWith("Template Clinic: not imported, because that template already has a draft", StringComparison.Ordinal));
        Assert.Contains("Mine", templates.GetVersion(draft.Id)!.Layout);
    }

    [Fact]
    public void A_template_file_changed_inside_the_bundle_is_refused_and_no_draft_is_made()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        // The release.json states the hash of the layout as exported; the file now holds other text, so it no longer matches.
        var tampered = Edited(bundle, _ => { }, (name, bytes) => name.StartsWith("templates/", StringComparison.Ordinal)
            ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("Clinic text", "Other text"))
            : null);
        var service = new ReleaseBundle();
        var read = ReleaseBundle.Read(tampered);
        Assert.True(read.Ok, Describe(read));

        var result = service.Import(read);

        Assert.Equal(0, result.ImportedDrafts);
        Assert.Contains(result.Lines, l => l.StartsWith("Template Clinic: refused.", StringComparison.Ordinal) && l.Contains("version.contentHash"));
        Assert.Null(new ReportTemplateManager().GetTemplateByName("Clinic"));
    }

    [Fact]
    public void A_template_file_that_does_not_match_the_hash_in_release_json_is_refused()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        var wrong = new string('a', 64);
        var service = new ReleaseBundle();
        var read = ReleaseBundle.Read(Edited(bundle, json => ((JsonObject)((JsonObject)((JsonArray)json["items"]!)[0]!)["template"]!)["contentHash"] = wrong));

        var result = service.Import(read);

        Assert.Equal(0, result.ImportedDrafts);
        Assert.Contains(result.Lines, l => l.Contains("does not have the content hash that release.json states"));
        Assert.Null(new ReportTemplateManager().GetTemplateByName("Clinic"));
    }

    [Fact]
    public void A_suite_version_missing_here_is_imported_as_a_draft_and_waits_to_be_published()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            // Publish a changed CT suite on the first computer, so the bundle names a suite version the second one lacks.
            var suites = new SuiteManager();
            var ct = suites.GetSuiteByModality(Modalities.CT)!;
            var draft = suites.CreateDraft(ct.Id, SeededVersion(Modalities.CT).Id);
            var definition = SuiteDefinition.FromJson(suites.GetVersion(draft.Id)!.Definition);
            definition.GeneralNotes.Add("Added on the first computer");
            suites.SaveDraft(draft.Id, definition);
            Assert.True(suites.Publish(draft.Id, "Notes", Array.Empty<string>()).Published);
            var releases = new ReleaseManager();
            var second = releases.CreateDraftRelease("With new CT", null, release.Id);
            releases.SaveDraftRelease(second.Id, "With new CT", null, Release.StandardTemplate, releases.GetItems(second.Id)
                .Select(i => i.Modality == Modalities.CT ? new ReleaseItem { Modality = i.Modality, SuiteVersionId = draft.Id, TemplateVersionID = i.TemplateVersionID } : i).ToList());
            bundle = Export(second.Id);
        }

        using var other = Fresh();
        var service = new ReleaseBundle();
        var read = ReleaseBundle.Read(bundle);

        var status = service.Status(read);
        Assert.Equal(BundleSideState.Missing, status.Single(s => s.Modality == Modalities.CT).Suite);

        var result = service.Import(read);

        Assert.Contains(result.Lines, l => l == "CT suite: imported as a draft; publish it on the Suites tab.");
        Assert.Equal(2, result.ImportedDrafts);   // the CT suite and the Clinic template
        var suites2 = new SuiteManager();
        Assert.Equal(BundleSideState.DraftImported, service.Status(read).Single(s => s.Modality == Modalities.CT).Suite);
        Assert.Contains(result.Lines, l => l.StartsWith("MRI suite: already here", StringComparison.Ordinal));
        Assert.NotNull(suites2.GetDraft(suites2.GetSuiteByModality(Modalities.CT)!.Id));
    }

    [Fact]
    public void A_suite_file_edited_with_its_own_hash_line_deleted_is_still_refused_against_release_json()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            var suites = new SuiteManager();
            var ct = suites.GetSuiteByModality(Modalities.CT)!;
            var draft = suites.CreateDraft(ct.Id, SeededVersion(Modalities.CT).Id);
            var definition = SuiteDefinition.FromJson(suites.GetVersion(draft.Id)!.Definition);
            definition.GeneralNotes.Add("Only on the first computer");
            suites.SaveDraft(draft.Id, definition);
            Assert.True(suites.Publish(draft.Id, "Notes", Array.Empty<string>()).Published);
            var releases = new ReleaseManager();
            var next = releases.CreateDraftRelease("Next", null, release.Id);
            releases.SaveDraftRelease(next.Id, "Next", null, Release.StandardTemplate, releases.GetItems(next.Id)
                .Select(i => i.Modality == Modalities.CT ? new ReleaseItem { Modality = i.Modality, SuiteVersionId = draft.Id, TemplateVersionID = i.TemplateVersionID } : i).ToList());
            bundle = Export(next.Id);
        }

        using var second = Fresh();
        var tampered = Edited(bundle, _ => { }, (name, bytes) =>
        {
            if (name != "suites/CT.olympus-suite.json") return null;
            var json = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(bytes))!;
            ((JsonObject)json["version"]!).Remove("contentHash");
            ((JsonObject)json["definition"]!)["generalNotes"] = new JsonArray("Edited by hand");
            return Encoding.UTF8.GetBytes(json.ToJsonString());
        });
        var service = new ReleaseBundle();

        var result = service.Import(ReleaseBundle.Read(tampered));

        Assert.Contains(result.Lines, l => l.StartsWith("CT suite: refused.", StringComparison.Ordinal));
        var suites2 = new SuiteManager();
        Assert.Null(suites2.GetDraft(suites2.GetSuiteByModality(Modalities.CT)!.Id));
    }

    [Fact]
    public void One_item_that_cannot_be_imported_is_reported_and_the_others_still_go_ahead()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        // A template of the same name but another scope makes the template import fail; the suite lines must still be listed.
        new ReportTemplateManager().CreateTemplate("Clinic", "MRI", null);
        var service = new ReleaseBundle();

        var result = service.Import(ReleaseBundle.Read(bundle));

        Assert.Equal(0, result.ImportedDrafts);
        Assert.Contains(result.Lines, l => l.StartsWith("Template Clinic: refused.", StringComparison.Ordinal) && l.Contains("MRI"));
        Assert.Contains(result.Lines, l => l.StartsWith("CT suite:", StringComparison.Ordinal));
        Assert.Contains(result.Lines, l => l.StartsWith("MRI suite:", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_an_administrator_can_import_a_bundle_or_create_a_release_from_one()
    {
        byte[] bundle;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            bundle = Export(release.Id);
        }

        using var second = Fresh();
        var read = ReleaseBundle.Read(bundle);
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };
        var service = new ReleaseBundle();

        Assert.ThrowsAny<UnauthorizedAccessException>(() => service.Import(read));
        Assert.ThrowsAny<UnauthorizedAccessException>(() => service.CreateRelease(read));

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        Assert.Null(new ReportTemplateManager().GetTemplateByName("Clinic"));
    }

    // ------------------------------------------------------------------ the Releases tab

    private static string TempFile(TestDatabase db, string name) => Path.Combine(Path.GetDirectoryName(db.Path)!, Guid.NewGuid().ToString("N") + "-" + name);

    [AvaloniaFact]
    public async Task The_tab_exports_imports_checks_and_creates_the_release()
    {
        byte[] bundle;
        string exported;
        using (var first = Fresh())
        {
            var (release, _) = SpringRelease();
            var vm1 = new ReleasesViewModel();
            vm1.SelectedRelease = vm1.Releases.Single(r => r.Release.Id == release.Id);
            exported = TempFile(first, "Spring.olympus-release.zip");
            string? suggested = null;
            vm1.PickSavePath = name => { suggested = name; return Task.FromResult<string?>(exported); };

            await vm1.ExportReleaseCommand.ExecuteAsync(null);

            Assert.Equal("Spring-2027.olympus-release.zip", suggested);
            Assert.StartsWith("Exported to ", vm1.StatusMessage);
            Assert.Contains("Spring.olympus-release.zip", vm1.StatusMessage);
            bundle = await File.ReadAllBytesAsync(exported, TestContext.Current.CancellationToken);
            File.Delete(exported);
        }

        using var second = Fresh();
        var path = TempFile(second, "in.olympus-release.zip");
        await File.WriteAllBytesAsync(path, bundle, TestContext.Current.CancellationToken);
        var vm = new ReleasesViewModel { PickOpenPath = () => Task.FromResult<string?>(path) };
        Assert.False(vm.HasBundle);
        Assert.False(vm.CanCreateFromBundle);

        await vm.ImportReleaseCommand.ExecuteAsync(null);

        Assert.True(vm.HasBundle, vm.StatusMessage);
        Assert.Equal("Spring 2027", vm.BundleTitle);
        Assert.Equal(2, vm.BundleItems.Count);
        Assert.NotEmpty(vm.BundleLines);
        Assert.False(vm.CanCreateFromBundle);
        Assert.StartsWith("Imported 1 draft(s)", vm.StatusMessage);
        vm.CreateReleaseFromBundleCommand.Execute(null);
        Assert.Contains("Not every item", vm.StatusMessage);

        var templates = new ReportTemplateManager();
        var draft = templates.GetVersions(templates.GetTemplateByName("Clinic")!.Id).Single();
        Assert.True(templates.Publish(draft.Id, "From the bundle").Published);
        vm.CheckBundleCommand.Execute(null);
        Assert.True(vm.CanCreateFromBundle);

        vm.CreateReleaseFromBundleCommand.Execute(null);

        Assert.StartsWith("Created the draft 'Spring 2027'", vm.StatusMessage);
        Assert.True(vm.IsDraftSelected);
        Assert.Equal("Spring 2027", vm.SelectedRelease!.Release.Name);
        Assert.Equal("Clinic v1", vm.Items.Single(i => i.Modality == Modalities.CT).SelectedTemplate.Label);
        // The bundle is used up, so a second click cannot make a second draft release.
        Assert.False(vm.HasBundle);
        Assert.False(vm.CanCreateFromBundle);
        Assert.Empty(vm.BundleItems);
        File.Delete(path);
    }

    [AvaloniaFact]
    public async Task A_refused_bundle_shows_the_path_and_imports_nothing()
    {
        using var db = Fresh();
        var path = TempFile(db, "bad.olympus-release.zip");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("this is not a zip"), TestContext.Current.CancellationToken);
        var vm = new ReleasesViewModel { PickOpenPath = () => Task.FromResult<string?>(path) };

        await vm.ImportReleaseCommand.ExecuteAsync(null);

        Assert.StartsWith("Nothing was imported. file:", vm.StatusMessage);
        Assert.False(vm.HasBundle);
        Assert.Empty(vm.BundleItems);
        File.Delete(path);
    }

    [AvaloniaFact]
    public async Task Export_Release_and_Import_Release_do_nothing_when_no_file_is_picked()
    {
        using var db = Fresh();
        var vm = new ReleasesViewModel
        {
            PickSavePath = _ => Task.FromResult<string?>(null),
            PickOpenPath = () => Task.FromResult<string?>(null)
        };

        await vm.ExportReleaseCommand.ExecuteAsync(null);
        await vm.ImportReleaseCommand.ExecuteAsync(null);

        Assert.False(vm.HasBundle);
        Assert.Equal(string.Empty, vm.StatusMessage);
    }
}
