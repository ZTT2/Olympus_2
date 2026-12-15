using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Services;

public class PdfPasswordTests
{
    private static byte[] Pdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(c => c.Page(p => p.Content().Text("Report"))).GeneratePdf();
    }

    [Fact]
    public void A_locked_pdf_has_encryption_and_a_blank_password_leaves_it_open()
    {
        var open = Pdf();
        Assert.False(PdfPassword.IsLocked(open));
        Assert.Same(open, PdfPassword.Protect(open, ""));
        var locked = PdfPassword.Protect(open, "s3cret-pass");
        Assert.True(PdfPassword.IsLocked(locked));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(locked, 0, 4));
    }

    [Fact]
    public void Short_passwords_are_refused()
    {
        Assert.NotNull(PdfPassword.Problem("abc"));
        Assert.Null(PdfPassword.Problem("abcd"));
    }

    [Fact]
    public void The_email_draft_locks_pdf_attachments_only_when_a_password_is_set()
    {
        var pdf = Pdf();
        var to = new List<EmailAddress>();
        var attachments = new[] { new EmailAttachment("r.pdf", pdf), new EmailAttachment("n.txt", new byte[] { 1 }, "text/plain") };
        var open = new ReportEmailChoice(to, to, "S", "B", false).ToDraft(attachments);
        Assert.False(PdfPassword.IsLocked(open.Attachments[0].Content));
        var locked = new ReportEmailChoice(to, to, "S", "B", false) { PdfPassword = "secret1" }.ToDraft(attachments);
        Assert.True(PdfPassword.IsLocked(locked.Attachments[0].Content));
        Assert.Equal(new byte[] { 1 }, locked.Attachments[1].Content);
    }
}
