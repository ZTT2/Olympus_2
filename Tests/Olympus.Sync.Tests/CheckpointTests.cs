using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>
/// The Stage 3a checkpoint (design OLY-19 §17, rev. 2 §7): two installations converge on sites and units through the real
/// engine and the real service. Records with children, files and deletes come after the checkpoint.
/// </summary>
public sealed class CheckpointTests
{
    private static readonly string[] SitesAndUnits = ["Sites", "Units"];

    // ------------------------------------------------------------------ helpers

    private static int AddSite(SyncHarness h, Installation at, string name) => h.As(at, () =>
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = name[..Math.Min(3, name.Length)].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    });

    private static int AddUnit(SyncHarness h, Installation at, int siteId, string serial) => h.As(at, () =>
    {
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = siteId, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = serial, Room = "3",
            Department = "Radiology"
        }));
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    });

    private static int UnitId(SyncHarness h, Installation at, string serial) =>
        h.As(at, () => EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value);

    private static void EditUnit(SyncHarness h, Installation at, string serial, Action<Units> change) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(UnitIdHere(serial))!;
        change(unit);
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static int UnitIdHere(string serial) => EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;

    private static string? Scalar(Installation at, string sql, params (string, object?)[] parameters)
    {
        using var connection = at.Open();
        return Db.Query(connection, sql, r => r.IsDBNull(0) ? null : Convert.ToString(r.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), parameters)
            .FirstOrDefault();
    }

    private static long Count(Installation at, string sql, params (string, object?)[] parameters)
    {
        using var connection = at.Open();
        return Db.ScalarLong(connection, sql, parameters);
    }

    private static string UnitUid(Installation at, string serial) => Scalar(at, "SELECT Uid FROM Units WHERE SerialNumber = $s", ("$s", serial))!;

    // ------------------------------------------------------------------ the checkpoint

    [Fact]
    public async Task Sites_and_units_made_on_A_arrive_on_B_with_local_links()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-100");
        AddUnit(h, a, site, "SN-101");

        await h.SyncAllAsync();

        Projection.AssertConverged(a, b, SitesAndUnits);
        // On B the units point at B's own row ID of the site (§7: local row IDs never leave an installation).
        var siteOnB = Scalar(b, "SELECT ID FROM Sites WHERE SiteName = 'North Clinic'");
        Assert.Equal(2, Count(b, "SELECT COUNT(*) FROM Units WHERE SiteID = $s", ("$s", siteOnB)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('Sites', 'Units')"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('Sites', 'Units')"));
        Assert.Contains(b.Notifier.Calls, c => c.Tables.Contains("Units"));
    }

    [Fact]
    public async Task Offline_edits_of_different_units_on_A_and_B_both_survive()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        AddUnit(h, a, site, "SN-2");
        await h.SyncAllAsync();

        EditUnit(h, a, "SN-1", u => u.Room = "A-room");
        EditUnit(h, b, "SN-2", u => u.Room = "B-room");
        await h.SyncAllAsync();

        Projection.AssertConverged(a, b, SitesAndUnits);
        Assert.Equal("A-room", Scalar(b, "SELECT Room FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal("B-room", Scalar(a, "SELECT Room FROM Units WHERE SerialNumber = 'SN-2'"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts") + Count(b, "SELECT COUNT(*) FROM SyncConflicts"));
    }

    [Fact]
    public async Task The_same_unit_edited_on_both_keeps_the_later_edit_and_records_the_loser()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        await h.SyncAllAsync();

        EditUnit(h, a, "SN-1", u => u.Notes = "from A");
        await Task.Delay(20, TestContext.Current.CancellationToken);   // the outbox's change time is SQLite's clock
        EditUnit(h, b, "SN-1", u => u.Notes = "from B");
        await h.SyncAsync(b);   // B's later edit reaches the service first
        await h.SyncAsync(a);   // A's earlier one loses: A takes B's version and keeps its own as a conflict (§6.2)
        await h.SyncAllAsync();

        // Last write wins on the change time (§8.1), whichever installation pushes first.
        Projection.AssertConverged(a, b, SitesAndUnits);
        var notes = Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'");
        Assert.Equal("from B", notes);
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'Units' AND LocalPayload LIKE '%from A%'"));
        // The run's account owns it, for the physicist's own conflicts list (3b).
        Assert.Equal(SyncHarness.AdminUsername, Scalar(a, "SELECT Account FROM SyncConflicts WHERE TableName = 'Units'"));
    }

    [Fact]
    public async Task A_pull_while_a_change_is_pending_keeps_it_and_a_losing_push_then_leaves_the_winner()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        await h.SyncAllAsync();

        EditUnit(h, b, "SN-1", u => u.Notes = "older, from B");
        await Task.Delay(20, TestContext.Current.CancellationToken);   // the outbox's change time is SQLite's clock
        EditUnit(h, a, "SN-1", u => u.Notes = "newer, from A");
        await h.SyncAsync(a);
        await h.SyncAsync(b);   // B pushes first (it loses), then pulls

        Assert.Equal("newer, from A", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Units'"));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'Units' AND LocalPayload LIKE '%older, from B%'"));
        Projection.AssertConverged(a, b, SitesAndUnits);
    }

    [Fact]
    public async Task An_edit_made_while_a_losing_push_is_out_survives_and_is_pushed_on_the_winner()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        await h.SyncAllAsync();

        EditUnit(h, b, "SN-1", u => u.Notes = "B, first");
        await Task.Delay(20, TestContext.Current.CancellationToken);
        EditUnit(h, a, "SN-1", u => u.Notes = "A wins");
        await h.SyncAsync(a);
        // While B's push is out, the physicist on B saves again (§6.2: LocalVersion moves).
        b.Interceptor.BeforePush = () =>
        {
            EditUnit(h, b, "SN-1", u => u.Notes = "B, during the push");
            return Task.CompletedTask;
        };
        await h.SyncAsync(b);

        Assert.Equal("B, during the push", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE LocalPayload LIKE '%B, first%'"));

        await h.SyncAllAsync();
        Assert.Equal("B, during the push", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Projection.AssertConverged(a, b, SitesAndUnits);
    }

    [Fact]
    public async Task A_unit_that_arrives_on_an_earlier_pull_page_than_its_site_waits_in_the_inbox()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        AddUnit(h, a, site, "SN-2");
        await h.SyncAsync(a);
        // Editing the site gives it a later Seq than its units, so B's pull sends the units first, one per page.
        h.As(a, () =>
        {
            var s = EquipmentManager.GetSite(site)!;
            s.City = "Juneau";
            Assert.True(EquipmentManager.EditSite(s));
        });
        await h.SyncAsync(a);

        b.Context = b.Context with { PullPageSize = 1 };
        await h.SyncAsync(b);

        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncInbox"));
        Projection.AssertConverged(a, b, SitesAndUnits);
    }

    [Fact]
    public async Task After_a_full_sync_another_run_pushes_and_pulls_nothing()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        await h.SyncAllAsync();
        EditUnit(h, b, "SN-1", u => u.Room = "7");
        await h.SyncAllAsync();

        var againA = await h.SyncAsync(a);
        var againB = await h.SyncAsync(b);

        Assert.Equal((0, 0), (againA.Pushed, againA.Pulled));
        Assert.Equal((0, 0), (againB.Pushed, againB.Pulled));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox") + Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
    }

    [Fact]
    public async Task The_engine_writes_only_to_its_context_database_while_a_client_is_signed_in_elsewhere()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        AddUnit(h, a, site, "SN-1");
        await h.SyncAsync(a);

        // GlobalConfig points at the harness's empty folder, and a client account is "signed in" there: a manager guard
        // would throw UnauthorizedAccessException and a GlobalConfig read would land in the wrong database (§11.1).
        GlobalConfig.currentUser = new User { UserId = 999, Username = "client", AccessLevel = AccessLevels.Client };
        try
        {
            await h.SyncAsync(b);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.False(File.Exists(GlobalConfig.dbLocation_test), "the engine opened GlobalConfig's database");
    }

    [Fact]
    public async Task Sync_refuses_to_run_while_demonstration_data_is_present()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var site = AddSite(h, a, "Demo Site");
        AddUnit(h, a, site, "DEMO-XR-1");

        var result = await h.SyncAsync(a, expectSuccess: false);

        Assert.Equal("demo_data", result.ErrorCode);
        Assert.True(Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Units'") > 0, "nothing was pushed");
    }

    [Fact]
    public async Task With_the_encryption_rule_on_an_installation_that_says_its_database_is_plain_is_refused_at_sign_in()
    {
        using var h = new SyncHarness(requireEncryptedInstallations: true);
        var plain = await h.AddAsync("Plain", encrypted: false, signIn: false);

        var refused = await Assert.ThrowsAsync<SyncRefusedException>(() => h.SignInAsync(plain, SyncHarness.AdminUsername));

        Assert.Equal("installation_not_encrypted", refused.Code);
        var run = await h.SyncAsync(plain, expectSuccess: false);
        Assert.Equal("not_signed_in", run.ErrorCode);
    }

    [Fact]
    public async Task The_applier_pauses_between_transactions_so_a_save_on_the_same_database_is_never_starved()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = AddSite(h, a, "North Clinic");
        h.As(a, () =>
        {
            for (var i = 0; i < 600; i++)
                Assert.True(EquipmentManager.AddUnit(new Units
                {
                    SiteID = site, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = $"SN-{i:D4}"
                }));
        });
        await h.SyncAsync(a);

        // B applies 600 units (six transactions) with the app's real pause while "a physicist" saves in a loop: each save is a
        // BEGIN IMMEDIATE transaction like a manager's (architecture §12, D154).
        b.Context = b.Context with { ApplyPause = SyncContext.DefaultApplyPause, PullPageSize = 600 };
        var saves = new List<TimeSpan>();
        using var stop = new CancellationTokenSource();
        var saver = Task.Run(() =>
        {
            using var connection = b.Open();
            while (!stop.IsCancellationRequested)
            {
                var clock = Stopwatch.StartNew();
                using (var transaction = Db.BeginWrite(connection))
                {
                    Db.Execute(transaction, "INSERT OR REPLACE INTO SyncState (Key, Value) VALUES ('ContentionTest', $v)", ("$v", clock.ElapsedTicks));
                    transaction.Commit();
                }

                saves.Add(clock.Elapsed);
                Thread.Sleep(5);
            }
        }, TestContext.Current.CancellationToken);
        var run = await h.SyncAsync(b);
        await stop.CancelAsync();
        await saver;

        // Without the pause the saver got 2 to 5 saves in while about 1,200 changes were applied; with it, 54 to 277 (measured
        // 3 Dec 2026). So: at least one save per apply transaction, and none kept waiting long.
        Assert.True(run.Pulled >= 600, $"pulled {run.Pulled}");
        var transactions = (run.Pulled + SyncApplier.MaxChangesPerTransaction - 1) / SyncApplier.MaxChangesPerTransaction;
        var slowest = saves.Count == 0 ? TimeSpan.Zero : saves.Max();
        Assert.True(saves.Count >= transactions, $"{saves.Count} saves during {transactions} apply transactions: the saver was starved");
        Assert.True(slowest < TimeSpan.FromSeconds(1), $"a save waited {slowest.TotalMilliseconds:F0} ms ({saves.Count} saves)");
    }

    // ------------------------------------------------------------------ from the security review (3 Dec 2026)

    [Fact]
    public async Task A_pulled_change_of_the_wrong_shape_is_skipped_and_kept_not_fatal()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var applier = new SyncApplier(a.Context);
        var bad = new Olympus.Sync.Contracts.PulledChange("Units", Olympus.Sync.Contracts.SyncUid.New(), 7, Olympus.Sync.Contracts.SyncOp.Upsert, DateTimeOffset.UtcNow,
            Row: new System.Text.Json.Nodes.JsonObject { ["SiteID"] = new System.Text.Json.Nodes.JsonObject { ["uid"] = 5 }, ["SerialNumber"] = "X" });
        var good = new Olympus.Sync.Contracts.PulledChange("Sites", Olympus.Sync.Contracts.SyncUid.New(), 8, Olympus.Sync.Contracts.SyncOp.Upsert, DateTimeOffset.UtcNow,
            Row: new System.Text.Json.Nodes.JsonObject
            {
                ["FacilityName"] = "F", ["SiteName"] = "Good Site", ["AddressLine1"] = "1", ["City"] = "C", ["State"] = "S", ["ZIP"] = "1", ["Shortcode"] = "G"
            });

        await applier.ApplyAsync([bad, good], TestContext.Current.CancellationToken);

        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM Sites WHERE SiteName = 'Good Site'"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM Units WHERE SerialNumber = 'X'"));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'invalid' AND RowUid = $u", ("$u", bad.Uid)));
    }

    [Fact]
    public async Task An_embedded_link_never_carries_a_local_row_id()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var table = Olympus.Sync.Contracts.SyncSchema.Find("TestIssues")!;
        using var connection = a.Open();
        using var transaction = Db.BeginWrite(connection);
        var rowId = SyncRows.Insert(transaction, table, new Dictionary<string, object?> { ["TestID"] = "verification:999999:wall-3" });
        var uid = Db.Query(transaction, "SELECT Uid FROM TestIssues WHERE rowid = $r", r => r.GetString(0), ("$r", rowId)).Single();
        var translator = new SyncTranslator(transaction, a.Context.AssetsRoot);

        var payload = translator.Read(table, uid)!;
        // No verification 999999 here: the value goes without an ID, never with a row ID another installation would misread.
        Assert.Equal("verification::wall-3", Olympus.Sync.Contracts.SyncPayload.Row(payload)["TestID"]!.GetValue<string>());

        // A bare row ID coming in is refused: it would name whatever local row has that number.
        var incoming = new System.Text.Json.Nodes.JsonObject { ["TestID"] = "verification:1:wall-3" };
        Assert.Throws<InvalidOperationException>(() => translator.Write(table, uid, incoming, null, out _));

        // A Uid not here yet keeps its Uid form (it matches no row ID) and waits as an unresolved link.
        var missing = Olympus.Sync.Contracts.SyncUid.New();
        incoming["TestID"] = $"verification:{missing}:wall-3";
        Assert.Equal(WriteOutcome.Written, translator.Write(table, uid, incoming, null, out _));
        Assert.Contains(translator.Unresolved, u => u.TargetUid == missing && u.Column == "TestID");
        transaction.Rollback();
    }

    [Fact]
    public async Task A_planned_visit_pulled_without_its_client_hidden_columns_is_stored_with_their_placeholders()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var applier = new SyncApplier(a.Context);
        // What a client pulls of a calendar task (ADD-014): no name, notes, assignee or creator. The app enforces foreign keys, so
        // the hidden assignee is a real local account.
        var visit = new Olympus.Sync.Contracts.PulledChange("CalendarTasks", Olympus.Sync.Contracts.SyncUid.New(), 9, Olympus.Sync.Contracts.SyncOp.Upsert,
            DateTimeOffset.UtcNow, Row: new System.Text.Json.Nodes.JsonObject
            {
                ["StartAt"] = "2027-01-05T09:00:00", ["EndAt"] = "2027-01-05T12:00:00", ["CreatedAt"] = "2026-12-01T10:00:00", ["IsCompleted"] = 0,
                ["IsScheduled"] = 1
            });

        await applier.ApplyAsync([visit], TestContext.Current.CancellationToken);
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM CalendarTasks WHERE Uid = $u AND Name = 'Planned visit' AND AssignedUserID IN (SELECT ID FROM Users) AND CreatedByUserID = 0 AND Notes IS NULL",
            ("$u", visit.Uid)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts"));
    }
}
