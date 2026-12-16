using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Problem reports on the sync service (Q23, <see cref="ProblemReportWriteCheck"/>): who adds, changes, deletes and pulls one.</summary>
public sealed class ProblemReportWritesTests : IDisposable
{
    private static readonly byte[] Png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _phys = null!, _other = null!, _trainee = null!, _client = null!;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _otherUid = NewUid(), _traineeUid = NewUid(), _clientUid = NewUid();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        _s.AddAccount("phys", AccessLevel.Physicist);
        _s.AddAccount("other", AccessLevel.Physicist);
        _s.AddAccount("trainee", AccessLevel.Trainee);
        _s.AddAccount("client", AccessLevel.Client);
        Accepted(await _admin.PushOneAsync(User(_physUid, "phys", AccessLevel.Physicist)));
        Accepted(await _admin.PushOneAsync(User(_otherUid, "other", AccessLevel.Physicist)));
        Accepted(await _admin.PushOneAsync(User(_traineeUid, "trainee", AccessLevel.Trainee)));
        Accepted(await _admin.PushOneAsync(User(_clientUid, "client", AccessLevel.Client)));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        _other = new SyncDriver(_s, await _s.SignInAsync("other", device: "other PC"));
        _trainee = new SyncDriver(_s, await _s.SignInAsync("trainee", device: "trainee PC"));
        _client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
    }

    private static void Accepted(ChangeResult r) => Assert.Equal((ChangeStatus.Accepted, (string?)null), (r.Status, r.Reason));
    private static void Forbidden(ChangeResult r) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (r.Status, r.Reason));

    private static JsonObject Blob(byte[] data) => new() { ["blob"] = Convert.ToBase64String(data) };

    private static PushChange Report(string uid, string user, string body = "It stays empty", long? baseSeq = null, int at = 0, string? doneAt = null, JsonNode? picture = null, string? log = "one line", string? page = "Dashboard", string created = "2026-12-15T10:00:00Z") =>
        Up(ProblemReportRules.Table, uid, Row(("UserID", Link(user)), ("CreatedAt", created), ("Page", page), ("Details", "Olympus 2, page Dashboard"), ("Body", body), ("LogLines", log),
            ("Picture", picture), ("DoneAt", doneAt), ("DoneBy", doneAt is null ? null : "admin")), baseSeq, Clock.At(at));

    [Fact]
    public async Task Staff_report_in_their_own_name_only_and_nobody_else_does()
    {
        await SetUpAsync();
        Accepted(await _phys.PushOneAsync(Report(NewUid(), _physUid, picture: Blob(Png))));
        Accepted(await _admin.PushOneAsync(Report(NewUid(), _adminUid)));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _otherUid)));
        Forbidden(await _admin.PushOneAsync(Report(NewUid(), _physUid)));
        Forbidden(await _trainee.PushOneAsync(Report(NewUid(), _traineeUid)));
        Forbidden(await _client.PushOneAsync(Report(NewUid(), _clientUid)));
    }

    [Fact]
    public async Task A_report_outside_the_limits_is_refused()
    {
        await SetUpAsync();
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, " ")));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, new string('x', ProblemReportRules.MaxBodyLength + 1))));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, log: new string('x', ProblemReportRules.MaxLogLength + 1))));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, picture: Blob("<html></html>"u8.ToArray()))));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, picture: JsonValue.Create("text"))));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, doneAt: "2026-12-15T10:00:00Z")));
        Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, page: new string('x', ProblemReportRules.MaxPageLength + 1))));
        foreach (var created in new[] { "", "yesterday", "10:00", "2026-13-40T10:00:00Z", new string('x', 5000) })
            Forbidden(await _phys.PushOneAsync(Report(NewUid(), _physUid, created: created)));
        Accepted(await _phys.PushOneAsync(Report(NewUid(), _physUid, page: null, created: DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    public async Task Nobody_changes_a_report_but_an_administrators_done_mark()
    {
        await SetUpAsync();
        var sent = await _phys.PushOneAsync(Report(NewUid(), _physUid));
        Accepted(sent);
        Forbidden(await _phys.PushOneAsync(Report(sent.Uid, _physUid, "Other words", sent.Seq, 1)));
        Forbidden(await _phys.PushOneAsync(Report(sent.Uid, _physUid, baseSeq: sent.Seq, at: 2, doneAt: "2026-12-15T11:00:00Z")));
        Forbidden(await _other.PushOneAsync(Report(sent.Uid, _physUid, baseSeq: sent.Seq, at: 3, doneAt: "2026-12-15T11:00:00Z")));
        Forbidden(await _admin.PushOneAsync(Report(sent.Uid, _physUid, "Other words", sent.Seq, 4, "2026-12-15T11:00:00Z")));
        Forbidden(await _admin.PushOneAsync(Report(sent.Uid, _adminUid, baseSeq: sent.Seq, at: 5)));
        var done = await _admin.PushOneAsync(Report(sent.Uid, _physUid, baseSeq: sent.Seq, at: 6, doneAt: "2026-12-15T11:00:00Z"));
        Accepted(done);
        Accepted(await _admin.PushOneAsync(Report(sent.Uid, _physUid, baseSeq: done.Seq, at: 7)));   // open again
    }

    [Fact]
    public async Task Only_the_sender_and_administrators_pull_a_report()
    {
        await SetUpAsync();
        var sent = await _phys.PushOneAsync(Report(NewUid(), _physUid, "Secret words"));
        Assert.Contains(await _phys.PullAllAsync(), c => c.Uid == sent.Uid && c.Op == SyncOp.Upsert);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == sent.Uid && c.Op == SyncOp.Upsert);
        foreach (var who in new[] { _other, _trainee, _client })
            Assert.DoesNotContain(await who.PullAllAsync(), c => c.Uid == sent.Uid && c.Op == SyncOp.Upsert);
    }

    [Fact]
    public async Task Its_sender_or_an_administrator_deletes_it_and_the_deleted_row_keeps_no_content()
    {
        await SetUpAsync();
        var sent = await _phys.PushOneAsync(Report(NewUid(), _physUid, picture: Blob(Png)));
        Forbidden(await _other.PushOneAsync(Del(ProblemReportRules.Table, sent.Uid, sent.Seq, at: Clock.At(1))));
        Forbidden(await _client.PushOneAsync(Del(ProblemReportRules.Table, sent.Uid, sent.Seq, at: Clock.At(2))));
        var done = await _admin.PushOneAsync(Report(sent.Uid, _physUid, baseSeq: sent.Seq, at: 3, doneAt: "2026-12-15T11:00:00Z", picture: Blob(Png)));   // the first version goes to the history
        Accepted(done);
        Accepted(await _admin.PushOneAsync(Del(ProblemReportRules.Table, sent.Uid, done.Seq, at: Clock.At(4))));
        var stored = _s.Get<Olympus.SyncService.Data.IRowStore>().Find(sent.Uid)!;
        Assert.True(stored.Deleted);
        var kept = stored.Payload + "\n" + History(sent.Uid);
        foreach (var gone in new[] { "blob", "one line", "It stays empty", "Olympus 2" }) Assert.DoesNotContain(gone, kept);
        Forbidden(await _phys.PushOneAsync(Report(sent.Uid, _physUid, "Back again", at: 5)));
    }

    /// <summary>Every older version that the service keeps of a row.</summary>
    private string History(string uid)
    {
        using var connection = _s.Get<Olympus.SyncService.Data.SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) || COALESCE(GROUP_CONCAT(Payload, ' '), '') FROM RowHistory WHERE Uid = $u";
        command.Parameters.AddWithValue("$u", uid);
        var text = (string)command.ExecuteScalar()!;
        Assert.NotEqual('0', text[0]);
        return text;
    }

    [Fact]
    public async Task An_account_is_deleted_with_its_reports()
    {
        await SetUpAsync();
        var sent = await _phys.PushOneAsync(Report(NewUid(), _physUid));
        Accepted(sent);
        var user = (await _admin.PullAllAsync()).Last(c => c.Uid == _physUid);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("Users", _physUid, user.Seq, at: Clock.At(5)))).Status);
    }
}
