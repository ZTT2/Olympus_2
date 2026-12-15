using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// What the sync service refuses or keeps around a merge (Q72, D361): edits saved offline before or after it, units at different sites, and
/// merges that would show a client account the records of another site.
/// </summary>
public sealed class MergeSafetyTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        return admin;
    }

    private async Task<SyncDriver> AccountAsync(SyncDriver admin, string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), name, level, sites))).Status);
        return new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC"));
    }

    private StoredRow Find(string uid) => _s.Get<IRowStore>().Find(uid)!;

    /// <summary>A whole site row as an app of catalogue 69 sends it: the merge and the archive are in every edit, empty or not.</summary>
    private PushChange SiteRow(string uid, string name, long? baseSeq, int minute, string? into = null, string? mergedAt = null, string? archivedAt = null, string? city = null) =>
        Up("Sites", uid, Row(("SiteName", name), ("City", city), ("MergedIntoID", into is null ? null : Link(into)), ("MergedDate", mergedAt), ("MergedBy", into is null ? null : "Dr Ray"),
            ("MergedValues", into is null ? null : "{}"), ("ArchivedDate", archivedAt), ("ArchivedBy", archivedAt is null ? null : "Dr Ray"), ("ArchivedReason", null)), baseSeq, Clock.At(minute - 60));

    private static PushChange UnitRow(string uid, string site, string serial, string? into, long? baseSeq, int minute) =>
        Up("Units", uid, Row(("SiteID", Link(site)), ("SerialNumber", serial), ("Modality", "CT"), ("MergedIntoID", into is null ? null : Link(into)),
            ("MergedDate", into is null ? null : "2026-12-01T09:00:00Z")), baseSeq, Clock.At(minute - 60));

    private static string Answer(ChangeResult r) => r.Status + (r.Reason is null ? "" : " " + r.Reason);

    private async Task<(string Kept, string Other)> TwoSitesAsync(SyncDriver admin)
    {
        var (kept, other) = (NewUid(), NewUid());
        Assert.All((await admin.PushAsync(SiteRow(kept, "North Clinic", null, 0), SiteRow(other, "N. Clinic", null, 0))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        return (kept, other);
    }

    // ------------------------------------------------------------------ edits saved offline (finding 2)

    [Fact]
    public async Task An_edit_saved_before_the_merge_or_the_archive_reached_that_computer_undoes_neither()
    {
        var admin = await AdminAsync();
        var (kept, other) = await TwoSitesAsync(admin);
        var (otherSeq, keptSeq) = (Find(other).Seq, Find(kept).Seq);
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", otherSeq, 1, kept, "2026-12-01T09:00:00Z"))));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic", keptSeq, 1, archivedAt: "2026-12-01T10:00:00Z"))));

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", otherSeq, 5, city: "Juneau"))));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic", keptSeq, 5, city: "Sitka"))));

        Assert.Contains("Juneau", Find(other).Payload);
        Assert.Contains("Sitka", Find(kept).Payload);
        Assert.Equal(kept, Find(other).SiteUid);
        Assert.Contains("Dr Ray", Find(other).Payload);
        Assert.Contains("2026-12-01T10:00:00Z", Find(kept).Payload);

        // An undo and a restore on the version the service has are taken.
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic", Find(kept).Seq, 9))));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 9))));
        Assert.Equal(other, Find(other).SiteUid);
        Assert.DoesNotContain("2026-12-01T10:00:00Z", Find(kept).Payload);
    }

    [Fact]
    public async Task An_edit_saved_before_the_undo_brings_no_merge_and_no_archive_back()
    {
        var admin = await AdminAsync();
        var (kept, other) = await TwoSitesAsync(admin);
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"));
        await admin.PushOneAsync(SiteRow(kept, "North Clinic", Find(kept).Seq, 1, archivedAt: "2026-12-01T10:00:00Z"));
        var (mergedSeq, archivedSeq) = (Find(other).Seq, Find(kept).Seq);
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", mergedSeq, 2));
        await admin.PushOneAsync(SiteRow(kept, "North Clinic", archivedSeq, 2));

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", mergedSeq, 5, kept, "2026-12-01T09:00:00Z", city: "Juneau"))));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic", archivedSeq, 5, archivedAt: "2026-12-01T10:00:00Z", city: "Sitka"))));

        Assert.Contains("Juneau", Find(other).Payload);
        Assert.Contains("Sitka", Find(kept).Payload);
        Assert.Equal(other, Find(other).SiteUid);
        Assert.DoesNotContain("Dr Ray", Find(other).Payload);
        Assert.DoesNotContain("2026-12-01T10:00:00Z", Find(kept).Payload);

        // A merge made offline, on a version that somebody changed since, is a new one and is taken.
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", mergedSeq, 8, kept, "2026-12-03T09:00:00Z"))));
        Assert.Equal(kept, Find(other).SiteUid);
    }

    private static readonly EndedState MergeEnded = new("MergedDate", "2026-12-01T09:00:00Z"), ArchiveEnded = new("ArchivedDate", "2026-12-01T10:00:00Z");

    [Theory]
    [InlineData(true)]    // made on a version that somebody changed since
    [InlineData(false)]   // sent again after a restore of the service: on no version
    public async Task An_undo_and_a_restore_made_on_an_older_version_count_when_the_change_says_so(bool stale)
    {
        var admin = await AdminAsync();
        var (kept, other) = await TwoSitesAsync(admin);
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"));
        await admin.PushOneAsync(SiteRow(kept, "North Clinic", Find(kept).Seq, 1, archivedAt: "2026-12-01T10:00:00Z"));
        long? otherSeq = stale ? Find(other).Seq : null, keptSeq = stale ? Find(kept).Seq : null;
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 2, kept, "2026-12-01T09:00:00Z", city: "Juneau"));
        await admin.PushOneAsync(SiteRow(kept, "North Clinic", Find(kept).Seq, 2, archivedAt: "2026-12-01T10:00:00Z", city: "Sitka"));

        // Another merge or archive was undone there: this one stays.
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", otherSeq, 3) with { Ended = [MergeEnded with { Value = "2026-11-01T09:00:00Z" }, ArchiveEnded] })));
        Assert.Equal(kept, Find(other).SiteUid);

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "N. Clinic", otherSeq, 5) with { Ended = [MergeEnded] })));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic", keptSeq, 5) with { Ended = [ArchiveEnded] })));
        Assert.Equal(other, Find(other).SiteUid);
        Assert.DoesNotContain("Dr Ray", Find(other).Payload);
        Assert.DoesNotContain("Dr Ray", Find(kept).Payload);
    }

    [Fact]
    public async Task An_undo_counts_also_when_the_other_values_of_the_change_lose_against_a_newer_edit()
    {
        var admin = await AdminAsync();
        var (kept, other) = await TwoSitesAsync(admin);
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"));
        var merged = Find(other).Seq;
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", merged, 9, kept, "2026-12-01T09:00:00Z", city: "Juneau"));

        var answer = await admin.PushOneAsync(SiteRow(other, "N. Clinic", merged, 5, city: "Sitka") with { Ended = [MergeEnded] });

        Assert.Equal(ChangeStatus.Lost, answer.Status);
        Assert.Equal(Find(other).Seq, answer.Seq);   // the sender gets the version that counts now
        Assert.Contains("Juneau", answer.Payload!.ToJsonString());
        Assert.DoesNotContain("Dr Ray", answer.Payload.ToJsonString());
        Assert.Equal(other, Find(other).SiteUid);
        Assert.Contains("Juneau", Find(other).Payload);
        Assert.Contains(await admin.PullAllAsync(), c => c.Uid == other && c.Seq == Find(other).Seq);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(2)]   // loses against the newer edit
    public async Task The_word_for_an_undo_opens_nothing_to_an_account_that_may_not_undo(int minute)
    {
        var admin = await AdminAsync();
        var physicist = await AccountAsync(admin, "phys", AccessLevel.Physicist);
        var (kept, other) = await TwoSitesAsync(admin);
        var client = await AccountAsync(admin, "client", AccessLevel.Client, other);
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"));
        var merged = Find(other).Seq;
        await admin.PushOneAsync(SiteRow(other, "N. Clinic", merged, 4, kept, "2026-12-01T09:00:00Z", city: "Juneau"));
        foreach (var account in new[] { physicist, client })
        {
            Assert.Equal("rejected forbidden", Answer(await account.PushOneAsync(SiteRow(other, "N. Clinic", merged, minute) with { Ended = [MergeEnded] })));
            Assert.Equal(kept, Find(other).SiteUid);
        }
    }

    // ------------------------------------------------------------------ units at different sites (finding 4)

    [Fact]
    public async Task Units_at_different_sites_are_not_merged_so_no_client_sees_the_tests_of_the_other_site()
    {
        var admin = await AdminAsync();
        var (north, south) = await TwoSitesAsync(admin);
        var (a, b, ofA, ofB) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(UnitRow(a, north, "CT-1", null, null, 0), UnitRow(b, south, "CT-01", null, null, 0), TestSession(ofA, a, "Complete"), TestSession(ofB, b, "Complete"));
        var clientNorth = await AccountAsync(admin, "ann", AccessLevel.Client, north);
        var clientSouth = await AccountAsync(admin, "bo", AccessLevel.Client, south);

        var refused = await admin.PushOneAsync(UnitRow(b, south, "CT-01", a, Find(b).Seq, 1));
        Assert.Equal("rejected invalid", Answer(refused));
        Assert.NotNull(refused.Payload);   // the computer that merged them goes back to it
        Assert.DoesNotContain(await clientNorth.PullAllAsync(), c => c.Uid == ofB);
        Assert.DoesNotContain(await clientSouth.PullAllAsync(), c => c.Uid == ofA);

        // Moved to the same site first, in the same push too, it is taken.
        Assert.All((await admin.PushAsync(UnitRow(b, south, "CT-01", a, Find(b).Seq, 2), UnitRow(a, south, "CT-1", null, Find(a).Seq, 2))).Results, r => Assert.Equal("accepted", Answer(r)));
        Assert.Equal((south, south), (Find(ofA).SiteUid, Find(ofB).SiteUid));

        // The kept unit moves later: the records of both go with it, and an edit of the merged one is still taken.
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(UnitRow(a, north, "CT-1", null, Find(a).Seq, 3))));
        Assert.Equal((north, north), (Find(ofA).SiteUid, Find(ofB).SiteUid));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(UnitRow(b, south, "CT-01b", a, Find(b).Seq, 4))));
    }

    [Fact]
    public async Task Units_at_two_sites_that_were_merged_are_at_one_site()
    {
        var admin = await AdminAsync();
        var (north, south) = await TwoSitesAsync(admin);
        var (a, b) = (NewUid(), NewUid());
        await admin.PushAsync(UnitRow(a, north, "CT-1", null, null, 0), UnitRow(b, south, "CT-01", null, null, 0));
        await admin.PushOneAsync(SiteRow(south, "N. Clinic", Find(south).Seq, 1, north, "2026-12-01T09:00:00Z"));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(UnitRow(b, south, "CT-01", a, Find(b).Seq, 2))));
    }

    // ------------------------------------------------------------------ administrators only with a client account (finding 5)

    [Fact]
    public async Task With_a_client_account_at_either_site_only_an_administrator_merges_changes_or_undoes()
    {
        var admin = await AdminAsync();
        var physicist = await AccountAsync(admin, "phys", AccessLevel.Physicist);
        foreach (var assignKept in new[] { true, false })
        {
            var (kept, other, third) = (NewUid(), NewUid(), NewUid());
            await admin.PushAsync(SiteRow(kept, "K" + kept, null, 0), SiteRow(other, "O" + other, null, 0), SiteRow(third, "T" + third, null, 0));
            await AccountAsync(admin, "client" + assignKept, AccessLevel.Client, assignKept ? kept : other);

            var refused = await physicist.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"));
            Assert.Equal("rejected forbidden", Answer(refused));
            Assert.NotNull(refused.Payload);
            Assert.Equal(other, Find(other).SiteUid);

            Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 2, kept, "2026-12-01T09:00:00Z"))));
            Assert.Equal("rejected forbidden", Answer(await physicist.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 3))));
            Assert.Equal("rejected forbidden", Answer(await physicist.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 3, third, "2026-12-02T09:00:00Z"))));
            // The kept site goes into a third one: the client of either would see that one's records.
            Assert.Equal("rejected forbidden", Answer(await physicist.PushOneAsync(SiteRow(kept, "K" + kept, Find(kept).Seq, 3, third, "2026-12-02T09:00:00Z"))));
            Assert.Equal(kept, Find(other).SiteUid);

            // Every other edit of the merged site stays open to a physicist.
            Assert.Equal("accepted", Answer(await physicist.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 4, kept, "2026-12-01T09:00:00Z", city: "Juneau"))));
            Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(other, "O" + other, Find(other).Seq, 5))));
            Assert.Equal(other, Find(other).SiteUid);
        }
    }

    [Fact]
    public async Task Without_a_client_account_a_physicist_merges_and_undoes()
    {
        var admin = await AdminAsync();
        var physicist = await AccountAsync(admin, "phys", AccessLevel.Physicist);
        var (kept, other) = await TwoSitesAsync(admin);
        Assert.Equal("accepted", Answer(await physicist.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"))));
        Assert.Equal("accepted", Answer(await physicist.PushOneAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 2))));
    }

    // ------------------------------------------------------------------ the kept record comes later (finding 8)

    [Fact]
    public async Task Records_follow_a_kept_site_that_arrives_in_a_later_push()
    {
        var admin = await AdminAsync();
        var (other, taken, kept, unit, test) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(SiteRow(other, "N. Clinic", null, 0), SiteRow(taken, "North Clinic", null, 0), UnitRow(unit, other, "CT-1", null, null, 0), TestSession(test, unit, "Complete"));
        // The new kept site is refused in this push: its name is in use.
        var first = (await admin.PushAsync(SiteRow(other, "N. Clinic", Find(other).Seq, 1, kept, "2026-12-01T09:00:00Z"), SiteRow(kept, "North Clinic", null, 1))).Results;
        Assert.Equal(["accepted", "rejected duplicate"], first.Select(Answer));

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(SiteRow(kept, "North Clinic West", null, 2))));
        Assert.Equal((kept, kept, kept), (Find(other).SiteUid, Find(unit).SiteUid, Find(test).SiteUid));
    }

    [Fact]
    public async Task A_record_of_another_table_in_the_push_is_not_the_kept_one()
    {
        var admin = await AdminAsync();
        var (site, unit, wrong) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(SiteRow(site, "North Clinic", null, 0), UnitRow(unit, site, "CT-1", null, null, 0));
        var results = (await admin.PushAsync(UnitRow(unit, site, "CT-1", wrong, Find(unit).Seq, 1), SiteRow(wrong, "Not a unit", null, 1))).Results;
        Assert.Equal("retry missing parent", Answer(results[0]));
        Assert.DoesNotContain(wrong, Find(unit).Payload);
    }
}
