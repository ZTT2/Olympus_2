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
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The release notes panel, "What changed in your tests": when it is shown after sign-in, what its rows say, when the release is
/// stored as seen, and that the real view draws the rows.
/// </summary>
public sealed class ReleaseNotesTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Release _initial;
    private int _counter;

    public ReleaseNotesTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        _initial = ReleaseManager.DefaultRelease()!;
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

    private string OtherModality() => SuiteManager.GetSuites().First(s => s.Modality != Modalities.CT).Modality;

    /// <summary>Publishes a new version of the modality's suite (one test is renamed so the diff is not empty) and returns it.</summary>
    private SuiteVersion PublishChange(string modality, string note)
    {
        var suite = SuiteManager.GetSuiteByModality(modality)!;
        var draft = SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)!.Id);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Tests[0].Name += " changed " + ++_counter;
        SuiteManager.SaveDraft(draft.Id, definition);
        var publish = new PublishSuiteViewModel(new DialogManager(), draft.Id) { ChangeNote = note };
        foreach (var w in publish.Warnings) w.IsAcknowledged = true;
        publish.PublishCommand.Execute(null);
        Assert.True(publish.HasPublished, publish.ErrorMessage);
        return SuiteManager.GetVersion(draft.Id)!;
    }

    /// <summary>A published release that is the initial release with the given suite versions swapped in.</summary>
    private Release NewRelease(string name, params SuiteVersion[] versions)
    {
        var items = ReleaseManager.GetItems(_initial.Id);
        foreach (var version in versions)
        {
            var modality = SuiteManager.GetSuites().Single(s => s.Id == version.SuiteId).Modality;
            items.RemoveAll(i => i.Modality == modality);
            items.Add(new ReleaseItem { Modality = modality, SuiteVersionId = version.Id });
        }

        var draft = ReleaseManager.CreateDraftRelease(name, null, null);
        ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        Assert.True(ReleaseManager.PublishRelease(draft.Id).Published);
        return ReleaseManager.GetRelease(draft.Id)!;
    }

    private void MakeDefault(Release release) => Assert.True(ReleaseManager.SetPracticeDefault(release.Id, true).Changed);

    private void SeenInitial(User user) => ReleaseManager.SetNoticeSeen(user.UserId!.Value, _initial.Id);

    // ------------------------------------------------------------------ decisions

    [Fact]
    public void The_first_sign_in_stores_the_effective_release_and_shows_nothing()
    {
        var user = AddUser("notes1");
        Assert.Null(ReleaseManager.GetNotice(user.UserId!.Value));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits());

        Assert.Null(vm);
        var notice = ReleaseManager.GetNotice(user.UserId!.Value);
        Assert.NotNull(notice);
        Assert.Equal(_initial.Id, notice!.ReleaseId);
        Assert.NotNull(notice.SeenDate);
    }

    [Fact]
    public void The_same_release_shows_nothing_and_leaves_the_notice_alone()
    {
        var user = AddUser("notes2");
        SeenInitial(user);
        var before = ReleaseManager.GetNotice(user.UserId!.Value)!;

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits());

        Assert.Null(vm);
        var after = ReleaseManager.GetNotice(user.UserId!.Value)!;
        Assert.Equal(before.ReleaseId, after.ReleaseId);
        Assert.Equal(before.SeenDate, after.SeenDate);
    }

    [AvaloniaFact]
    public void A_newer_suite_version_shows_the_change_and_is_stored_only_when_dismissed()
    {
        var user = AddUser("notes3");
        SeenInitial(user);
        var oldVersion = SuiteManager.GetVersion(ReleaseManager.GetItems(_initial.Id).Single(i => i.Modality == Modalities.CT).SuiteVersionId)!;
        PublishChange(Modalities.CT, "Second CT note");
        var latest = PublishChange(Modalities.CT, "Third CT note");
        var release = NewRelease("Spring release", latest);
        MakeDefault(release);

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits());

        Assert.NotNull(vm);
        var row = Assert.Single(vm!.Rows);
        Assert.Equal(Modalities.CT, row.Modality);
        Assert.Equal($"v{oldVersion.VersionNumber} → v{latest.VersionNumber}", row.VersionChange);
        var older = oldVersion.ParseDefinition();
        var newer = latest.ParseDefinition();
        Assert.Equal(SuiteDiffBullets.Build(SuiteDiff.Compare(older, newer), older, newer), row.Changes);
        Assert.Contains(row.Changes, c => c.StartsWith("Tests changed (1): ", StringComparison.Ordinal));
        Assert.Equal(row.Changes.Concat(row.Notes), row.Bullets);
        Assert.Equal(new[] { $"Version {oldVersion.VersionNumber + 1}: Second CT note", $"Version {latest.VersionNumber}: Third CT note" }, row.Notes);
        Assert.Equal("What changed in your tests", vm.Title);
        // Showing the panel is not dismissing it.
        Assert.Equal(_initial.Id, ReleaseManager.GetNotice(user.UserId!.Value)!.ReleaseId);

        vm.GotItCommand.Execute(null);

        Assert.Equal(release.Id, ReleaseManager.GetNotice(user.UserId!.Value)!.ReleaseId);
        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits()));
    }

    [AvaloniaFact]
    public void The_modalities_come_from_the_units_in_the_database_when_none_are_given()
    {
        var user = AddUser("notes3b");
        SeenInitial(user);
        var site = _db.AddSiteAndUnit().Site;
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "Somatom", SerialNumber = "CT-NOTES" });
        MakeDefault(NewRelease("Summer release", PublishChange(Modalities.CT, "CT changed")));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user);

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

        var ctOnly = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits());
        Assert.Equal(Modalities.CT, Assert.Single(ctOnly!.Rows).Modality);

        var otherOnly = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, new[] { new Units { Modality = other } });
        Assert.Equal(other, Assert.Single(otherOnly!.Rows).Modality);
    }

    [AvaloniaFact]
    public void Nothing_is_shown_and_the_release_is_stored_when_the_changed_modalities_have_no_units()
    {
        var user = AddUser("notes4b");
        SeenInitial(user);
        var release = NewRelease("Winter release", PublishChange(OtherModality(), "Other changed"));
        MakeDefault(release);

        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits()));
        Assert.Equal(release.Id, ReleaseManager.GetNotice(user.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_client_account_stores_the_release_and_sees_nothing()
    {
        var client = AddUser("notes5", AccessLevels.Client);
        SeenInitial(client);
        var release = NewRelease("Client release", PublishChange(Modalities.CT, "CT changed"));
        MakeDefault(release);

        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), client, CtUnits()));
        Assert.Equal(release.Id, ReleaseManager.GetNotice(client.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_pinned_user_is_compared_by_the_pinned_release_not_the_default()
    {
        var pinned = AddUser("notes6");
        SeenInitial(pinned);
        var release = NewRelease("Pinned release", PublishChange(Modalities.CT, "CT changed"));
        ReleaseManager.SetPin(pinned.UserId!.Value, release.Id);

        // The practice default is still the initial release, but this user's effective release is the pin.
        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), pinned, CtUnits());
        Assert.NotNull(vm);
        Assert.Equal(release.Id, vm!.ReleaseId);
        Assert.Equal(release.Name, vm.ReleaseName);
        vm.GotItCommand.Execute(null);
        Assert.Equal(release.Id, ReleaseManager.GetNotice(pinned.UserId!.Value)!.ReleaseId);

        // A user who saw the initial release and is pinned to it sees nothing when the practice default moves on.
        var other = AddUser("notes6b");
        SeenInitial(other);
        ReleaseManager.SetPin(other.UserId!.Value, _initial.Id);
        MakeDefault(release);
        Assert.Null(ReleaseNotesViewModel.CreateFor(new DialogManager(), other, CtUnits()));
        Assert.Equal(_initial.Id, ReleaseManager.GetNotice(other.UserId!.Value)!.ReleaseId);
    }

    [AvaloniaFact]
    public void A_modality_with_no_suite_in_the_release_last_seen_says_new_suite_with_its_change_note()
    {
        var user = AddUser("notes7");
        var latest = PublishChange(Modalities.CT, "CT changed");
        // The release last seen had no CT item; the new one has.
        var withoutCt = ReleaseManager.GetItems(_initial.Id).Where(i => i.Modality != Modalities.CT).ToList();
        var seen = ReleaseManager.CreateDraftRelease("No CT release", null, null);
        ReleaseManager.SaveDraftRelease(seen.Id, seen.Name, seen.Notes, seen.ReportTemplate, withoutCt);
        Assert.True(ReleaseManager.PublishRelease(seen.Id).Published);
        ReleaseManager.SetNoticeSeen(user.UserId!.Value, seen.Id);
        MakeDefault(NewRelease("CT release", latest));

        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user, CtUnits());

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
        var vm = ReleaseNotesViewModel.CreateFor(new DialogManager(), user,
            new[] { new Units { Modality = Modalities.CT }, new Units { Modality = other } });
        Assert.Equal(2, vm!.Rows.Count);

        var view = new ReleaseNotesView { DataContext = vm };
        var window = TestWindows.Show(view, 900, 700);

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(Modalities.CT, texts);
        Assert.Contains(other, texts);
        Assert.Contains("Version 2: CT render note", texts);
        Assert.Contains(vm.Rows[0].Changes[0], texts);
        Assert.Contains("•", texts);
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CancelButton");   // the footer's dismiss button, labelled Close
        Assert.True(button.Bounds.Width > 0 && button.Bounds.Height > 0, $"button bounds {button.Bounds}");
        Assert.Contains("Close", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Same(vm.GotItCommand, button.Command);
        window.Close();
    }
}
