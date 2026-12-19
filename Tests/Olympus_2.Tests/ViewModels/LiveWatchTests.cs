using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>B4.20, Watch a junior's test live: who may watch, the shortened sync interval, Share live and the live reload.</summary>
public class LiveWatchTests
{
    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", Name = "Test", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
                    Limits = new SuiteLimits { Min = "0", Max = "100" },
                    Inputs = { new SuiteInput { Id = "x", Label = "Output" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestSession StoredDraft(Units unit, string reading)
    {
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Junior", Assignment());
        session.Status = TestSession.Draft;
        session.Results.Clear();
        session.Results.Add(new Olympus_2.Models.Testing.TestResult
        {
            TestId = "t", TestName = "Test", Section = "Section", Method = "formula", ResultValue = double.Parse(reading, System.Globalization.CultureInfo.InvariantCulture),
            ResultUnit = "mGy", Decimals = 2, Status = TestStatus.Pass, Inputs = { ["x"] = reading }
        });
        TestManager.SaveSession(session);
        return TestManager.GetSession(session.Id!.Value)!;
    }

    [Fact]
    public void A_colleague_who_did_not_work_on_a_draft_may_watch_it_but_its_author_may_not()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var draft = StoredDraft(unit, "5");
            Assert.Equal(LiveWatch.OwnTest, LiveWatch.Refusal(GlobalConfig.currentUser, draft, ReviewerRule.PeerReview));

            GlobalConfig.currentUser = AddAccount("senior", AccessLevels.Physicist);

            Assert.Null(LiveWatch.Refusal(GlobalConfig.currentUser, draft, ReviewerRule.PeerReview));
        }
    }

    [Fact]
    public void A_complete_test_a_trainee_and_a_client_cannot_be_watched()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var draft = StoredDraft(unit, "5");
            var complete = TestManager.GetSession(draft.Id!.Value)!;
            complete.Status = TestSession.Complete;
            var senior = AddAccount("senior", AccessLevels.Physicist);
            var trainee = AddAccount("trainee", AccessLevels.Trainee);
            var customer = AddAccount("customer", AccessLevels.Client);
            GlobalConfig.currentUser = senior;
            Assert.Equal(LiveWatch.NotInProgress, LiveWatch.Refusal(GlobalConfig.currentUser, complete, ReviewerRule.PeerReview));

            GlobalConfig.currentUser = trainee;
            Assert.Equal(LiveWatch.PhysicistsOnly, LiveWatch.Refusal(GlobalConfig.currentUser, draft, ReviewerRule.PeerReview));

