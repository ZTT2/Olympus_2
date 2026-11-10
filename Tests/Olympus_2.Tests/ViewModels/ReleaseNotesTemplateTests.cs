using System;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The release notes panel's "Report layout changed" line (spec section 5.1): shown in a modality's row when its test report
/// template version differs between the release last seen and the user's effective release, and not otherwise.
/// </summary>
public sealed class ReleaseNotesTemplateTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReleaseManager _releases = new();
    private readonly SuiteManager _suites = new();
    private readonly ReportTemplateManager _templates = new();
    private readonly Release _initial;
    private int _counter;

    public ReleaseNotesTemplateTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        _initial = _releases.DefaultRelease()!;
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    private User AddUser(string name)
    {
        var id = UserManager.AddUser(new User { Username = name, FirstName = "F", LastName = "L", AccessLevel = AccessLevels.Physicist }, "first-pass");
        return UserManager.GetUser(id)!;
    }

    private static Units[] CtUnits() => new[] { new Units { Modality = Modalities.CT } };

    private string OtherModality() => _suites.GetSuites().First(s => s.Modality != Modalities.CT).Modality;

    private int InitialCtSuite() => _releases.GetItems(_initial.Id).Single(i => i.Modality == Modalities.CT).SuiteVersionId;

    /// <summary>The initial release's item for a modality, with its template version kept.</summary>
    private ReleaseItem InitialItem(string modality) => _releases.GetItems(_initial.Id).Single(i => i.Modality == modality);

    private static ReleaseItem CtItem(int suiteVersionId, int? templateVersionId) =>
        new() { Modality = Modalities.CT, SuiteVersionId = suiteVersionId, TemplateVersionID = templateVersionId };

    /// <summary>Publishes a new version of the modality's suite (one test is renamed so the diff is not empty) and returns it.</summary>
    private SuiteVersion PublishChange(string modality, string note)
    {
        var suite = _suites.GetSuiteByModality(modality)!;
        var draft = _suites.CreateDraft(suite.Id, _suites.GetLatestPublished(suite.Id)!.Id);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Tests[0].Name += " changed " + ++_counter;
        _suites.SaveDraft(draft.Id, definition);
        var publish = new PublishSuiteViewModel(new DialogManager(), draft.Id, _suites, _releases) { ChangeNote = note };
        foreach (var w in publish.Warnings) w.IsAcknowledged = true;
        publish.PublishCommand.Execute(null);
        Assert.True(publish.HasPublished, publish.ErrorMessage);
        return _suites.GetVersion(draft.Id)!;
    }

    /// <summary>Publishes a CT report template version (one text block) and returns its id, the value a release item's template holds.</summary>
    private int PublishTemplate()
    {
        var template = _templates.CreateTemplate("CT layout " + ++_counter, Modalities.CT, null);
        var draft = _templates.CreateDraft(template.Id, null);
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Layout " + _counter } });
        _templates.SaveDraft(draft.Id, layout);
        Assert.True(_templates.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    /// <summary>A published release that is the initial release with the given items replacing the initial ones of their modalities.</summary>
    private Release NewRelease(string name, params ReleaseItem[] changed)
    {
        var items = _releases.GetItems(_initial.Id);
        foreach (var item in changed)
        {
            items.RemoveAll(i => i.Modality == item.Modality);
            items.Add(item);
        }

        var draft = _releases.CreateDraftRelease(name, null, null);
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        Assert.True(_releases.PublishRelease(draft.Id).Published);
        return _releases.GetRelease(draft.Id)!;
    }

    private void MakeDefault(Release release) => Assert.True(_releases.SetPracticeDefault(release.Id, true).Changed);

    // ------------------------------------------------------------------ the line

    [AvaloniaFact]
    public void A_changed_report_template_version_adds_the_line_to_that_modalitys_row()
    {
        var user = AddUser("layout1");
        var before = PublishTemplate();
        var after = PublishTemplate();
        var seen = NewRelease("Layout seen", CtItem(InitialCtSuite(), before));
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        MakeDefault(NewRelease("Layout changed", CtItem(InitialCtSuite(), after)));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        var row = Assert.Single(vm!.Rows);
        Assert.Equal(Modalities.CT, row.Modality);
        Assert.Equal(new[] { ReleaseNotesViewModel.ReportLayoutLine }, row.Notes);
    }

    [AvaloniaFact]
    public void A_null_to_a_template_version_counts_as_a_change()
    {
        var user = AddUser("layout2");
        var template = PublishTemplate();
        var seen = NewRelease("Null layout seen", CtItem(InitialCtSuite(), null));
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        MakeDefault(NewRelease("Null layout changed", CtItem(InitialCtSuite(), template)));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        var row = Assert.Single(vm!.Rows);
        Assert.Contains(ReleaseNotesViewModel.ReportLayoutLine, row.Notes);
    }

    [AvaloniaFact]
    public void An_unchanged_report_template_adds_no_line_and_no_row_for_that_modality()
    {
        var user = AddUser("layout3");
        var template = PublishTemplate();
        var other = OtherModality();
        var otherVersion = PublishChange(other, "Other changed");
        var seen = NewRelease("Same layout seen", CtItem(InitialCtSuite(), template));
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        // The other modality changes its suite, the CT template stays the same: only the other modality has a row.
        var otherItem = new ReleaseItem { Modality = other, SuiteVersionId = otherVersion.Id, TemplateVersionID = InitialItem(other).TemplateVersionID };
        MakeDefault(NewRelease("Same layout changed", CtItem(InitialCtSuite(), template), otherItem));

        var units = new[] { new Units { Modality = Modalities.CT }, new Units { Modality = other } };
        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, units);

        var row = Assert.Single(vm!.Rows);
        Assert.Equal(other, row.Modality);
        Assert.DoesNotContain(ReleaseNotesViewModel.ReportLayoutLine, row.Notes);
    }

    [AvaloniaFact]
    public void A_suite_change_without_a_template_change_adds_no_line()
    {
        var user = AddUser("layout4");
        var template = PublishTemplate();
        var seen = NewRelease("Suite seen", CtItem(InitialCtSuite(), template));
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        var latest = PublishChange(Modalities.CT, "CT suite note");
        MakeDefault(NewRelease("Suite changed", CtItem(latest.Id, template)));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        var row = Assert.Single(vm!.Rows);
        Assert.Equal(new[] { $"Version {latest.VersionNumber}: CT suite note" }, row.Notes);
        Assert.DoesNotContain(ReleaseNotesViewModel.ReportLayoutLine, row.Notes);
    }

    [AvaloniaFact]
    public void A_suite_change_and_a_template_change_show_the_suite_change_then_the_line()
    {
        var user = AddUser("layout5");
        var seen = NewRelease("Both seen", CtItem(InitialCtSuite(), null));
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        var latest = PublishChange(Modalities.CT, "Both note");
        var template = PublishTemplate();
        MakeDefault(NewRelease("Both changed", CtItem(latest.Id, template)));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        var row = Assert.Single(vm!.Rows);
        var initialVersion = _suites.GetVersion(InitialCtSuite())!;
        Assert.Equal($"v{initialVersion.VersionNumber} → v{latest.VersionNumber}", row.VersionChange);
        Assert.Equal(new[] { $"Version {latest.VersionNumber}: Both note", ReleaseNotesViewModel.ReportLayoutLine }, row.Notes);
    }
}
