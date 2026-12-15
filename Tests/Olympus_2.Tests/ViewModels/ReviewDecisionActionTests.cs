using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Approve and Return with Comments for what is In review: a test session waiting for its peer review (D306) and a shielding
/// design whose status is In Review. The reviewer decides through the view model commands; anyone a rule keeps from deciding
/// sees the actions turned off with the rule as the reason; the right-click menus carry the entries.
/// </summary>
public class ReviewDecisionActionTests
{
    private static readonly DateTime Day = new(2026, 11, 2);
    private static readonly DateTime At = new(2026, 11, 3, 9, 0, 0);

    private static void SignIn(User user) => GlobalConfig.currentUser = UserManager.GetUser(user.UserId)!;

    /// <summary>A completed test by "author" that waits for the review of "peer" (the practice asks a review of every test).</summary>
    private static (User Author, User Peer, int SessionId) WaitingTest(Units unit)
    {
        var author = TestUsers.AddAccount("author", AccessLevels.Physicist);
        var peer = TestUsers.AddAccount("peer", AccessLevels.Physicist);
        TestReviews.SaveRule(PeerReviewRule.AllTests);
        SignIn(author);
        var id = TestingTestData.CompleteSession(unit, Day).Id!.Value;
        TestReviews.Request(id, peer.UserId!.Value, At);
        return (author, peer, id);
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

    [AvaloniaFact]
    public void The_reviewer_approves_a_waiting_test_through_Review_and_the_testing_dialog()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var (_, peer, id) = WaitingTest(unit);
                SignIn(peer);
                var testing = TestResults(unit, site, id);

                Assert.True(testing.IsSelectedInReview);
                Assert.True(testing.CanDecideSelectedReview);
                testing.ReviewTestCommand.Execute(null);

                var editor = Assert.IsType<TestSessionEditorViewModel>(testing.OpenedEditor);
                Assert.True(editor.IsReviewing);
                Assert.False(editor.ShowReviewBlocked);
                Assert.Contains("checklist", editor.ApproveReviewTip);   // Approve waits for the checklist, and says so
                foreach (var check in editor.ReviewChecklist) check.IsChecked = true;
                Assert.DoesNotContain("checklist", editor.ApproveReviewTip);
                editor.ReviewComment = "Looks right";
                editor.ApproveReviewCommand.Execute(null);

                var latest = TestReviews.Standing(id).Latest!;
                Assert.True(latest.IsApproved);
                Assert.Equal("Looks right", latest.Comment);
                Assert.Contains(AuditTrail.For("TestSession", id.ToString()), e => e.Field == "Review" && e.NewValue!.StartsWith("Approved by"));
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    /// <summary>
    /// Q69: the author saves a test that waits for a review as a draft again and hands it to the reviewer, who works on it and completes
    /// it. The reviewer may not decide any more, so the review can be asked of somebody else; the draft opens for editing.
    /// </summary>
    [AvaloniaFact]
    public void A_waiting_review_whose_reviewer_took_the_draft_over_can_be_asked_of_another_physicist()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var third = TestUsers.AddAccount("third", AccessLevels.Physicist);
                var (author, peer, id) = WaitingTest(unit);
                Db.Execute("UPDATE TestSessions SET Physicist = $p WHERE ID = $id", ("$p", author.DisplayName), ("$id", id));
                SignIn(author);
                Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Request(id, third.UserId!.Value, At));   // the reviewer may still decide
                var testing = TestResults(unit, site, id);
                Assert.False(testing.CanRequestReview);
                testing.OpenTestCommand.Execute(null);
                testing.OpenedEditor!.SaveDraftCommand.Execute(null);
                Assert.Equal(TestSession.Draft, TestManager.GetSession(id)!.Status);
                DraftHandover.HandOver(id, peer.UserId!.Value, null, author);

                SignIn(peer);
                testing = TestResults(unit, site, id);
                Assert.False(testing.OpensReadOnly(testing.SelectedSession));
                testing.OpenTestCommand.Execute(null);
                Assert.False(testing.OpenedEditor!.IsReviewing || testing.OpenedEditor.ShowReviewBlocked || testing.OpenedEditor.IsReadOnly);
                Assert.Contains("worked on this test", testing.OpenedEditor.ReviewNote);
                var session = TestManager.GetSession(id)!;
                session.Status = TestSession.Complete;
                TestManager.SaveSession(session);
                Assert.Empty(TestReviews.ForReviewer(peer.UserId!.Value));

                testing = TestResults(unit, site, id);
                Assert.False(testing.IsSelectedInReview);
                Assert.True(testing.CanRequestReview);
                Assert.Contains("worked on this test", testing.ReviewText);
                Assert.Contains("Request Review…", testing.SignTip);
                TestReviews.Request(id, third.UserId!.Value, At.AddHours(1));
                Assert.Equal(third.UserId, TestReviews.Standing(id).Latest!.RequestedToId);

