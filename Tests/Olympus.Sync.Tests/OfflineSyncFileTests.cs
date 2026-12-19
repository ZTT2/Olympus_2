using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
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

    private static Task<SyncFileImport> Import(SyncContext context, byte[] bytes, string password) =>
        OfflineSyncFile.ImportAsync(context, bytes, password, TestContext.Current.CancellationToken);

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
        Assert.Equal(outboxBefore, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));   // applied as a pull: nothing is queued to push again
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
        Assert.Null(OfflineSyncFile.Allows(suites, "u", AccessLevels.Administrator));
        Assert.NotNull(OfflineSyncFile.Allows(suites, "u", AccessLevels.Physicist));
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Client));
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Trainee));
        Assert.NotNull(OfflineSyncFile.Allows(null, "u", AccessLevels.Administrator));
        Assert.Null(OfflineSyncFile.Allows(SyncSchema.Find("Units"), "u", AccessLevels.Physicist));
        var signed = new System.Text.Json.Nodes.JsonObject { ["row"] = new System.Text.Json.Nodes.JsonObject { ["SignedDate"] = "2026-12-01" } };
        Assert.NotNull(OfflineSyncFile.Allows(SyncSchema.Find("TestSessions"), "u", AccessLevels.Physicist, signed));
    }
}
