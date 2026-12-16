using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus.SyncService.Mail;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus.Sync.Tests;

/// <summary>
/// A scheduled export end to end (Q80): the app makes the file, queues the email, the sync service sends it to a fake mail transport.
/// No real email. The data in the file is the data at the run, not at the time the schedule was saved.
/// </summary>
public sealed class ScheduledExportTests
{
    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };

    private static async Task<(SyncHarness H, Installation A, int SiteId)> SetUpAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.Service<MailSettingsStore>().Save(new MailConfig("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "secret", "olympus@practice.test", "Olympus", null, 993,
            MailSecurity.Tls, null, null, null, 60, null, "practice.test"));
        h.AddSiteAndUnit(a, "SN-1", "North Clinic");
        var siteId = h.As(a, () => EquipmentManager.GetUnits().Single().SiteID!.Value);
        using (var connection = a.Open()) Db.Execute(connection, "UPDATE Users SET Phone = '907-555-0100' WHERE Username = 'Admin'");   // the account's Users row reaches the service, which links it to the sync account
        await h.SyncAllAsync();
        return (h, a, siteId);
    }

    private static async Task RunAsync(SyncHarness h, Installation a, ExportSchedule schedule)
    {
        // The harness keeps its service address in memory, not in the database the check reads: say the service is there.
        ScheduledSends.HasService = () => true;
        Assert.Null(h.As(a, () => ExportSchedules.Run(schedule, DateTime.Now), Admin));
        await h.SyncAsync(a);
        Assert.Equal(1, await h.Service<ScheduledSendService>().RunDueAsync(TestContext.Current.CancellationToken, DateTimeOffset.UtcNow.AddHours(1)));
    }

    [Fact]
    public async Task A_csv_list_goes_out_with_the_rows_as_they_are_at_the_run_not_when_it_was_scheduled()
    {
        var (h, a, siteId) = await SetUpAsync();
        using var _ = h;
        var schedule = new ExportSchedule { Source = ExportSource.Units, ListName = "Units", NamesFilters = true, Format = ExportFormat.Csv, Recipients = ["boss@practice.test"] };
        h.AddUnit(a, siteId, "SN-2-ADDED-AFTER-SCHEDULING");   // a change made after the schedule was saved

        await RunAsync(h, a, schedule);

        var mail = Assert.Single(h.Mail.Sent);
        Assert.Equal("boss@practice.test", mail.To);
        Assert.StartsWith("Units_", mail.Attachment!.FileName);
        Assert.EndsWith(".csv", mail.Attachment.FileName);
        Assert.Equal("text/csv", mail.Attachment.ContentType);
        var csv = System.Text.Encoding.UTF8.GetString(mail.Attachment.Data);
        Assert.StartsWith("Site,Unit,Modality,Serial", csv);
        Assert.Contains("SN-1", csv);
        Assert.Contains("SN-2-ADDED-AFTER-SCHEDULING", csv);
        // The email only names the file; the data is in the file.
        Assert.DoesNotContain("SN-1", mail.Body);
        Assert.Contains("Units", mail.Body);
        Assert.Contains("attached", mail.Body);

        await h.SyncAsync(a);   // the sent row comes back with its file emptied
        Assert.Equal("Sent", Fixtures.Scalar(a, "SELECT State FROM ScheduledSends"));
        Assert.Equal(0L, Fixtures.Count(a, "SELECT COUNT(*) FROM ScheduledSends WHERE AttachmentData IS NOT NULL AND State = 'Sent'"));
    }

    [Fact]
    public async Task A_report_goes_out_as_a_pdf_and_a_list_can_go_as_a_pdf_too()
    {
        var (h, a, siteId) = await SetUpAsync();
        using var _ = h;
        await RunAsync(h, a, new ExportSchedule { Source = ExportSource.SiteAnnualSummary, SiteId = siteId, SiteName = "North Clinic", Recipients = ["boss@practice.test"] });
        await RunAsync(h, a, new ExportSchedule { Source = ExportSource.Units, ListName = "Units", NamesFilters = true, Format = ExportFormat.Pdf, Recipients = ["boss@practice.test"] });

        Assert.Equal(2, h.Mail.Sent.Count);
        foreach (var mail in h.Mail.Sent)
        {
            Assert.Equal("application/pdf", mail.Attachment!.ContentType);
            Assert.EndsWith(".pdf", mail.Attachment.FileName);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(mail.Attachment.Data, 0, 5));
        }
    }
}