                SignIn(third);
                Assert.Single(TestReviews.ForReviewer(third.UserId!.Value));
                Assert.True(TestResults(unit, site, id).CanDecideSelectedReview);
                TestReviews.Approve(id, null, At.AddHours(2));
                Assert.True(TestReviews.Standing(id).Latest!.IsApproved);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_author_of_a_waiting_test_sees_the_actions_turned_off_with_the_self_review_rule()
    {
        var (db, site, unit) = TestUsers.Setup();
        using (db)
        {
            try
            {
                var (author, _, id) = WaitingTest(unit);
                SignIn(author);
                var testing = TestResults(unit, site, id);

                Assert.True(testing.IsSelectedInReview);   // shown, not hidden
                Assert.False(testing.CanDecideSelectedReview);
                Assert.Contains(TestReviews.SelfReviewMessage, testing.DecideReviewTip);
                Assert.Contains("peer", testing.DecideReviewTip);
                testing.ReviewTestCommand.Execute(null);
                Assert.Null(testing.OpenedEditor);

                testing.OpenTestCommand.Execute(null);
                var editor = Assert.IsType<TestSessionEditorViewModel>(testing.OpenedEditor);
                Assert.False(editor.IsReviewing);
                Assert.True(editor.ShowReviewBlocked);
                Assert.Contains(TestReviews.SelfReviewMessage, editor.ReviewBlockedReason);

                // A third physicist: the review was asked of someone else.
                TestUsers.SignInAsAdmin();
                SignIn(TestUsers.AddAccount("bystander", AccessLevels.Physicist));
                var other = TestResults(unit, site, id);
                Assert.False(other.CanDecideSelectedReview);
                Assert.Equal("Who reviews: Peer review. This review was asked of peer. Only they can approve or return it.", other.DecideReviewTip);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    private static (Sites Site, Units Unit, int DesignId) InReviewDesign(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = ShieldingManager.InReviewStatus, DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        return (site, unit, id);
    }

    [AvaloniaFact]
    public void An_in_review_design_is_approved_from_the_editor_header_and_the_audit_keeps_the_comment()
    {
        using var db = TestDatabase.Create();
        var (site, unit, id) = InReviewDesign(db);
        var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.View, ShieldingManager.GetDesign(id));
        try
        {
            Assert.True(editor.ShowReviewDecision);
            Assert.True(editor.ApproveDesignCommand.CanExecute(null));
            string? decided = null;
            editor.ReviewDecided = message => decided = message;

            editor.ApproveDesignCommand.Execute(null);
            var dialog = Assert.IsType<DesignReviewDecisionViewModel>(editor.ReviewDecision);
            dialog.Comment = "Checked against NCRP 147";
            dialog.DecideCommand.Execute(null);

            Assert.Null(dialog.ValidationMessage);
            Assert.Equal("Shielding design approved", decided);
            Assert.Equal(ShieldingManager.ApprovedStatus, ShieldingManager.GetDesign(id)!.Status);
            var audit = Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()), e => e.Field == "Status" && e.Action == AuditTrail.Changed);
            Assert.Equal(ShieldingManager.InReviewStatus, audit.OldValue);
            Assert.Equal("Approved (comment: Checked against NCRP 147)", audit.NewValue);

            Assert.Throws<InvalidOperationException>(() => ShieldingManager.ApproveDesign(id, null));   // only an In Review design
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Return_with_comments_needs_a_comment_and_takes_the_design_back_to_draft()
    {
        using var db = TestDatabase.Create();
        var (site, unit, id) = InReviewDesign(db);
        var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.View, ShieldingManager.GetDesign(id));
        try
        {
            editor.ReturnDesignWithCommentsCommand.Execute(null);
            var dialog = Assert.IsType<DesignReviewDecisionViewModel>(editor.ReviewDecision);
            dialog.DecideCommand.Execute(null);
            Assert.Equal(ShieldingManager.ReturnNeedsCommentMessage, dialog.CommentError);
            Assert.Equal(ShieldingManager.InReviewStatus, ShieldingManager.GetDesign(id)!.Status);

            dialog.Comment = "The north wall needs a source";
            dialog.DecideCommand.Execute(null);

            Assert.Equal("Draft", ShieldingManager.GetDesign(id)!.Status);
            Assert.False(editor.ShowReviewDecision);   // without a page the editor reloads the stored design
            var audit = Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()), e => e.Field == "Status" && e.Action == AuditTrail.Changed);
            Assert.Contains("The north wall needs a source", audit.NewValue);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_shielding_page_shows_the_decision_for_an_in_review_design_and_turns_it_off_with_the_reason()
    {
        using var db = TestDatabase.Create();
        try
        {
            GlobalConfig.currentUser = new User { UserId = 1, Username = "phys", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
            var page = new ShieldingViewModel();
            page.DesignStatus = ShieldingManager.InReviewStatus;
            Assert.True(page.IsDesignInReview);
            Assert.True(page.CanDecideDesignReview);
            page.DesignStatus = "Draft";
            Assert.False(page.IsDesignInReview);

            GlobalConfig.currentUser = new User { UserId = 2, Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client };
            page.DesignStatus = ShieldingManager.InReviewStatus;
            Assert.True(page.IsDesignInReview);
            Assert.False(page.CanDecideDesignReview);
            Assert.False(page.ApproveDesignCommand.CanExecute(null));
            Assert.Contains("Only a physicist or an administrator", page.ApproveDesignTip);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_right_click_menus_carry_approve_and_return_with_comments()
    {
        var views = Path.Combine(RepoRoot.Find(), "Views");
        var shielding = File.ReadAllText(Path.Combine(views, "ShieldingView.axaml"));
        Assert.Equal(3, Count(shielding, "Command=\"{Binding ApproveDesignCommand}\""));
        Assert.Equal(3, Count(shielding, "Command=\"{Binding ReturnDesignWithCommentsCommand}\""));

        var testResults = File.ReadAllText(Path.Combine(views, "UnitTestingPanel.axaml"));
        var menu = testResults[testResults.IndexOf("<TreeDataGrid.ContextMenu>", StringComparison.Ordinal)..];
        Assert.Contains("Header=\"Approve…\"", menu);
        Assert.Contains("Header=\"Return with Comments…\"", menu);
        Assert.Contains("ToolTip.Tip=\"{Binding DecideReviewTip}\" ToolTip.ShowOnDisabled=\"True\"", menu);

        var editor = File.ReadAllText(Path.Combine(views, "ShieldingDesignEditorView.axaml"));
        Assert.Contains("Command=\"{Binding ApproveDesignCommand}\"", editor);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}
