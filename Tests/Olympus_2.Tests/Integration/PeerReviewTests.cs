using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// D306: the peer review before signing (Request Review…, Approve, Return with comments, an edit clearing the approval) and
/// supervised trainee testing (a trainee saves Draft and Complete tests, its supervisor reviews and a physicist signs).
/// </summary>
public class PeerReviewTests
{
    private static readonly DateTime Day = new(2026, 11, 2);
    private static readonly DateTime At = new(2026, 11, 3, 9, 0, 0);

    private static void SignIn(User user) => GlobalConfig.currentUser = UserManager.GetUser(user.UserId)!;

    private static void SignInAsAdmin() => TestUsers.SignInAsAdmin();

    /// <summary>A trainee account supervised by <paramref name="supervisor"/>, saved by the administrator signed in.</summary>
    private static User AddTrainee(User? supervisor)
    {
        var trainee = TestUsers.AddAccount("trainee", AccessLevels.Trainee);
        trainee.SupervisorId = supervisor?.UserId;
        UserManager.UpdateUser(trainee);
        return UserManager.GetUser(trainee.UserId)!;
    }

    [Fact]
    public void A_required_review_is_requested_returned_and_approved_and_only_an_approval_of_the_stored_version_signs()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
            var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
            var bystander = TestUsers.AddAccount("bystander", AccessLevels.Physicist);
            TestReviews.SaveRule(PeerReviewRule.AllTests);
            SignIn(author);
            var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;

            Assert.Contains("needs a peer review", TestReviews.SignBlocker(TestManager.GetSession(id)!));
            Assert.Throws<InvalidOperationException>(() => TestManager.Sign(id, "Author", "PhD"));
            Assert.Equal(TestReviews.SelfReviewMessage,
                Assert.Throws<InvalidOperationException>(() => TestReviews.Request(id, author.UserId!.Value, At)).Message);
            Assert.Throws<InvalidOperationException>(() => TestReviews.Request(id, -1, At));   // nobody who may sign

            TestReviews.Request(id, peer.UserId!.Value, At);
            Assert.True(TestReviews.Standing(id).Latest!.IsRequested);
            Assert.Throws<InvalidOperationException>(() => TestReviews.Request(id, bystander.UserId!.Value, At));   // one at a time
            Assert.Contains("waiting for review by peer", TestReviews.SignBlocker(TestManager.GetSession(id)!));
            Assert.Equal(TestReviews.SelfReviewMessage,
                Assert.Throws<InvalidOperationException>(() => TestReviews.Approve(id, null, At.AddHours(1))).Message);   // the author

