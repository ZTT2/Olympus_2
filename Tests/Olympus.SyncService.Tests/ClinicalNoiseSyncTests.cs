using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Phantomless QA (B4.06) on the service: <c>ClinicalNoiseUnits</c> and <c>ClinicalNoiseSeries</c> are staff only. A client account of
/// the unit's own site pulls none of their rows and may not push one; the Series Instance UID's hash never leaves the installation.
/// </summary>
public sealed class ClinicalNoiseSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private static PushChange Measured(string uid, string unitUid) =>
        Up("ClinicalNoiseUnits", uid, Row(("UnitID", Link(unitUid)), ("StartedDate", "2026-12-01"), ("StartedBy", "phys")));

    private static PushChange Series(string uid, string unitUid, double noise = 11.5) =>
        Up("ClinicalNoiseSeries", uid, Row(("UnitID", Link(unitUid)), ("SeriesDate", "2026-12-01"), ("Protocol", "Head"),
            ("Kvp", 120.0), ("CtdivolMgy", 50.0), ("SliceThicknessMm", 5.0), ("Kernel", "H30s"), ("ImageCount", 40L), ("NoiseHu", noise),
            ("Method", "GNL 0–100 HU, 6 mm"), ("ReceivedDate", "2026-12-01")));

    [Fact]
    public async Task A_client_of_the_units_site_pulls_no_row_and_pushes_none()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator)));
        var (site, unit) = (NewUid(), NewUid());
        await admin.PushAsync(Site(site, "Alpha"),
            Up("Units", unit, Row(("SiteID", Link(site)), ("SerialNumber", "CT-1"), ("Modality", "CT"), ("Make", "Acme"), ("Model", "X"), ("Room", "1"))));
        _s.AddAccount("cli", AccessLevel.Client);
        Accepted(await admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, site)));
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));

        var measured = await admin.PushOneAsync(Measured(NewUid(), unit));
        var series = await admin.PushOneAsync(Series(NewUid(), unit));
        Accepted(measured);
        Accepted(series);

        var pulled = await client.PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Table is "ClinicalNoiseUnits" or "ClinicalNoiseSeries");
        Assert.Contains(pulled, c => c.Uid == unit);                                     // the client does see its unit

        foreach (var change in new[] { Measured(NewUid(), unit), Series(NewUid(), unit), Series(series.Uid, unit, 99) with { BaseSeq = series.Seq } })
            Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(change)).Status);

        // Staff pull the rows, without the UID hash (local only).
        var staff = await admin.PullAllAsync();
        var row = Assert.Single(staff, c => c.Uid == series.Uid && c.Op == SyncOp.Upsert);
        Assert.False(row.Row!.AsObject().ContainsKey("SeriesUidHash"));
        Assert.Contains(staff, c => c.Uid == measured.Uid && c.Op == SyncOp.Upsert);
    }
}
