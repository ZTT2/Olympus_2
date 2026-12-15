using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// D326: the reviewer rule "Who reviews" beside "Peer review before signing": Self-approval (the author approves its own
/// test, recorded as Self-approved; never a trainee's test), Peer review (today's rules) and Senior reviewers (only accounts an
/// administrator marked as senior reviewers are asked and decide). Model, Request Review dialog and Test Results tab.
/// </summary>
public class ReviewerRuleTests
{
    private static readonly DateTime Day = new(2026, 11, 2);
    private static readonly DateTime At = new(2026, 11, 3, 9, 0, 0);

    private static void SignIn(User user) => GlobalConfig.currentUser = UserManager.GetUser(user.UserId)!;

    /// <summary>Marks or unmarks a senior reviewer, as an administrator in the user editor does.</summary>
    private static void MarkSenior(User user, bool senior)
    {
        TestUsers.SignInAsAdmin();
        var stored = UserManager.GetUser(user.UserId)!;
        stored.SeniorReviewer = senior;
        UserManager.UpdateUser(stored);
    }

    private static UnitTestingViewModel TestResults(Units unit, Sites site, int sessionId)
    {
        var dialog = new DialogManager();
        dialog.Register<Olympus_2.Views.TestSessionEditorView, TestSessionEditorViewModel>();
        var testing = new UnitTestingViewModel(dialog, readOnly: false, (_, _, _) => { });
        testing.Load(unit, site);
        testing.SelectedSession = testing.Sessions.Single(s => s.Id == sessionId);
        return testing;
    }

    [Fact]
    public void The_reviewer_rule_is_peer_review_by_default_admin_only_and_audited()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            try
            {
                Assert.Equal(ReviewerRule.PeerReview, TestReviews.ReadReviewerRule());
                foreach (var rule in Enum.GetValues<ReviewerRule>()) Assert.Equal(rule, TestReviews.ParseReviewerRule(TestReviews.Text(rule)));
                Assert.Equal(ReviewerRule.PeerReview, TestReviews.ParseReviewerRule("nonsense"));

                TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
                Assert.Equal(ReviewerRule.SeniorReviewers, TestReviews.ReadReviewerRule());
                Assert.Contains(AuditTrail.For("Setting", TestReviews.ReviewerRuleKey), e => e.OldValue == "Peer review" && e.NewValue == "Senior reviewers");

                SignIn(TestUsers.AddAccount("phys", AccessLevels.Physicist));
                Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SaveReviewerRule(ReviewerRule.SelfApproval));
                Assert.Equal(ReviewerRule.SeniorReviewers, TestReviews.ReadReviewerRule());
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Under_self_approval_the_author_approves_its_own_test_and_it_shows_as_self_approved()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                SignIn(author);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;

                // Peer review (the default): no self-approval.
                Assert.Equal(TestReviews.SelfApprovalOffMessage,
                    Assert.Throws<InvalidOperationException>(() => TestReviews.SelfApprove(id, null, At)).Message);

