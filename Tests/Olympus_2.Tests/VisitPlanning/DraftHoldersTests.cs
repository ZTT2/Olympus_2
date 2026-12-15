using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Q69 and D306: whoever held a draft never decides its review, also after it was handed back.</summary>
public class DraftHoldersTests
{
    private static readonly DateTime Now = DateTime.Now;

    private static int Draft(Units unit, User holder)
    {
        GlobalConfig.currentUser = holder;
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = new DateTime(2026, 12, 14), TestType = TestSession.TestTypes[0], Physicist = holder.DisplayName,
            Status = TestSession.Draft, Results = { new Models.Testing.TestResult { TestId = "a", TestName = "A", Status = TestStatus.Pass, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }

    private static void Complete(int id, User by, string? physicist = null)
    {
        GlobalConfig.currentUser = by;
        var session = TestManager.GetSession(id)!;
        session.Status = TestSession.Complete;
        if (physicist is not null) session.Physicist = physicist;
        TestManager.SaveSession(session);
    }

    /// <summary>A request written before the rule (or pulled from an older app), so that the decision itself is checked.</summary>
    private static void Asked(int id, User by, User of) =>
        Db.Execute("INSERT INTO TestReviews (SessionID, ContentHash, State, RequestedByUserID, RequestedToUserID, RequestedDate, Supervised) VALUES ($s, 'c1:x', 'Requested', $b, $o, $d, 0)",
            ("$s", id), ("$b", by.UserId), ("$o", of.UserId), ("$d", ReviewWrites.Stamp(Now.AddHours(-2))));

    private static void NeverDecides(int id, User asker, User holder)
    {
        GlobalConfig.currentUser = asker;
        Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Request(id, holder.UserId!.Value, Now));
        Asked(id, asker, holder);
        GlobalConfig.currentUser = holder;
        Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Approve(id, null, Now));
        Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Return(id, "Look again", Now));
        Assert.DoesNotContain(TestReviews.ForSession(id), r => r.IsApproved || r.IsReturned);
    }

    [Fact]
    public void The_account_a_draft_was_handed_to_never_decides_its_review()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho"), kim = PlanningTestData.Account("kim", "Kim", "Park");
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, dana);
        DraftHandover.HandOver(id, lee.UserId!.Value, null, dana);
        Complete(id, lee);
        NeverDecides(id, dana, lee);

        Db.Execute("DELETE FROM TestReviews");
        GlobalConfig.currentUser = lee;
        Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Request(id, dana.UserId!.Value, Now));   // nor the account that started it
        TestReviews.Request(id, kim.UserId!.Value, Now);
        GlobalConfig.currentUser = kim;
        TestReviews.Approve(id, null, Now);
        Assert.True(TestReviews.Standing(id).Latest!.IsApproved);
    }

    [Fact]
    public void A_draft_handed_there_and_back_still_names_both_holders()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, dana);
        DraftHandover.HandOver(id, lee.UserId!.Value, null, dana);
        GlobalConfig.currentUser = lee;
        DraftHandover.HandOver(id, dana.UserId!.Value, null, lee);
        Complete(id, dana);
        Assert.Equal("Dana Reyes", TestManager.GetSession(id)!.Physicist);
        NeverDecides(id, dana, lee);
    }

    [Fact]
    public void Undo_keeps_the_colleague_among_the_holders()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, dana);
        DraftHandover.TakeBack(DraftHandover.HandOver(id, lee.UserId!.Value, null, dana), dana);
        Complete(id, dana);
        NeverDecides(id, dana, lee);
    }

    [Fact]
    public void A_supervisor_who_put_their_own_name_on_a_trainees_draft_does_not_review_it()
    {
        using var db = TestDatabase.Create();
        User sam = PlanningTestData.Account("sam", "Sam", "Boss"), tia = PlanningTestData.Account("tia", "Tia", "New", AccessLevels.Trainee);
        GlobalConfig.currentUser = PlanningTestData.Admin;
        tia.SupervisorId = sam.UserId;
        UserManager.UpdateUser(tia);
        tia = UserManager.GetUser(tia.UserId!.Value)!;
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, tia);
        GlobalConfig.currentUser = sam;
        var session = TestManager.GetSession(id)!;
        session.Physicist = sam.DisplayName;
        TestManager.SaveSession(session);

        // The trainee's test can't go to this supervisor any more: it says so and stays a draft.
        Assert.ThrowsAny<InvalidOperationException>(() => Complete(id, tia));
        Assert.Equal(TestSession.Draft, TestManager.GetSession(id)!.Status);
        Asked(id, tia, sam);
        Db.Execute("UPDATE TestSessions SET Status = 'Complete' WHERE ID = $id", ("$id", id));
        GlobalConfig.currentUser = sam;
        Assert.ThrowsAny<InvalidOperationException>(() => TestReviews.Approve(id, null, Now));
    }

    [Fact]
    public void The_dialog_offers_no_former_holder_as_a_reviewer()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho"), kim = PlanningTestData.Account("kim", "Kim", "Park");
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, dana);
        DraftHandover.TakeBack(DraftHandover.HandOver(id, lee.UserId!.Value, null, dana), dana);
        Complete(id, dana);
        var offered = TestReviews.Reviewers(id, ReviewerRule.PeerReview, dana, UserManager.GetUsers()).Select(u => u.UserId).ToList();
        Assert.Contains(kim.UserId, offered);
        Assert.DoesNotContain(lee.UserId, offered);
    }

    /// <summary>A signature and an approval made before the column existed stay valid: neither covers the holders.</summary>
    [Fact]
    public void The_holders_change_no_content_hash_and_no_signature()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var (_, unit) = db.AddSiteAndUnit();
        var id = Draft(unit, dana);
        string? Hash()
        {
            using var connection = Db.Open();
            using SqliteTransaction transaction = connection.BeginTransaction();
            return TestReviews.ContentHash(transaction, id);
        }

        var before = Hash();
        DraftHandover.HandOver(id, lee.UserId!.Value, null, dana);
        Assert.Equal(before, Hash());
    }
}
