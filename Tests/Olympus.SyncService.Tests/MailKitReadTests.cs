using MimeKit;
using Olympus.SyncService.Mail;

namespace Olympus.SyncService.Tests;

/// <summary>
/// How the MailKit transport reads an email (MSG.20, D-NEW-W6MAIL): the sender counts as verified only by the receiving
/// server's top Authentication-Results, automatic replies are known by their headers, and HTML loses its script and style.
/// </summary>
public sealed class MailKitReadTests
{
    private static HeaderList Headers(params (string Name, string Value)[] headers)
    {
        var list = new HeaderList();
        foreach (var (name, value) in headers) list.Add(name, value);
        return list;
    }

    [Theory]
    [InlineData("mx.practice.test; dmarc=pass header.from=site-a.test", true)]
    [InlineData("mx.practice.test; dkim=pass header.d=site-a.test; dmarc=none", true)]
    [InlineData("mx.practice.test; dkim=pass header.d=mail.site-a.test", false)]       // a subdomain of the From domain does not align
    [InlineData("mx.practice.test; dkim=pass header.d=evil.test; spf=pass smtp.mailfrom=evil.test", false)]
    [InlineData("mx.practice.test; dmarc=fail header.from=site-a.test", false)]
    [InlineData("mx.practice.test; dmarc=pass header.from=evil.test", false)]
    public void Only_a_pass_for_the_from_domain_verifies_the_sender(string results, bool verified) =>
        Assert.Equal(verified, MailKitTransport.SenderVerified(Headers(("Authentication-Results", results)), "rae@site-a.test", "mx.practice.test"));

    [Fact]
    public void A_pass_the_sender_wrote_does_not_count()
    {
        var headers = Headers(("Authentication-Results", "mx.practice.test; dmarc=fail header.from=site-a.test"),
            ("Authentication-Results", "mx.practice.test; dmarc=pass header.from=site-a.test"));
        Assert.False(MailKitTransport.SenderVerified(headers, "rae@site-a.test", "mx.practice.test"));       // lower down
        var forged = Headers(("Authentication-Results", "evil.test; dmarc=pass header.from=site-a.test"));
        Assert.False(MailKitTransport.SenderVerified(forged, "rae@site-a.test", "mx.practice.test"));        // another id, on top
        Assert.False(MailKitTransport.SenderVerified(Headers(("Authentication-Results", "mx.practice.test; dmarc=pass header.from=site-a.test")),
            "rae@site-a.test", null));                                                                      // no verifying server set
        Assert.False(MailKitTransport.SenderVerified(Headers(), "rae@site-a.test", "mx.practice.test"));
    }

    [Fact]
    public void Hostile_html_is_read_in_one_pass()
    {
        var html = string.Concat(Enumerable.Repeat("<script>", 50_000)) + string.Concat(Enumerable.Repeat("<<<<", 50_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        MailKitTransport.HtmlText(html);
        MailKitTransport.HtmlText(string.Concat(Enumerable.Repeat("<a ", 100_000)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), watch.Elapsed.ToString());
    }

    [Theory]
    [InlineData("Precedence", "bulk", true)]
    [InlineData("Precedence", "list", true)]
    [InlineData("X-Autoreply", "yes", true)]
    [InlineData("Auto-Submitted", "auto-replied", true)]
    [InlineData("Auto-Submitted", "no", false)]
    [InlineData("List-Id", "<news.site-a.test>", true)]
    [InlineData("Return-Path", "<>", true)]
    [InlineData("Subject", "Re: visit", false)]
    public void Automatic_replies_are_known_by_their_headers(string name, string value, bool automatic) =>
        Assert.Equal(automatic, MailKitTransport.IsAutomatic(Headers((name, value)), "rae@site-a.test", isReport: false));

    [Fact]
    public void Html_loses_script_style_and_comments_and_keeps_its_text()
    {
        var text = MailKitTransport.HtmlText("<html><head><style>p{color:red}</style></head><body><script>alert(1)</script><!-- hidden -->"
                                             + "<p>Monday works.</p><p>Rae &amp; Bo</p></body></html>");
        Assert.DoesNotContain("alert", text);
        Assert.DoesNotContain("color", text);
        Assert.DoesNotContain("hidden", text);
        Assert.Contains("Monday works.", text);
        Assert.Contains("Rae & Bo", text);
    }

    [Fact]
    public void A_whole_email_gives_its_sender_recipients_message_id_and_attachments()
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Rae, RSO", "rae@site-a.test"));
        message.To.Add(new MailboxAddress("Olympus", "olympus+k3m9q2x7tb@practice.test"));
        message.Subject = "Re: Room 2 door";
        message.MessageId = "abc@site-a.test";
        message.Headers.Insert(0, new Header("Authentication-Results", "mx.practice.test; dmarc=pass header.from=site-a.test"));
        var body = new BodyBuilder { TextBody = "Monday works." };
        body.Attachments.Add("plan.pdf", [1, 2, 3]);
        message.Body = body.ToMessageBody();

        var mail = MailKitTransport.Read(message.Headers, message.TextBody, message.HtmlBody, message.Attachments.Count(), isReport: false, "mx.practice.test");
        Assert.Equal("rae@site-a.test", mail.FromAddress);
        Assert.Equal("Rae, RSO", mail.FromName);
        Assert.Contains("olympus+k3m9q2x7tb@practice.test", mail.To);
        Assert.Equal("Re: Room 2 door", mail.Subject);
        Assert.Equal("abc@site-a.test", mail.MessageId?.Trim('<', '>'));
        Assert.True(mail.SenderVerified);
        Assert.Equal(1, mail.Attachments);
        Assert.False(mail.IsAutomatic);
    }
}
