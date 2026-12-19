using System.Text;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// B5.25: sync by file. A file made on one computer is applied on another through the same applier as a pull: the same conflict
/// rules, no access bypass, wrong password / another practice / replay refused.
/// </summary>
public sealed class OfflineSyncFileTests
{
    private const string Password = "correct horse battery";

    private static void EditRoom(SyncHarness h, Installation at, string serial, string room) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
        unit.Room = room;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static async Task<SyncFileImport> Import(SyncContext context, byte[] bytes, string password)
    {
        var preview = await OfflineSyncFile.PreviewAsync(context, bytes, password, TestContext.Current.CancellationToken);
        return await OfflineSyncFile.ImportAsync(context, bytes, password, preview, TestContext.Current.CancellationToken);
    }

    /// <summary>Opens a file, changes its envelope, locks it again with the same password: what anyone who knows the password can do.</summary>
    private static byte[] Forge(byte[] file, Action<JsonObject> change)
    {
        var envelope = (JsonObject)JsonNode.Parse(SyncFileCrypto.Open(file, Password))!;
        change(envelope);
        return SyncFileCrypto.Seal(Encoding.UTF8.GetBytes(envelope.ToJsonString()), Password, SyncFileCrypto.MinIterations);
    }

    private static byte[] ForgedFile(Installation like, JsonArray changes, string account = "Admin", int level = AccessLevels.Administrator) =>
        SyncFileCrypto.Seal(Encoding.UTF8.GetBytes(new JsonObject
        {
            ["format"] = OfflineSyncFile.Format, ["fileId"] = Guid.NewGuid().ToString("N"), ["catalogue"] = SyncSchema.Version,
            ["serviceId"] = Scalar(like, "SELECT Value FROM SyncState WHERE Key = $k", ("$k", SyncEngine.ServiceIdKey)),
            ["exportedAt"] = DateTimeOffset.UtcNow.ToString("O"), ["account"] = account, ["accessLevel"] = level, ["device"] = "forged", ["changes"] = changes
        }.ToJsonString()), Password, SyncFileCrypto.MinIterations);

    private static JsonObject Change(string table, string uid, JsonObject row, long baseSeq = 0, string? changedAt = null) => new()
    {
        ["table"] = table, ["uid"] = uid, ["baseSeq"] = baseSeq, ["changedAt"] = changedAt ?? DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"), ["row"] = row
    };

    private static string? Room(Installation at, string serial) => Scalar(at, "SELECT Room FROM Units WHERE SerialNumber = $s", ("$s", serial));

    private static SyncFileExport Export(Installation from, bool everything = false) =>
        OfflineSyncFile.Export(from.Context.ConnectionString, from.Context.AssetsRoot, SyncHarness.AdminUsername, AccessLevels.Administrator, Password, everything, SyncFileCrypto.MinIterations);

