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

    private static readonly string SettingUid = SyncUid.Deterministic(AppSettingScope.Table, FetalDoseWrites.PatientDetailsSettingKey);

    private PushChange Setting(JsonNode? value) =>
        Store.Find(SettingUid) is { } stored ? Up(AppSettingScope.Table, SettingUid, Row(("Value", value)), stored.Seq) : Up(AppSettingScope.Table, SettingUid, Row(("Value", value)));

    /// <summary>The practice's setting is on by default (no row); <paramref name="patientDetails"/> false has an administrator turn it off.</summary>
    private async Task SetUpAsync(bool patientDetails = true)
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var r = await _admin.PushAsync(Site(_site, "Harbor"), Site(_siteB, "Other"), Unit(_unit, _site, "SN-1"));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        (_pat, _) = await AccountAsync("pat", AccessLevel.Physicist);
        (_client, _me) = await AccountAsync("cli", AccessLevel.Client);
        (_other, _otherUid) = await AccountAsync("cli2", AccessLevel.Client);
        if (!patientDetails) Accepted(await _admin.PushOneAsync(Setting(FetalDoseWrites.Off)));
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
        var report = Up("DoseReports", NewUid(), Row(("SiteID", Link(_site)), ("ExamType", "Fetal dose"), ("ExamDate", "2026")));
        Accepted(await _pat.PushOneAsync(report));
        var letter = Row(("DoseReportID", Link(report.Uid!)), ("LetterFileName", "Fetal dose letter.pdf"), ("Letter", new JsonObject { ["blob"] = Convert.ToBase64String("%PDF-1.7"u8.ToArray()) }),
            ("AnsweredBy", "Pat"), ("AnsweredDate", "2026-11-09"));
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, letter, Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        Accepted(await _pat.PushOneAsync(Up("ClientRequests", request.Uid!, Row(("Status", FetalDoseWrites.Answered)), Store.Find(request.Uid!)!.Seq, Clock.At(1))));
        var mine = (await _client.PullAllAsync()).Last(c => c.Uid == patient.Uid);
        Assert.Equal("Fetal dose letter.pdf", mine.Row!["LetterFileName"]?.ToString());
        Assert.NotNull(Stored(patient.Uid!)["DoseReportID"]);
        Assert.Null(mine.Row["DoseReportID"]);   // hidden from the client, its own row too
        Assert.NotNull((await _pat.PullAllAsync()).Last(c => c.Uid == patient.Uid).Row!["DoseReportID"]);
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == patient.Uid);
    }

    [Fact]
    public async Task History_conflicts_and_deleted_copies_keep_neither_the_patient_nor_the_letter()
    {
        await SetUpAsync();
        var request = Request(_me);
        var patient = Patient(request.Uid!, _me);
        Assert.All((await _client.PushAsync(request, patient)).Results, Accepted);
        var pdf = Convert.ToBase64String("%PDF-1.7 fetal letter"u8.ToArray());
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("Letter", new JsonObject { ["blob"] = pdf }), ("AnsweredBy", "Pat")),
            Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        var seq = Store.Find(patient.Uid!)!.Seq;
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("AnsweredDate", "2026-11-09")), seq, Clock.At(2))));
        // An older copy from another computer loses: the loser is kept as a conflict.
        await _admin.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("AnsweredBy", "Admin")), seq, Clock.At(1)));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del(FetalDoseWrites.Table, patient.Uid!, Store.Find(patient.Uid!)!.Seq))).Status);

        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Payload FROM Rows WHERE TableName = $t UNION ALL SELECT Payload FROM RowHistory WHERE TableName = $t " +
                              "UNION ALL SELECT LoserPayload FROM Conflicts WHERE TableName = $t";
        command.Parameters.AddWithValue("$t", FetalDoseWrites.Table);
        var copies = 0;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            copies++;
            var text = reader.GetString(0);
            foreach (var kept in new[] { "MRN-77", "Jane Example", "1990-02-03", pdf }) Assert.DoesNotContain(kept, text);
        }
        Assert.True(copies >= 3);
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
        var withdrawn = Request(_me);
        Accepted(await _client.PushOneAsync(withdrawn));
        Accepted(await _client.PushOneAsync(Up("ClientRequests", withdrawn.Uid!, Row(("Status", ClientWrites.Withdrawn)), Store.Find(withdrawn.Uid!)!.Seq, Clock.At(1))));
        Forbidden(await _client.PushOneAsync(Patient(withdrawn.Uid!, _me)));                                     // no longer open
    }

    [Fact]
    public async Task With_patient_details_off_only_the_sites_reference_arrives_from_any_account()
    {
        await SetUpAsync(patientDetails: false);
        var request = Request(_me);
        Accepted(await _client.PushOneAsync(request));
        // Off: the MRN, the name and the birth date are refused, also one at a time, and a row without the site's reference.
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me)));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("PatientMrn", null), ("PatientBirthDate", null), ("Reference", "A-17"))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("PatientMrn", null), ("PatientName", null), ("PatientBirthDate", null))));
        Forbidden(await _client.PushOneAsync(Patient(request.Uid!, _me, ("PatientMrn", null), ("PatientName", null), ("PatientBirthDate", null),
            ("Reference", new string('x', FetalDoseWrites.MaxReferenceLength + 1)))));
        var patient = Patient(request.Uid!, _me, ("PatientMrn", null), ("PatientName", null), ("PatientBirthDate", null), ("Reference", "A-17"));
        Accepted(await _client.PushOneAsync(patient));

        // Staff can't add a patient to it either; their answer without one goes in.
        Forbidden(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("PatientMrn", "MRN-77")), Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("AnsweredBy", "Pat")), Store.Find(patient.Uid!)!.Seq, Clock.At(2))));
        Assert.Equal("A-17", Stored(patient.Uid!)["Reference"]!.GetValue<string>());
        Assert.Null(Stored(patient.Uid!)["PatientMrn"]);

        // Turned on: the patient arrives again, and a client's new row needs the MRN.
        Accepted(await _admin.PushOneAsync(Setting("1")));
        var second = Request(_me);
        Accepted(await _client.PushOneAsync(second));
        Forbidden(await _client.PushOneAsync(Patient(second.Uid!, _me, ("PatientMrn", null), ("Reference", "A-18"))));
        var named = Patient(second.Uid!, _me, ("Reference", "A-18"));
        Accepted(await _client.PushOneAsync(named));

        // Off again: the stored row loses its patient, staff still answer it, and nobody adds a patient value back.
        Accepted(await _admin.PushOneAsync(Setting(FetalDoseWrites.Off)));
        Assert.Null(Stored(named.Uid!)["PatientName"]);
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, named.Uid!, Row(("AnsweredBy", "Pat")), Store.Find(named.Uid!)!.Seq, Clock.At(3))));
        Forbidden(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, named.Uid!, Row(("PatientName", "Someone Else")), Store.Find(named.Uid!)!.Seq, Clock.At(4))));
        // A client may not turn the setting on.
        Forbidden(await _client.PushOneAsync(Setting("1")));
        Accepted(await _admin.PushOneAsync(Setting(null)));   // an empty value is on, like no row
        var third = Request(_me);
        Accepted(await _client.PushOneAsync(third));
        Accepted(await _client.PushOneAsync(Patient(third.Uid!, _me)));
    }

    [Fact]
    public async Task Staff_can_not_move_a_request_to_another_account()
    {
        await SetUpAsync();
        var request = Request(_me);
        var patient = Patient(request.Uid!, _me);
        Assert.All((await _client.PushAsync(request, patient)).Results, Accepted);
        var others = Request(_otherUid);
        Accepted(await _other.PushOneAsync(others));

        foreach (var staff in new[] { _pat, _admin })
        {
            Forbidden(await staff.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("CreatedByUserID", Link(_otherUid))), Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
            Forbidden(await staff.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("RequestID", Link(others.Uid!))), Store.Find(patient.Uid!)!.Seq, Clock.At(1))));
        }
        Assert.DoesNotContain(await _other.PullAllAsync(), c => c.Uid == patient.Uid);
        Accepted(await _pat.PushOneAsync(Up(FetalDoseWrites.Table, patient.Uid!, Row(("AnsweredBy", "Pat")), Store.Find(patient.Uid!)!.Seq, Clock.At(2))));
    }

    [Fact]
    public async Task Turning_patient_details_off_clears_stored_rows()
    {
        await SetUpAsync();
        var request = Request(_me);
        var patient = Patient(request.Uid!, _me, ("Reference", "A-17"));
        Assert.All((await _client.PushAsync(request, patient)).Results, Accepted);
        var before = Store.Find(patient.Uid!)!.Seq;
        await _pat.PullAllAsync();

        Accepted(await _admin.PushOneAsync(Setting(FetalDoseWrites.Off)));

        Assert.True(Store.Find(patient.Uid!)!.Seq > before);   // a new version, so every computer pulls it
        foreach (var column in FetalDoseWrites.PatientColumns) Assert.Null(Stored(patient.Uid!)[column]);
        Assert.Equal("A-17", Stored(patient.Uid!)["Reference"]!.GetValue<string>());
        Assert.Equal("CT abdomen and pelvis", Stored(patient.Uid!)["Exams"]!.GetValue<string>());
        var pulled = (await _pat.PullAllAsync()).Last(c => c.Uid == patient.Uid);
        Assert.Null(pulled.Row!["PatientMrn"]);
        Assert.Null((await _client.PullAllAsync()).Last(c => c.Uid == patient.Uid).Row!["PatientName"]);
        var seq = Store.Find(patient.Uid!)!.Seq;
        Accepted(await _admin.PushOneAsync(Setting(" 0 ")));   // still off: nothing changes again
        Assert.Equal(seq, Store.Find(patient.Uid!)!.Seq);
    }

    [Fact]
    public async Task An_answered_letter_is_not_overwritten_silently()
    {
        await SetUpAsync();
        var request = Request(_me);
        var patient = Patient(request.Uid!, _me);
        Assert.All((await _client.PushAsync(request, patient)).Results, Accepted);
        var first = "%PDF-1.7 first letter"u8.ToArray();
        JsonObject Pdf(byte[] bytes) => new() { ["blob"] = Convert.ToBase64String(bytes) };
        PushChange Answer(int at, params (string Column, JsonNode? Value)[] values) =>
            Up(FetalDoseWrites.Table, patient.Uid!, Row(values), Store.Find(patient.Uid!)!.Seq, Clock.At(at));
        Accepted(await _pat.PushOneAsync(Answer(1, ("Letter", Pdf(first)), ("AnsweredBy", "Pat"), ("AnsweredDate", "2026-11-09"))));

        Forbidden(await _admin.PushOneAsync(Answer(2, ("Letter", Pdf("%PDF-1.7 another"u8.ToArray())))));
        Forbidden(await _pat.PushOneAsync(Answer(2, ("Letter", null))));
        Forbidden(await _pat.PushOneAsync(Answer(2, ("Letter", Pdf("%PDF-1.7 another"u8.ToArray())), ("AnsweredBy", "Pat"))));
        Accepted(await _pat.PushOneAsync(Answer(3, ("Letter", Pdf("%PDF-1.7 second letter"u8.ToArray())), ("AnsweredBy", "Lee"), ("AnsweredDate", "2026-11-12"))));

        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Payload FROM RowHistory WHERE Uid = $u";
        command.Parameters.AddWithValue("$u", patient.Uid!);
        var kept = new List<JsonObject>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) kept.Add(JsonNode.Parse(reader.GetString(0))!.AsObject());
        var answered = Assert.Single(kept, k => k["letterSha256"] is not null);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(first)), answered["letterSha256"]!.GetValue<string>());
        Assert.Equal("Pat", SyncPayload.Row(answered)["AnsweredBy"]!.GetValue<string>());
        Assert.Null(SyncPayload.Row(answered)["Letter"]);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData(" 0 ", false)]
    [InlineData("false", false)]
    [InlineData("Off", false)]
    [InlineData("1", true)]
    [InlineData("", true)]
    public async Task The_setting_is_read_leniently_and_only_an_off_value_turns_patient_details_off(string value, bool on)
    {
        await SetUpAsync();
        Accepted(await _admin.PushOneAsync(Setting(value)));
        var request = Request(_me);
        Accepted(await _client.PushOneAsync(request));
        Assert.Equal(on ? ChangeStatus.Accepted : ChangeStatus.Rejected, (await _client.PushOneAsync(Patient(request.Uid!, _me))).Status);
        Assert.True(FetalDoseWrites.IsOffValue(JsonValue.Create(false)));
        Assert.True(FetalDoseWrites.IsOffValue(JsonValue.Create(0)));
        Assert.False(FetalDoseWrites.IsOffValue(null));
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
