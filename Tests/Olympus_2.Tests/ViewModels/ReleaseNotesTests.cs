using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The release notes panel, "What changed in your tests": when it is shown after sign-in, what its rows say, when the release is
/// stored as seen, and that the real view draws the rows.
/// </summary>
public sealed class ReleaseNotesTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReleaseManager _releases = new();
    private readonly SuiteManager _suites = new();
    private readonly Release _initial;
    private int _counter;

    public ReleaseNotesTests()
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

    private User AddUser(string name, int level = AccessLevels.Physicist)
    {
        var id = UserManager.AddUser(new User { Username = name, FirstName = "F", LastName = "L", AccessLevel = level }, "first-pass");
        return UserManager.GetUser(id)!;
    }

    private static Units[] CtUnits() => new[] { new Units { Modality = Modalities.CT } };

    private string OtherModality() => _suites.GetSuites().First(s => s.Modality != Modalities.CT).Modality;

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

    /// <summary>A published release that is the initial release with the given suite versions swapped in.</summary>
    private Release NewRelease(string name, params SuiteVersion[] versions)
    {
        var items = _releases.GetItems(_initial.Id);
        foreach (var version in versions)
        {
            var modality = _suites.GetSuites().Single(s => s.Id == version.SuiteId).Modality;
            items.RemoveAll(i => i.Modality == modality);
            items.Add(new ReleaseItem { Modality = modality, SuiteVersionId = version.Id });
        }

        var draft = _releases.CreateDraftRelease(name, null, null);
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        Assert.True(_releases.PublishRelease(draft.Id).Published);
        return _releases.GetRelease(draft.Id)!;
    }

    private void MakeDefault(Release release) => Assert.True(_releases.SetPracticeDefault(release.Id, true).Changed);

    private void SeenInitial(User user) => _releases.SetNoticeSeen(user.UserId!.Value, _initial.Id);

    // ------------------------------------------------------------------ decisions

    [Fact]
    public void The_first_sign_in_stores_the_effective_release_and_shows_nothing()
    {
        var user = AddUser("notes1");
        Assert.Null(_releases.GetNotice(user.UserId!.Value));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        Assert.Null(vm);
        var notice = _releases.GetNotice(user.UserId!.Value);
        Assert.NotNull(notice);
        Assert.Equal(_initial.Id, notice!.ReleaseId);
        Assert.NotNull(notice.SeenDate);
    }

    [Fact]
    public void The_same_release_shows_nothing_and_leaves_the_notice_alone()
    {
        var user = AddUser("notes2");
        SeenInitial(user);
        var before = _releases.GetNotice(user.UserId!.Value)!;

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        Assert.Null(vm);
        var after = _releases.GetNotice(user.UserId!.Value)!;
        Assert.Equal(before.ReleaseId, after.ReleaseId);
        Assert.Equal(before.SeenDate, after.SeenDate);
    }

    [AvaloniaFact]
    public void A_newer_suite_version_shows_the_change_and_is_stored_only_when_dismissed()
    {
        var user = AddUser("notes3");
        SeenInitial(user);
        var oldVersion = _suites.GetVersion(_releases.GetItems(_initial.Id).Single(i => i.Modality == Modalities.CT).SuiteVersionId)!;
        PublishChange(Modalities.CT, "Second CT note");
        var latest = PublishChange(Modalities.CT, "Third CT note");
        var release = NewRelease("Spring release", latest);
        MakeDefault(release);

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        Assert.NotNull(vm);
        var row = Assert.Single(vm!.Rows);
        Assert.Equal(Modalities.CT, row.Modality);
        Assert.Equal($"v{oldVersion.VersionNumber} → v{latest.VersionNumber}", row.VersionChange);
        var expected = SuiteDiff.Compare(oldVersion.ParseDefinition(), latest.ParseDefinition()).Summary();
        Assert.Equal(expected, row.Summary);
        Assert.NotEqual("No changes", row.Summary);
        Assert.Equal(new[] { $"Version {oldVersion.VersionNumber + 1}: Second CT note", $"Version {latest.VersionNumber}: Third CT note" }, row.Notes);
        Assert.Equal("What changed in your tests", vm.Title);
        // Showing the panel is not dismissing it.
        Assert.Equal(_initial.Id, _releases.GetNotice(user.UserId!.Value)!.ReleaseId);

        vm.GotItCommand.Execute(null);

        Assert.Equal(release.Id, _releases.GetNotice(user.UserId!.Value)!.ReleaseId);
        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits()));
    }

    [AvaloniaFact]
    public void The_modalities_come_from_the_units_in_the_database_when_none_are_given()
    {
        var user = AddUser("notes3b");
        SeenInitial(user);
        var site = _db.AddSiteAndUnit().Site;
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "Somatom", SerialNumber = "CT-NOTES" });
        MakeDefault(NewRelease("Summer release", PublishChange(Modalities.CT, "CT changed")));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites);

        Assert.Equal(Modalities.CT, Assert.Single(vm!.Rows).Modality);
    }

    [AvaloniaFact]
    public void A_modality_the_user_has_no_units_for_is_left_out()
    {
        var user = AddUser("notes4");
        SeenInitial(user);
        var other = OtherModality();
        var release = NewRelease("Autumn release", PublishChange(Modalities.CT, "CT changed"), PublishChange(other, "Other changed"));
        MakeDefault(release);

        var ctOnly = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());
        Assert.Equal(Modalities.CT, Assert.Single(ctOnly!.Rows).Modality);

        var otherOnly = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, new[] { new Units { Modality = other } });
        Assert.Equal(other, Assert.Single(otherOnly!.Rows).Modality);
    }

    [AvaloniaFact]
    public void Nothing_is_shown_and_the_release_is_stored_when_the_changed_modalities_have_no_units()
    {
        var user = AddUser("notes4b");
        SeenInitial(user);
        var release = NewRelease("Winter release", PublishChange(OtherModality(), "Other changed"));
        MakeDefault(release);

        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits()));
        Assert.Equal(release.Id, _releases.GetNotice(user.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_client_account_stores_the_release_and_sees_nothing()
    {
        var client = AddUser("notes5", AccessLevels.Client);
        SeenInitial(client);
        var release = NewRelease("Client release", PublishChange(Modalities.CT, "CT changed"));
        MakeDefault(release);

        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), client, _releases, _suites, CtUnits()));
        Assert.Equal(release.Id, _releases.GetNotice(client.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_pinned_user_is_compared_by_the_pinned_release_not_the_default()
    {
        var pinned = AddUser("notes6");
        SeenInitial(pinned);
        var release = NewRelease("Pinned release", PublishChange(Modalities.CT, "CT changed"));
        _releases.SetPin(pinned.UserId!.Value, release.Id);

        // The practice default is still the initial release, but this user's effective release is the pin.
        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), pinned, _releases, _suites, CtUnits());
        Assert.NotNull(vm);
        Assert.Equal(release.Id, vm!.ReleaseId);
        Assert.Equal(release.Name, vm.ReleaseName);
        vm.GotItCommand.Execute(null);
        Assert.Equal(release.Id, _releases.GetNotice(pinned.UserId!.Value)!.ReleaseId);

        // A user who saw the initial release and is pinned to it sees nothing when the practice default moves on.
        var other = AddUser("notes6b");
        SeenInitial(other);
        _releases.SetPin(other.UserId!.Value, _initial.Id);
        MakeDefault(release);
        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), other, _releases, _suites, CtUnits()));
        Assert.Equal(_initial.Id, _releases.GetNotice(other.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_modality_with_no_suite_in_the_release_last_seen_says_new_suite_with_its_change_note()
    {
        var user = AddUser("notes7");
        var latest = PublishChange(Modalities.CT, "CT changed");
        // The release last seen had no CT item; the new one has.
        var withoutCt = _releases.GetItems(_initial.Id).Where(i => i.Modality != Modalities.CT).ToList();
        var seen = _releases.CreateDraftRelease("No CT release", null, null);
        _releases.SaveDraftRelease(seen.Id, seen.Name, seen.Notes, seen.ReportTemplate, withoutCt);
        Assert.True(_releases.PublishRelease(seen.Id).Published);
        _releases.SetNoticeSeen(user.UserId!.Value, seen.Id);
        MakeDefault(NewRelease("CT release", latest));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites, CtUnits());

        var row = Assert.Single(vm!.Rows);
        Assert.Equal("New suite", row.VersionChange);
        Assert.Equal(new[] { $"Version {latest.VersionNumber}: CT changed" }, row.Notes);
    }

    // ------------------------------------------------------------------ the view

    [AvaloniaFact]
    public void The_view_draws_a_row_per_modality_and_a_got_it_button()
    {
        var user = AddUser("notes8");
        SeenInitial(user);
        var other = OtherModality();
        MakeDefault(NewRelease("Render release", PublishChange(Modalities.CT, "CT render note"), PublishChange(other, "Other render note")));
        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, _releases, _suites,
            new[] { new Units { Modality = Modalities.CT }, new Units { Modality = other } });
        Assert.Equal(2, vm!.Rows.Count);

        var view = new ReleaseNotesView { DataContext = vm };
        var window = new Window { Width = 900, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(Modalities.CT, texts);
        Assert.Contains(other, texts);
        Assert.Contains("Version 2: CT render note", texts);
        Assert.Contains(vm.Rows[0].Summary, texts);
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "GotItButton");
        Assert.True(button.Bounds.Width > 0 && button.Bounds.Height > 0, $"button bounds {button.Bounds}");
        Assert.Contains("Got It", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Same(vm.GotItCommand, button.Command);
        window.Close();
    }
}
