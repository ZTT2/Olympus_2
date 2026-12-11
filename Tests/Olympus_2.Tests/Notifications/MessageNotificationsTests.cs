using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Notifications;

/// <summary>The bell's request and message notifications (item 30, options 1 and 11) and the Messages page's rows, pure.</summary>
public class MessageNotificationsTests
{
    internal static readonly DateTime Now = new(2026, 12, 8, 9, 30, 0);   // a Tuesday

    internal static readonly User Physicist = new() { UserId = 5, Username = "dr.who", FirstName = "Dr", LastName = "Who", AccessLevel = AccessLevels.Physicist };
    internal static readonly User OtherPhysicist = new() { UserId = 7, Username = "dr.no", FirstName = "Dr", LastName = "No", AccessLevel = AccessLevels.Physicist };
    internal static readonly User Client = new() { UserId = 20, Username = "jo", FirstName = "Jo", AccessLevel = AccessLevels.Client };

    internal static ClientRequest Request(int id, string status = ClientWrites.Open, DateTime? created = null, DateTime? decided = null,
        DateTime? acknowledged = null) =>
        new(id, 1, 3, ClientRequests.Visit, null, null, "Please", status, Client.UserId, "Jo", created ?? Now.AddHours(-2), null,
            decided is null ? null : "Dr Who", decided, null, acknowledged is null ? null : "Dr Who", acknowledged);

    internal static ConversationMessage Msg(int id, int conversation, bool practice, DateTime sent, int? by = null) =>
        new(id, conversation, practice ? ClientWrites.PracticeSide : ClientWrites.SiteSide, "Text " + id, by ?? (practice ? Physicist.UserId : Client.UserId),
            practice ? "Dr Who" : "Jo", sent);

    internal static Conversation Conv(int id, string kind = ClientWrites.MessageConversation, int? request = null, int? assigned = null) =>
        new(id, 1, "Door interlock", kind, request, null, Client.UserId, "Jo", Now.AddDays(-1), assigned);

    internal static MessageSources Sources(User me, IReadOnlyList<Conversation>? conversations = null, IReadOnlyList<ConversationMessage>? messages = null,
        IReadOnlyList<ClientRequest>? requests = null, IReadOnlyList<MessageRead>? reads = null, string? owner = "Dr Who") =>
        new(new MessageData(conversations ?? [], messages ?? [], reads ?? [], []), requests ?? [], [], new Dictionary<int, int>(),
            new Dictionary<int, Sites> { [1] = new() { SiteID = 1, Name = "North Clinic", Owner = owner } },
            new Dictionary<int, Units>(), me, [Physicist, OtherPhysicist], MessageAnswerTime.DefaultDays);

    [Fact]
    public void Staff_see_a_request_nobody_acknowledged_only_when_it_is_routed_to_them()
    {
        var sources = Sources(Physicist, requests: [Request(1), Request(2, ClientWrites.Acknowledged, acknowledged: Now)]);
        var item = Assert.Single(MessageNotifications.Build(sources, Now));
        Assert.Equal((NotificationKind.ClientRequest, "request:1:Open", "Not acknowledged"), (item.Kind, item.Key, item.StateText));
        Assert.Equal(ApplicationPageNames.Messages, item.Destination!.Page);
        Assert.Equal(ConversationList.RequestKey(1), item.Destination.ConversationKey);

        // The site's primary physicist is Dr Who: Dr No gets nothing; a site with no primary physicist goes to everyone.
        Assert.Empty(MessageNotifications.Build(Sources(OtherPhysicist, requests: [Request(1)]), Now));
        Assert.Single(MessageNotifications.Build(Sources(OtherPhysicist, requests: [Request(1)], owner: null), Now));
        Assert.Single(MessageNotifications.Build(Sources(OtherPhysicist, requests: [Request(1)], owner: "Someone who left"), Now));
    }

    [Fact]
    public void An_assigned_conversation_goes_only_to_its_assignee()
    {
        var messages = new[] { Msg(1, 1, practice: false, Now.AddHours(-1)) };
        Assert.Empty(MessageNotifications.Build(Sources(Physicist, [Conv(1, assigned: OtherPhysicist.UserId)], messages), Now));
        var item = Assert.Single(MessageNotifications.Build(Sources(OtherPhysicist, [Conv(1, assigned: OtherPhysicist.UserId)], messages), Now));
        Assert.Equal((NotificationKind.Message, "1 new"), (item.Kind, item.StateText));
    }

