using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Sync;

/// <summary>
/// The email bridge's shared rules (MSG.20, SET.03, D-NEW-W6MAIL): reply codes in the address or the subject, the reply text
/// without the quoted message, the settings check, the mail-app fallback link and the Email channel of a notice kind.
/// </summary>
public class MailBridgeContractTests
{
    [Fact]
    public void A_reply_code_is_found_in_the_plus_address_or_the_subject_tag()
    {
        var token = MailBridge.NewToken();
        Assert.True(MailBridge.IsToken(token));
        Assert.NotEqual(token, MailBridge.NewToken());

        var address = MailBridge.ReplyAddress("olympus@practice.test", token);
        Assert.Equal($"olympus+{token}@practice.test", address);
        Assert.Null(MailBridge.ReplyAddress("not an address", token));
        Assert.Equal(token, MailBridge.FindToken(["someone@else.test", address!.ToUpperInvariant()], "Re: hello"));

        var subject = MailBridge.Subject("Room 2 door", token);
        Assert.Equal($"Room 2 door [Olympus #{token}]", subject);
        Assert.Equal(subject, MailBridge.Subject(subject, token));            // the tag is not added twice
        Assert.Equal(token, MailBridge.FindToken(["olympus@practice.test"], "RE: " + subject));
        Assert.Null(MailBridge.FindToken(["olympus@practice.test"], "Room 2 door"));
        Assert.Null(MailBridge.FindToken(["olympus+0000000000@practice.test"], null));    // 0 is not in the alphabet
    }

    [Fact]
    public void The_reply_text_stops_at_the_quoted_message()
    {
        Assert.Equal("Monday works.", MailBridge.ReplyText("Monday works.\r\n\r\nOn Mon 8 Nov, Olympus wrote:\r\n> We come on Monday."));
        Assert.Equal("Yes", MailBridge.ReplyText("Yes\n-----Original Message-----\nFrom: x"));
        Assert.Equal("Fine\nthanks", MailBridge.ReplyText("Fine\nthanks\n> quoted"));
        Assert.Equal("", MailBridge.ReplyText(null));
        Assert.Equal("", MailBridge.ReplyText("On Mon, Olympus wrote:\n> We come on Monday."));      // quote only: held, never the thread
        Assert.Equal("", MailBridge.ReplyText("> We come on Monday.\nSee you"));
        Assert.True(MailBridge.ReplyText(new string('a', ClientWrites.MaxBodyLength + 50)).Length <= ClientWrites.MaxBodyLength);
    }

    [Fact]
    public void Addresses_compare_without_the_plus_tag_and_case()
    {
        Assert.True(MailBridge.IsAddress("rae@site.test"));
        Assert.False(MailBridge.IsAddress("rae@"));
        Assert.False(MailBridge.IsAddress("a@b.test, c@d.test"));
        Assert.True(MailBridge.SameAddress("Rae+x@Site.test", "rae@site.test"));
        Assert.False(MailBridge.SameAddress("rae@site.test", "rae@other.test"));
        Assert.True(MailBridge.ReceivesMessages("Reports; Messages"));
        Assert.False(MailBridge.ReceivesMessages("Reports; Billing"));
    }

    [Fact]
    public void A_settings_change_is_checked_before_it_goes_to_the_service()
    {
        var good = new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "u", "p", "olympus@practice.test", "Olympus", null, 993,
            MailSecurity.Tls, null, null, null, 60);
        Assert.Null(MailBridge.UpdateProblem(good));
        Assert.NotNull(MailBridge.UpdateProblem(good with { SmtpPort = 0 }));
        Assert.NotNull(MailBridge.UpdateProblem(good with { FromAddress = "olympus" }));
        Assert.NotNull(MailBridge.UpdateProblem(good with { SmtpSecurity = "Maybe" }));
        Assert.NotNull(MailBridge.UpdateProblem(good with { MaxPerHour = MailBridge.MaxMaxPerHour + 1 }));
        Assert.NotNull(MailBridge.UpdateProblem(good with { ImapHost = "imap.practice.test", ReplyAddress = null }));    // replies need their mailbox
    }

    [Fact]
    public void The_mail_app_draft_holds_only_the_recipients_and_the_subject()
    {
        var link = EmailBridge.Mailto(["rae@site.test", "RAE@site.test", "bad", null, "bo@site.test"], "Room 2 door & more");
        Assert.NotNull(link);
        Assert.Equal("mailto", link!.Scheme);
        Assert.Equal("mailto:rae@site.test?to=bo@site.test&subject=Room%202%20door%20%26%20more", link.OriginalString);
        Assert.DoesNotContain("body", link.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.Null(EmailBridge.Mailto(["bad"], "x"));
    }

    [Fact]
    public void A_site_message_that_came_by_email_says_so_in_its_bubble()
    {
        var now = new DateTime(2026, 12, 12, 10, 0, 0);
        var byEmail = new Olympus_2.Models.Messages.ConversationMessage(1, 1, "Site", "Monday works.", null, "Rae", now, Via: MailBridge.ViaEmail);
        Assert.True(byEmail.CameByEmail);
        Assert.Equal("Rae · by email", new Olympus_2.ViewModels.Messages.MessageBubble(byEmail, false, "Rae", now, null, [], []).FromText);
        var typed = byEmail with { Via = null };
        Assert.False(typed.CameByEmail);
        Assert.False((byEmail with { Side = "Practice" }).CameByEmail);     // only a site's message comes in by email
    }

    [Fact]
    public void Contacts_can_receive_messages_by_email()
    {
        Assert.Contains(ContactNotices.Messages, ContactNotices.Kinds);
        Assert.Equal("Reports; Messages", ContactNotices.Join(true, false, false, messages: true));
        Assert.Equal(MailBridge.MessagesKind, ContactNotices.Messages);
    }

    [Fact]
    public void The_email_channel_is_stored_by_kind_name_and_carries_the_notice()
    {
        var state = new NotificationUserState();
        Assert.False(NotificationRouting.Uses(state, NotificationKind.QcOutOfLimit, NotificationChannel.Email));
        NotificationRouting.Set(state, NotificationKind.QcOutOfLimit, NotificationChannel.Email, true);
        Assert.Equal(["QcOutOfLimit"], state.EmailKinds);
        Assert.True(NotificationRouting.Uses(state, NotificationKind.QcOutOfLimit, NotificationChannel.Email));
        NotificationRouting.Set(state, NotificationKind.QcOutOfLimit, NotificationChannel.Email, false);
        Assert.Empty(state.EmailKinds);
    }
}
