using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.PracticeApi;

public sealed record ApiSite(string Uid, string Name, string? Facility, string? City, string? State);

public sealed record ApiUnit(string Uid, string SiteUid, string? Modality, string? Make, string? Model, string? SerialNumber, string? Room, string? ServiceStatus);

public sealed record ApiDue(string UnitUid, string SiteUid, string State, DateOnly? LastTested, DateOnly? NextDue, int? IntervalMonths);

public sealed record ApiLastResult(string UnitUid, string SiteUid, string TestUid, DateOnly? TestDate, string? TestType, string? OverallResult, bool Signed);

/// <summary>An answer of the practice API: the rows and the day the due states were worked out on.</summary>
public sealed record ApiAnswer<T>(DateOnly AsOf, IReadOnlyList<T> Data);

/// <summary>
/// What the practice API reads (B3.30): the sites in use and their units, due states and latest completed tests, from the
/// whole row store, worked out as the client endpoints do (<see cref="ClientReadService.Load"/>). Archived sites (Q75) and
/// merged duplicates (Q72) are left out. Only the fields named in the answer records leave the service: no notes, no names of
/// people, nothing about a patient (none of these tables holds a patient field on the service). The worked-out view is kept until
/// the row store changes (its <see cref="IRowStore.CurrentSeq"/>), so a burst of calls reads the store once.
/// </summary>
public sealed class PracticeApiReader(IRowStore store)
{
    private static readonly string[] Tables = ["Sites", "Units", "TestSessions", "SiteTestRules", "TestIntervals"];

    public IReadOnlyList<ApiSite> Sites() =>
        InUse(Load(), out _)
            .Select(s => new ApiSite(s.Key, s.Value.Name, Text(s.Value.Row, "FacilityName"), Text(s.Value.Row, "City"), Text(s.Value.Row, "State")))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public IReadOnlyList<ApiUnit> Units() =>
        UnitsInUse(Load())
            .Select(u => new ApiUnit(u.Uid, u.Site, Text(u.Row, "Modality"), Text(u.Row, "Make"), Text(u.Row, "Model"), Text(u.Row, "SerialNumber"),
                Text(u.Row, "Room"), Text(u.Row, "ServiceStatus")))
            .ToList();

    public IReadOnlyList<ApiDue> Due(DateOnly today)
    {
        var view = Load();
        return UnitsInUse(view).Select(u =>
        {
            var summary = view.Evaluate(u, today);
            return new ApiDue(u.Uid, u.Site, summary.State, summary.LastTested, summary.NextDue, view.IntervalFor(u));
        }).ToList();
    }

    public IReadOnlyList<ApiLastResult> LastResults()
    {
        var view = Load();
        var latest = view.Sessions.GroupBy(s => s.Unit, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Date ?? DateOnly.MinValue).ThenByDescending(s => s.Uid, StringComparer.Ordinal).First(),
                StringComparer.Ordinal);
        return UnitsInUse(view).Where(u => latest.ContainsKey(u.Uid)).Select(u =>
        {
            var s = latest[u.Uid];
            return new ApiLastResult(u.Uid, u.Site, s.Uid, s.Date, Text(s.Row, "TestType"), Text(s.Row, "OverallResult"), Text(s.Row, "SignedDate") is not null);
        }).ToList();
    }

    private readonly Lock _gate = new();
    private (long Seq, ClientReadService.ClientView View)? _cached;

    private ClientReadService.ClientView Load()
    {
        var seq = store.CurrentSeq();
        lock (_gate)
        {
            if (_cached is { } hit && hit.Seq == seq) return hit.View;
        }

        var view = Read();
        lock (_gate) _cached = (seq, view);
        return view;
    }

    private ClientReadService.ClientView Read() =>
        ClientReadService.Load(Tables.SelectMany(t => store.LiveRows(t)).Select(r => (r.Table, r.Uid, Parse(r.Payload))).Where(r => r.Item3 is not null)
            .Select(r => (r.Table, r.Uid, r.Item3!)), null);

    private static IEnumerable<KeyValuePair<string, (string Name, JsonObject Row)>> InUse(ClientReadService.ClientView view, out HashSet<string> uids)
    {
        var list = view.Sites.Where(s => !view.Archived.Contains(s.Key))
            .Select(s => new KeyValuePair<string, (string, JsonObject)>(s.Key, (s.Value, view.SiteRows[s.Key]))).ToList();
        uids = list.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        return list;
    }

    private static IEnumerable<ClientReadService.UnitRow> UnitsInUse(ClientReadService.ClientView view)
    {
        InUse(view, out var sites);
        return view.Units.Where(u => sites.Contains(u.Site)).OrderBy(u => u.Site, StringComparer.Ordinal).ThenBy(u => u.Uid, StringComparer.Ordinal);
    }

    private static string? Text(JsonObject row, string column) => ClientReadService.Text(row, column);

    private static JsonObject? Parse(string payload)
    {
        try
        {
            return JsonNode.Parse(payload) is JsonObject stored ? SyncPayload.Row(stored) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
