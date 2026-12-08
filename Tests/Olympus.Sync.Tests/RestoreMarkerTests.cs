using System.Security.Cryptography;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// A restored sync service (D213, architecture §12): <c>/sync/hello</c> carries a restore marker the backups don't carry.
/// When it changes, each installation sends again what it had sent above the restored point, re-checks its files and pulls
/// from 0, so nothing accepted after the backup is lost and no change numbered after the restore is skipped.
/// </summary>
public sealed class RestoreMarkerTests
{
    private static readonly string[] SitesAndUnits = ["Sites", "Units"];

    private static void EditUnit(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(h.UnitId(at, serial))!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static async Task<(SyncHarness H, Installation A, Installation B)> TwoAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        return (h, a, b);
    }

    [Fact]
    public async Task After_a_restore_computers_that_refreshed_since_the_backup_resume_without_signing_in_again()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var backup = h.SnapshotService();
        EditUnit(h, a, "SN-1", "after the backup");
        await h.SyncAllAsync();   // both refresh their sign-in after the backup

        h.RestoreService(backup);

        foreach (var at in new[] { a, b })
        {
            var result = await h.SyncAsync(at, expectSuccess: false);
            Assert.True(result.Succeeded, result.ErrorCode);
        }
        await h.SyncAllAsync();
        Assert.Equal("after the backup", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
    }

    [Fact]
    public async Task A_throttled_resume_keeps_the_sign_in_and_the_next_run_resumes()
    {
        var (h, a, _) = await TwoAsync();
        using var __ = h;
        var backup = h.SnapshotService();
        EditUnit(h, a, "SN-1", "after the backup");
        await h.SyncAllAsync();
        h.RestoreService(backup);

        a.Interceptor.Respond = request => request.RequestUri?.AbsolutePath == "/auth/resume"
            ? new HttpResponseMessage((System.Net.HttpStatusCode)429)
            {
                Content = System.Net.Http.Json.JsonContent.Create(new { error = "too_many_attempts" }),
                Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2)) }
            }
            : null;
        var throttled = await h.SyncAsync(a, expectSuccess: false);

        Assert.False(throttled.Succeeded);
        Assert.NotNull(a.Context.Tokens.RefreshToken);   // a 429 is not a refusal: the sign-in and the resume key stay
        Assert.NotNull(a.Context.Tokens.ResumeKey);

        a.Interceptor.Respond = null;
        var resumed = await h.SyncAsync(a, expectSuccess: false);
        Assert.True(resumed.Succeeded, resumed.ErrorCode);
    }

    [Fact]
    public async Task The_first_marker_is_only_stored_and_sends_nothing_again()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var stored = Scalar(a, "SELECT Value FROM SyncState WHERE Key = $k", ("$k", SyncEngine.RestoreIdKey));
        Assert.Equal(h.Service<Olympus.SyncService.Data.ServiceMarker>().RestoreId, stored);
        Assert.Equal(stored, Scalar(b, "SELECT Value FROM SyncState WHERE Key = $k", ("$k", SyncEngine.RestoreIdKey)));
        Assert.Equal((0, 0), ((await h.SyncAsync(a)).Pushed, (await h.SyncAsync(b)).Pushed));
        Assert.DoesNotContain(a.Log.Lines, l => l.Contains("was restored", StringComparison.Ordinal));
    }

    [Fact]
    public async Task After_a_restore_lost_records_and_files_come_back_and_new_changes_are_not_skipped()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var backup = h.SnapshotService();

        // After the backup: an edit and a report with a file on A, pulled by B (whose cursor moves past the restored point).
        EditUnit(h, a, "SN-1", "after the backup");
        var source = Path.Combine(h.Root, "Annual survey.pdf");
        var bytes = RandomNumberGenerator.GetBytes(256);
        File.WriteAllBytes(source, bytes);
        var unitOnA = h.UnitId(a, "SN-1");
        h.As(a, () => UnitReportManager.AddReport(new UnitReport { UnitID = unitOnA, Title = "Annual" }, source));
        await h.SyncAllAsync();
        var report = Scalar(a, "SELECT Uid FROM UnitReports")!;
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));

        h.RestoreService(backup);
        Assert.False(h.Service<Olympus.SyncService.Files.BlobStore>().Exists(sha));
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE Uid = $u", ("$u", report)));

        // B syncs first and adds a unit: the service numbers it again from the restored point, below B's old cursor.
        await h.SyncAsync(b);
        var site = h.As(b, () => EquipmentManager.GetUnits().First().SiteID!.Value);
        h.AddUnit(b, site, "SN-after");
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        Assert.Contains(a.Log.Lines, l => l.Contains("was restored", StringComparison.Ordinal));
        Assert.Equal("after the backup", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-after'"));
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE Uid = $u AND Deleted = 0", ("$u", report)));
        Assert.True(h.Service<Olympus.SyncService.Files.BlobStore>().Exists(sha));
        Assert.Equal("Present", Scalar(b, "SELECT State FROM SyncAttachments WHERE OwnerUid = $u", ("$u", report)));
        Projection.AssertConverged(a, b, SitesAndUnits);
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox") + Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts") + Count(b, "SELECT COUNT(*) FROM SyncConflicts"));
    }

    [Fact]
    public async Task A_change_sent_again_loses_to_a_newer_edit_made_after_the_restore()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var backup = h.SnapshotService();
        EditUnit(h, a, "SN-1", "A, lost in the restore");
        await h.SyncAsync(a);

        h.RestoreService(backup, newVolume: true);
        await Later();
        EditUnit(h, b, "SN-1", "B, after the restore");
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        Assert.Equal("B, after the restore", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Projection.AssertConverged(a, b, SitesAndUnits);
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'lost'"));
    }
}
