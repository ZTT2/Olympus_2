using Avalonia.Headless.XUnit;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Messages;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Messages page (item 30): rows, filters, opening a request from the bell, acknowledging, sending and read receipts.</summary>
public class MessagesViewModelTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);

    private static (User Admin, User Client, int North, Units Unit) Seed(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, unit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        db.AddSiteAndUnit("South Hospital", "SN-S");
        var id = UserManager.AddUser(new User { Username = "cli", FirstName = "Jo", AccessLevel = AccessLevels.Client }, "test-pass");
        ClientAccess.SetSites(id, [north.SiteID!.Value]);
        return (admin, UserManager.GetUser(id)!, north.SiteID!.Value, unit);
    }

    [AvaloniaFact]
    public void A_client_request_shows_as_a_row_staff_acknowledge_from_the_page_and_the_site_sees_it()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, unit) = Seed(db);
        try
        {
            GlobalConfig.currentUser = client;
            var request = ClientRequests.Add(north, unit.id, ClientRequests.Retest, null, null, "After the service", Now);

            GlobalConfig.currentUser = admin;
            var page = new MessagesViewModel(() => Now);
            page.OpenKey(ConversationList.RequestKey(request));
            Assert.Equal(ConversationList.RequestKey(request), page.Selected?.Key);
            Assert.True(page.CanAcknowledge);
            Assert.False(page.CanWithdraw);
            page.AcknowledgeCommand.Execute(null);
            Assert.Equal(ClientWrites.Acknowledged, page.Selected?.Entry.Request?.Status);
            Assert.False(page.CanAcknowledge);
            Assert.True(page.CanSchedule);

            page.DraftText = "We will come on Friday.";
            page.SendCommand.Execute(null);
            Assert.Single(page.Bubbles);

            GlobalConfig.currentUser = client;
            var clientPage = new MessagesViewModel(() => Now.AddHours(1));
            var row = Assert.Single(clientPage.Rows);
            Assert.Equal(("Acknowledged", 1), (row.StatusText, row.UnreadCount));
            clientPage.Selected = row;   // opening marks it read
            Assert.Equal(0, clientPage.Selected!.UnreadCount);
            Assert.True(clientPage.CanWithdraw);
            Assert.False(clientPage.CanAcknowledge);

            GlobalConfig.currentUser = admin;
            var again = new MessagesViewModel(() => Now.AddHours(2));
            again.OpenKey(ConversationList.RequestKey(request));
            Assert.StartsWith("Seen by Jo", again.Bubbles.Single().SeenText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_new_message_starts_a_conversation_and_the_filters_and_board_sort_the_rows()
    {
        using var db = TestDatabase.Create();
        var (admin, client, north, _) = Seed(db);
        try
        {
            GlobalConfig.currentUser = client;
            ClientRequests.Add(north, null, ClientRequests.Visit, null, null, null, Now);
            var page = new MessagesViewModel(() => Now);
            Assert.Single(page.NewSiteOptions);   // its own site only
            page.StartNewCommand.Execute(null);
            page.NewSubject = "Door interlock";
            page.NewBody = "It sticks.";
            page.SendNewCommand.Execute(null);
            Assert.Equal("Door interlock", page.Selected?.Title);
            Assert.Equal(2, page.Rows.Count);

            page.Filter = MessageFilter.Requests;
            Assert.Equal("Visit request", Assert.Single(page.Rows).KindText);
            page.Filter = MessageFilter.All;
            page.ShowsBoard = true;
            Assert.Equal(new[] { 1, 0, 0, 0 }, page.BoardColumns.Select(c => c.Cards.Count));

            GlobalConfig.currentUser = admin;
            var staff = new MessagesViewModel(() => Now);
            Assert.Contains(staff.Rows, r => r.Title == "Door interlock" && r.IsUnread);
            Assert.True(MessagesViewModel.Matches(staff.Rows.First(r => r.Title == "Door interlock"), MessageFilter.Unread, north));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
