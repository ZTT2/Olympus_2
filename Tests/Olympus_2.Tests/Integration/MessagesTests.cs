using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Messages in the app (item 30, D309): conversations, messages, record cards, files and read receipts, each limited to the
/// account's own sites for a client account; requests acknowledged by staff; nobody edits or deletes a sent message.
/// </summary>
public class MessagesTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);

    private sealed record Seed(User Admin, int North, int South, Units NorthUnit, Units SouthUnit);

    private static Seed SeedSites(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-S");
        return new Seed(admin, north.SiteID!.Value, south.SiteID!.Value, northUnit, southUnit);
    }

    private static User Add(Seed seed, string username, int level, params int[] sites)
    {
        GlobalConfig.currentUser = seed.Admin;
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = level }, "test-pass");
        if (sites.Length > 0) ClientAccess.SetSites(id, sites);
        return UserManager.GetUser(id)!;
    }

    private static int Session(Units unit, bool signed = true)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate)
                      VALUES ($unit, $type, '2026-11-20', 'Complete', 'Fail', $signed)
                      """, ("$unit", unit.id), ("$type", unit.Modality), ("$signed", signed ? "2026-11-21" : null));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static int Issue(int sessionId, bool told = true)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, NotifiedDate, OpenedDate)
                      VALUES ($s, 'noise', 'Noise', 'Major', $told, '2026-11-30')
                      """, ("$s", sessionId), ("$told", told ? "2026-12-01" : null));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static AttachmentFile Pdf(string name = "service.pdf", int bytes = 32) => new(name, new byte[bytes]);

    [Fact]
    public void A_client_writes_only_on_its_own_sites_and_only_with_unit_or_report_cards()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        var southConversation = Conversations.StartAndSend(seed.South, "Hello South", ClientWrites.MessageConversation, null, null, "Hi", null, null, Now);

        GlobalConfig.currentUser = client;
        Assert.Throws<UnauthorizedAccessException>(() =>
            Conversations.StartAndSend(seed.South, "Door", ClientWrites.MessageConversation, null, null, "Broken", null, null, Now));
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.Send(southConversation, "Sneaky", null, null, Now));

        var mine = Conversations.StartAndSend(seed.North, "Door interlock", ClientWrites.MessageConversation, null, null, "It sticks",
            new MessageCard(MessageCardKind.Unit, seed.NorthUnit.id!.Value), [Pdf()], Now);
        Assert.Throws<UnauthorizedAccessException>(() =>
            Conversations.Send(mine, "Theirs", new MessageCard(MessageCardKind.Unit, seed.SouthUnit.id!.Value), null, Now));
        var session = Session(seed.NorthUnit);
        Assert.Throws<UnauthorizedAccessException>(() =>
            Conversations.Send(mine, "A test", new MessageCard(MessageCardKind.TestSession, session), null, Now));
        foreach (var any in new[] { "setup.exe", "scan.dcm", "old.doc", "old.xls" })   // any file type (Zack, 2026-12-11)
            Assert.True(ClientWrites.IsAllowedAttachment(any));
        Assert.Throws<ArgumentException>(() => Conversations.Send(mine, "Bad name", null, [Pdf("..\\evil.pdf")], Now));
        Assert.Throws<ArgumentException>(() => Conversations.Send(mine, "Big file", null, [Pdf(bytes: (int)SyncPayload.MaxBlobColumnBytes + 1)], Now));
        Assert.Throws<ArgumentException>(() => Conversations.Send(mine, "  ", null, null, Now));

        var data = Conversations.Read(ClientAccess.VisibleSiteIds(client));
        var conversation = Assert.Single(data.Conversations);
        Assert.Equal(("Door interlock", "cli"), (conversation.Subject, conversation.StartedByName));
        var message = Assert.Single(data.Messages);
        Assert.Equal((ClientWrites.SiteSide, MessageCardKind.Unit), (message.Side, message.Card!.Kind));
        var file = Assert.Single(data.Attachments);
        Assert.Equal(32, Conversations.AttachmentData(file.Id)!.Length);
    }

    [Fact]
    public void Staff_answer_as_the_practice_with_any_card_of_the_site_and_a_trainee_can_not_write()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        var trainee = Add(seed, "trainee", AccessLevels.Trainee);
        GlobalConfig.currentUser = client;
        var conversation = Conversations.StartAndSend(seed.North, "Door", ClientWrites.MessageConversation, null, null, "Help", null, null, Now);

        GlobalConfig.currentUser = seed.Admin;
        var unsigned = Session(seed.NorthUnit, signed: false);
        Assert.Throws<UnauthorizedAccessException>(() =>
            Conversations.Send(conversation, "Draft", new MessageCard(MessageCardKind.TestSession, unsigned), null, Now));   // the site can't see it
        var untold = Issue(Session(seed.NorthUnit), told: false);
        Assert.Throws<UnauthorizedAccessException>(() =>
            Conversations.Send(conversation, "Untold", new MessageCard(MessageCardKind.FollowUp, untold), null, Now));
        var told = Issue(Session(seed.NorthUnit));
        var answer = Conversations.Send(conversation, "Booked for Friday", new MessageCard(MessageCardKind.FollowUp, told), null, Now.AddHours(1));
        Assert.Equal(ClientWrites.PracticeSide, Conversations.Read(null).Messages.Single(m => m.Id == answer).Side);

        GlobalConfig.currentUser = trainee;
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.Send(conversation, "Hi", null, null, Now));
        GlobalConfig.currentUser = null;
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.Send(conversation, "Hi", null, null, Now));
    }

    [Fact]
    public void Read_receipts_are_added_once_never_for_own_messages_and_only_on_own_sites()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        var southClient = Add(seed, "south", AccessLevels.Client, seed.South);
        GlobalConfig.currentUser = client;
        var conversation = Conversations.StartAndSend(seed.North, "Door", ClientWrites.MessageConversation, null, null, "Help", null, null, Now);
        var question = Conversations.Read(null).Messages.Single().Id;
        Assert.Equal(0, Conversations.MarkRead([question], Now));   // its own

        GlobalConfig.currentUser = seed.Admin;
        Assert.Equal(1, Conversations.MarkRead([question], Now));
        Assert.Equal(0, Conversations.MarkRead([question], Now));   // once
        var answer = Conversations.Send(conversation, "On it", null, null, Now);

        GlobalConfig.currentUser = southClient;
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.MarkRead([answer], Now));
        GlobalConfig.currentUser = client;
        Assert.Equal(1, Conversations.MarkRead([answer], Now));
        var reads = Conversations.Read(null).Reads;
        Assert.Equal(2, reads.Count);
        Assert.Contains(reads, r => r.MessageId == answer && r.UserId == client.UserId && r.ReaderName == client.DisplayName);
    }

    [Fact]
    public void Staff_acknowledge_a_request_the_site_sees_and_may_still_withdraw_and_staff_schedule_or_decline_it()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        GlobalConfig.currentUser = client;
        var first = ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, "Please come", Now);
        var second = ClientRequests.Add(seed.North, null, ClientRequests.Visit, null, null, "And again", Now);
        Assert.Throws<UnauthorizedAccessException>(() => ClientRequests.Acknowledge(first, client, Now));

        GlobalConfig.currentUser = seed.Admin;
        ClientRequests.Acknowledge(first, seed.Admin, Now);
        Assert.Throws<InvalidOperationException>(() => ClientRequests.Acknowledge(first, seed.Admin, Now));   // once
        ClientRequests.Acknowledge(second, seed.Admin, Now);
        var acknowledged = ClientRequests.ForSites(null).Single(r => r.Id == first);
        Assert.True(acknowledged is { IsAcknowledged: true, IsOpen: true });
        Assert.Equal(Now.Date, acknowledged.AcknowledgedDate);
        Assert.Contains(ClientRequests.Open(), r => r.Id == first);

        GlobalConfig.currentUser = client;
        ClientRequests.Withdraw(first);
        GlobalConfig.currentUser = seed.Admin;
        ClientRequests.Decline(second, "Tested last week", seed.Admin, Now);
        Assert.Equal(ClientWrites.Declined, ClientRequests.ForSites(null).Single(r => r.Id == second).Status);
    }

    [Fact]
    public void A_retest_request_names_a_told_follow_up_of_its_own_unit_and_gets_one_conversation()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        var told = Issue(Session(seed.NorthUnit));
        var untold = Issue(Session(seed.NorthUnit), told: false);
        var south = Issue(Session(seed.SouthUnit));

        GlobalConfig.currentUser = client;
        var unit = seed.NorthUnit.id!.Value;
        Assert.ThrowsAny<Exception>(() => ClientRequests.Add(seed.North, unit, ClientRequests.Retest, null, null, null, Now, untold));
        Assert.ThrowsAny<Exception>(() => ClientRequests.Add(seed.North, unit, ClientRequests.Retest, null, null, null, Now, south));
        Assert.ThrowsAny<Exception>(() => ClientRequests.Add(seed.North, unit, ClientRequests.Visit, null, null, null, Now, told));
        var request = ClientRequests.Add(seed.North, unit, ClientRequests.Retest, null, null, "Fixed now", Now, told);
        Assert.Equal(told, ClientRequests.ForSites(null).Single(r => r.Id == request).TestIssueId);

        var a = Conversations.Start(seed.North, "Retest", ClientWrites.RequestConversation, request, null, Now);
        var b = Conversations.Start(seed.North, "Retest", ClientWrites.RequestConversation, request, null, Now);
        Assert.Equal(a, b);
        Assert.Throws<UnauthorizedAccessException>(() => Conversations.Start(seed.North, "Hidden", ClientWrites.FollowUpConversation, null, untold, Now));
        Conversations.Start(seed.North, "Noise", ClientWrites.FollowUpConversation, null, told, Now);
    }

    [Fact]
    public void Only_staff_assign_a_conversation_and_only_to_staff_and_deleting_a_site_removes_its_conversations()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        var physicist = Add(seed, "phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = seed.Admin;
        var conversation = Conversations.StartAndSend(seed.South, "Door", ClientWrites.MessageConversation, null, null, "Hi", null, null, Now);

        Assert.Throws<UnauthorizedAccessException>(() => Conversations.Assign(conversation, physicist.UserId, client));
        Assert.Throws<ArgumentException>(() => Conversations.Assign(conversation, client.UserId, seed.Admin));
        Conversations.Assign(conversation, physicist.UserId, seed.Admin);
        Assert.Equal(physicist.UserId, Conversations.Get(conversation)!.AssignedUserId);

        EquipmentManager.DeleteUnit(seed.SouthUnit.id);
        EquipmentManager.DeleteSite(seed.South);
        Assert.Empty(Conversations.Read(null).Conversations);
        Assert.Empty(Conversations.Read(null).Messages);
    }

    [Fact]
    public void Quick_replies_fill_their_placeholders_and_only_staff_save_them()
    {
        using var db = TestDatabase.Create();
        var seed = SeedSites(db);
        var client = Add(seed, "cli", AccessLevels.Client, seed.North);
        Assert.Equal("Visit to North Clinic on 2026-12-14 for CT 1.",
            QuickReplies.Fill("Visit to {site} on {date} for {unit}.", "North Clinic", "CT 1", new DateTime(2026, 12, 14)));

        GlobalConfig.currentUser = client;
        Assert.Throws<UnauthorizedAccessException>(() => QuickReplies.Save(null, "Hi", "Hello", Now));
        GlobalConfig.currentUser = seed.Admin;
        var id = QuickReplies.Save(null, "Booked", "We booked {date}.", Now);
        Assert.Contains(QuickReplies.All(), r => r.Id == id && r.Name == "Booked");
        QuickReplies.Remove(id);
        Assert.DoesNotContain(QuickReplies.All(), r => r.Id == id);
    }

    [Fact]
    public void A_received_file_of_any_type_is_saved_for_opening_with_the_internet_zone_mark_and_never_outside_its_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-message-files-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var name in new[] { "..\\evil.pdf", "a/b.pdf", "..", null })
                Assert.Throws<InvalidOperationException>(() => MessageFiles.SaveForOpening(folder, 1, name, [1, 2, 3]));

            var path = MessageFiles.SaveForOpening(folder, 7, "Service report.pdf", [1, 2, 3]);
            Assert.Equal(Path.Combine(folder, "7-Service report.pdf"), path);
            Assert.Equal([1, 2, 3], File.ReadAllBytes(path));
            if (OperatingSystem.IsWindows()) Assert.Equal(MessageFiles.InternetZoneMark, File.ReadAllText(path + ":Zone.Identifier"));
            Assert.True(File.Exists(MessageFiles.SaveForOpening(folder, 8, "scan.dcm", [4]))); // any file type (Zack, 2026-12-11)
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