                TestUsers.SignInAsAdmin();
                TestReviews.SaveReviewerRule(ReviewerRule.SelfApproval);
                SignIn(author);
                Assert.Contains("approve it yourself", TestReviews.SignBlocker(TestManager.GetSession(id)!));
                TestUsers.SignInAsAdmin();
                SignIn(TestUsers.AddAccount("other", AccessLevels.Physicist));
                Assert.Equal(TestReviews.NotAuthorSelfApprovalMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SelfApprove(id, null, At)).Message);   // not its author
                Assert.False(TestReviews.CanSelfApprove(id, GlobalConfig.currentUser!));
                SignIn(author);
                Assert.True(TestReviews.CanSelfApprove(id, GlobalConfig.currentUser!));
                Assert.True(TestReviews.CanSelfApprove(ReviewerRule.SelfApproval, GlobalConfig.currentUser, TestReviews.Standing(id)));
                TestReviews.SelfApprove(id, "Solo practice", At);

                var standing = TestReviews.Standing(id);
                Assert.True(standing.Latest!.IsSelfApproved);
                Assert.Equal((author.UserId, author.UserId, (int?)null), (standing.Latest.RequestedById, standing.Latest.RequestedToId, standing.Latest.RequestId));
                Assert.Null(TestReviews.SignBlocker(TestManager.GetSession(id)!));
                var session = TestManager.GetSession(id)!;
                session.Review = standing;
                Assert.Equal("Self-approved", session.ReviewDisplay);
                Assert.Equal("author (self-approved)", ReportContextBuilder.ReviewOf(id)!.ReviewedBy);
                Assert.Contains(AuditTrail.For("TestSession", id.ToString()), e => e.Field == "Review" && e.NewValue == "Self-approved by author: Solo practice");

                // A later change clears it like any approval; the author approves again and signs.
                session.Notes = "Changed";
                TestManager.SaveSession(session);
                Assert.Contains("changed after it was approved", TestReviews.SignBlocker(TestManager.GetSession(id)!));
                TestReviews.SelfApprove(id, null, At.AddHours(1));
                TestManager.Sign(id, "Author", "PhD");
                Assert.True(TestManager.GetSession(id)!.IsSigned);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void A_trainees_test_is_never_self_approved_and_a_waiting_review_is_never_bypassed()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var supervisor = TestUsers.AddAccount("super", AccessLevels.Physicist);
                var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
                var trainee = TestUsers.AddAccount("trainee", AccessLevels.Trainee);
                trainee.SupervisorId = supervisor.UserId;
                UserManager.UpdateUser(trainee);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                TestReviews.SaveReviewerRule(ReviewerRule.SelfApproval);

                SignIn(trainee);
                var traineeTest = TestingTestData.CompleteSession(unit, Day).Id!.Value;   // goes to the supervisor
                Assert.Equal(TestReviews.TraineeSelfApprovalMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SelfApprove(traineeTest, null, At)).Message);
                SignIn(supervisor);
                Assert.False(TestReviews.CanSelfApprove(ReviewerRule.SelfApproval, GlobalConfig.currentUser, TestReviews.Standing(traineeTest)));
                Assert.Equal(TestReviews.TraineeSelfApprovalMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SelfApprove(traineeTest, null, At)).Message);
                TestReviews.Approve(traineeTest, null, At);   // the supervisor's own review stays possible
                Assert.Equal(TestReviews.TraineeSelfApprovalMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SelfApprove(traineeTest, null, At.AddHours(1))).Message);

                SignIn(supervisor);
                var own = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                TestReviews.Request(own, peer.UserId!.Value, At);
                Assert.Contains("waiting for review by peer", Assert.Throws<InvalidOperationException>(() => TestReviews.SelfApprove(own, null, At)).Message);
                Assert.Equal(TestReviews.SelfReviewMessage, Assert.Throws<InvalidOperationException>(() => TestReviews.Approve(own, null, At)).Message);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Under_senior_reviewers_only_marked_accounts_are_asked_and_decide_and_a_trainee_still_asks_its_supervisor()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
                var senior = TestUsers.AddAccount("senior", AccessLevels.Physicist);
                var trainee = TestUsers.AddAccount("trainee", AccessLevels.Trainee);
                trainee.SupervisorId = peer.UserId;
                UserManager.UpdateUser(trainee);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
                MarkSenior(senior, true);
                Assert.True(UserManager.GetUser(senior.UserId)!.IsSeniorReviewer);
                Assert.Contains(AuditTrail.For("User", senior.UserId!.Value.ToString()), e => e.Field == "SeniorReviewer" && e.NewValue == "Yes");

                // A senior reviewer can't mark itself, or unmark itself.
                SignIn(senior);
                var self = UserManager.GetUser(senior.UserId)!;
                self.SeniorReviewer = false;
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(self));

                SignIn(author);
                Assert.Equal(new[] { "senior" }, TestReviews.Reviewers(ReviewerRule.SeniorReviewers, GlobalConfig.currentUser!, UserManager.GetUsers()).Select(u => u.Username));
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                Assert.Contains("senior reviewer", TestReviews.SignBlocker(TestManager.GetSession(id)!));
                Assert.Contains(TestReviews.NotSeniorReviewerMessage,
                    Assert.Throws<InvalidOperationException>(() => TestReviews.Request(id, peer.UserId!.Value, At)).Message);
                TestReviews.Request(id, senior.UserId!.Value, At);

                // Unmarked after it was asked: the review waits for a senior reviewer, and says so.
                MarkSenior(senior, false);
                SignIn(senior);
                Assert.Equal(TestReviews.NotSeniorReviewerMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(id, null, At.AddHours(1))).Message);
                MarkSenior(senior, true);
                SignIn(senior);
                TestReviews.Approve(id, null, At.AddHours(1));
                Assert.Null(TestReviews.SignBlocker(TestManager.GetSession(id)!));

                // A trainee's test goes to its (not senior) supervisor, who decides it.
                SignIn(trainee);
                var traineeTest = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                Assert.Equal(peer.UserId, TestReviews.Standing(traineeTest).Latest!.RequestedToId);
                SignIn(peer);
                TestReviews.Approve(traineeTest, null, At);
                Assert.True(TestReviews.Standing(traineeTest).Latest!.IsApproved);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Expired_senior_cannot_decide()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                var senior = TestUsers.AddAccount("senior", AccessLevels.Physicist);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
                MarkSenior(senior, true);
                SignIn(author);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                TestReviews.Request(id, senior.UserId!.Value, At);

                // Its access ended yesterday: no longer counted as a senior reviewer.
                TestUsers.SignInAsAdmin();
                var stored = UserManager.GetUser(senior.UserId)!;
                stored.ActiveUntil = DateTime.Today.AddDays(-1);
                UserManager.UpdateUser(stored);
                SignIn(senior);
                Assert.Equal(TestReviews.NotSeniorReviewerMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(id, null, At.AddHours(1))).Message);

                TestUsers.SignInAsAdmin();
                stored = UserManager.GetUser(senior.UserId)!;
                stored.ActiveUntil = DateTime.Today;
                UserManager.UpdateUser(stored);
                SignIn(senior);
                TestReviews.Approve(id, null, At.AddHours(1));
                Assert.True(TestReviews.Standing(id).Latest!.IsApproved);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Author_cannot_decide_review_of_own_session()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                SignIn(author);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;

                // Another physicist asks the author about the author's own test: refused (Q69), and a request stored before that
                // rule is still not the author's to decide.
                SignIn(peer);
                Assert.Equal(TestReviews.HolderReviewMessage,
                    Assert.Throws<InvalidOperationException>(() => TestReviews.Request(id, author.UserId!.Value, At)).Message);
                Olympus_2.Data.Db.Execute("INSERT INTO TestReviews (SessionID, State, RequestedByUserID, RequestedToUserID, RequestedDate, Supervised) VALUES ($s, 'Requested', $b, $t, $d, 0)",
                    ("$s", id), ("$b", peer.UserId), ("$t", author.UserId), ("$d", Olympus.Sync.Contracts.ReviewWrites.Stamp(At)));
                SignIn(author);
                Assert.Equal(TestReviews.SelfReviewMessage,
                    Assert.Throws<InvalidOperationException>(() => TestReviews.Approve(id, null, At.AddHours(1))).Message);
                Assert.True(TestReviews.Standing(id).Latest!.IsRequested);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [Fact]
    public void Trainee_cannot_request_review_of_others_session()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var supervisor = TestUsers.AddAccount("super", AccessLevels.Physicist);
                var trainee = TestUsers.AddAccount("trainee", AccessLevels.Trainee);
                trainee.SupervisorId = supervisor.UserId;
                UserManager.UpdateUser(trainee);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                SignIn(supervisor);
                var others = TestingTestData.CompleteSession(unit, Day).Id!.Value;

                SignIn(trainee);
                Assert.Equal(TestReviews.TraineeOthersTestMessage,
                    Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Request(others, supervisor.UserId!.Value, At)).Message);
                Assert.Null(TestReviews.Standing(others).Latest);
                var own = TestingTestData.CompleteSession(unit, Day).Id!.Value;   // asks its supervisor on completion
                Assert.Equal(supervisor.UserId, TestReviews.Standing(own).Latest!.RequestedToId);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Request_review_offers_approve_it_myself_under_self_approval_and_names_the_rule_when_nobody_else_is_senior()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                TestReviews.SaveReviewerRule(ReviewerRule.SelfApproval);
                SignIn(author);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;

                var testing = TestResults(unit, site, id);
                Assert.True(testing.CanRequestReview);
                Assert.Contains("Self-approval", testing.SignTip);
                testing.RequestReviewCommand.Execute(null);
                var requester = Assert.IsType<RequestReviewViewModel>(testing.ReviewRequester);
                Assert.True(requester.CanSelfApprove);
                Assert.StartsWith("Who reviews: Self-approval", requester.Lead);
                requester.ApproveMyself = true;
                Assert.Equal("Approve", requester.PrimaryText);
                requester.Comment = "Checked twice";
                requester.RequestCommand.Execute(null);
                Assert.Null(requester.ValidationMessage);
                Assert.True(TestReviews.Standing(id).Latest!.IsSelfApproved);

                // Senior reviewers, and the author is the only senior reviewer: the dialog names the rule.
                MarkSenior(author, true);
                TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
                SignIn(author);
                var next = TestingTestData.CompleteSession(unit, Day.AddDays(1)).Id!.Value;
                var again = TestResults(unit, site, next);
                again.RequestReviewCommand.Execute(null);
                var seniorOnly = Assert.IsType<RequestReviewViewModel>(again.ReviewRequester);
                Assert.False(seniorOnly.CanSelfApprove);
                Assert.True(seniorOnly.HasNoReviewers);
                Assert.Equal(TestReviews.NoOtherSeniorReviewerMessage, seniorOnly.NoReviewersText);
                seniorOnly.RequestCommand.Execute(null);
                Assert.Equal(TestReviews.NoOtherSeniorReviewerMessage, seniorOnly.ValidationMessage);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_turned_off_review_actions_name_the_active_reviewer_rule()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
                var senior = TestUsers.AddAccount("senior", AccessLevels.Physicist);
                TestReviews.SaveRule(PeerReviewRule.AllTests);
                TestReviews.SaveReviewerRule(ReviewerRule.SeniorReviewers);
                MarkSenior(senior, true);
                SignIn(author);
                var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
                TestReviews.Request(id, senior.UserId!.Value, At);

                Assert.Contains("Who reviews: Senior reviewers.", TestResults(unit, site, id).DecideReviewTip);   // the author

                SignIn(senior);
                Assert.True(TestResults(unit, site, id).CanDecideSelectedReview);

                MarkSenior(senior, false);   // unmarked while the review waits
                SignIn(senior);
                var unmarked = TestResults(unit, site, id);
                Assert.False(unmarked.CanDecideSelectedReview);
                Assert.StartsWith(TestReviews.NotSeniorReviewerMessage, unmarked.DecideReviewTip);

                TestUsers.SignInAsAdmin();
                TestReviews.SaveReviewerRule(ReviewerRule.SelfApproval);
                SignIn(author);
                Assert.StartsWith("Who reviews: Self-approval. You asked senior", TestResults(unit, site, id).DecideReviewTip);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
