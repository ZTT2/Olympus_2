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
        Assert.Equal(ChangeReason.StillLinked, (await _phys.PushOneAsync(Del(PastResultWriteCheck.Imports, import.Uid, import.Seq, at: Clock.At(4)))).Reason);
        Assert.Equal(ChangeReason.StillLinked, (await _phys.PushOneAsync(Del("RecordAttachments", file.Uid, file.Seq, at: Clock.At(5)))).Reason);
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
        var none = await _phys.PushOneAsync(Test(NewUid(), _physUid));
        Accepted(await _phys.PushOneAsync(Signed(NewUid(), "2026-04-03", When(1))));   // signed without the imported values
        Accepted(await _other.PushOneAsync(Comparing(NewUid(), test.Uid)));
        Assert.Equal(ChangeReason.ImportUsed, (await _phys.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(5)))).Reason);
        Assert.Equal(ChangeReason.ImportUsed, (await _admin.PushOneAsync(Del("TestSessions", test.Uid, test.Seq, at: Clock.At(6)))).Reason);
        Accepted(await _phys.PushOneAsync(Del("TestSessions", none.Uid, none.Seq, at: Clock.At(7))));
        Assert.False(_s.Get<IRowStore>().Find(test.Uid)!.Deleted);
    }

    // ------------------------------------------------------------------ an app from before imported tests

    [Fact]
    public async Task A_physicist_without_Delete_Tests_gets_the_import_back_and_no_other_record_with_it()
    {
        await SetUpAsync();
        var rows = await ImportOfTwoAsync();
        var user = _s.Get<IRowStore>().Find(_physUid)!;
        var denied = User(_physUid, "phys", AccessLevel.Physicist) with { BaseSeq = user.Seq, ChangedAt = Clock.At(1) };
        denied.Row![PermissionOverrides.Column] = "-DeleteTests";
        Accepted(await _admin.PushOneAsync(denied));

        var undo = rows.Values.Select(r => r.Uid == rows["import"].Uid ? r : r with { ParentUid = rows["import"].Uid }).ToArray();
        var refused = await _phys.PushAsync(undo);
        Assert.All(refused.Results, r => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (r.Status, r.Reason)));
        Assert.All(refused.Results, r => Assert.NotNull(r.Payload));   // the computer that tried puts every row back
        Assert.All(rows.Values, r => Assert.False(_s.Get<IRowStore>().Find(r.Uid!)!.Deleted));

        // The answer is no way to read another record: one in the group that is no part of an import, or an account that never had it.
        var mixed = await _phys.PushAsync([.. undo, Del("Users", _adminUid, 1, at: Clock.At(6)) with { ParentUid = rows["import"].Uid }]);
        Assert.All(mixed.Results, r => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (r.Status, r.Reason)));
        Assert.All(mixed.Results, r => Assert.True(r.Payload is null && r.Restored is null));
        foreach (var driver in new[] { _trainee, _client })
            Assert.All((await driver.PushAsync(undo)).Results, r => Assert.True(r.Reason == ChangeReason.Forbidden && r.Payload is null && r.Restored is null));
    }

    [Fact]
    public async Task What_is_attached_to_a_test_is_found_without_reading_any_file()
    {
        await SetUpAsync();
        var test = await _phys.PushOneAsync(Test(NewUid(), _physUid));
        var file = NewUid();
        Accepted(await _phys.PushOneAsync(FileOn(file, "TestSessions", test.Uid)));
        Accepted(await _phys.PushOneAsync(FileOn(NewUid(), "Units", _unit)));
        using (var writer = _s.Get<IRowStore>().BeginWrite())
            Assert.Equal([file], writer.LiveNaming("RecordAttachments", null, "EntityUid", [test.Uid]));

        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + SqliteRowStore.AttachedTo;
        command.Parameters.AddWithValue("$b", "[\"x\"]");
        var plan = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) plan.Add(reader.GetString(3));
        Assert.Contains(plan, p => p.Contains("SEARCH Rows USING") && p.Contains("IX_Rows_AttachedTo"));
        Assert.DoesNotContain(plan, p => p.StartsWith("SCAN Rows", StringComparison.Ordinal));
    }

    private static PushChange Comment(string uid, string user, string session) =>
        Up("RecordComments", uid, Row(("Entity", "TestSession"), ("EntityID", "1"), ("EntityUid", session), ("Kind", "Comment"), ("UserID", Link(user)), ("CreatedAt", When(0)), ("Body", "From the old binder")));

    private static PushChange FileOn(string uid, string table, string record) =>
        Up("RecordAttachments", uid, Row(("EntityTable", table), ("EntityUid", record), ("FileName", "photo.png"), ("Data", null), ("AddedDate", When(0))));

    [Fact]
    public async Task An_older_app_pulls_no_imported_test_and_has_it_after_its_update()
    {
        await SetUpAsync();
        string import = NewUid(), test = NewUid(), source = NewUid(), photo = NewUid(), comment = NewUid(), done = NewUid(), donePhoto = NewUid();
        foreach (var change in new[] { Import(import, _physUid), Test(test, _physUid, import), File(source, import), FileOn(photo, "TestSessions", test), Comment(comment, _physUid, test),
                     Signed(done, "2026-04-03", When(0)), FileOn(donePhoto, "TestSessions", done) })
            Accepted(await _phys.PushOneAsync(change));
        var imported = new[] { import, test, source, photo, comment };

        _other.CatalogueVersion = 67;
        foreach (var names in new[] { false, true })
        {
            _other.PullNamesCatalogue = names;
            foreach (var limit in new[] { 500, 1 })
            {
                var pulled = (await _other.PullAllAsync(0, limit)).Select(c => c.Uid).ToList();
                Assert.Empty(pulled.Intersect(imported));
                Assert.Contains(done, pulled);
                Assert.Contains(donePhoto, pulled);
            }

            foreach (var table in new[] { "TestSessions", "PastResultImports", "RecordAttachments", "RecordComments" })
                Assert.Empty((await _other.PullAsync(table: table)).Changes.Select(c => c.Uid).Intersect(imported));
        }

        _other.CatalogueVersion = SyncSchema.Version;
        _other.PullNamesCatalogue = true;
        Assert.Empty(imported.Except((await _other.PullAllAsync()).Select(c => c.Uid)));
        Assert.Contains(test, (await _other.PullAsync(table: "TestSessions")).Changes.Select(c => c.Uid));
    }

    [Fact]
    public async Task No_push_answer_gives_an_older_app_an_imported_test()
    {
        await SetUpAsync();
        string import = NewUid(), test = NewUid();
        Accepted(await _phys.PushOneAsync(Import(import, _physUid)));
        Accepted(await _phys.PushOneAsync(Test(test, _physUid, import)));
        _admin.CatalogueVersion = 67;
        var edit = await _admin.PushOneAsync(Up("TestSessions", test, Row(("UnitID", Link(_unit)), ("Status", "Complete")), null, Clock.At(1)));
        Forbidden(edit);
        Assert.Null(edit.Payload);
        // The unit's delete: this computer does not know the imported test, so the unit comes back, without it.
        var unit = _s.Get<IRowStore>().Find(_unit)!;
        var refused = await _admin.PushOneAsync(Del("Units", _unit, unit.Seq, at: Clock.At(2)));
        Assert.Equal(ChangeStatus.Rejected, refused.Status);
        Assert.Equal([_unit], refused.Restored!.Select(r => r.Uid));
        var alone = await _admin.PushOneAsync(Del("TestSessions", test, null, at: Clock.At(3)));
        Assert.Equal(ChangeStatus.Rejected, alone.Status);
        Assert.Null(alone.Payload);
        Assert.True(alone.Restored is null or { Count: 0 });
        Assert.False(_s.Get<IRowStore>().Find(test)!.Deleted);
    }

    // ------------------------------------------------------------------ undo: any order, all or nothing

    [Theory]
    [InlineData("import file first second")]
    [InlineData("file import second first")]
    [InlineData("first import second file")]
    public async Task An_undo_does_not_depend_on_the_order_of_its_deletes(string order)
    {
        await SetUpAsync();
        var rows = await ImportOfTwoAsync();
        var answers = await _phys.PushAsync(order.Split(' ').Select(name => rows[name]).ToArray());
        Assert.All(answers.Results, Accepted);
        Assert.All(rows.Values, r => Assert.True(_s.Get<IRowStore>().Find(r.Uid!)!.Deleted));
    }

    /// <summary>The delete markers of an import with two tests and its file, each its own group.</summary>
    private async Task<Dictionary<string, PushChange>> ImportOfTwoAsync()
    {
        var import = await _phys.PushOneAsync(Import(NewUid(), _physUid));
        var first = await _phys.PushOneAsync(Test(NewUid(), _physUid, import.Uid));
        var second = await _phys.PushOneAsync(Test(NewUid(), _physUid, import.Uid, more: ("TestDate", "2022-04-03")));
        var file = await _phys.PushOneAsync(File(NewUid(), import.Uid));
        foreach (var result in new[] { import, first, second, file }) Accepted(result);
        return new Dictionary<string, PushChange>
        {
            ["import"] = Del(PastResultWriteCheck.Imports, import.Uid, import.Seq, at: Clock.At(5)), ["first"] = Del("TestSessions", first.Uid, first.Seq, at: Clock.At(5)),
            ["second"] = Del("TestSessions", second.Uid, second.Seq, at: Clock.At(5)), ["file"] = Del("RecordAttachments", file.Uid, file.Seq, at: Clock.At(5))
        };
    }

    [Theory]
    [InlineData("compared")]
    [InlineData("follow-up")]
    [InlineData("follow-up retest")]
    [InlineData("retest")]
    [InlineData("image series")]
    [InlineData("image of a test")]
    [InlineData("sent report")]
    [InlineData("file")]
    [InlineData("comment")]
    public async Task An_undo_is_refused_whole_while_anything_uses_one_of_its_tests(string use)
    {
        await SetUpAsync();
        var rows = await ImportOfTwoAsync();
        var test = rows["second"].Uid!;
        var dependent = NewUid();
        Accepted(await _other.PushOneAsync(use switch
        {
            "compared" => Comparing(dependent, test),
            "follow-up" => Up("TestIssues", dependent, Row(("SessionID", Link(test)), ("TestID", "ct.hvl"), ("OpenedDate", When(0)))),
            "follow-up retest" => Up("TestIssues", dependent, Row(("RetestSessionID", Link(test)), ("TestID", "ct.hvl"), ("OpenedDate", When(0)))),
            "retest" => Up("TestSessions", dependent, Row(("UnitID", Link(_unit)), ("TestDate", "2026-04-03"), ("Status", "Draft"), ("Version", 1), ("RetestOfSessionID", Link(test)))),
            "image series" => Up("ImageSeries", dependent, Row(("UnitID", Link(_unit)), ("Kind", "Test"), ("TestSessionID", Link(test)))),
            "image of a test" => Up("ImageSeries", dependent, Row(("UnitID", Link(_unit)), ("Kind", "Test")), children: new JsonObject
                { ["ImageSeriesFiles"] = new JsonArray(), ["ImageSeriesTests"] = new JsonArray(new JsonObject { ["TestSessionID"] = Link(test), ["TestID"] = "ct.hvl" }) }),
            "sent report" => Up("ReportDeliveries", dependent, Row(("SessionID", Link(test)), ("SentDate", When(0)))),
            "file" => FileOn(dependent, "TestSessions", test),
            _ => Comment(dependent, _otherUid, test)
        }));

        // Each delete its own group, then all in one, as the app sends them: refused whole, and every row comes back.
        var apart = await _phys.PushAsync(rows.Values.ToArray());
        Assert.All(apart.Results, r => Assert.Equal((ChangeStatus.Rejected, ChangeReason.ImportUsed), (r.Status, r.Reason)));
        Assert.All(apart.Results, r => Assert.NotNull(r.Payload));
        var together = await _phys.PushAsync(rows.Values.Select(r => r.Uid == rows["import"].Uid ? r : r with { ParentUid = rows["import"].Uid }).ToArray());
        Assert.All(together.Results, r => Assert.Equal((ChangeStatus.Rejected, ChangeReason.ImportUsed), (r.Status, r.Reason)));
        Assert.All(rows.Values, r => Assert.False(_s.Get<IRowStore>().Find(r.Uid!)!.Deleted));

        // Without it the same undo goes through; the dependent's own delete may be in the batch, in any place.
        if (use != "compared")
        {
            var row = _s.Get<IRowStore>().Find(dependent)!;
            var answers = await _admin.PushAsync([.. rows.Values, Del(row.Table, dependent, row.Seq, at: Clock.At(6))]);
            Assert.All(answers.Results, Accepted);
        }
    }

    /// <summary>A signed test whose previous values came from <paramref name="imported"/>.</summary>
    private PushChange Comparing(string uid, string imported) =>
        Up("TestSessions", uid, Row(("UnitID", Link(_unit)), ("TestDate", "2026-04-03"), ("Status", "Complete"), ("Version", 1), ("SignedBy", "Dr Phys"), ("SignedDate", When(1)),
            ("ComparedImports", $"{NewUid()} {imported}")));

    // ------------------------------------------------------------------ when it was imported

    [Fact]
    public async Task The_service_says_when_a_physicist_imported_and_an_administrators_first_upload_keeps_its_dates()
    {
        await SetUpAsync();
        const string old = "2020-01-01 08:00:00";
        string import = NewUid(), test = NewUid();
        PushChange[] early = [Up(PastResultWriteCheck.Imports, import, Row(("Kind", "Spreadsheet"), ("FileName", "old.csv"), ("ImportedDate", old), ("ImportedByUserID", Link(_physUid)), ("ImportedBy", "phys"))),
            Test(test, _physUid, import, more: [("ImportedDate", old), ("TestDate", "2019-04-03")])];
        Assert.All((await _phys.PushAsync(early)).Results, Accepted);
        foreach (var uid in new[] { import, test })
            Assert.Equal(_s.Time.GetUtcNow().UtcDateTime.ToString("O"), (string?)RowOf(uid)["ImportedDate"]);
        // The computer that imported still has its own time until its next pull: the same row again is no change.
        Assert.All((await _phys.PushAsync(early)).Results, Accepted);

        var first = Test(NewUid(), _physUid, more: [("ImportedDate", old), ("TestDate", "2019-04-03")]);
        Accepted(await _admin.PushOneAsync(first));
        Assert.Equal(old, (string?)RowOf(first.Uid!)["ImportedDate"]);
    }

    private JsonObject RowOf(string uid) => SyncPayload.Row(JsonNode.Parse(_s.Get<IRowStore>().Find(uid)!.Payload)!.AsObject());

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
