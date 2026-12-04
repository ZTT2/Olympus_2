using System.Net.Http.Json;
using System.Text.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The restore marker (D213, architecture §12): <c>/sync/hello</c> returns an id the backups don't carry and the <c>Seq</c>
/// it started at; a new or lost volume, or a row store rolled back below what the service had committed, makes a new one.
/// </summary>
public sealed class RestoreMarkerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-marker-" + Guid.NewGuid().ToString("N"));

    private string MarkerFile => Path.Combine(_folder, "restore-marker");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [Fact]
    public void A_new_volume_gets_an_id_at_its_current_seq()
    {
        var marker = ServiceMarker.Load(MarkerFile, 0);
        Assert.Equal(32, marker.RestoreId.Length);
        Assert.Equal(0, marker.RestoredSeq);
        Assert.True(File.Exists(MarkerFile));
    }

    [Fact]
    public void A_restart_keeps_the_id()
    {
        var first = ServiceMarker.Load(MarkerFile, 0);
        first.Committed(40);
        var again = ServiceMarker.Load(MarkerFile, 40);
        Assert.Equal(first.RestoreId, again.RestoreId);
        Assert.Equal(0, again.RestoredSeq);
    }

    [Fact]
    public void A_row_store_rolled_back_below_the_committed_seq_gets_a_new_id_at_the_restored_seq()
    {
        var first = ServiceMarker.Load(MarkerFile, 0);
        first.Committed(40);
        var restored = ServiceMarker.Load(MarkerFile, 31);
        Assert.NotEqual(first.RestoreId, restored.RestoreId);
        Assert.Equal(31, restored.RestoredSeq);
        // and that id holds on the next start
        Assert.Equal(restored.RestoreId, ServiceMarker.Load(MarkerFile, 31).RestoreId);
    }

    [Fact]
    public void A_lost_or_unreadable_marker_file_gets_a_new_id()
    {
        var first = ServiceMarker.Load(MarkerFile, 12);
        File.WriteAllText(MarkerFile, "{ not json");
        var unreadable = ServiceMarker.Load(MarkerFile, 12);
        Assert.NotEqual(first.RestoreId, unreadable.RestoreId);
        File.Delete(MarkerFile);
        var lost = ServiceMarker.Load(MarkerFile, 12);
        Assert.NotEqual(unreadable.RestoreId, lost.RestoreId);
        Assert.Equal(12, lost.RestoredSeq);
    }

    [Fact]
    public void A_seq_below_the_last_committed_is_never_recorded()
    {
        var marker = ServiceMarker.Load(MarkerFile, 0);
        marker.Committed(50);
        marker.Committed(20);
        Assert.Equal(marker.RestoreId, ServiceMarker.Load(MarkerFile, 50).RestoreId);   // 50 is still the high-water mark
    }

    [Fact]
    public async Task Hello_returns_the_marker_and_each_push_moves_its_committed_seq()
    {
        using var s = new ServiceFixture();
        s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(s, await s.SignInAsync("admin"));
        var hello = await HelloAsync(s, admin.Session);
        var marker = s.Get<ServiceMarker>();
        Assert.Equal(marker.RestoreId, hello.GetProperty("restoreId").GetString());
        Assert.Equal(marker.RestoredSeq, hello.GetProperty("restoredSeq").GetInt64());

        var pushed = await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        Assert.Equal(ChangeStatus.Accepted, pushed.Status);
        var file = Path.Combine(s.Folder, "restore-marker");
        Assert.Equal(pushed.Seq, JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("highestSeq").GetInt64());
    }

    private static async Task<JsonElement> HelloAsync(ServiceFixture s, Session session)
    {
        var response = await s.GetAsync("/sync/hello", session);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>())!;
    }
}