            GlobalConfig.currentUser = customer;
            Assert.Equal(LiveWatch.PhysicistsOnly, LiveWatch.Refusal(GlobalConfig.currentUser, draft, ReviewerRule.PeerReview));
            Assert.Equal(LiveWatch.PhysicistsOnly, LiveWatch.Refusal(null, draft, ReviewerRule.PeerReview));
        }
    }

    [Fact]
    public void Under_the_Senior_reviewers_rule_only_a_senior_reviewer_may_watch()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var draft = StoredDraft(unit, "5");
            GlobalConfig.currentUser = AddAccount("peer", AccessLevels.Physicist);

            Assert.Equal(TestReviews.NotSeniorReviewerMessage, LiveWatch.Refusal(GlobalConfig.currentUser, draft, ReviewerRule.SeniorReviewers));
        }
    }

    [Fact]
    public void A_draft_takes_comments_only_from_those_who_worked_on_it_or_may_review_it()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var draft = StoredDraft(unit, "5");
            var author = GlobalConfig.currentUser!;
            var peer = AddAccount("peer", AccessLevels.Physicist);
            var trainee = AddAccount("trainee", AccessLevels.Trainee);

            TestComments.Add(draft.Id!.Value, "t", "Recheck the chamber", peer);   // Peer review: any physicist who may review
            Assert.Throws<UnauthorizedAccessException>(() => RecordComments.Add(TestComments.Entity, draft.Id!.Value, CommentKind.Comment, "Hi", trainee));

            TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
            var refused = Assert.Throws<UnauthorizedAccessException>(() => TestComments.Add(draft.Id!.Value, "t", "Again", peer));
            Assert.Equal(TestReviews.NotSeniorReviewerMessage, refused.Message);
            Assert.Throws<UnauthorizedAccessException>(() => RecordComments.SetPrivateNote(TestComments.Entity, draft.Id!.Value, "Mine", peer));
            RecordComments.Add(TestComments.Entity, draft.Id!.Value, CommentKind.Pinned, "Done", author);   // the author answers

            var complete = TestManager.GetSession(draft.Id!.Value)!;
            complete.Status = TestSession.Complete;
            TestManager.SaveSession(complete);
            TestComments.Add(draft.Id!.Value, "t", "Fine now", peer);   // only a test in progress is held to the rule
        }
    }

    [Fact]
    public async Task While_a_test_is_watched_the_sync_runs_on_the_short_interval_and_goes_back_after()
    {
        var scheduler = new SyncScheduler(() => null, TimeProvider.System);
        Assert.Equal(SyncScheduler.Interval, scheduler.NextDelay);

        var token = scheduler.BeginLive();
        var second = scheduler.BeginLive();
        Assert.Equal(SyncScheduler.LiveInterval, scheduler.NextDelay);
        Assert.Equal(2, scheduler.LiveCount);

        token.Dispose();
        token.Dispose();
        Assert.Equal(SyncScheduler.LiveInterval, scheduler.NextDelay);
        second.Dispose();
        Assert.Equal(SyncScheduler.Interval, scheduler.NextDelay);
        Assert.Equal(0, scheduler.LiveCount);
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public void A_watching_dialog_is_read_only_pins_comments_and_shows_the_readings_saved_since()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var draft = StoredDraft(unit, "5");
            GlobalConfig.currentUser = AddAccount("senior", AccessLevels.Physicist);
            var scheduler = new SyncScheduler(() => null, TimeProvider.System);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Assignment().Resolved!, draft, true)
            {
                WatchPost = action => action(),
                LiveScheduler = scheduler
            };
            TestSessionEditorViewModel? next = null;
            editor.Replaced += replacement => next = replacement;

            editor.StartWatching("Junior");

            Assert.True(editor.IsWatching);
            Assert.True(editor.IsReadOnly);
            Assert.True(editor.CanPinTestComments);
            Assert.Equal(1, scheduler.LiveCount);

            var stored = TestManager.GetSession(draft.Id!.Value)!;
            stored.Results[0].Inputs["x"] = "7";
            stored.Results[0].ResultValue = 7;
            TestManager.SaveSession(stored);
            var uid = SyncRecordInfo.UidOf(GlobalConfig.ConnectionString, "TestSessions", draft.Id!.Value)!;
            AppSyncNotifier.Instance.RecordsChanged(["TestSessions"], [uid]);

            Assert.NotNull(next);
            Assert.True(next!.IsWatching);
            Assert.Equal("7", next.Tests.Single().Inputs.Single().Readings[0].Value);
            Assert.Equal(1, scheduler.LiveCount);

            next.CancelCommand.Execute(null);
            Assert.Equal(0, scheduler.LiveCount);
        }
    }

    [AvaloniaFact]
    public void Share_live_is_off_until_chosen_and_then_stores_the_draft_as_it_changes()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var scheduler = new SyncScheduler(() => null, TimeProvider.System);
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Assignment().Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Junior", Assignment()), false)
            {
                LiveScheduler = scheduler
            };
            editor.Tests.Single().Inputs.Single().Readings[0].Value = "5";

            Assert.False(editor.ShareLive);
            editor.ShareDraftNow();
            Assert.Empty(TestManager.GetSessions(unit.id!.Value));

            editor.ShareLive = true;
            Assert.Single(TestManager.GetSessions(unit.id!.Value));
            Assert.Equal(1, scheduler.LiveCount);

            editor.Tests.Single().Inputs.Single().Readings[0].Value = "6";
            editor.ShareDraftNow();
            Assert.Equal("6", TestManager.GetSession(TestManager.GetSessions(unit.id!.Value).Single().Id!.Value)!.Results[0].Inputs["x"]);

            editor.ShareLive = false;
            Assert.Equal(0, scheduler.LiveCount);
        }
    }
}