    [Fact]
    public void Unread_counts_skip_own_and_read_messages_and_staff_count_only_the_sites()
    {
        var messages = new[] { Msg(1, 1, false, Now.AddHours(-3)), Msg(2, 1, true, Now.AddHours(-2)), Msg(3, 1, false, Now.AddHours(-1)) };
        var reads = new[] { new MessageRead(1, Physicist.UserId, "Dr Who", Now.AddHours(-2)) };
        var staffRow = Assert.Single(ConversationList.Build(new MessageData([Conv(1)], messages, reads, []), [], [], new Dictionary<int, int>(),
            Physicist.UserId, isClient: false));
        Assert.Equal(1, staffRow.UnreadCount);   // message 3 only
        var clientRow = Assert.Single(ConversationList.Build(new MessageData([Conv(1)], messages, [], []), [], [], new Dictionary<int, int>(),
            Client.UserId, isClient: true));
        Assert.Equal(1, clientRow.UnreadCount);   // the practice's message 2
    }

    [Fact]
    public void A_site_waiting_longer_than_the_answer_time_shows_as_waiting_too_long()
    {
        // Sent on Wednesday 2 December: Thursday, Friday, Monday and Tuesday are four working days.
        var messages = new[] { Msg(1, 1, false, new DateTime(2026, 12, 2, 16, 0, 0)) };
        var reads = new[] { new MessageRead(1, Physicist.UserId, "Dr Who", Now) };
        var item = Assert.Single(MessageNotifications.Build(Sources(Physicist, [Conv(1)], messages, reads: reads), Now));
        Assert.Equal((NotificationKind.MessageWaiting, "Waiting 4 working days", true), (item.Kind, item.StateText, item.IsFail));

        // The practice answered: nothing waits.
        var answered = messages.Append(Msg(2, 1, true, Now.AddHours(-1))).ToArray();
        Assert.Empty(MessageNotifications.Build(Sources(Physicist, [Conv(1)], answered, reads: reads), Now));
        Assert.Equal(0, ConversationList.WorkingDaysBetween(new DateTime(2026, 12, 5), new DateTime(2026, 12, 6)));   // Saturday to Sunday
    }

    [Fact]
    public void A_client_sees_the_practices_decisions_and_new_messages_but_not_its_own_open_requests()
    {
        var requests = new[]
        {
            Request(1), Request(2, ClientWrites.Acknowledged, acknowledged: Now.AddDays(-1)), Request(3, ClientWrites.Declined, decided: Now.AddDays(-2)),
            Request(4, ClientWrites.Scheduled, decided: Now.AddDays(-40))
        };
        var conversations = new[] { Conv(9, ClientWrites.RequestConversation, request: 3) };
        var messages = new[] { Msg(1, 9, practice: true, Now.AddHours(-1)) };
        var items = MessageNotifications.Build(Sources(Client, conversations, messages, requests), Now).ToList();
        Assert.Equal(new[] { "request:2:Acknowledged", "request:3:Declined" }, items.Where(i => i.Kind == NotificationKind.ClientRequest).Select(i => i.Key).Order());
        var message = Assert.Single(items, i => i.Kind == NotificationKind.Message);
        Assert.Equal(ConversationList.RequestKey(3), message.Destination!.ConversationKey);
        Assert.DoesNotContain(items, i => i.Kind == NotificationKind.MessageWaiting);
    }

    [Fact]
    public void Two_conversations_about_one_request_show_as_one_row()
    {
        var conversations = new[] { Conv(1, ClientWrites.RequestConversation, request: 4), Conv(2, ClientWrites.RequestConversation, request: 4) };
        var messages = new[] { Msg(1, 1, false, Now.AddHours(-3)), Msg(2, 2, true, Now.AddHours(-2)) };
        var row = Assert.Single(ConversationList.Build(new MessageData(conversations, messages, [], []), [Request(4)], [], new Dictionary<int, int>(),
            Physicist.UserId, false));
        Assert.Equal(new[] { 1, 2 }, row.Messages.Select(m => m.Id));
        Assert.Null(row.WaitingSince);   // the practice spoke last
    }
}
