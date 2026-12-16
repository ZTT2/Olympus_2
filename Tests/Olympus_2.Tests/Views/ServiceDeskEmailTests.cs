using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Views;

/// <summary>Email Service Desk… (Q90): the draft about a failed test or a follow-up, what may not go out, and its service call. Invented data; nothing is sent.</summary>
public class ServiceDeskEmailTests
{
    private const string CameraNote = "GPS 41.0 N ANNA EXAMPLE";

    /// <summary>A JPEG whose file holds a camera note after its first marker.</summary>
    internal static byte[] Photo(SKColor colour)
    {
        using var bitmap = new SKBitmap(640, 480);
        using (var canvas = new SKCanvas(bitmap)) canvas.Clear(colour);
        using var image = SKImage.FromBitmap(bitmap);
        var plain = image.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
        var note = Encoding.ASCII.GetBytes(CameraNote);
        return [.. plain[..2], 0xFF, 0xFE, 0, (byte)(note.Length + 2), .. note, .. plain[2..]];
    }

    internal static (int Session, TestResult Failed) FailedTest(ClientSiteSeed seed)
    {
        var session = TestingTestData.CompleteSession(seed.Ct, DateTime.Today.AddDays(-3), scale: 3);
        var id = session.Id ?? TestManager.GetSessions(seed.Ct.id!.Value).First().Id!.Value;
        var failed = TestManager.GetSession(id)!.Results.First(r => r.Status == TestStatus.Fail && r.ResultValue is not null);
        RecordAttachments.Add(TestPhotos.Table, id, TestPhotos.NameFor(failed.TestId, "Anna Example scan.jpg"), Photo(SKColors.SteelBlue), DateTime.Now);
        return (id, failed);
    }

    private static void Settle()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    private static string Decoded(string emlPath)
    {
        var text = File.ReadAllText(emlPath);
        var body = text.Split("\r\n\r\n")[2];
        return text[..text.IndexOf("\r\n\r\n", StringComparison.Ordinal)] + "\n" + Encoding.UTF8.GetString(Convert.FromBase64String(body[..body.IndexOf("--", StringComparison.Ordinal)].Replace("\r\n", "")));
    }

