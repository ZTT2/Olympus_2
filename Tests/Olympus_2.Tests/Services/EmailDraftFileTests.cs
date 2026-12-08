using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The email draft file (.eml) and the report email's subject, body and recipients.</summary>
public class EmailDraftFileTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 8, 14, 5, 0, TimeSpan.FromHours(-9));

    private static string Decode(string encodedWords) =>
        string.Concat(Regex.Matches(encodedWords, @"=\?utf-8\?B\?([^?]*)\?=").Select(m => Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups[1].Value))));

    /// <summary>A header's value with its folded lines joined.</summary>
    private static string HeaderOf(string eml, string name)
    {
        var m = Regex.Match(eml, $@"^{name}: (.*?)\r\n(?![ \t])", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(m.Success, $"no {name} header");
        return m.Groups[1].Value.Replace("\r\n ", " ", StringComparison.Ordinal);
    }

    [Fact]
    public void The_draft_is_an_unsent_mime_message_with_the_pdf_attached()
    {
        var pdf = Enumerable.Range(0, 3000).Select(i => (byte)(i % 251)).ToArray();
        var draft = new EmailDraft(
            [new EmailAddress("jane@clinic.org", "Jane Doe"), new EmailAddress("rso@clinic.org")],
            [new EmailAddress("zoe@clinic.org", "Zoë Brontë")],
            "Test Hospital – Siemens Ysio performance test report – 2026-12-08",
            "Dear Jane,\nAttached.\n\nKind regards",
            [new EmailAttachment("Test Hospital_Siemens Ysio_Annual survey_2026-12-08.pdf", pdf)]);

        var eml = EmailDraftFile.Build(draft, At, "BOUNDARY");

        Assert.StartsWith("X-Unsent: 1\r\n", eml);
        Assert.DoesNotMatch(@"(?<!\r)\n", eml);                       // CRLF everywhere
        Assert.All(eml.Split("\r\n"), line => Assert.True(line.Length <= 998));
        Assert.Equal("Jane Doe <jane@clinic.org>, rso@clinic.org", HeaderOf(eml, "To"));
        Assert.Equal("Zoë Brontë", Decode(HeaderOf(eml, "Cc")));
        Assert.Contains("<zoe@clinic.org>", HeaderOf(eml, "Cc"));
        Assert.Equal(draft.Subject, Decode(HeaderOf(eml, "Subject")));  // the en dashes: RFC 2047 encoded words
        Assert.Equal("Tue, 08 Dec 2026 14:05:00 -0900", HeaderOf(eml, "Date"));
        Assert.Equal("1.0", HeaderOf(eml, "MIME-Version"));
        Assert.Equal("multipart/mixed; boundary=\"BOUNDARY\"", HeaderOf(eml, "Content-Type"));
        Assert.DoesNotContain("\r\nFrom:", eml);                       // the mail app's own account sends it
        Assert.EndsWith("--BOUNDARY--\r\n", eml);

        var parts = eml.Split("--BOUNDARY\r\n");
        Assert.Equal(3, parts.Length);                                 // preamble, body, attachment
        var body = parts[1].Split("\r\n\r\n", 2);
        Assert.Contains("Content-Type: text/plain; charset=utf-8", body[0]);
        Assert.Equal("Dear Jane,\r\nAttached.\r\n\r\nKind regards", Encoding.UTF8.GetString(Convert.FromBase64String(body[1].Replace("\r\n", "", StringComparison.Ordinal))));

        var attachment = parts[2].Split("\r\n\r\n", 2);
        Assert.Contains("Content-Type: application/pdf; name=\"Test Hospital_Siemens Ysio_Annual survey_2026-12-08.pdf\"", attachment[0]);
        Assert.Contains("Content-Disposition: attachment; filename=\"Test Hospital_Siemens Ysio_Annual survey_2026-12-08.pdf\"", attachment[0]);
        Assert.Contains("Content-Transfer-Encoding: base64", attachment[0]);
        var lines = attachment[1].Replace("--BOUNDARY--\r\n", "", StringComparison.Ordinal).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.All(lines, l => Assert.True(l.Length <= 76));
        Assert.Equal(76, lines[0].Length);
        Assert.Equal(pdf, Convert.FromBase64String(string.Concat(lines)));
    }

    [Fact]
    public void A_non_ascii_file_name_and_a_long_subject_are_encoded_words_of_at_most_75_characters()
    {
        var subject = string.Concat(Enumerable.Repeat("Hôpital Sainte–Thérèse ", 6)).Trim();
        var draft = new EmailDraft([new EmailAddress("a@b.org")], [], subject, "x",
            [new EmailAttachment("Hôpital_rapport.pdf", [1, 2, 3])]);

        var eml = EmailDraftFile.Build(draft, At, "B");

        var words = Regex.Matches(HeaderOf(eml, "Subject"), @"=\?utf-8\?B\?[^?]*\?=").Select(m => m.Value).ToList();
        Assert.True(words.Count > 1);
        Assert.All(words, w => Assert.True(w.Length <= 75));
        Assert.Equal(subject, Decode(HeaderOf(eml, "Subject")));
        var disposition = HeaderOf(eml, "Content-Disposition");
        Assert.StartsWith("attachment; filename=\"=?utf-8?B?", disposition);
        Assert.Equal("Hôpital_rapport.pdf", Decode(disposition));
    }

    [Fact]
    public void Write_puts_the_draft_in_a_new_temporary_eml_file()
    {
        var draft = new EmailDraft([new EmailAddress("a@b.org")], [], "Site – unit performance test report – 2026-12-08", "x", []);
        var path = EmailDraftFile.Write(draft, At);
        try
        {
            Assert.Equal(".eml", Path.GetExtension(path));
            Assert.StartsWith("X-Unsent: 1\r\n", File.ReadAllText(path));
            Assert.NotEqual(path, EmailDraftFile.Write(draft, At));     // its own folder each time
        }
        finally
        {
            File.Delete(path);
            TempReportFile.RemoveFolderOf(path);
        }
    }

    [Fact]
    public async Task Only_an_eml_file_that_exists_is_opened_in_the_mail_app()
    {
        var opened = new List<string>();
        Task<bool> Launch(Avalonia.Controls.Control? _, string p)
        {
            opened.Add(p);
            return Task.FromResult(true);
        }

        var path = EmailDraftFile.Write(new EmailDraft([], [], "s", "b", []), At);
        try
        {
            Assert.True(await LauncherService.OpenEmailDraftAsync(null, path, Launch));
            Assert.False(await LauncherService.OpenEmailDraftAsync(null, Path.ChangeExtension(path, ".exe"), Launch));
            Assert.False(await LauncherService.OpenEmailDraftAsync(null, path + ".missing.eml", Launch));
            Assert.Equal(new[] { path }, opened);
        }
        finally
        {
            File.Delete(path);
            TempReportFile.RemoveFolderOf(path);
        }
    }

    // ------------------------------------------------------------------ subject, body, recipients

    private static SiteContact Contact(string name, string? email, bool primary = false) =>
        new() { Name = name, Email = email, IsPrimary = primary, SiteId = 1 };

    [Fact]
    public void The_report_goes_to_the_primary_contact_else_the_first_contact_with_an_email_address()
    {
        var primary = Contact("Pat Primary", "pat@clinic.org", primary: true);
        var other = Contact("Olga Other", "olga@clinic.org");
        var noEmail = Contact("Nina Nomail", null, primary: true);
        var bad = Contact("Bad Address", "not-an-address");

        Assert.Same(primary, ReportEmail.DefaultRecipient([other, primary]));
        Assert.Same(other, ReportEmail.DefaultRecipient([noEmail, bad, other]));
        Assert.Null(ReportEmail.DefaultRecipient([noEmail, bad]));
        Assert.Equal(new[] { other }, ReportEmail.WithEmail([noEmail, bad, other]));
    }

    [Fact]
    public void Typed_addresses_are_checked_and_take_a_known_contacts_name()
    {
        var contacts = new[] { Contact("Pat Primary", "pat@clinic.org", primary: true) };

        var list = ReportEmail.ParseAddresses("PAT@clinic.org; extra@clinic.org, pat@clinic.org", contacts, out var problem);

        Assert.Null(problem);
        Assert.Equal(new[] { new EmailAddress("PAT@clinic.org", "Pat Primary"), new EmailAddress("extra@clinic.org") }, list);
        Assert.Null(ReportEmail.ParseAddresses("pat@clinic.org; nope", contacts, out problem));
        Assert.Equal("\"nope\" doesn't look like an email address.", problem);
        Assert.Empty(ReportEmail.ParseAddresses("  ", contacts, out _)!);
        Assert.Equal("a@x.org; b@x.org", ReportEmail.AddAddress("a@x.org;", "b@x.org"));
        Assert.Equal("a@x.org", ReportEmail.AddAddress("a@x.org", "A@x.org"));
    }

    [Fact]
    public void The_subject_and_the_body_template_fill_in_the_site_unit_date_and_reports()
    {
        var date = new DateTime(2026, 12, 8);
        Assert.Equal("Test Hospital – Siemens Ysio performance test report – 2026-12-08", ReportEmail.Subject("Test Hospital", "Siemens Ysio", date));

        var values = ReportEmail.Values("Test Hospital", null, "Siemens Ysio", date, ["Siemens Ysio · Annual survey · 2026-12-08"], "Dr Test");
        var body = ReportEmail.Expand(ReportEmail.DefaultBodyTemplate, values);

        Assert.StartsWith("Dear Test Hospital team,\n", body);
        Assert.Contains("for Test Hospital:\n- Siemens Ysio · Annual survey · 2026-12-08\n", body);
        Assert.EndsWith("Kind regards,\nDr Test", body);
        Assert.Equal("Hi Pat, {unknown} 2026-12-08",
            ReportEmail.Expand("Hi {contact}, {unknown} {date}", ReportEmail.Values("S", "Pat", "U", date, [], null)));
    }
}