            SignIn(bystander);
            Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(id, null, At.AddHours(1)));
            Assert.Empty(TestReviews.ForReviewer(bystander.UserId!.Value));

            SignIn(peer);
            var waiting = Assert.Single(TestReviews.ForReviewer(peer.UserId!.Value));
            Assert.Equal((id, "author"), (waiting.SessionId, waiting.RequestedByName));
            Assert.Throws<ArgumentException>(() => TestReviews.Return(id, " ", At.AddHours(1)));
            TestReviews.Return(id, "Check the kVp readings", At.AddHours(1));
            var returned = TestReviews.Standing(id).Latest!;
            Assert.True(returned.IsReturned);
            Assert.Equal("Check the kVp readings", returned.Comment);
            Assert.Contains("returned this test", TestReviews.SignBlocker(TestManager.GetSession(id)!));
            Assert.Empty(TestReviews.ForReviewer(peer.UserId!.Value));
            Assert.Throws<InvalidOperationException>(() => TestReviews.Approve(id, null, At.AddHours(2)));   // nothing waiting

            SignIn(author);
            TestManager.SaveSession(TestManager.GetSession(id)!);   // the author changes it
            TestReviews.Request(id, peer.UserId!.Value, At.AddHours(2));
            SignIn(peer);
            TestReviews.Approve(id, "Looks right", At.AddHours(3));
            Assert.Null(TestReviews.SignBlocker(TestManager.GetSession(id)!));

            SignIn(author);
            TestManager.SaveSession(TestManager.GetSession(id)!);   // an edit after the approval clears it
            Assert.Contains("changed after it was approved", TestReviews.SignBlocker(TestManager.GetSession(id)!));
            Assert.Throws<InvalidOperationException>(() => TestManager.Sign(id, "Author", "PhD"));
            Assert.True(TestReviews.NeedsRequest(PeerReviewRule.AllTests, TestManager.GetSession(id)!, TestReviews.Standing(id)));

            TestReviews.Request(id, peer.UserId!.Value, At.AddHours(4));
            SignIn(peer);
            TestReviews.Approve(id, null, At.AddHours(5));
            SignIn(author);
            TestManager.Sign(id, "Author", "PhD");
            Assert.True(TestManager.GetSession(id)!.IsSigned);
            Assert.Empty(TestReviews.ForReviewer(peer.UserId!.Value));

            var review = ReportContextBuilder.ReviewOf(id)!;
            Assert.Equal(("peer", At.AddHours(5), null), (review.ReviewedBy, review.ReviewedDate, review.TestedBy));
            using var connection = Db.Open();
            Assert.True(Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE Field = 'Review'") >= 6);
        }
    }

    [Fact]
    public void The_practice_rule_is_off_by_default_admin_only_and_failed_only_asks_for_failed_tests()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            Assert.Equal(PeerReviewRule.Off, TestReviews.ReadRule());
            foreach (var rule in Enum.GetValues<PeerReviewRule>()) Assert.Equal(rule, TestReviews.Parse(TestReviews.Text(rule)));
            Assert.Equal(PeerReviewRule.Off, TestReviews.Parse("nonsense"));
            Assert.True(TestReviews.IsRequired(PeerReviewRule.FailedTests, TestStatus.Fail));
            Assert.False(TestReviews.IsRequired(PeerReviewRule.FailedTests, TestStatus.Pass));
            Assert.False(TestReviews.IsRequired(PeerReviewRule.Off, TestStatus.Fail));

            var passed = TestingTestData.CompleteSession(unit, Day).Id!.Value;
            var failed = TestingTestData.CompleteSession(unit, Day, scale: 3.0).Id!.Value;
            Assert.Equal(TestStatus.Fail, TestManager.GetSession(failed)!.OverallResult);
            Assert.Equal(2, SiteVisitReport.ToSign(site.SiteID!.Value, Day).Count);   // Off: both sign

            TestReviews.SaveRule(PeerReviewRule.FailedTests);
            Assert.Equal(PeerReviewRule.FailedTests, TestReviews.ReadRule());
            Assert.Equal(passed, Assert.Single(SiteVisitReport.ToSign(site.SiteID!.Value, Day)).Session.Id);   // Sign All leaves the failed test
            Assert.Throws<InvalidOperationException>(() => TestManager.Sign(failed, "Admin", "PhD"));
            TestManager.Sign(passed, "Admin", "PhD");

            SignIn(TestUsers.AddAccount("phys", AccessLevels.Physicist));
            Assert.Throws<UnauthorizedAccessException>(() => TestReviews.SaveRule(PeerReviewRule.Off));
            Assert.Equal(PeerReviewRule.FailedTests, TestReviews.ReadRule());
        }
    }

    [Fact]
    public void A_trainee_tests_only_under_a_physicist_supervisor()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var client = TestUsers.AddAccount("client", AccessLevels.Client);
            var unsupervised = TestUsers.AddAccount("loner", AccessLevels.Trainee);
            unsupervised.SupervisorId = client.UserId;
            Assert.Equal(UserManager.SupervisorRefusal, Assert.Throws<ArgumentException>(() => UserManager.UpdateUser(unsupervised)).Message);
            unsupervised.SupervisorId = unsupervised.UserId;
            Assert.Throws<ArgumentException>(() => UserManager.UpdateUser(unsupervised));

            SignIn(unsupervised);
            Assert.False(ClientAccess.CanTest(GlobalConfig.currentUser));
            Assert.Equal(ClientAccess.UnsupervisedTraineeMessage,
                Assert.Throws<UnauthorizedAccessException>(() => TestingTestData.CompleteSession(unit, Day)).Message);

            SignInAsAdmin();
            var supervisor = TestUsers.AddAccount("super", AccessLevels.Physicist);
            var trainee = AddTrainee(supervisor);
            Assert.Equal(supervisor.UserId, trainee.SupervisorId);
            SignIn(trainee);
            Assert.True(ClientAccess.CanTest(GlobalConfig.currentUser));
            trainee.SupervisorId = null;   // a trainee does not choose its own supervisor
            Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(trainee));
            Assert.Equal(supervisor.UserId, UserManager.GetUser(trainee.UserId)!.SupervisorId);
        }
    }

    [Fact]
    public void A_supervised_trainees_completed_test_goes_to_its_supervisor_and_only_a_physicist_signs_it()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var supervisor = TestUsers.AddAccount("super", AccessLevels.Physicist);
            var other = TestUsers.AddAccount("other", AccessLevels.Physicist);
            var trainee = AddTrainee(supervisor);

            SignIn(trainee);
            var draft = TestingTestData.CompleteSession(unit, Day, status: TestSession.Draft).Id!.Value;
            Assert.Null(TestReviews.Standing(draft).Latest);   // a draft asks nobody
            var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
            var request = TestReviews.Standing(id);
            Assert.True(request is { Supervised: true, Latest: { IsRequested: true } });
            Assert.Equal((supervisor.UserId, "trainee"), (request.Latest!.RequestedToId, request.TestedBy));
            TestManager.SaveSession(TestManager.GetSession(id)!);   // saved again: still the one request
            Assert.Single(TestReviews.ForSession(id));

            Assert.Throws<UnauthorizedAccessException>(() => TestManager.Sign(id, "Trainee", "BSc"));
            Assert.Throws<UnauthorizedAccessException>(() => TestManager.DeleteSession(draft));
            Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(id, null, At));

            SignIn(supervisor);
            Assert.Contains("waiting for review by super", TestReviews.SignBlocker(TestManager.GetSession(id)!));   // rule Off: still reviewed
            Assert.Throws<InvalidOperationException>(() => TestManager.Sign(id, "Super", "PhD"));
            Assert.True(Assert.Single(TestReviews.ForReviewer(supervisor.UserId!.Value)).Supervised);
            SignIn(other);
            Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Approve(id, null, At));
            SignIn(supervisor);
            TestReviews.Approve(id, null, At);
            TestManager.Sign(id, "Super", "PhD");

            SignIn(trainee);
            var signed = TestManager.GetSession(id)!;
            Assert.Equal(ClientAccess.TraineeSignedMessage, Assert.Throws<UnauthorizedAccessException>(() => TestManager.SaveSession(signed)).Message);
            signed.AmendmentReason = "Typo";
            Assert.Throws<UnauthorizedAccessException>(() => TestManager.SaveSession(signed));

            var context = SampleReportContext.Build(unit.Modality!, SampleScenario.Typical) with
            {
                Session = TestManager.GetSession(id)!, Review = ReportContextBuilder.ReviewOf(id)
            };
            Assert.Equal("Tested by trainee · Supervised and signed by Super", SignatureBlock.SupervisedLine(context));
            Assert.Equal("super", ReportTokens.Expand("{review.by}", context));
            // The approval is dated no earlier than the request, which the trainee's save made today.
            Assert.True(context.Review!.ReviewedDate >= TestReviews.ForSession(id).Last().RequestedDate);
            Assert.Equal(context.Review.ReviewedDate.ToString("d"), ReportTokens.Expand("{review.date}", context));
        }
    }

    [Fact]
    public void A_trainee_asks_only_its_supervisor_and_a_returned_test_completed_again_asks_again()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            var supervisor = TestUsers.AddAccount("super", AccessLevels.Physicist);
            var other = TestUsers.AddAccount("other", AccessLevels.Physicist);
            var trainee = AddTrainee(supervisor);
            SignIn(trainee);
            var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;

            SignIn(supervisor);
            TestReviews.Return(id, "Redo the HVL", At);
            SignIn(trainee);
            Assert.Throws<UnauthorizedAccessException>(() => TestReviews.Request(id, other.UserId!.Value, At.AddHours(1)));
            TestManager.SaveSession(TestManager.GetSession(id)!);
            Assert.True(TestReviews.Standing(id).Latest!.IsRequested);
            Assert.Equal(3, TestReviews.ForSession(id).Count);
        }
    }
}
