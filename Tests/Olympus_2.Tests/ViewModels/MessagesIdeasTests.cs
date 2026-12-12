using Avalonia.Headless.XUnit;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Messages;
using SkiaSharp;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Messages ideas wave: drafts, flags, mute, search, needs reply, staff notes, tasks, arrival notices, team channels, slash shortcuts and markup.</summary>
public class MessagesIdeasTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);

    private static (User Admin, User Client, int North, int South, Units Unit) Seed(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Hospital", "SN-S");
        var id = UserManager.AddUser(new User { Username = "cli", FirstName = "Jo", AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(id, [north.SiteID!.Value]);
        return (admin, UserManager.GetUser(id)!, north.SiteID!.Value, south.SiteID!.Value, unit);
    }

    private static MessageMarkStore NewStore()
    {
        var path = Path.Combine(TestEnvironment.Root, "marks-" + Guid.NewGuid().ToString("N") + ".json");
        return new MessageMarkStore(() => path);
    }

    private static int Message(int site, string subject, string body) =>
        Conversations.StartAndSend(site, subject, ClientWrites.MessageConversation, null, null, body, null, null, Now);

    // ------------------------------------------------------------------ small models

    [Fact]
    public void A_slash_shortcut_is_the_word_after_a_slash_at_the_end()
    {
        Assert.Equal("vis", QuickReplies.SlashQuery("Thanks, /vis"));
        Assert.Equal("", QuickReplies.SlashQuery("/"));
        Assert.Null(QuickReplies.SlashQuery("and/or"));
        Assert.Null(QuickReplies.SlashQuery("/visit planned"));
        Assert.Equal("Thanks, We come Friday.", QuickReplies.ReplaceSlash("Thanks, /vis", "We come Friday."));
        var replies = new List<QuickReply>
        {
            new(1, "Report sent", "x", 1), new(2, "Visit", "y", 2), new(3, "Revisit", "z", 3)
        };
        Assert.Equal(["Visit", "Revisit"], QuickReplies.Matching(replies, "vis").Select(r => r.Name));
    }

    [Fact]
    public void Marks_keep_drafts_flags_and_mutes_per_row()
    {
        var marks = new MessageMarks();
        Assert.True(marks.SetDraft("c:1", "Half written"));
        Assert.Equal("Half written", marks.DraftOf("c:1"));
        Assert.True(marks.SetDraft("c:1", "  "));
        Assert.Null(marks.DraftOf("c:1"));
        Assert.True(marks.SetFlagged("r:2", true));
        Assert.False(marks.SetFlagged("r:2", true));
        Assert.True(marks.IsFlagged("r:2"));
        Assert.True(marks.SetMuted("f:3", true, Now));
        Assert.True(marks.IsMutedRow("f:3"));
        Assert.True(marks.SetMuted("f:3", false, Now));
        Assert.False(marks.IsMutedRow("f:3"));
    }

    [AvaloniaFact]
    public void A_ring_drawn_on_a_picture_comes_back_as_a_png_of_the_same_size()
    {
        using var bitmap = new SKBitmap(40, 20);
        bitmap.Erase(SKColors.White);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        var ring = MarkupEllipse.Between(0.8, 0.9, 0.2, 0.1);
        Assert.Equal((0.2, 0.1), (Math.Round(ring.X, 3), Math.Round(ring.Y, 3)));
        var marked = ImageMarkup.Draw(data.ToArray(), [ring]);
        using var back = SKBitmap.Decode(marked);
        Assert.Equal((40, 20), (back.Width, back.Height));
        Assert.Equal("scan-marked.png", ImageMarkup.MarkedName("scan.jpg"));
        Assert.True(ImageMarkup.IsPicture("A.JPG"));
        Assert.True(ImageMarkup.IsPdf("report.pdf"));
    }

    [Fact]
    public void Dictation_adds_what_was_heard_after_the_text() =>
        Assert.Equal("Hello there", Dictation.Append("Hello ", "there"));

    // ------------------------------------------------------------------ the page

    [AvaloniaFact]
    public void A_draft_stays_with_its_row_and_flags_and_mark_unread_filter_the_list()
    {
        using var db = TestDatabase.Create();
        var (_, _, north, south, _) = Seed(db);
        try
        {
            Message(north, "Door interlock", "It sticks.");
            Message(south, "Lead apron", "Torn at the seam.");
            var store = NewStore();
            var page = new MessagesViewModel(() => Now, store);
            var door = page.Rows.Single(r => r.Title == "Door interlock");
            var apron = page.Rows.Single(r => r.Title == "Lead apron");

            page.Selected = door;
            page.DraftText = "We come on";
            page.Selected = apron;
            Assert.Equal("", page.DraftText);
            Assert.True(page.Rows.Single(r => r.Title == "Door interlock").HasDraft);
            page.Selected = page.Rows.Single(r => r.Title == "Door interlock");
            Assert.Equal("We come on", page.DraftText);

            page.ToggleFlagCommand.Execute(null);
            page.Filter = MessageFilter.Flagged;
            Assert.Equal("Door interlock", Assert.Single(page.Rows).Title);

            page.Filter = MessageFilter.All;
            page.MarkUnreadCommand.Execute(page.Rows.Single(r => r.Title == "Lead apron"));
            Assert.True(page.Rows.Single(r => r.Title == "Lead apron").IsUnread);

            // The marks are kept for the account: a new page reads them back.
            var again = new MessagesViewModel(() => Now, store);
            Assert.True(again.Rows.Single(r => r.Title == "Door interlock").IsFlagged);
            Assert.True(again.Rows.Single(r => r.Title == "Lead apron").IsMarkedUnread);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Search_finds_words_in_messages_and_the_global_search_opens_the_conversation_for_its_own_sites_only()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, south, _) = Seed(db);
        try
        {
            Message(north, "Door interlock", "The kVp on CT 2 was 3 % high.");
            Message(south, "Lead apron", "Torn at the seam.");
            var page = new MessagesViewModel(() => Now, NewStore());
            page.SearchText = "kvp high";
            var row = Assert.Single(page.Rows);
            Assert.Contains("kVp", row.PreviewText);
            page.ClearSearchCommand.Execute(null);
            Assert.Equal(2, page.Rows.Count);

            var hit = Assert.Single(GlobalSearch.Find("seam"), h => h.Kind == SearchHit.Message);
            Assert.Equal("Lead apron", hit.Title);
            Assert.StartsWith("c:", hit.ConversationKey);

            GlobalConfig.currentUser = client;
            Assert.DoesNotContain(GlobalSearch.Find("seam"), h => h.Kind == SearchHit.Message);
            Assert.Single(GlobalSearch.Find("kvp"), h => h.Kind == SearchHit.Message);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Needs_reply_ranks_the_rows_a_site_waits_on()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, _, _) = Seed(db);
        try
        {
            GlobalConfig.currentUser = client;
            Message(north, "Door interlock", "It sticks.");
            GlobalConfig.currentUser = admin;
            Message(north, "Answered by us", "We wrote last.");
            var page = new MessagesViewModel(() => Now.AddDays(3), NewStore());
            page.Filter = MessageFilter.NeedsReply;
            var row = Assert.Single(page.Rows);
            Assert.Equal("Door interlock", row.Title);
            Assert.True(row.HasTriage);
            Assert.Equal("3 d", row.Triage!.TimerText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_staff_note_shows_to_staff_in_the_conversation_and_never_to_the_site()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, _, _) = Seed(db);
        try
        {
            GlobalConfig.currentUser = client;
            Message(north, "Door interlock", "It sticks.");
            GlobalConfig.currentUser = admin;
            var page = new MessagesViewModel(() => Now.AddHours(1), NewStore());
            page.Selected = page.Rows.Single();
            Assert.True(page.CanWriteStaffNote);
            page.WriteStaffNoteCommand.Execute(null);
            Assert.Equal("Add Note", page.SendText);
            page.DraftText = "Their engineer is slow; call on Monday.";
            page.SendCommand.Execute(null);
            Assert.Equal(2, page.Bubbles.Count);
            Assert.True(page.Bubbles[1].IsStaffNote);
            Assert.Equal(1, page.NoteCount);

            GlobalConfig.currentUser = client;
            var clientPage = new MessagesViewModel(() => Now.AddHours(2), NewStore());
            clientPage.Selected = clientPage.Rows.Single();
            Assert.Single(clientPage.Bubbles);
            Assert.False(clientPage.CanWriteStaffNote);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_visit_made_from_a_conversation_sends_an_arrival_notice_the_site_confirms()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, _, unit) = Seed(db);
        try
        {
            GlobalConfig.currentUser = client;
            Message(north, "Annual survey", "When do you come?");
            GlobalConfig.currentUser = admin;
            var page = new MessagesViewModel(() => Now, NewStore());
            page.Selected = page.Rows.Single();
            page.CreateVisitCommand.Execute(null);
            Assert.True(page.HasLinkedTask);
            var key = page.Selected!.Key;
            var taskId = page.Selected.Entry.Conversation!.TaskId!.Value;
            Assert.Equal(key, ConversationLinks.KeyForTask(taskId));
            var task = CalendarTaskRepository.GetTask(taskId)!;
            Assert.Equal((TaskKind.Visit, north), (task.Kind, task.SiteId!.Value));

            // Planned on Boards, then the notice goes from the conversation.
            Assert.False(page.CanSendArrivalNotice);
            task.IsScheduled = true;
            task.StartAt = Now.Date.AddDays(7).AddHours(9);
            task.EndAt = task.StartAt.AddHours(4);
            CalendarTaskRepository.SaveTask(task, [], [], admin);
            page.Selected = null;
            page.OpenKey(key);
            Assert.True(page.CanSendArrivalNotice);
            page.SendArrivalNoticeCommand.Execute(null);
            Assert.Contains("North Clinic", page.Bubbles.Last().Body);
            Assert.True(page.Bubbles.Last().IsArrivalNotice);
            Assert.Contains("no answer yet", page.ArrivalText);

            GlobalConfig.currentUser = client;
            var clientPage = new MessagesViewModel(() => Now.AddHours(1), NewStore());
            clientPage.Selected = clientPage.Rows.Single();
            var notice = clientPage.Bubbles.Single(b => b.IsArrivalNotice);
            Assert.True(notice.CanAnswerArrival);
            clientPage.ConfirmArrivalCommand.Execute(notice);
            Assert.False(clientPage.Bubbles.Single(b => b.IsArrivalNotice).CanAnswerArrival);

            GlobalConfig.currentUser = admin;
            Assert.Contains("Confirmed", ConversationLinks.ArrivalState(taskId)!.Text);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Team_channels_are_staff_only_and_a_closed_channel_takes_no_posts()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, _, _) = Seed(db);
        try
        {
            var page = new MessagesViewModel(() => Now, NewStore());
            page.ShowChannelsCommand.Execute(null);
            Assert.True(page.ShowsChannels);
            Assert.False(page.ShowsConversations);
            page.StartAddChannelCommand.Execute(null);
            page.NewChannelSite = page.ChannelSiteOptions.Single(o => o.SiteId == north);
            page.AddChannelCommand.Execute(null);
            Assert.Equal("# North Clinic", page.ChannelTitle);
            page.ChannelDraft = "Who covers their visit in March?";
            page.PostToChannelCommand.Execute(null);
            Assert.Single(page.ChannelPosts);

            page.ToggleChannelClosedCommand.Execute(null);
            Assert.False(page.CanPost);
            Assert.Throws<InvalidOperationException>(() => TeamChannels.Post(page.SelectedChannel!.Id, "Late", admin));

            GlobalConfig.currentUser = client;
            Assert.Empty(TeamChannels.All());
            Assert.ThrowsAny<Exception>(() => TeamChannels.Add("Mine", null, null, client, Now));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
