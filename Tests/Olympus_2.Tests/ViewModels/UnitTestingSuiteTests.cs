using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The unit's Testing tab on suite assignment: the assignment text, New Test, Start from last, disabled states (spec §6, §6.1).</summary>
public class UnitTestingSuiteTests
{
    private static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
    }

    private static UnitTestingViewModel Open(Sites site, Units unit, bool readOnly = false, List<string>? toasts = null)
    {
        var dialog = new DialogManager();
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        var testing = new UnitTestingViewModel(dialog, readOnly, (_, message, _) => toasts?.Add(message));
        testing.Load(unit, site);
        return testing;
    }

    /// <summary>Publishes a release "Spring 2027" holding the seeded suite version of the unit's modality.</summary>
    private static Release PublishSpring(Units unit)
    {
        var releases = new ReleaseManager();
        var suites = new SuiteManager();
        var modality = Modalities.Normalize(unit.Modality)!;
        var versionId = suites.GetLatestPublished(suites.GetSuiteByModality(modality)!.Id)!.Id;
        var draft = releases.CreateDraftRelease("Spring 2027", null, null);
        releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = modality, SuiteVersionId = versionId } });
        Assert.True(releases.PublishRelease(draft.Id).Published);
        return releases.GetRelease(draft.Id)!;
    }

    [AvaloniaFact]
    public void The_tab_shows_the_suite_version_release_and_how_it_was_chosen()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = new ReleaseManager().ResolveFor((int?)null, unit).Assignment!;
            var testing = Open(site, unit);

            Assert.StartsWith($"{assignment.SuiteName} v{assignment.SuiteVersion.VersionNumber} · release '{assignment.Release!.Name}' (practice default)",
                testing.AssignmentText);
            Assert.True(testing.CanAddTest);
            Assert.Equal("Start testing this unit", testing.NewTestTip);
            Assert.False(testing.HasNotice);
        }
    }

    [AvaloniaFact]
    public void A_pinned_release_is_named_as_pinned()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var spring = PublishSpring(unit);
            new ReleaseManager().SetPin(GlobalConfig.currentUser!.UserId!.Value, spring.Id);

            var testing = Open(site, unit);

            Assert.Contains("· release 'Spring 2027' (pinned)", testing.AssignmentText);
            Assert.True(testing.CanAddTest);
        }
    }

    [AvaloniaFact]
    public void A_retired_pin_shows_the_notice_and_the_practice_default_still_applies()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var releases = new ReleaseManager();
            var spring = PublishSpring(unit);
            releases.SetPin(GlobalConfig.currentUser!.UserId!.Value, spring.Id);
            releases.RetireRelease(spring.Id, true);

            var testing = Open(site, unit);

            Assert.True(testing.HasNotice);
            Assert.Equal("Your pinned release 'Spring 2027' was retired; the practice default is used.", testing.NoticeText);
            Assert.True(testing.CanAddTest);
            Assert.DoesNotContain("(pinned)", testing.AssignmentText);
        }
    }

    [AvaloniaFact]
    public void With_no_suite_released_for_the_modality_new_test_is_disabled_with_the_reason()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            using (var c = db.Open()) AppSettings.Remove(c, AppSettings.DefaultReleaseId);

            var testing = Open(site, unit);

            var reason = $"No test suite is released for {Modalities.Normalize(unit.Modality)}. Ask an administrator.";
            Assert.False(testing.CanAddTest);
            Assert.False(testing.CanStartFromLast);
            Assert.Equal(reason, testing.AssignmentText);
            Assert.Equal(reason, testing.NewTestTip);
            Assert.Equal(reason, testing.StartFromLastTip);
        }
    }

    [AvaloniaFact]
    public void While_the_suites_are_not_set_up_both_buttons_are_disabled_with_the_seed_message()
    {
        using var db = TestDatabase.Create(includeSuites: false);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit();
        SuiteSeeder.ResetState();

        var testing = Open(site, unit);

        Assert.False(testing.CanAddTest);
        Assert.False(testing.CanStartFromLast);
        Assert.Equal("Test suites aren't set up yet. Ask an administrator.", testing.NewTestTip);
        Assert.Equal("Test suites aren't set up yet. Ask an administrator.", testing.AssignmentText);
    }

    [AvaloniaFact]
    public void While_the_suites_are_not_set_up_retest_and_editing_are_disabled_and_viewing_still_works()
    {
        const string text = "Test suites aren't set up yet. Ask an administrator.";
        using var db = TestDatabase.Create(includeSuites: false);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit();
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), status: TestSession.Draft);
        var toasts = new List<string>();
        var testing = Open(site, unit, toasts: toasts);

        testing.SelectedSession = new TestSession { Status = TestSession.Complete, OverallResult = TestStatus.Fail };
        Assert.False(testing.CanRetest);
        Assert.Equal(text, testing.RetestTip);

        testing.SelectedSession = new TestSession { Status = TestSession.Complete, SignedDate = new DateTime(2026, 3, 2) };
        Assert.Equal("Open", testing.OpenText);
        Assert.True(testing.OpensReadOnly(testing.SelectedSession));

        testing.SelectedSession = draft;
        Assert.True(testing.HasSelectedSession);
        Assert.Equal("Open", testing.OpenText);
        Assert.Equal(text, testing.OpenTip);
        Assert.True(testing.OpensReadOnly(draft));

        testing.OpenTestCommand.Execute(null);

        Assert.Equal(new[] { text }, toasts);
    }

    [AvaloniaFact]
    public void With_the_suites_set_up_a_failed_test_can_be_retested_and_a_draft_continued()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var testing = Open(site, unit);

            testing.SelectedSession = new TestSession { Status = TestSession.Complete, OverallResult = TestStatus.Fail };
            Assert.True(testing.CanRetest);
            Assert.Equal("Start a retest of only the items that failed, linked to this test's follow-ups", testing.RetestTip);

            testing.SelectedSession = new TestSession { UnitType = Modalities.CT, Status = TestSession.Draft };
            Assert.Equal("Continue", testing.OpenText);
            Assert.Equal("Open the selected test", testing.OpenTip);
            Assert.False(testing.OpensReadOnly(testing.SelectedSession));
        }
    }

    [AvaloniaFact]
    public void An_unlinked_test_session_says_it_has_no_test_suite_and_opens_read_only()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = new TestSession { UnitId = unit.id!.Value, UnitType = "Telepathy", ProtocolName = "Old", Status = TestSession.Draft, TestDate = new DateTime(2026, 3, 1) };
            TestManager.SaveSession(session);
            var toasts = new List<string>();
            var testing = Open(site, unit, toasts: toasts);

            testing.OpenEditor(session);

            Assert.True(testing.OpensReadOnly(session));
            Assert.Equal(new[] { "This test session's unit type 'Telepathy' has no test suite." }, toasts);
        }
    }

    [AvaloniaFact]
    public void Start_from_last_needs_a_completed_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var testing = Open(site, unit);
            Assert.True(testing.CanAddTest);
            Assert.False(testing.CanStartFromLast);
            Assert.Equal("This unit has no completed test to start from.", testing.StartFromLastTip);

            TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
            testing.Load(unit, site);

            Assert.True(testing.CanStartFromLast);
            Assert.Equal("Start a new test with the readings of this unit's last completed test", testing.StartFromLastTip);
        }
    }

    [AvaloniaFact]
    public void A_client_cannot_start_a_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));

            var testing = Open(site, unit, readOnly: true);

            Assert.False(testing.CanAddTest);
            Assert.False(testing.CanStartFromLast);
        }
    }

    [AvaloniaFact]
    public void A_test_session_with_no_stamped_suite_version_reopens_without_crashing()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
            Assert.Null(TestManager.GetSession(session.Id!.Value)!.SuiteVersionId);
            var testing = Open(site, unit);

            var failure = Record.Exception(() => testing.OpenEditor(TestManager.GetSession(session.Id!.Value)));

            Assert.Null(failure);
        }
    }

    [AvaloniaFact]
    public void A_stamped_test_session_reopens_on_its_suite_version()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var assignment = new ReleaseManager().ResolveFor((int?)null, unit).Assignment!;
            var draft = TestSessionFactory.NewFromSuite(unit.id!.Value, Modalities.Normalize(unit.Modality)!, "Annual survey",
                new DateTime(2026, 3, 1), "Tester", assignment);
            TestManager.SaveSession(draft);
            var stored = TestManager.GetSession(draft.Id!.Value)!;
            Assert.Equal(assignment.SuiteVersion.Id, stored.SuiteVersionId);
            var testing = Open(site, unit);

            var failure = Record.Exception(() => testing.OpenEditor(stored));

            Assert.Null(failure);
        }
    }}
