using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Handing a draft to a colleague (Q69) and the directions links (Q66).</summary>
public class HandOverAndDirectionsTests
{
    private static TestSession Draft(Units unit, User holder, string status = TestSession.Draft)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = new DateTime(2026, 12, 14), TestType = TestSession.TestTypes[0],
            Physicist = holder.DisplayName, Status = status, Results = { new Models.Testing.TestResult { TestId = "a", TestName = "A", Status = TestStatus.Pass, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        return session;
    }

    [Fact]
    public void A_draft_moves_to_the_colleague_with_a_note_and_the_audit_trail_names_both()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var (_, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = dana;
        var id = Draft(unit, dana).Id!.Value;

        var handed = DraftHandover.HandOver(id, lee.UserId!.Value, "HVL is left to do", dana);

        Assert.Empty(OpenDrafts.For(dana));
        Assert.Equal(id, Assert.Single(OpenDrafts.For(lee)).SessionId);
        Assert.Equal(("Dana Reyes", "Lee Cho"), (handed.From, handed.To));
        var entry = Assert.Single(AuditTrail.For("TestSession", id.ToString()), e => e.Field == DraftHandover.AuditField);
        Assert.Equal(("Dana Reyes", "Lee Cho"), (entry.OldValue, entry.NewValue));
        Assert.Contains("HVL is left to do", Assert.Single(RecordComments.MentionsOf(lee, DateTime.Now.AddHours(-1))).Body);   // Lee's notice

        // Dana no longer holds it; Undo works until Lee saves.
        Assert.Throws<UnauthorizedAccessException>(() => DraftHandover.HandOver(id, lee.UserId!.Value, null, dana));
        DraftHandover.TakeBack(handed, dana);
        Assert.Single(OpenDrafts.For(dana));
        Assert.Empty(RecordComments.MentionsOf(lee, DateTime.Now.AddHours(-1)));
    }

    [Fact]
    public void Undo_is_refused_after_the_colleague_worked_on_the_draft()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var (_, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = dana;
        var id = Draft(unit, dana).Id!.Value;
        var handed = DraftHandover.HandOver(id, lee.UserId!.Value, null, dana);
        GlobalConfig.currentUser = lee;
        Thread.Sleep(20);
        TestManager.SaveSession(TestManager.GetSession(id)!);
        GlobalConfig.currentUser = dana;

        Assert.Throws<InvalidOperationException>(() => DraftHandover.TakeBack(handed, dana));
        Assert.Single(OpenDrafts.For(lee));
    }

    /// <summary>A trainee's test goes to its supervisor for review, so its draft changes hands for nobody: not by an administrator, not by a supervisor named on it.</summary>
    [Fact]
    public void A_draft_that_a_trainee_started_is_not_handed_over()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho"),
            tia = PlanningTestData.Account("tia", "Tia", "New", AccessLevels.Trainee);
        var (_, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = dana;
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = new DateTime(2026, 12, 14), TestType = TestSession.TestTypes[0], Physicist = dana.DisplayName, Status = TestSession.Draft
        };
        TestManager.SaveSession(session);
        var id = session.Id!.Value;
        Assert.Null(DraftHandover.Problem(TestManager.GetSession(id), dana));
        Db.Execute("UPDATE TestSessions SET CreatedByUserID = $t WHERE ID = $id", ("$t", tia.UserId), ("$id", id));

        foreach (var actor in new[] { dana, PlanningTestData.Admin })
        {
            GlobalConfig.currentUser = actor;
            Assert.Equal(DraftHandover.TraineeDraft, DraftHandover.Problem(TestManager.GetSession(id), actor));
            Assert.Equal(DraftHandover.TraineeDraft, Assert.Throws<InvalidOperationException>(() => DraftHandover.HandOver(id, lee.UserId!.Value, null, actor)).Message);
        }

        Assert.Equal(dana.DisplayName, TestManager.GetSession(id)!.Physicist);
    }

    [Fact]
    public void Only_a_draft_its_holder_and_a_staff_colleague()
    {
        using var db = TestDatabase.Create();
        User dana = PlanningTestData.Account("dana", "Dana", "Reyes"), lee = PlanningTestData.Account("lee", "Lee", "Cho");
        var client = PlanningTestData.Account("site", "Site", "Person", AccessLevels.Client);
        var (_, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = dana;
        var draft = Draft(unit, dana).Id!.Value;
        var complete = Draft(unit, dana, TestSession.Complete).Id!.Value;
        var signed = Draft(unit, dana).Id!.Value;
        Db.Execute("UPDATE TestSessions SET SignedDate = '2026-12-14', SignedBy = 'Dana Reyes' WHERE ID = $id", ("$id", signed));

        Assert.Throws<InvalidOperationException>(() => DraftHandover.HandOver(complete, lee.UserId!.Value, null, dana));
        Assert.Throws<InvalidOperationException>(() => DraftHandover.HandOver(signed, lee.UserId!.Value, null, dana));
        Assert.Throws<InvalidOperationException>(() => DraftHandover.HandOver(signed, lee.UserId!.Value, null, PlanningTestData.Admin));
        Assert.Throws<InvalidOperationException>(() => DraftHandover.HandOver(draft, client.UserId!.Value, null, dana));
        Assert.Throws<UnauthorizedAccessException>(() => DraftHandover.HandOver(draft, dana.UserId!.Value, null, lee));   // taking a colleague's
        Assert.Throws<UnauthorizedAccessException>(() => DraftHandover.HandOver(draft, lee.UserId!.Value, null, client));
        Assert.Equal("Dana Reyes", TestManager.GetSession(signed)!.Physicist);
        Assert.Equal("Lee Cho", DraftHandover.HandOver(draft, lee.UserId!.Value, null, PlanningTestData.Admin).To);       // an administrator may
    }

    [Fact]
    public void Directions_use_the_coordinates_else_the_address()
    {
        var links = DirectionLinks.For(61.2181, -149.9003, "1 Main St, Anchorage");
        Assert.Equal([DirectionLinks.Google, DirectionLinks.Apple, DirectionLinks.Waze], links.Select(l => l.App));
        Assert.All(links, l => Assert.Contains("61.2181%2C-149.9003", l.Url));
        Assert.All(DirectionLinks.For(null, null, "1 Main St & 2nd, Anchorage"), l => Assert.Contains("1%20Main%20St%20%26%202nd%2C%20Anchorage", l.Url));
        Assert.Empty(DirectionLinks.For(null, null, " "));
        Assert.Empty(DirectionLinks.For(new Sites { Name = "No address" }));
        Assert.All(links, l => Assert.True(LauncherService.TryMakeWebUri(l.Url, out _)));
    }

    [AvaloniaFact]
    public void A_map_opens_only_on_a_click()
    {
        var opened = new List<string>();
        var dialog = new DirectionsViewModel(null, new Sites { Name = "Cedar Ridge", AddressLine1 = "1 Main St", City = "Anchorage", State = "AK" })
        {
            Open = url => { opened.Add(url); return Task.FromResult(true); }
        };
        Assert.Empty(opened);
        Assert.NotNull(dialog.Code);
        dialog.Links[2].OpenCommand.Execute(null);
        Assert.StartsWith("https://waze.com/ul?q=", Assert.Single(opened));
    }
}
