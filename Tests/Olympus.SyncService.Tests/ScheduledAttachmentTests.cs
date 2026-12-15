using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>A scheduled email with a PDF or CSV file (Q80): the service checks the file again, never sends without it, and empties it when done. No real email.</summary>
public sealed class ScheduledAttachmentTests : IDisposable
{
    private readonly FakeMailTransport _mail = new();
    private readonly ServiceFixture _s;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _site = NewUid(), _contact = NewUid();
    private SyncDriver _phys = null!;

    public ScheduledAttachmentTests() =>
        _s = new ServiceFixture(settings => settings["Sync:MailPollSeconds"] = "0", services => services.AddSingleton<IMailTransport>(_mail));

    public void Dispose() => _s.Dispose();

    private ScheduledSendService Service => _s.Get<ScheduledSendService>();

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var adminSession = await _s.SignInAsync("admin");
        var admin = new SyncDriver(_s, adminSession);
        Assert.All((await admin.PushAsync(User(_adminUid, "admin", AccessLevel.Administrator), User(_physUid, "phys", AccessLevel.Physicist))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.All((await admin.PushAsync(Site(_site, "A"), Up("SiteContacts", _contact, Row(("SiteID", Link(_site)), ("Name", "Rae"), ("Email", "rae@site-a.test"),
            ("Receives", "Reports; Messages"), ("IsPrimary", 0))))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", adminSession, JsonContent.Create(
            new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus", null, 993,
                MailSecurity.Tls, null, null, null, 60, null, "x.test")))).StatusCode);
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
    }

    private PushChange Email(string uid, string? name, byte[]? data, string? hash = null, string kind = "Email", int? size = null) =>
        Up("ScheduledSends", uid, Row(("UserID", Link(_physUid)), ("Kind", kind), ("SendAt", "2026-12-16T09:00:00Z"), ("ConversationID", null),
            ("Subject", "Units list"), ("Body", "The Units list for Practice."), ("Recipients", "rae@site-a.test"), ("State", "Queued"), ("SentAt", null), ("Problem", null),
            ("CreatedAt", "2026-12-15T08:00:00Z"), ("AttachmentName", name), ("AttachmentSize", data is null ? size : size ?? data.Length),
            ("AttachmentSha256", hash ?? (data is null ? null : ScheduledAttachments.Sha256(data))), ("AttachmentData", data is null ? null : new JsonObject { ["blob"] = Convert.ToBase64String(data) })));

    private async Task<JsonObject> RowAsync(string uid) => (await _phys.PullAllAsync()).Last(c => c.Uid == uid).Row!;

    [Fact]
    public async Task A_pdf_goes_out_with_the_email_under_its_own_name_and_is_emptied_afterwards()
    {
        await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(Email(uid, "Units list.pdf", Pdf))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:00:00Z")));

        var sent = Assert.Single(_mail.Sent);
        Assert.Equal("Units list.pdf", sent.Attachment!.FileName);
        Assert.Equal("application/pdf", sent.Attachment.ContentType);
        Assert.Equal(Pdf, sent.Attachment.Data);
        var after = await RowAsync(uid);
        Assert.Equal("Sent", after["State"]!.GetValue<string>());
        Assert.Null(after["AttachmentData"]);   // the file is not kept once the email is out
    }

    [Fact]
    public async Task A_csv_goes_out_and_a_cancelled_send_must_not_keep_its_file()
    {
        await SetUpAsync();
        var csv = Encoding.UTF8.GetBytes("Site,Unit\nA,CT 1\n");
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(Email(uid, "units.csv", csv))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:00:00Z")));
        Assert.Equal("text/csv", Assert.Single(_mail.Sent).Attachment!.ContentType);

        var keep = NewUid();
        var queued = await _phys.PushOneAsync(Email(keep, "units.csv", csv));
        var cancelled = Email(keep, "units.csv", csv);
        cancelled.Row!["State"] = "Cancelled";
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(cancelled with { BaseSeq = queued.Seq, ChangedAt = Clock.At(30) })).Status);
        var emptied = Email(keep, "units.csv", null, size: csv.Length);
        emptied.Row!["State"] = "Cancelled";
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(emptied with { BaseSeq = queued.Seq, ChangedAt = Clock.At(31) })).Status);
    }

    [Fact]
    public async Task A_wrong_checksum_a_wrong_type_a_wrong_size_and_a_path_in_the_name_are_refused()
    {
        await SetUpAsync();
        var csv = Encoding.UTF8.GetBytes("a,b\n1,2\n");
        // Another file's checksum: the bytes do not match what the row says, so no other file can be named this way.
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.pdf", Pdf, hash: ScheduledAttachments.Sha256(csv)))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.pdf", Pdf, size: Pdf.Length + 1))).Status);
        // Wrong type: an executable, a PDF name over text, a CSV name over binary data.
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.exe", Pdf))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.pdf", csv))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.csv", Pdf.Concat(new byte[] { 0 }).ToArray()))).Status);
        // A path in the name.
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "../a.pdf", Pdf))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "C:\\a.pdf", Pdf))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "x/a.csv", csv))).Status);
        // A message carries no file.
        Assert.Equal(ChangeStatus.Rejected, (await _phys.PushOneAsync(Email(NewUid(), "a.pdf", Pdf, kind: "Message"))).Status);
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task A_file_over_ten_megabytes_is_refused()
    {
        await SetUpAsync();
        var big = new byte[(int)SyncPayload.MaxBlobColumnBytes + 1];
        Encoding.ASCII.GetBytes("%PDF-1.7").CopyTo(big, 0);
        Assert.NotEqual(ChangeStatus.Accepted, (await _phys.PushOneAsync(Email(NewUid(), "big.pdf", big))).Status);
        var limit = new byte[(int)SyncPayload.MaxBlobColumnBytes];
        Encoding.ASCII.GetBytes("%PDF-1.7").CopyTo(limit, 0);
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(Email(NewUid(), "limit.pdf", limit))).Status);
    }

    [Fact]
    public async Task A_row_without_its_file_waits_and_fails_after_a_day_and_never_sends_without_it()
    {
        await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _phys.PushOneAsync(Email(uid, "missing.pdf", null, size: 1234))).Status);
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:30:00Z")));
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-17T08:59:00Z")));
        Assert.Equal("Queued", (await RowAsync(uid))["State"]!.GetValue<string>());
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-17T09:00:00Z")));
        var failed = await RowAsync(uid);
        Assert.Equal("Failed", failed["State"]!.GetValue<string>());
        Assert.Contains("never arrived", failed["Problem"]!.GetValue<string>());
        Assert.Empty(_mail.Sent);
    }
}