    private static async Task<(SyncHarness H, Installation A, Installation B)> TwoInSync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B");
        await h.SyncAsync(b);
        Assert.Equal("3", Room(b, "SN-1"));
        return (h, a, b);
    }

    [Fact]
    public async Task A_change_made_offline_on_one_computer_is_applied_on_another()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var outboxBefore = Count(b, "SELECT COUNT(*) FROM SyncOutbox");

        var file = Export(a);
        var done = await Import(b.Context, file.Bytes, Password);

        Assert.True(file.Changes >= 1);
        Assert.Equal("Room 9", Room(b, "SN-1"));
        Assert.True(done.Applied >= 1);
        Assert.Equal(0, done.KeptHere);
        Assert.True(Count(b, "SELECT COUNT(*) FROM SyncOutbox") > outboxBefore);   // applied as an edit by hand: queued for the service to judge
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncFileReceipts WHERE FileId = $f AND Direction = 'Applied'", ("$f", file.FileId)));
    }

    [Fact]
    public async Task A_file_is_applied_once_and_the_computer_that_made_it_never_applies_it()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);
        await Import(b.Context, file.Bytes, Password);

        var again = await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, file.Bytes, Password));
        var own = await Assert.ThrowsAsync<SyncFileException>(() => Import(a.Context, file.Bytes, Password));

        Assert.Contains("already applied", again.Message);
        Assert.Contains("already applied", own.Message);
    }

    [Fact]
    public async Task The_next_file_holds_only_what_changed_since_the_last_one()
    {
        var (h, a, _) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        Assert.True(Export(a).Changes >= 1);
        Assert.Equal(0, Export(a).Changes);
        EditRoom(h, a, "SN-1", "Room 10");
        Assert.Equal(1, Export(a).Changes);
        Assert.True(Export(a, everything: true).Changes >= 1);
    }

    [Fact]
    public async Task A_wrong_password_or_a_damaged_file_changes_nothing()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);

        await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, file.Bytes, "not the password"));
        var damaged = (byte[])file.Bytes.Clone();
        damaged[^20] ^= 0x01;
        await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, damaged, Password));
        await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, [1, 2, 3], Password));

        Assert.Equal("3", Room(b, "SN-1"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncFileReceipts"));
    }

    [Fact]
    public async Task A_file_for_another_practice_is_refused()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);
        using (var connection = b.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            SyncStore.SetState(transaction, SyncEngine.ServiceIdKey, "another-practice");
            transaction.Commit();
        }

        var e = await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, file.Bytes, Password));

        Assert.Contains("another practice", e.Message);
        Assert.Equal("3", Room(b, "SN-1"));
    }

    [Fact]
    public async Task A_computer_that_has_not_joined_a_service_makes_and_applies_no_file()
    {
        var (h, a, _) = await TwoInSync();
        using var _ = h;
        var c = await h.AddAsync("C", signIn: false);
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);

        await Assert.ThrowsAsync<SyncFileException>(() => Import(c.Context, file.Bytes, Password));
        Assert.Throws<SyncFileException>(() => Export(c));
    }

    [Fact]
    public async Task A_client_account_cannot_make_or_apply_a_file()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);

        await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context with { LocalAccessLevel = AccessLevels.Client }, file.Bytes, Password));
        Assert.Throws<SyncFileException>(() => OfflineSyncFile.Export(a.Context.ConnectionString, a.Context.AssetsRoot, "jlee", AccessLevels.Client, Password));
        Assert.Equal("3", Room(b, "SN-1"));
    }

    [Fact]
    public async Task A_change_waiting_here_keeps_this_computers_version_for_the_service_to_judge()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        EditRoom(h, b, "SN-1", "Room B");   // pending on B too
        var file = Export(a);

        var done = await Import(b.Context, file.Bytes, Password);

        Assert.Equal("Room B", Room(b, "SN-1"));
        Assert.Equal(1, done.KeptHere);
        Assert.Equal(0, done.Applied);
    }

    [Fact]
    public async Task A_record_already_newer_here_is_not_overwritten()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);
        // B hears of a newer version of the record from the service before the file arrives.
        EditRoom(h, b, "SN-1", "Room later");
        await h.SyncAsync(b);

        var done = await Import(b.Context, file.Bytes, Password);

        Assert.Equal("Room later", Room(b, "SN-1"));
        Assert.Equal(1, done.KeptHere);
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("AuditLog")]
    [InlineData("Quotes")]
    [InlineData("Invoices")]
    [InlineData("AgreementPrices")]
    public void Accounts_the_audit_trail_and_prices_never_travel(string table)
    {
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find(table), "uid-1", AccessLevels.Administrator));
    }

    [Fact]
    public void Administrator_settings_travel_only_between_administrators_and_a_signed_record_is_never_changed()
    {
        var suites = SyncSchema.Find("TestSuites");
        Assert.NotNull(OfflineSyncFile.Allows(suites, "u", AccessLevels.Administrator));   // publishing rules of its own: not on the allowlist
        Assert.NotNull(OfflineSyncFile.Allows(suites, "u", AccessLevels.Physicist));
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Client));
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Trainee));
        Assert.NotNull(OfflineSyncFile.Allows(null, "u", AccessLevels.Administrator));
        Assert.Null(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Physicist));
        var signed = new System.Text.Json.Nodes.JsonObject { ["row"] = new System.Text.Json.Nodes.JsonObject { ["SignedDate"] = "2026-12-01" } };
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("TestSessions"), "u", AccessLevels.Physicist, signed));
    }

    [Fact]
    public async Task A_forged_file_cannot_write_admin_tables_or_a_signed_record()
    {
        var (h, _, b) = await TwoInSync();
        using var _ = h;
        var physicist = b.Context with { LocalAccessLevel = AccessLevels.Physicist };
        var adminTable = new[] { "PublicHolidays", "TeamSkills", "PracticeNotices", "TaskBoards", "ReportSnippets", "TestSuites" }
            .First(t => Count(b, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", ("$n", t)) > 0);
        Assert.Contains(adminTable, (IEnumerable<string>)AdministratorTables.Tables);
        var suiteUid = SyncUid.New();
        var sessionUid = SyncUid.New();
        var file = ForgedFile(b, new JsonArray
        {
            Change(adminTable, suiteUid, new JsonObject { ["Name"] = "Forged" }),
            Change("TestSessions", sessionUid, new JsonObject { ["SignedBy"] = "Dr Forged", ["SignedDate"] = "2026-12-01", ["Status"] = "Signed" })
        });   // claims an administrator made it

        var preview = await OfflineSyncFile.PreviewAsync(physicist, file, Password, TestContext.Current.CancellationToken);
        var done = await Import(physicist, file, Password);

        Assert.Equal("Admin", preview.ClaimedMaker);   // shown, never used
        Assert.Equal(0, preview.Total);
        Assert.Equal(0, done.Applied);
        Assert.Equal(1, done.Refused);   // the administrator-only table
        Assert.Equal(1, done.Signed);    // the signed record
        Assert.Equal(0, Count(b, $"SELECT COUNT(*) FROM {adminTable} WHERE Uid = $u", ("$u", suiteUid)));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", sessionUid)));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid IN ($a, $b)", ("$a", suiteUid), ("$b", sessionUid)));
    }

    [Fact]
    public async Task An_imported_change_is_not_marked_accepted_and_is_audited()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        var unit = Scalar(b, "SELECT Uid FROM Units WHERE SerialNumber = 'SN-1'")!;
        const string StateSql = "SELECT Seq || '/' || IFNULL(AcceptedHash, '') || '/' || IFNULL(UpdatedAt, '') FROM SyncRowState WHERE TableName = 'Units' AND RowUid = $u";
        var stateBefore = Scalar(b, StateSql, ("$u", unit));
        var seq = Scalar(b, "SELECT Seq FROM SyncRowState WHERE TableName = 'Units' AND RowUid = $u", ("$u", unit));
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Forge(Export(a).Bytes, e => e["account"] = "Somebody Else");

        var done = await Import(b.Context, file, Password);

        Assert.Equal("Room 9", Room(b, "SN-1"));
        Assert.Equal(stateBefore, Scalar(b, StateSql, ("$u", unit)));   // the service has accepted nothing
        Assert.Equal("Pending", Scalar(b, "SELECT State FROM SyncOutbox WHERE TableName = 'Units' AND RowUid = $u", ("$u", unit)));
        Assert.Equal(seq, Scalar(b, "SELECT BaseSeq FROM SyncOutbox WHERE TableName = 'Units' AND RowUid = $u", ("$u", unit)));   // the base version this computer holds
        Assert.Equal(b.Context.Account, Scalar(b, "SELECT Account FROM SyncOutbox WHERE TableName = 'Units' AND RowUid = $u", ("$u", unit)));   // the importer's edit
        var audit = Scalar(b, "SELECT UserName || '|' || NewValue FROM AuditLog WHERE Action = 'Sync file applied' AND Entity = 'Units'");
        Assert.NotNull(audit);
        Assert.StartsWith(b.Context.Account + "|", audit);
        Assert.Contains(done.FileId, audit);
        Assert.Contains("Somebody Else", audit);
        Assert.Contains("not verified", audit);

        await h.SyncAsync(b);   // the service judges it as it judges any edit
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE State = 'Pending'"));
    }

    [Fact]
    public async Task An_older_file_applied_after_a_newer_one_changes_nothing()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var older = Export(a);
        await Later();
        EditRoom(h, a, "SN-1", "Room 10");
        var newer = Export(a);
        await Import(b.Context, newer.Bytes, Password);
        Assert.Equal("Room 10", Room(b, "SN-1"));

        var done = await Import(b.Context, older.Bytes, Password);
        Assert.Equal("Room 10", Room(b, "SN-1"));
        Assert.Equal(0, done.Applied);

        // After the sync service has the record, a file whose change is older than the record's last change here still changes nothing.
        await h.SyncAsync(b);
        var stale = Forge(Export(a, everything: true).Bytes, e =>
        {
            foreach (var change in e["changes"]!.AsArray().OfType<JsonObject>()) change["changedAt"] = "2001-01-01T00:00:00.0000000+00:00";
            foreach (var change in e["changes"]!.AsArray().OfType<JsonObject>().Where(c => c["table"]!.GetValue<string>() == "Units"))
                change["row"]!["Room"] = "Stale";
            e["fileId"] = Guid.NewGuid().ToString("N");
        });
        var later = await Import(b.Context, stale, Password);
        Assert.Equal(0, later.Applied);
        Assert.NotEqual("Stale", Room(b, "SN-1"));
    }

    [Fact]
    public async Task A_file_interrupted_midway_is_not_applied_twice()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        h.As(a, () =>
        {
            var site = EquipmentManager.GetSites().Single();
            site.FacilityName = "Changed Health";
            Assert.True(EquipmentManager.EditSite(site));
        });
        var file = Export(a);
        Assert.True(file.Changes >= 2);
        var outboxBefore = Count(b, "SELECT COUNT(*) FROM SyncOutbox");

        OfflineSyncFile.AfterEachRecord = applied => throw new IOException("the computer lost power");
        try
        {
            await Assert.ThrowsAsync<IOException>(() => Import(b.Context, file.Bytes, Password));
        }
        finally
        {
            OfflineSyncFile.AfterEachRecord = null;
        }

        Assert.Equal("3", Room(b, "SN-1"));   // none of it stays
        Assert.Equal(outboxBefore, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncFileReceipts WHERE FileId = $f", ("$f", file.FileId)));
        Assert.False(AppSync.Scheduler.Running);   // the hold is let go

        var done = await Import(b.Context, file.Bytes, Password);   // it can be applied again, once
        Assert.True(done.Applied >= 2);
        Assert.Equal("Room 9", Room(b, "SN-1"));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncFileReceipts WHERE FileId = $f", ("$f", file.FileId)));
        await Assert.ThrowsAsync<SyncFileException>(() => Import(b.Context, file.Bytes, Password));
    }

    [Fact]
    public async Task A_file_cannot_start_while_a_sync_run_holds_the_scheduler()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        EditRoom(h, a, "SN-1", "Room 9");
        var file = Export(a);
        var preview = await OfflineSyncFile.PreviewAsync(b.Context, file.Bytes, Password, TestContext.Current.CancellationToken);

        using (AppSync.Scheduler.TryHold())
            await Assert.ThrowsAsync<SyncFileException>(() => OfflineSyncFile.ImportAsync(b.Context, file.Bytes, Password, preview, TestContext.Current.CancellationToken));

        Assert.Equal("3", Room(b, "SN-1"));
    }

    [Fact]
    public async Task A_file_never_carries_file_paths_or_attachments()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        // The removal itself, on export and import: the path columns of a record and its children go, the rest stays.
        var documents = SyncSchema.Find("SiteDocuments")!;
        var row = new JsonObject { ["Title"] = "Certificate", ["FilePath"] = new JsonObject { ["path"] = "../../../evil.txt" } };
        Assert.Equal(1, OfflineSyncFile.StripPaths(documents, row, null));
        Assert.False(row.ContainsKey("FilePath"));
        Assert.True(row.ContainsKey("Title"));

        // A forged file that carries one anyway: nothing is written outside the Assets folder, and no attachment is registered.
        var site = Scalar(b, "SELECT Uid FROM Sites LIMIT 1")!;
        var attachments = Count(b, "SELECT COUNT(*) FROM SyncAttachments");
        var evil = Path.Combine(Path.GetDirectoryName(b.Context.AssetsRoot.TrimEnd(Path.DirectorySeparatorChar))!, "evil.txt");
        var file = ForgedFile(b, new JsonArray
        {
            Change("SiteDocuments", SyncUid.New(), new JsonObject
            {
                ["SiteID"] = site, ["Title"] = "Certificate", ["DocumentType"] = "Letter", ["FilePath"] = new JsonObject { ["path"] = "../../../evil.txt", ["sha256"] = new string('a', 64), ["size"] = 3 }
            }),
            Change("SyncAttachments", SyncUid.New(), new JsonObject { ["LocalPath"] = "../../../evil.txt" })
        });

        var done = await Import(b.Context, file, Password);

        Assert.True(done.Refused >= 1);   // an attachment row is no record at all
        Assert.Equal(attachments, Count(b, "SELECT COUNT(*) FROM SyncAttachments"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SiteDocuments WHERE FilePath LIKE '%evil%'"));
        Assert.False(File.Exists(evil));

        // And a file this computer makes holds none: export keeps path columns out.
        h.As(a, () => { });
        var made = Export(a, everything: true);
        var text = Encoding.UTF8.GetString(SyncFileCrypto.Open(made.Bytes, Password));
        Assert.DoesNotContain("\"FilePath\"", text);
    }

    private static async Task<(SyncHarness H, Installation A, Installation B, string Session, int Unit)> WithSession(string status = TestSession.Draft)
    {
        var (h, a, b) = await TwoInSync();
        var unit = h.UnitId(a, "SN-1");
        var id = h.AddSession(a, unit, "first note", status, "1", "2");
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        return (h, a, b, Scalar(a, "SELECT Uid FROM TestSessions WHERE ID = $i", ("$i", id))!, unit);
    }

    private static long SeqOf(Installation at, string table, string uid) =>
        long.Parse(Scalar(at, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid))!);

    [Fact]
    public async Task A_file_cannot_add_a_review_approval()
    {
        var (h, _, b) = await TwoInSync();
        using var _ = h;
        var uid = SyncUid.New();
        var file = ForgedFile(b, new JsonArray { Change("TestReviews", uid, new JsonObject { ["Decision"] = "Approved" }) });

        var done = await Import(b.Context, file, Password);

        Assert.Equal(0, done.Applied);
        Assert.Equal(1, done.Refused);
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", uid)));
        foreach (var name in new[] { "TestReviews", "PastResultImports", "Messages", "QcChecklistVersions", "QcRecordReviews", "ProtocolReviews", "TestSuites", "ReportTemplates" })
            Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find(name), "u", AccessLevels.Administrator));
    }

    [Fact]
    public async Task A_file_cannot_change_an_imported_test()
    {
        var (h, _, b, session, _) = await WithSession();
        using var _ = h;
        Scalar(b, "SELECT 1");
        using (var connection = b.Open()) Db.Execute(connection, "UPDATE TestSessions SET Status = 'Imported' WHERE Uid = $u", ("$u", session));
        var seq = SeqOf(b, "TestSessions", session);
        var outbox = Count(b, "SELECT COUNT(*) FROM SyncOutbox");

        var file = ForgedFile(b, new JsonArray { Change("TestSessions", session, new JsonObject { ["Notes"] = "rewritten" }, seq) });
        var done = await Import(b.Context, file, Password);

        Assert.Equal(0, done.Applied);
        Assert.Equal("first note", Scalar(b, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(outbox, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
        // and a file cannot turn a test into an imported one
        using (var connection = b.Open()) Db.Execute(connection, "UPDATE TestSessions SET Status = 'Draft' WHERE Uid = $u", ("$u", session));
        var file2 = ForgedFile(b, new JsonArray { Change("TestSessions", session, new JsonObject { ["Status"] = "Imported", ["ImportID"] = SyncUid.New() }, SeqOf(b, "TestSessions", session)) });
        Assert.Equal(0, (await Import(b.Context, file2, Password)).Applied);
    }

    [Fact]
    public async Task A_file_cannot_edit_an_append_only_row()
    {
        var (h, _, b) = await TwoInSync();
        using var _ = h;
        var conversation = SyncUid.New();
        var message = SyncUid.New();
        var file = ForgedFile(b, new JsonArray
        {
            Change("Messages", message, new JsonObject { ["Body"] = "rewritten", ["ConversationID"] = conversation }),
            Change("QcChecklistVersions", SyncUid.New(), new JsonObject { ["State"] = "Draft" })
        });

        var done = await Import(b.Context, file, Password);

        Assert.Equal(0, done.Applied);
        Assert.Equal(2, done.Refused);
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", message)));
    }

    [Fact]
    public async Task An_imported_change_audits_each_changed_field()
    {
        var (h, a, b) = await TwoInSync();
        using var _ = h;
        h.As(a, () =>
        {
            var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-1");
            unit.Room = "Room 9";
            unit.Department = "Cardiology";
            Assert.True(EquipmentManager.EditUnit(unit));
        });

        await Import(b.Context, Export(a).Bytes, Password);

        string? Field(string field, string column) => Scalar(b, $"SELECT {column} FROM AuditLog WHERE Action = 'Changed' AND Entity = 'Units' AND Field = $f AND UserName = $u", ("$f", field), ("$u", b.Context.Account));
        Assert.Equal("3", Field("Room", "OldValue"));
        Assert.Equal("Room 9", Field("Room", "NewValue"));
        Assert.Equal("Radiology", Field("Department", "OldValue"));
        Assert.Equal("Cardiology", Field("Department", "NewValue"));
    }

    [Fact]
    public async Task Applying_a_file_keeps_local_child_files()
    {
        var (h, _, b, session, _) = await WithSession();
        using var _ = h;
        Assert.Equal(2, Count(b, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", session)));
        var seq = SeqOf(b, "TestSessions", session);
        var change = Change("TestSessions", session, new JsonObject { ["Notes"] = "second note" }, seq);
        change["children"] = new JsonObject { ["TestResults"] = new JsonArray() };   // an empty list must not wipe the local rows

        var done = await Import(b.Context, ForgedFile(b, new JsonArray { change }), Password);

        Assert.Equal(1, done.Applied);
        Assert.Equal("second note", Scalar(b, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(2, Count(b, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u", ("$u", session)));

        // The rule itself: a table with file paths keeps its local rows whatever the file lists.
        var withPaths = SyncSchema.Tables.First(t => t.Parent is not null && t.Columns.Any(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths));
        var parent = SyncSchema.Find(withPaths.Parent!)!;
        var local = new JsonObject { ["row"] = new JsonObject(), ["children"] = new JsonObject { [withPaths.Name] = new JsonArray(new JsonObject { ["Uid"] = "u1" }) } };
        var incoming = new JsonObject { [withPaths.Name] = new JsonArray(new JsonObject { ["Uid"] = "u1" }) };
        OfflineSyncFile.KeepLocalChildren(parent, incoming, local);
        Assert.False(incoming.ContainsKey(withPaths.Name));
    }

    [Fact]
    public async Task A_change_dated_in_the_future_and_odd_names_are_dealt_with()
    {
        var (h, _, b) = await TwoInSync();
        using var _ = h;
        var unit = Scalar(b, "SELECT Uid FROM Units WHERE SerialNumber = 'SN-1'")!;
        var seq = SeqOf(b, "Units", unit);
        var longName = new string('x', 300) + "\u0007";
        var file = ForgedFile(b, new JsonArray
        {
            Change("Units", unit, new JsonObject { ["Room"] = "Future" }, seq, DateTimeOffset.UtcNow.AddHours(2).ToString("O")),
            Change("<b>Evil</b>", SyncUid.New(), new JsonObject())
        }, account: longName);

        var preview = await OfflineSyncFile.PreviewAsync(b.Context, file, Password, TestContext.Current.CancellationToken);

        Assert.Equal(0, preview.Total);
        Assert.Equal(1, preview.UnknownTables);
        Assert.True(preview.ClaimedMaker!.Length <= 81);
        Assert.DoesNotContain("<b>", preview.Text + string.Join(' ', preview.Notes));
        Assert.Contains("unknown table", string.Join(' ', preview.Notes));
        Assert.Equal("3", Room(b, "SN-1"));
    }
}
