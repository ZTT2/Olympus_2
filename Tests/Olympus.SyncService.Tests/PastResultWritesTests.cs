using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Imported past results (<see cref="PastResultWriteCheck"/>, Q37): in the account's own name, never signed, never changed, undone by their importer.</summary>
public sealed class PastResultWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _other = null!, _trainee = null!, _client = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid(), _clientUid = NewUid();
    private readonly string _site = NewUid(), _unit = NewUid();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        _s.AddAccount("trainee", AccessLevel.Trainee);
        _s.AddAccount("client", AccessLevel.Client);
        var response = await _admin.PushAsync(User(_physUid, "phys", AccessLevel.Physicist), User(_otherUid, "other", AccessLevel.Physicist),
            User(_traineeUid, "trainee", AccessLevel.Trainee), User(_clientUid, "client", AccessLevel.Client), Site(_site, "Example Hospital"), Unit(_unit, _site, "SN-1"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        _client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
    }

    private static void Accepted(ChangeResult result) => Assert.Equal((ChangeStatus.Accepted, null), (result.Status, result.Reason));

    private static void Forbidden(ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static string When(int minutes) => Clock.At(minutes).UtcDateTime.ToString("O");

    private static PushChange Import(string uid, string user, long? baseSeq = null, string name = "Typed Name", string file = "old.csv", DateTimeOffset? at = null) =>
        Up(PastResultWriteCheck.Imports, uid, Row(("Kind", "Spreadsheet"), ("FileName", file), ("FileHash", new string('a', 64)), ("ImportedDate", When(0)),
            ("ImportedByUserID", Link(user)), ("ImportedBy", name)), baseSeq, at);

    private PushChange Test(string uid, string user, string? import = null, long? baseSeq = null, DateTimeOffset? at = null, params (string Column, JsonNode? Value)[] more)
    {
        var row = Row(("UnitID", Link(_unit)), ("TestDate", "2021-04-03"), ("TestType", "Past test"), ("Physicist", "R. Moss"), ("Status", "Imported"), ("Version", 1),
            ("ImportID", import is null ? null : Link(import)), ("ImportedDate", When(0)), ("ImportedByUserID", Link(user)), ("ImportedBy", "Typed Name"), ("OriginalDateText", "3/4/2021"));
        foreach (var (column, value) in more) row[column] = value?.DeepClone();
        return Up("TestSessions", uid, row, baseSeq, at);
    }

    private PushChange Signed(string uid, string day, string signed, long? baseSeq = null, DateTimeOffset? at = null) =>
        Up("TestSessions", uid, Row(("UnitID", Link(_unit)), ("TestDate", day), ("Status", "Complete"), ("Version", 1), ("SignedBy", "Dr Phys"), ("SignedDate", signed)), baseSeq, at);

    private static PushChange File(string uid, string import, string name = "old.csv", long? baseSeq = null, DateTimeOffset? at = null) =>
        Up("RecordAttachments", uid, Row(("EntityTable", "PastResultImports"), ("EntityUid", import), ("FileName", name), ("Data", null), ("AddedDate", When(0))), baseSeq, at);

    [Fact]
    public async Task An_import_is_added_in_the_accounts_own_name_and_the_service_writes_the_name()
    {
        await SetUpAsync();
        var import = await _phys.PushOneAsync(Import(NewUid(), _physUid));
        Accepted(import);
        var test = await _phys.PushOneAsync(Test(NewUid(), _physUid, import.Uid));
        Accepted(test);
        Accepted(await _phys.PushOneAsync(File(NewUid(), import.Uid)));
        foreach (var uid in new[] { import.Uid, test.Uid })
            Assert.DoesNotContain("Typed Name", _s.Get<IRowStore>().Find(uid)!.Payload);
        Forbidden(await _phys.PushOneAsync(Import(NewUid(), _otherUid)));
        Forbidden(await _phys.PushOneAsync(Test(NewUid(), _otherUid)));
        Forbidden(await _other.PushOneAsync(Test(NewUid(), _otherUid, import.Uid)));   // adding to another account's import
        Forbidden(await _other.PushOneAsync(File(NewUid(), import.Uid)));
        Accepted(await _admin.PushOneAsync(Import(NewUid(), _physUid)));   // the first upload sends everybody's
        Assert.False(_s.Get<IRowStore>().Find(test.Uid)!.ClientVisible);
        Assert.False(_s.Get<IRowStore>().Find(import.Uid)!.ClientVisible);
    }

    [Fact]
    public async Task Trainees_and_clients_add_none()
    {
        await SetUpAsync();
        foreach (var (driver, uid) in new[] { (_trainee, _traineeUid), (_client, _clientUid) })
        {
            Forbidden(await driver.PushOneAsync(Import(NewUid(), uid)));
            Forbidden(await driver.PushOneAsync(Test(NewUid(), uid)));
        }
    }

    [Fact]
    public async Task An_imported_test_has_no_signature_and_its_dates_make_sense()
    {
        await SetUpAsync();
        foreach (var (column, value) in new (string, JsonNode?)[]
                 {
                     ("SignedBy", "Dr Phys"), ("SignedDate", When(0)), ("Version", 2), ("ImportedDate", null), ("ImportedDate", When(60)), ("TestDate", "2999-01-01"),
                     ("RetestOfSessionID", Link(NewUid())), ("Status", "Complete"), ("Status", "Draft")
                 })
        {
            Forbidden(await _phys.PushOneAsync(Test(NewUid(), _physUid, more: (column, value))));
            Forbidden(await _admin.PushOneAsync(Test(NewUid(), _adminUid, more: (column, value))));
        }
    }

    [Fact]
    public async Task An_imported_test_never_changes_and_a_refused_change_gets_the_stored_one_back()
    {
        await SetUpAsync();
        var test = await _phys.PushOneAsync(Test(NewUid(), _physUid));
        // An older app that signs or edits it (it does not know the status) gets the service's version, so its copy is put right.
        foreach (var (driver, minute) in new[] { (_phys, 1), (_admin, 2) })
        {
            var refused = await driver.PushOneAsync(Up("TestSessions", test.Uid, Row(("UnitID", Link(_unit)), ("Status", "Complete"), ("SignedBy", "Dr Phys"), ("SignedDate", When(1))), test.Seq, Clock.At(minute)));
            Forbidden(refused);
            Assert.Equal("Imported", (string?)SyncPayload.Row(refused.Payload!)["Status"]);
            Assert.Equal(test.Seq, refused.Seq);
        }

        Accepted(await _other.PushOneAsync(Up("TestSessions", test.Uid, Row(("UnitID", Link(_unit)), ("TestDate", "2021-04-03")), test.Seq, Clock.At(3))));   // nothing changed
    }

    [Fact]
    public async Task A_test_done_in_Olympus_never_becomes_an_imported_one()
    {
        await SetUpAsync();
        var draft = await _phys.PushOneAsync(Up("TestSessions", NewUid(), Row(("UnitID", Link(_unit)), ("TestDate", "2026-04-03"), ("Status", "Draft"), ("Version", 1))));
        Accepted(draft);
        Forbidden(await _phys.PushOneAsync(Test(draft.Uid, _physUid, null, draft.Seq, Clock.At(1))));
        var signed = await _phys.PushOneAsync(Signed(NewUid(), "2026-04-03", When(0)));
        Forbidden(await _admin.PushOneAsync(Test(signed.Uid, _adminUid, null, signed.Seq, Clock.At(1))));
        Forbidden(await _phys.PushOneAsync(Up("TestSessions", draft.Uid, Row(("UnitID", Link(_unit)), ("ImportedBy", "Somebody")), draft.Seq, Clock.At(2))));
    }

    [Fact]
    public async Task Only_the_importer_or_an_administrator_deletes_and_a_refused_delete_comes_back()
    {
        await SetUpAsync();
        var import = await _phys.PushOneAsync(Import(NewUid(), _physUid));
        var test = await _phys.PushOneAsync(Test(NewUid(), _physUid, import.Uid));
        var file = await _phys.PushOneAsync(File(NewUid(), import.Uid));
        var refused = await _other.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(1)));
        Forbidden(refused);
        Assert.NotNull(refused.Payload);
        Assert.Equal(test.Uid, Assert.Single(refused.Restored!).Uid);
        Forbidden(await _other.PushOneAsync(Del(PastResultWriteCheck.Imports, import.Uid, import.Seq, at: Clock.At(2))));
        Forbidden(await _other.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq, at: Clock.At(3))));
        // The record and its file stay while one of its tests does.
        Forbidden(await _phys.PushOneAsync(Del(PastResultWriteCheck.Imports, import.Uid, import.Seq, at: Clock.At(4))));
        Forbidden(await _phys.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq, at: Clock.At(5))));
        Accepted(await _phys.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(6))));
        Accepted(await _phys.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq, at: Clock.At(7))));
        Accepted(await _phys.PushOneAsync(Del(PastResultWriteCheck.Imports, import.Uid, import.Seq, at: Clock.At(8))));
        // Another account can't bring the undone test back.
        Forbidden(await _other.PushOneAsync(Up("TestSessions", test.Uid, Row(("UnitID", Link(_unit))), test.Seq, Clock.At(9))));
    }

    [Fact]
    public async Task An_import_a_later_signed_test_compares_with_is_not_undone_by_anyone()
    {
        await SetUpAsync();
        var test = await _phys.PushOneAsync(Test(NewUid(), _physUid));
        Accepted(await _phys.PushOneAsync(Signed(NewUid(), "2020-04-03", When(1))));   // an earlier day does not compare
        Accepted(await _phys.PushOneAsync(Signed(NewUid(), "2022-04-03", When(-10))));   // signed before the import
        Accepted(await _other.PushOneAsync(Signed(NewUid(), "2026-04-03", When(1))));
        Forbidden(await _phys.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(5))));
        Forbidden(await _admin.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(6))));
        Assert.False(_s.Get<IRowStore>().Find(test.Uid)!.Deleted);
    }

    [Fact]
    public async Task The_source_file_is_never_replaced()
    {
        await SetUpAsync();
        var import = await _phys.PushOneAsync(Import(NewUid(), _physUid));
        var file = await _phys.PushOneAsync(File(NewUid(), import.Uid));
        Forbidden(await _phys.PushOneAsync(File(file.Uid, import.Uid, "other.csv", file.Seq, Clock.At(1))));
        Forbidden(await _admin.PushOneAsync(Up("RecordAttachments", file.Uid, Row(("EntityTable", "Sites"), ("EntityUid", _site)), file.Seq, Clock.At(2))));
        Forbidden(await _admin.PushOneAsync(Import(import.Uid, _physUid, import.Seq, file: "other.csv", at: Clock.At(3))));
    }
}
