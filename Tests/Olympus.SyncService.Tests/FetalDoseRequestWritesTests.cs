using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// A site asks for a fetal dose estimate (B3.08): the request names no patient and every client account of the site sees it; the patient row is
/// the asking account's own, pulled only by it and staff; staff put the letter in it. Everything else a client tries is refused.
/// </summary>
public sealed class FetalDoseRequestWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _pat = null!, _client = null!, _other = null!;
    private string _me = null!, _otherUid = null!;
    private readonly string _site = NewUid(), _siteB = NewUid(), _unit = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var r = await _admin.PushAsync(Site(_site, "Harbor"), Site(_siteB, "Other"), Unit(_unit, _site, "SN-1"));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        (_pat, _) = await AccountAsync("pat", AccessLevel.Physicist);
        (_client, _me) = await AccountAsync("cli", AccessLevel.Client);
        (_other, _otherUid) = await AccountAsync("cli2", AccessLevel.Client);
    }

    private async Task<(SyncDriver, string)> AccountAsync(string name, string level)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, level, level == AccessLevel.Client ? [_site] : []))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static void Forbidden(ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private JsonObject Stored(string uid) => SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject());

    private PushChange Request(string by, string kind = FetalDoseWrites.Kind, params (string Column, JsonNode? Value)[] more)
    {
        var row = Row(("SiteID", Link(_site)), ("UnitID", Link(_unit)), ("Kind", kind), ("PreferredTo", "2026-11-13"), ("Status", ClientWrites.Open),
            ("CreatedByUserID", Link(by)), ("CreatedByName", "x"), ("CreatedDate", "2026-11-08 10:00:00"));
        foreach (var (column, value) in more) row[column] = value?.DeepClone();
        return Up("ClientRequests", NewUid(), row);
    }

    private static PushChange Patient(string request, string by, params (string Column, JsonNode? Value)[] more)
    {
        var row = Row(("RequestID", Link(request)), ("PatientMrn", "MRN-77"), ("PatientName", "Jane Example"), ("PatientBirthDate", "1990-02-03"),
            ("ExamDate", "2026-11-05"), ("Exams", "CT abdomen and pelvis"), ("GestationalWeeks", 12), ("Urgency", FetalDoseWrites.Routine), ("Note", null),
            ("CreatedByUserID", Link(by)), ("CreatedByName", "x"), ("CreatedDate", "2026-11-08 10:00:00"));
        foreach (var (column, value) in more) row[column] = value?.DeepClone();
        return Up(FetalDoseWrites.Table, NewUid(), row);
    }

    [Fact]
    public async Task Only_the_asking_account_and_staff_get_the_patient_and_staff_send_the_letter_back()
    {
        await SetUpAsync();
        var request = Request(_me);
        var patient = Patient(request.Uid!, _me);
        Assert.All((await _client.PushAsync(request, patient)).Results, Accepted);
        Assert.Equal("cli", Stored(patient.Uid!)["CreatedByName"]?.ToString());

        // The site's other account sees that a request waits, never the patient; the asking account and staff get both.
        var others = await _other.PullAllAsync();
        Assert.Contains(others, c => c.Uid == request.Uid && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(others, c => c.Uid == patient.Uid);
        Assert.Contains(await _client.PullAllAsync(), c => c.Uid == patient.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _pat.PullAllAsync(), c => c.Uid == patient.Uid && c.Op == SyncOp.Upsert);

        // Staff answer: the letter goes into the row and the request is Answered.
        var letter = Row(("LetterFileName", "Fetal dose letter.pdf"), ("Letter", new JsonObject { ["blob"] = Convert.ToBase64String("%PDF-1.7"u8.ToArray()) }),
            ("AnsweredBy", "Pat"), ("AnsweredDate", "2026-11-09"));
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, letter, Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        Accepted(await _pat.PushOneAsync(Up("ClientRequests", request.Uid!, Row(("Status", FetalDoseWrites.Answered)), Store.Find(request.Uid!)!.Seq, Clock.At(1))));
        var mine = (await _client.PullAllAsync()).Last(c => c.Uid == patient.Uid);
        Assert.Equal("Fetal dose letter.pdf", mine.Row!["LetterFileName"]?.ToString());
        Assert.Null(mine.Row["DoseReportID"]);   // hidden from the client
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == patient.Uid);
    }

    [Fact]
    public async Task A_client_can_not_name_the_patient_on_the_request_nor_write_the_answer()
    {
        await SetUpAsync();
        Forbidden(await _client.PushOneAsync(Request(_me, more: ("Note", "Jane Example, MRN-77"))));          // the request is seen by the whole site
        Forbidden(await _client.PushOneAsync(Request(_me, more: ("EventDate", "2026-11-05"))));
        Forbidden(await _client.PushOneAsync(Request(_me, more: ("PreferredTo", null))));                     // no answer-by day
        Forbidden(await _client.PushOneAsync(Request(_me, more: ("Status", FetalDoseWrites.Answered))));
        Forbidden(await _client.PushOneAsync(Request(_otherUid)));

        var request = Request(_me);
        Accepted(await _client.PushOneAsync(request));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("LetterFileName", "mine.pdf"))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("AnsweredBy", "me"))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("PatientMrn", null))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("Exams", "  "))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("GestationalWeeks", 60))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("ExamDate", "2030-01-01"))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("Urgency", "Yesterday"))));
        var patient = Patient(request.Uid!, _me);
        Accepted(await _client.PushOneAsync(patient));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me)));                                     // one per request
        Forbidden(await _client.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("PatientMrn", "MRN-78")), Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await _client.PushOneAsync(Del(FetalDoseWrites.Table, patient.Uid!, Store.Find(patient.Uid!)!.Seq))).Status);
    }

    [Fact]
    public async Task The_patient_goes_only_on_the_accounts_own_fetal_dose_request()
    {
        await SetUpAsync();
        var others = Request(_otherUid);
        Accepted(await _other.PushOneAsync(others));
        Forbidden(await _client.PushOneAsync(Patient(others.Uid!, _me)));                                       // another account's request
        Forbidden(await _client.PushOneAsync(Patient(others.Uid!, _otherUid)));
        var visit = Up("ClientRequests", NewUid(), Row(("SiteID", Link(_site)), ("Kind", "Visit"), ("Status", ClientWrites.Open), ("CreatedByUserID", Link(_me)),
            ("CreatedByName", "x"), ("CreatedDate", "2026-11-08 10:00:00")));
        Accepted(await _client.PushOneAsync(visit));
        Forbidden(await _client.PushOneAsync(Patient(visit.Uid!, _me)));                                         // not a fetal dose request
    }

    [Fact]
    public async Task An_app_from_before_fetal_dose_requests_does_not_get_one()
    {
        await SetUpAsync();
        var request = Request(_me);
        Accepted(await _client.PushOneAsync(request));
        _pat.CatalogueVersion = 78;
        Assert.DoesNotContain(await _pat.PullAllAsync(), c => c.Uid == request.Uid);
        _pat.CatalogueVersion = SyncSchema.Version;
        Assert.Contains(await _pat.PullAllAsync(), c => c.Uid == request.Uid && c.Op == SyncOp.Upsert);
    }
}
