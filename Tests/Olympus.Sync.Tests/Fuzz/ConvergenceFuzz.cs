using System.Globalization;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests.Fuzz;

/// <summary>
/// The convergence test (design OLY-19 §16.4): random operations on three installations, synced in random order, then the
/// three-part oracle: (1) the projections agree, (2) quiescence within five rounds, (3) no silent loss: every write an
/// installation sent is the service's current version, or in its history or conflicts, or in the writer's conflicts.
/// Operations go through the app's managers as an administrator, so access rules never refuse them; a manager that refuses
/// (a signed session's unit) skips the operation. Seeds are fixed and a failure prints its seed.
/// </summary>
public sealed class ConvergenceFuzz
{
    private static readonly string[] Tables = ["Sites", "Units", "TestSessions", "AuditLog"];
    private static readonly string[] Logged = ["Sites", "Units", "TestSessions"];

    [Theory]
    [InlineData(11)]
    [InlineData(22)]
    [InlineData(33)]
    public Task Three_installations_converge(int seed) => RunAsync(seed, 60);

    /// <summary>The long run before a stage closes (3a: at least 20 seeds × 1,000 operations): <c>OLYMPUS_SYNC_FUZZ=seeds,ops</c>.</summary>
    [Fact]
    [Trait("Category", "Slow")]
    public async Task Long_run_from_the_environment()
    {
        var setting = Environment.GetEnvironmentVariable("OLYMPUS_SYNC_FUZZ");
        if (string.IsNullOrWhiteSpace(setting)) Assert.Skip("Set OLYMPUS_SYNC_FUZZ=seeds,ops for the long convergence run.");
        var parts = setting.Split(',');
        var seeds = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var ops = int.Parse(parts[1], CultureInfo.InvariantCulture);
        for (var seed = 1000; seed < 1000 + seeds; seed++) await RunAsync(seed, ops);
    }

    private static async Task RunAsync(int seed, int operations)
    {
        try
        {
            await new Run(seed).ExecuteAsync(operations);
        }
        catch (Exception e) when (e is not Xunit.Sdk.SkipException)
        {
            throw new Xunit.Sdk.XunitException($"Convergence fuzz failed with seed {seed}: {e.Message}\n{e}");
        }
    }

    private sealed class Run(int seed)
    {
        private readonly Random _random = new(seed);
        private readonly Dictionary<(string Installation, string Table, string Uid), string> _pending = [];
        private readonly List<(string Installation, string Table, string Uid, string Hash)> _sent = [];
        private SyncHarness _h = null!;
        private Installation[] _all = null!;
        private int _serial;

        public async Task ExecuteAsync(int operations)
        {
            using var h = _h = new SyncHarness();
            _all = [await h.AddAsync("A"), await h.AddAsync("B"), await h.AddAsync("C")];
            var site = h.AddSite(_all[0], "North");
            for (var i = 0; i < 3; i++) h.AddUnit(_all[0], site, NextSerial());
            await h.SyncAllAsync();

            for (var op = 0; op < operations; op++)
            {
                var at = _all[_random.Next(_all.Length)];
                Operate(at);
                if (_random.NextDouble() < 0.4) await SyncAsync(_all[_random.Next(_all.Length)]);
            }

            await QuiesceAsync();
            for (var i = 1; i < _all.Length; i++) Projection.AssertConverged(_all[0], _all[i], Tables);
            AssertNothingLost();
        }

        private string NextSerial() => "FZ-" + (++_serial).ToString("000", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ operations

        private void Operate(Installation at)
        {
            var roll = _random.Next(100);
            try
            {
                if (roll < 25) EditUnit(at);
                else if (roll < 35) AddUnit(at);
                else if (roll < 55) AddSession(at);
                else if (roll < 75) EditSession(at);
                else if (roll < 83) SignSession(at);
                else if (roll < 90) DeleteSession(at);
                else if (roll < 94) DeleteUnit(at);
                else EditSite(at);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or UnauthorizedAccessException)
            {
                // A refusal the app would show the physicist (a signed record, a record deleted meanwhile): nothing was written.
            }
        }

        private T? Pick<T>(List<T> items) where T : class => items.Count == 0 ? null : items[_random.Next(items.Count)];

        private List<string> Uids(Installation at, string sql) => Db.Query(at.Open(), sql, r => r.GetString(0));

        private void EditUnit(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM Units")) is not { } uid) return;
            _h.As(at, () =>
            {
                var unit = EquipmentManager.GetUnit((int)Count(at, "SELECT ID FROM Units WHERE Uid = $u", ("$u", uid)))!;
                unit.Notes = $"{at.Name} {_random.Next(1000)}";
                EquipmentManager.EditUnit(unit);
            });
            Log(at, "Units", uid);
        }

        private void AddUnit(Installation at)
        {
            if (Count(at, "SELECT COUNT(*) FROM Sites") == 0) return;
            var site = (int)Count(at, "SELECT ID FROM Sites ORDER BY ID LIMIT 1");
            var id = _h.AddUnit(at, site, NextSerial());
            Log(at, "Units", Uid(at, "Units", id));
        }

        private void AddSession(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM Units")) is not { } unit) return;
            var id = _h.AddSession(at, (int)Count(at, "SELECT ID FROM Units WHERE Uid = $u", ("$u", unit)), $"made on {at.Name}", TestSession.Draft,
                Enumerable.Range(0, 1 + _random.Next(3)).Select(i => "t" + i).ToArray());
            Log(at, "TestSessions", Uid(at, "TestSessions", id));
        }

        private void EditSession(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM TestSessions WHERE SignedDate IS NULL")) is not { } uid) return;
            var addResult = _random.Next(2) == 0;
            _h.EditSession(at, uid, s =>
            {
                if (addResult) s.Results.Add(new TestResult { TestId = "x" + _random.Next(1000), TestName = "Extra", ResultValue = 1, SortOrder = s.Results.Count });
                else s.Notes = $"{at.Name} {_random.Next(1000)}";
            });
            Log(at, "TestSessions", uid);
        }

        private void SignSession(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM TestSessions WHERE SignedDate IS NULL")) is not { } uid) return;
            _h.EditSession(at, uid, s => s.Status = TestSession.Complete);
            _h.SignSession(at, uid, "Dr " + at.Name);
            Log(at, "TestSessions", uid);
        }

        private void DeleteSession(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM TestSessions WHERE SignedDate IS NULL")) is not { } uid) return;
            _h.As(at, () => TestManager.DeleteSession((int)Count(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid))));
        }

