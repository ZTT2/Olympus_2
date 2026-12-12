using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The wave 6 client writes in the app (D-NEW-W6CW): a client account confirms a planned visit or asks to move it (BRD.17) and
/// sends the documents the practice asked for in a conversation (MSG.04). Each only on the account's own sites, audited under it.
/// </summary>
public class VisitAnswersAndRequestedDocumentsTests
{
    private static readonly DateTime Today = DateTime.Today;

    private sealed record Seed(User Admin, int North, int South, Units NorthUnit);

    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Hospital", "SN-S");
        return new Seed(admin, north.SiteID!.Value, south.SiteID!.Value, northUnit);
    }

    private static User Client(Seed seed, string username, params int[] sites)
    {
        GlobalConfig.currentUser = seed.Admin;
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(id, sites);
        return UserManager.GetUser(id)!;
    }

    private static int Task(Seed seed, int? siteId, int? unitId, bool scheduled = true, bool completed = false)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO CalendarTasks (Name, StartAt, EndAt, AssignedUserID, CreatedByUserID, CreatedAt, IsScheduled, IsCompleted, SiteID, UnitID)
                      VALUES ('Annual survey', $start, $end, $admin, $admin, $now, $s, $c, $site, $unit)
                      """, ("$start", Today.AddDays(5).ToString("yyyy-MM-ddT09:00:00")), ("$end", Today.AddDays(5).ToString("yyyy-MM-ddT12:00:00")),
            ("$admin", seed.Admin.UserId), ("$now", Today.ToString("yyyy-MM-ddT00:00:00")), ("$s", scheduled ? 1 : 0), ("$c", completed ? 1 : 0),
            ("$site", siteId), ("$unit", unitId));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static string? AuditUser(string entity, int id, string field)
    {
        using var c = Db.Open();
        return Db.Query(c, "SELECT UserName FROM AuditLog WHERE Entity = $e AND EntityID = $id AND Field = $f ORDER BY ID DESC",
            r => r.Str(0), ("$e", entity), ("$id", id.ToString()), ("$f", field)).FirstOrDefault();
    }

    [Fact]
    public void A_client_confirms_or_asks_to_move_a_planned_visit_of_its_own_site_and_staff_see_the_newest_answer()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var siteVisit = Task(seed, seed.North, null);
        var unitVisit = Task(seed, null, seed.NorthUnit.id);
        var southVisit = Task(seed, seed.South, null);
        var finished = Task(seed, seed.North, null, completed: true);
        var now = Today.AddHours(10);
        try
        {
            // Staff never answer for the site.
            Assert.Throws<UnauthorizedAccessException>(() => VisitAnswers.Answer([siteVisit], ClientWrites.VisitConfirmed, null, null, null, now));

            GlobalConfig.currentUser = Client(seed, "cli", seed.North);
            Assert.Throws<UnauthorizedAccessException>(() => VisitAnswers.Answer([southVisit], ClientWrites.VisitConfirmed, null, null, null, now));
            Assert.Throws<InvalidOperationException>(() => VisitAnswers.Answer([finished], ClientWrites.VisitConfirmed, null, null, null, now));
            Assert.Throws<ArgumentException>(() => VisitAnswers.Answer([siteVisit], "Cancelled", null, null, null, now));
            Assert.Throws<ArgumentException>(() => VisitAnswers.Answer([siteVisit], ClientWrites.VisitConfirmed, Today.AddDays(9), null, null, now));
            Assert.Throws<ArgumentException>(() => VisitAnswers.Answer([siteVisit], ClientWrites.VisitMoveAsked, Today.AddDays(-1), null, null, now));

            // The Client Dashboard shows one visit for the day and site, standing for both tasks.
            var visit = Assert.Single(ClientDashboard.Load(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser), null, Today).Visits);
            Assert.Equal(new[] { siteVisit, unitVisit }, visit.TaskIds!.Order());
            Assert.False(visit.HasAnswer);

            Assert.Equal(2, VisitAnswers.Answer(visit.TaskIds!, ClientWrites.VisitConfirmed, null, null, null, now));
            Assert.Equal(2, VisitAnswers.Answer(visit.TaskIds!, ClientWrites.VisitMoveAsked, Today.AddDays(8), Today.AddDays(10), "Room 2 is busy",
                now.AddMinutes(5)));
            Assert.Equal("cli", AuditUser(CalendarTaskRepository.Entity, siteVisit, "VisitAnswer"));

            var answered = Assert.Single(ClientDashboard.Load(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser), null, Today).Visits);
            Assert.Equal("You asked to move it", answered.AnswerText);
            Assert.Contains("Room 2 is busy", answered.AnswerTip);

            // Staff see the newest answer on the Boards card.
            GlobalConfig.currentUser = seed.Admin;
            var task = CalendarTaskRepository.GetTask(siteVisit)!;
            CalendarTaskRepository.FillVisitUnits([task]);
            Assert.Equal(ClientWrites.VisitMoveAsked, task.SiteAnswer?.Answer);
            Assert.Contains(TaskCards.Pills(task, null), p => p.Text == "Site asks to move" && p.Tone == "Warn");

            // The task's delete takes its answers along.
            CalendarTaskRepository.DeleteTask(siteVisit, seed.Admin);
            Assert.False(VisitAnswers.Latest([siteVisit]).ContainsKey(siteVisit));
            Assert.True(VisitAnswers.Latest([unitVisit]).ContainsKey(unitVisit));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Moved_visit_drops_old_answer()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var visit = Task(seed, seed.North, null);
        var now = Today.AddHours(10);
        try
        {
            GlobalConfig.currentUser = Client(seed, "cli", seed.North);
            VisitAnswers.Answer([visit], ClientWrites.VisitConfirmed, null, null, null, now);
            var answer = Assert.Single(VisitAnswers.Latest([visit]).Values);
            Assert.Equal(now, answer.AnsweredDate);   // stored in UTC, shown on this computer's clock

            // The practice moves the visit: the old answer no longer stands for it, on the dashboard or the Boards card.
            using (var c = Db.Open())
                Db.Execute(c, "UPDATE CalendarTasks SET StartAt = $s WHERE ID = $id", ("$s", Today.AddDays(12).ToString("yyyy-MM-ddT09:00:00")), ("$id", visit));
            Assert.Empty(VisitAnswers.Latest([visit]));
            Assert.False(Assert.Single(ClientDashboard.Load(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser), null, Today).Visits).HasAnswer);

            VisitAnswers.Answer([visit], ClientWrites.VisitMoveAsked, null, null, "Still busy that week", now.AddMinutes(1));
            Assert.Equal(ClientWrites.VisitMoveAsked, VisitAnswers.Latest([visit])[visit].Answer);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Staff_request_documents_and_a_client_of_the_site_sends_each_once_with_a_file()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var now = Today.AddHours(9);
        try
        {
            var conversation = Conversations.Start(seed.North, "Before the visit", ClientWrites.MessageConversation, null, null, now);
            Assert.Throws<ArgumentException>(() => RequestedDocuments.Request(conversation, ["  "], null, now));
            Assert.Throws<ArgumentException>(() => RequestedDocuments.Request(conversation, ["Floor plan"], Today.AddDays(-1), now));
            Assert.Equal(2, RequestedDocuments.Request(conversation, ["Floor plan", "Equipment list", "floor plan", ""], Today.AddDays(7), now));
            var items = RequestedDocuments.ForConversations([conversation]);
            Assert.Equal(new[] { "Floor plan", "Equipment list" }, items.Select(i => i.Label));
            Assert.All(items, i => Assert.Equal($"Needed by {Today.AddDays(7):yyyy-MM-dd}", i.StateText));
            // The site is told in the conversation.
            Assert.Contains(Conversations.Read(null).Messages, m => m.ConversationId == conversation && m.Body.Contains("• Equipment list"));

            var plan = items[0];
            var file = new AttachmentFile("plan.pdf", [1, 2, 3]);

            GlobalConfig.currentUser = Client(seed, "other", seed.South);
            Assert.Throws<UnauthorizedAccessException>(() => RequestedDocuments.Provide(plan.Id, file, now));

            GlobalConfig.currentUser = Client(seed, "cli", seed.North);
            Assert.Throws<UnauthorizedAccessException>(() => RequestedDocuments.Request(conversation, ["Service report"], null, now));
            Assert.Throws<UnauthorizedAccessException>(() => RequestedDocuments.AskAgain(plan.Id));
            Assert.Throws<UnauthorizedAccessException>(() => RequestedDocuments.Remove(plan.Id));
            var messageId = RequestedDocuments.Provide(plan.Id, file, now.AddHours(1));
            Assert.Throws<InvalidOperationException>(() => RequestedDocuments.Provide(plan.Id, file, now.AddHours(2)));

            var sent = RequestedDocuments.ForConversations([conversation])[0];
            Assert.True(sent.IsProvided);
            Assert.Equal("cli", sent.ProvidedByName);
            var data = Conversations.Read(null);
            var attachment = Assert.Single(data.Attachments, a => a.Id == sent.AttachmentId);
            Assert.Equal(messageId, attachment.MessageId);
            Assert.Equal(ClientWrites.SiteSide, data.Messages.Single(m => m.Id == messageId).Side);
            Assert.Equal("cli", AuditUser("RequestedDocument", plan.Id, "Provided"));

            // Staff ask again (the file stays on its message) or take an item off the list.
            GlobalConfig.currentUser = seed.Admin;
            RequestedDocuments.AskAgain(plan.Id);
            Assert.False(RequestedDocuments.ForConversations([conversation])[0].IsProvided);
            Assert.Contains(Conversations.Read(null).Attachments, a => a.Id == sent.AttachmentId);
            RequestedDocuments.Remove(items[1].Id);
            Assert.Single(RequestedDocuments.ForConversations([conversation]));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
