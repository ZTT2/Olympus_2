using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;
using Olympus_2.ViewModels;

namespace Olympus.Sync.Tests;

/// <summary>
/// The Sync Conflicts card (3b W5; OLY-19 §8.5, §8.6) on two real installations: a lost change shows what differs and
/// <i>Use This Version</i> sends it again so it wins everywhere; <i>Keep</i> leaves the record and empties the list; a site
/// refused as a duplicate is renamed and then reaches the other computer.
/// </summary>
public sealed class SyncConflictsTests
{
    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };

    private static SyncConflictsViewModel Card(Installation at, List<string>? toasts = null) =>
        new((_, message, _) => toasts?.Add(message), () => Admin, () => at.Context.ConnectionString, () => at.Context.AssetsRoot,
            () => (_, _, _, yes) => yes());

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

    private static void AddUnit(SyncHarness h, Installation at, int siteId, string serial) => h.As(at, () =>
        Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = siteId, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = serial, Room = "3",
            Department = "Radiology"
        })));

    private static void EditNotes(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value)!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static string? Scalar(Installation at, string sql)
    {
        using var connection = at.Open();
        return Db.Query(connection, sql, r => r.IsDBNull(0) ? null : Convert.ToString(r.GetValue(0), System.Globalization.CultureInfo.InvariantCulture))
            .FirstOrDefault();
    }

    /// <summary>A's earlier edit of SN-1 loses to B's later one; A keeps its version as a lost conflict.</summary>
    private static async Task<(SyncHarness H, Installation A, Installation B)> LostOnAAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        AddUnit(h, a, AddSite(h, a, "North Clinic"), "SN-1");
        await h.SyncAllAsync();
        EditNotes(h, a, "SN-1", "from A");
        await Task.Delay(20, TestContext.Current.CancellationToken);   // the outbox's change time is SQLite's clock
        EditNotes(h, b, "SN-1", "from B");
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        return (h, a, b);
    }

    [Fact]
    public async Task A_lost_change_shows_what_differs_and_Use_This_Version_makes_it_win_everywhere()
    {
        var (h, a, b) = await LostOnAAsync();
        using var _ = h;
        var card = Card(a);
        card.Load();

        var row = Assert.Single(card.Rows);
        Assert.Equal("Lost", row.KindLabel);
        Assert.Equal("Unit SN-1", row.Title);
        Assert.Contains("Notes", row.ChangedFields);
        Assert.True(row.CanUseThisVersion);
        Assert.False(row.CanRename);
        Assert.Equal("from B", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));

        card.UseThisVersionCommand.Execute(row);

        Assert.Empty(card.Rows);
        Assert.Equal("from A", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal("Pending", Scalar(a, "SELECT State FROM SyncOutbox WHERE TableName = 'Units'"));
        // Like any edit, it leaves an audit entry by the account that chose it (security review of 3 Dec, finding 4).
        Assert.Equal(SyncHarness.AdminUsername,
            Scalar(a, "SELECT UserName FROM AuditLog WHERE Entity = 'Unit' AND Field = 'Sync conflict' AND EntityUid IS NOT NULL"));
        await h.SyncAllAsync();
        Assert.Equal("from A", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Projection.AssertConverged(a, b, "Sites", "Units");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Use_This_Version_of_an_older_edit_undoes_no_merge_and_no_archive(bool merge)
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var (kept, other) = (AddSite(h, a, "North Clinic"), AddSite(h, a, "Old Clinic"));
        await h.SyncAllAsync();
        void EditCity(Installation at, string city) => h.As(at, () =>
        {
            var site = EquipmentManager.GetSites().Single(s => s.Name == "Old Clinic");
            site.City = city;
            Assert.True(EquipmentManager.EditSite(site));
        });
        EditCity(b, "from B");   // offline, before the merge or archive
        await Later();
        EditCity(a, "from A");
        h.As(a, () =>
        {
            if (merge) RecordMerges.Merge(MergeKind.Site, kept, other, new Dictionary<string, MergeTake>());
            else SiteArchive.Archive(other, "Closed", DateTime.Now);
        });
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        var card = Card(b);
        card.Load();
        card.UseThisVersionCommand.Execute(Assert.Single(card.Rows));
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal("from B", Scalar(at, "SELECT City FROM Sites WHERE SiteName = 'Old Clinic'"));
            Assert.Equal("1", Scalar(at, $"SELECT COUNT(*) FROM Sites WHERE SiteName = 'Old Clinic' AND {(merge ? "MergedIntoID IS NOT NULL AND MergedDate" : "ArchivedReason = 'Closed' AND ArchivedDate")} IS NOT NULL"));
            Assert.Equal(["North Clinic"], h.As(at, () => EquipmentManager.GetSites()).Select(s => s.Name));
            Assert.Equal("0", Scalar(at, "SELECT COUNT(*) FROM SyncEndedStates"));
        }

        Projection.AssertConverged(a, b, "Sites");
    }

    [Fact]
    public async Task Use_This_Version_never_replaces_a_version_signed_on_another_computer()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var session = h.AddSession(a, h.AddSiteAndUnit(a), "draft", TestSession.Complete, "kvp");
        await h.SyncAllAsync();
        var uid = SyncRecordInfo.UidOf(a.Context.ConnectionString, "TestSessions", session)!;
        h.SignSession(a, uid, "Dr A");
        await h.SyncAsync(a);
        await Task.Delay(20, TestContext.Current.CancellationToken);
        h.EditSession(b, uid, s => s.Notes = "a later draft edit");
        await h.SyncAllAsync();

        var entry = Assert.Single(SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true), c => c.RowUid == uid);
        Assert.Equal("The version kept everywhere is signed, so yours can't replace it. Amend the record instead.",
            SyncConflictActions.UseThisVersion(b.Context.ConnectionString, b.Context.AssetsRoot, entry, SyncHarness.AdminUsername));

        Assert.Equal("draft", Scalar(b, $"SELECT Notes FROM TestSessions WHERE Uid = '{uid}'"));
        Assert.Null(Scalar(b, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'TestSessions' HAVING COUNT(*) > 0"));
        Assert.Null(Scalar(b, "SELECT UserName FROM AuditLog WHERE Field = 'Sync conflict'"));
    }

    [Fact]
    public async Task Keep_leaves_the_record_as_it_is_and_takes_the_conflict_off_the_list()
    {
        var (h, a, _) = await LostOnAAsync();
        using var _h = h;
        var card = Card(a);
        card.Load();

        card.KeepCommand.Execute(Assert.Single(card.Rows));

        Assert.Empty(card.Rows);
        Assert.False(card.HasRows);
        Assert.Equal("from B", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal(0, SyncConflictList.CountFor(a.Context.ConnectionString, null, isAdministrator: true));
    }

    [Fact]
    public async Task A_site_refused_as_a_duplicate_is_renamed_and_then_reaches_the_other_computer()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        await h.SyncAllAsync();
        AddSite(h, a, "North Clinic");
        AddSite(h, b, "North Clinic");   // the same name made on another computer before either synced
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.Equal("Blocked", Scalar(b, "SELECT State FROM SyncOutbox WHERE TableName = 'Sites'"));

        var toasts = new List<string>();
        var card = Card(b, toasts);
        card.Load();
        var row = Assert.Single(card.Rows, r => r.Entry.Reason == ChangeReason.Duplicate);
        Assert.Equal("Duplicate", row.KindLabel);
        Assert.True(row.CanRename);
        Assert.Equal("North Clinic", row.NewName);

        row.NewName = "North Clinic East";
        h.As(b, () => card.RenameCommand.Execute(row));

        Assert.Equal("Pending", Scalar(b, "SELECT State FROM SyncOutbox WHERE TableName = 'Sites'"));
        Assert.DoesNotContain(card.Rows, r => r.Entry.Reason == ChangeReason.Duplicate);
        await h.SyncAllAsync();
        Assert.Equal("1", Scalar(a, "SELECT COUNT(*) FROM Sites WHERE SiteName = 'North Clinic East'"));
        Projection.AssertConverged(a, b, "Sites");
    }
}