    [AvaloniaFact]
    public async Task A_failed_test_drafts_the_email_and_logs_the_call_only_after_the_user_says_it_went()
    {
        using var seed = new ClientSiteSeed();
        seed.Ct.ServiceContact = "Example Service, 555 0100, desk@example.com";
        Assert.True(EquipmentManager.EditUnit(seed.Ct));
        var (id, failed) = FailedTest(seed);
        var dialog = new DialogManager();
        var tab = new UnitTestingViewModel(dialog, readOnly: false, (_, _, _) => { });
        tab.Load(seed.Ct, EquipmentManager.GetSite(seed.Site));
        tab.SelectedSession = tab.Sessions.Single(s => s.Id == id);
        Assert.True(tab.CanEmailServiceDesk);
        tab.ServiceDesk.Launch = (_, _) => Task.FromResult(true);
        await tab.EmailServiceDeskCommand.ExecuteAsync(null);

        var compose = tab.ServiceDesk.Composer!;
        Assert.Equal(("desk@example.com", "Example Service"), (compose.To, compose.Vendor));
        Assert.Contains("Serial number: SN-CT2", compose.Body);
        Assert.Contains("Harbor Clinic", compose.Body);
        Assert.Contains($"Finding: {failed.TestName}: measured", compose.Body);
        Assert.Contains("Readings:", compose.Body);
        Assert.False(Assert.Single(compose.Photos).IsIncluded);

        // One finding only, with its photo.
        foreach (var other in compose.Findings.Where(f => f.Finding.Title != failed.TestName)) other.IsIncluded = false;
        compose.Photos[0].IsIncluded = true;
        Assert.Contains("1 photo attached.", compose.Body);
        Assert.Equal(compose.Findings.Count, compose.Findings.Count(f => f.Finding.Title == failed.TestName == compose.Body.Contains($"Finding: {f.Finding.Title}")));

        compose.SendCommand.Execute(null);
        Assert.Contains("no patient data", compose.ValidationMessage);
        compose.HasNoPatientData = true;
        compose.Body += "\nThe patient name is on the plate.";
        Assert.False(compose.HasNoPatientData);   // a change takes the tick off
        compose.HasNoPatientData = true;
        compose.SendCommand.Execute(null);
        Assert.Contains("\"patient name\"", compose.ValidationMessage);
        compose.Body = compose.Body.Replace("The patient name is on the plate.", "The tube arcs.");
        compose.HasNoPatientData = true;
        compose.SendCommand.Execute(null);
        Settle();

        var raw = File.ReadAllText(tab.ServiceDesk.LastDraftPath!);
        var email = Decoded(tab.ServiceDesk.LastDraftPath!);
        Assert.Contains("X-Unsent: 1", email);
        Assert.Contains("desk@example.com", email);
        Assert.Contains("The tube arcs.", email);
        Assert.Contains("Photo 1.jpg", raw);
        Assert.DoesNotContain("Anna", raw);   // the photo's own name does not go out
        Assert.Empty(ServiceCalls.Get(seed.Ct.id!.Value));

        tab.ServiceDesk.PendingYes!();
        var call = Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value));
        Assert.Equal(("Example Service", true), (call.Vendor, call.IsOpen));
        Assert.StartsWith("Emailed desk@example.com on", call.Description);
        Assert.Contains(failed.TestName, call.Description);
        var linked = ServiceCalls.LinkedIssueIds(call.Id);
        Assert.Equal(TestIssues.Get(seed.Ct.id).Where(i => i.TestId == failed.TestId).Select(i => i.Id).Order(), linked.Order());
    }

    [AvaloniaFact]
    public async Task A_follow_up_emails_its_own_finding_and_a_second_email_adds_a_line_to_the_open_call()
    {
        using var seed = new ClientSiteSeed();
        var (_, failed) = FailedTest(seed);
        TestIssues.OpenForFailures(TestManager.GetSessions(seed.Ct.id!.Value).Select(s => TestManager.GetSession(s.Id!.Value)!).First(), DateTime.Now);
        var issue = TestIssues.Get(seed.Ct.id).First(i => i.TestId == failed.TestId);
        RecordAttachments.Add("TestIssues", issue.Id, "plate.jpg", Photo(SKColors.DarkGreen), DateTime.Now);
        var page = new FollowUpsViewModel();
        var view = new FollowUpsView { DataContext = page };
        var window = TestWindows.Show(view, 1800, 1400);
        try
        {
            page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
            Settle();
            page.ServiceDesk.Launch = (_, _) => Task.FromResult(true);
            var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SheetEmailServiceDesk");
            Assert.True(button.IsEffectivelyVisible);
            button.Command!.Execute(button.CommandParameter);
            Settle();
            var shown = view.GetVisualDescendants().OfType<ServiceDeskEmailView>().Single();
            var compose = page.ServiceDesk.Composer!;
            Assert.Same(compose, shown.DataContext);
            Assert.Equal(2, compose.Photos.Count);   // the follow-up's and the test's
            Assert.Equal("", compose.To);
            compose.To = "help@example.org";
            compose.KeepsAddress = true;
            compose.HasNoPatientData = true;
            compose.SendCommand.Execute(null);
            Assert.Null(compose.ValidationMessage);
            Settle();
            page.ServiceDesk.PendingYes!();
            Settle();
            var call = Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value));
            Assert.Equal([issue.Id], ServiceCalls.LinkedIssueIds(call.Id));
            Assert.Equal("Example, help@example.org", EquipmentManager.GetUnit(seed.Ct.id!.Value)!.ServiceContact);

            // The next draft starts with the kept address, and its email joins the call that is still open.
            var second = ServiceDeskEmail.ForFollowUp(issue.Id);
            Assert.Equal(("help@example.org", false), (second.Address, second.CanKeepAddress));
            ServiceDeskEmail.Log(second, second.Findings, "Example", "Emailed help@example.org again", DateTime.Now);
            var one = Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value));
            Assert.Contains("\nEmailed help@example.org again", one.Description);
            Assert.Equal([issue.Id], ServiceCalls.LinkedIssueIds(one.Id));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A service contact is often the hospital's own department: one client's readings must not go to another client's address.</summary>
    [AvaloniaFact]
    public void The_address_comes_from_a_unit_of_the_same_site_only_also_after_a_merge()
    {
        using var seed = new ClientSiteSeed();
        var (id, _) = FailedTest(seed);
        var (other, _) = seed.Db.AddSiteAndUnit("Valley Clinic", "SN-VC");
        void Keep(string serial, int site, string contact) => Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = site, Modality = "CT", Make = "Example", Model = "Optima 660", SerialNumber = serial, Room = "9", Owner = "Admin", ServiceContact = contact
        }));
        Keep("SN-V2", other.SiteID!.Value, "Valley biomed, biomed@valley.example.org");
        Assert.Null(ServiceDeskEmail.ForSession(id).Address);

        RecordMerges.Merge(MergeKind.Site, seed.Site, other.SiteID!.Value, new Dictionary<string, MergeTake>());
        Assert.Equal("biomed@valley.example.org", ServiceDeskEmail.ForSession(id).Address);
    }

    /// <summary>The service can refuse a queued email: the service log says "queued", and "Emailed" only once it went.</summary>
    [AvaloniaTheory]
    [InlineData("Sent")]
    [InlineData("Failed")]
    [InlineData("Cancelled")]
    public async Task A_queued_email_is_logged_as_sent_only_after_it_was_sent(string outcome)
    {
        using var seed = new ClientSiteSeed();
        var (id, _) = FailedTest(seed);
        var said = new List<string>();
        var steps = new ServiceDeskEmailing(new DialogManager(), (message, _) => said.Add(message), () => { });
        var hasService = ScheduledSends.HasService;
        ScheduledSends.HasService = () => true;
        try
        {
            await steps.StartAsync(null, () => ServiceDeskEmail.ForSession(id));
            var compose = steps.Composer!;
            (compose.To, compose.SendsLater, compose.HasNoPatientData) = ("desk@example.com", true, true);
            compose.SendCommand.Execute(null);
            Assert.Null(compose.ValidationMessage);
            Settle();
        }
        finally
        {
            ScheduledSends.HasService = hasService;
        }

        string Log() => Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value)).Description!;
        Assert.StartsWith("Email to desk@example.com queued on", Log());
        Assert.Contains("not sent yet", Log());
        Assert.Equal(0, ServiceDeskEmail.SettleQueued());

        var send = Assert.Single(ScheduledSends.Queue(seed.Admin.UserId!.Value));
        Assert.Null(ScheduledSends.Reschedule(seed.Admin.UserId!.Value, send.Id, DateTime.Now.AddDays(5)));
        var findings = Log()[Log().IndexOf("not sent yet", StringComparison.Ordinal)..]["not sent yet".Length..];
        Db.Execute("UPDATE ScheduledSends SET State = $s, SentAt = $at, Problem = $p WHERE ID = $id", ("$s", outcome),
            ("$at", outcome == "Sent" ? new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc).ToString("O") : null), ("$p", outcome == "Failed" ? "The address is not on the approved list." : null), ("$id", send.Id));
        Assert.Equal(1, ServiceDeskEmail.SettleQueued());
        Assert.Equal(outcome switch
        {
            "Sent" => $"Emailed desk@example.com on {new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc).ToLocalTime():yyyy-MM-dd HH:mm}",
            "Failed" => "Email to desk@example.com not sent (The address is not on the approved list)",
            _ => "Email to desk@example.com cancelled, not sent"
        } + findings, Log());
        Assert.Equal(0, ServiceDeskEmail.SettleQueued());
    }

    [AvaloniaFact]
    public void Send_later_queues_the_text_and_the_photos_as_one_pdf_and_nothing_else()
    {
        using var seed = new ClientSiteSeed();
        var (id, _) = FailedTest(seed);
        var source = ServiceDeskEmail.ForSession(id);
        Assert.False(new ServiceDeskEmailViewModel(new DialogManager(), source, service: false).CanSendLater);
        var compose = new ServiceDeskEmailViewModel(new DialogManager(), source, service: true) { To = "desk@example.com", SendsLater = true, DayText = "nonsense" };
        compose.Photos[0].IsIncluded = true;
        compose.HasNoPatientData = true;
        Assert.Equal("Send Later", compose.PrimaryText);
        compose.SendCommand.Execute(null);
        Assert.Equal("Choose a day and a time.", compose.ValidationMessage);
        compose.DayText = DateTime.Today.AddDays(2).ToString("yyyy-MM-dd");
        Assert.Contains("approved list", compose.WhenPreview);
        compose.SendCommand.Execute(null);
        Assert.Null(compose.ValidationMessage);

        var queued = Assert.Single(ScheduledSends.Queue(seed.Admin.UserId!.Value));
        Assert.Equal(("Email", "desk@example.com"), (queued.Kind, queued.Recipients));
        var (name, data) = Db.Query("SELECT AttachmentName, AttachmentData FROM ScheduledSends", r => (r.GetString(0), (byte[])r.GetValue(1))).Single();
        Assert.EndsWith(".pdf", name);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(data, 0, 5));
        Assert.DoesNotContain(CameraNote, Encoding.Latin1.GetString(data));
    }

    [Fact]
    public void The_photos_are_written_anew_without_the_cameras_notes()
    {
        var original = Photo(SKColors.Maroon);
        Assert.Contains(CameraNote, Encoding.Latin1.GetString(original));
        var clean = ServiceDeskEmail.Clean(original)!;
        Assert.DoesNotContain(CameraNote, Encoding.Latin1.GetString(clean));
        Assert.Null(ServiceDeskEmail.Clean([1, 2, 3]));
    }

    [Theory]
    [InlineData("MRN 12345", true)]
    [InlineData("patient's name on the image", true)]
    [InlineData("Date of birth 1960", true)]
    [InlineData("The patient table does not move", false)]
    [InlineData("Patient dose is 12 % high", false)]
    public void The_plain_signs_of_patient_data_are_refused(string text, bool refused) =>
        Assert.Equal(refused, ServiceDeskEmail.PatientDataProblem("Subject", text) is not null);

    [Theory]
    [InlineData("Example Service, 555 0100, desk@example.com", "desk@example.com", "Example Service")]
    [InlineData("desk@example.com", "desk@example.com", null)]
    [InlineData("555 0100", null, null)]
    [InlineData(null, null, null)]
    public void The_address_and_the_company_come_from_the_service_contact(string? contact, string? address, string? company) =>
        Assert.Equal((address, company), (ServiceDeskEmail.AddressIn(contact), ServiceDeskEmail.CompanyIn(contact)));

    [AvaloniaFact]
    public void A_client_can_not_draft_one()
    {
        using var seed = new ClientSiteSeed();
        var (id, _) = FailedTest(seed);
        seed.As(seed.AddAccount("jo", AccessLevels.Client));
        Assert.ThrowsAny<Exception>(() => ServiceDeskEmail.ForSession(id));
        var tab = new UnitTestingViewModel(new DialogManager(), readOnly: true, (_, _, _) => { });
        tab.Load(seed.Ct, EquipmentManager.GetSite(seed.Site));
        tab.SelectedSession = tab.Sessions.First();
        Assert.False(tab.CanEmailServiceDesk);
    }
}
