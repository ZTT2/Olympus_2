using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus.Sync.Tests.Harness;

/// <summary>
/// The convergence oracle's projection (design OLY-19 §16.4 part 1): each record of the given tables as its canonical wire
/// payload (synced columns only, links as Uids, children sorted), keyed by Uid. Local row IDs and local-only columns are
/// left out, so two installations that agree produce equal dumps.
/// </summary>
public static class Projection
{
    public static SortedDictionary<string, string> Dump(Installation installation, params string[] tables)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        using var connection = installation.Open();
        using var transaction = Db.BeginWrite(connection);
        var translator = new SyncTranslator(transaction, installation.Context.AssetsRoot);
        foreach (var name in tables)
        {
            var table = SyncSchema.Find(name)!;
            foreach (var uid in Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {name}", r => r.GetString(0)))
                result[$"{name}/{uid}"] = SyncPayload.Canonical(translator.Read(table, uid));
        }

        transaction.Rollback();
        return result;
    }

    /// <summary>Fails with the first difference when two installations' projections differ.</summary>
    public static void AssertConverged(Installation a, Installation b, params string[] tables)
    {
        var left = Dump(a, tables);
        var right = Dump(b, tables);
        foreach (var key in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
        {
            left.TryGetValue(key, out var l);
            right.TryGetValue(key, out var r);
            if (l != r) Assert.Fail($"{key} differs:\n{a.Name}: {l ?? "(missing)"}\n{b.Name}: {r ?? "(missing)"}");
        }
    }
}