        private void DeleteUnit(Installation at)
        {
            if (Count(at, "SELECT COUNT(*) FROM Units") <= 1 || Pick(Uids(at, "SELECT Uid FROM Units")) is not { } uid) return;
            _h.As(at, () => EquipmentManager.DeleteUnit((int)Count(at, "SELECT ID FROM Units WHERE Uid = $u", ("$u", uid))));
        }

        private void EditSite(Installation at)
        {
            if (Pick(Uids(at, "SELECT Uid FROM Sites")) is not { } uid) return;
            _h.As(at, () =>
            {
                var id = (int)Count(at, "SELECT ID FROM Sites WHERE Uid = $u", ("$u", uid));
                var site = EquipmentManager.GetSites().Single(s => s.SiteID == id);
                site.City = $"City {_random.Next(1000)}";
                EquipmentManager.EditSite(site);
            });
            Log(at, "Sites", uid);
        }

        // ------------------------------------------------------------------ the oracle

        /// <summary>The installation's version of a record after a write: replaces its earlier unsent write (one outbox row, §6.2).</summary>
        private void Log(Installation at, string table, string uid)
        {
            using var connection = at.Open();
            using var transaction = Db.BeginWrite(connection);
            var payload = new SyncTranslator(transaction, at.Context.AssetsRoot).Read(SyncSchema.Find(table)!, uid);
            transaction.Rollback();
            if (payload is null) _pending.Remove((at.Name, table, uid));
            else _pending[(at.Name, table, uid)] = SyncPayload.Hash(payload);
        }

        private async Task SyncAsync(Installation at)
        {
            // What this run sends: the installation's last write of each record it still has.
            foreach (var key in _pending.Keys.Where(k => k.Installation == at.Name).ToList())
            {
                if (Count(at, $"SELECT COUNT(*) FROM {key.Table} WHERE Uid = $u", ("$u", key.Uid)) > 0) _sent.Add((key.Installation, key.Table, key.Uid, _pending[key]));
                _pending.Remove(key);
            }

            await _h.SyncAsync(at);
        }

        private async Task QuiesceAsync()
        {
            for (var round = 0; round < 5; round++)
            {
                foreach (var at in _all) await SyncAsync(at);
                if (_all.All(Settled)) break;
            }

            // Once nothing is left to send, one more round carries the last pushes to the installations that synced before them.
            foreach (var at in _all) await SyncAsync(at);

            foreach (var at in _all)
            {
                Assert.True(Settled(at), $"{at.Name} still has unsent changes after five rounds");
                var last = await _h.SyncAsync(at);
                Assert.True(last.Pushed == 0 && last.Pulled == 0, $"{at.Name} still moved {last.Pushed} up and {last.Pulled} down after quiescence");
            }
        }

        /// <summary>No pending change left except blocked ones the installation lists as conflicts.</summary>
        private static bool Settled(Installation at) =>
            Count(at, """
                      SELECT COUNT(*) FROM SyncOutbox o WHERE o.State = 'Pending'
                         OR (o.State = 'Blocked' AND NOT EXISTS (SELECT 1 FROM SyncConflicts c WHERE c.RowUid = o.RowUid))
                      """) + Count(at, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE PushedSeq IS NULL") == 0;

        private void AssertNothingLost()
        {
            foreach (var (installation, table, uid, hash) in _sent)
            {
                var kept = _h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE Uid = $u AND PayloadHash = $h", ("$u", uid), ("$h", hash))
                           + _h.ServiceCount("SELECT COUNT(*) FROM RowHistory WHERE Uid = $u AND PayloadHash = $h", ("$u", uid), ("$h", hash));
                if (kept > 0) continue;
                var loserPayloads = ServiceTexts("SELECT LoserPayload FROM Conflicts WHERE Uid = $u", uid)
                    .Concat(_all.Single(a => a.Name == installation) is var at
                        ? Db.Query(at.Open(), "SELECT LocalPayload FROM SyncConflicts WHERE RowUid = $u AND LocalPayload IS NOT NULL", r => r.GetString(0), ("$u", uid))
                        : []);
                Assert.True(loserPayloads.Any(p => SyncPayload.Hash(System.Text.Json.Nodes.JsonNode.Parse(p)) == hash),
                    $"{installation}'s write of {table} {uid} is nowhere: not current, not in the history, not in any conflicts list");
            }
        }

        private List<string> ServiceTexts(string sql, string uid)
        {
            using var connection = _h.Service<Olympus.SyncService.Data.SqliteDatabase>().Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$u", uid);
            var result = new List<string>();
            using var reader = command.ExecuteReader();
            while (reader.Read()) result.Add(reader.GetString(0));
            return result;
        }
    }
}
