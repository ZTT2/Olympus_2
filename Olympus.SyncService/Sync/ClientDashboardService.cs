using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// <c>GET /client/dashboard</c>: the signed-in account's sites with their units' due states, for a client that has no local
/// copy of the rows (the browser client). It reads only what the account's pull gives it (<see cref="PullService.Read"/>:
/// the same scope, row filters and client-hidden columns), so it can show no site, unit or test the account could not pull.
/// A unit's last test is its latest completed session (the desktop app derives <c>Units.LastTested</c> the same way).
/// </summary>
public sealed class ClientDashboardService(PullService pull, TimeProvider time)
{
    private static readonly IReadOnlySet<string> Tables =
        new HashSet<string>(StringComparer.Ordinal) { "Sites", "Units", "TestSessions", "SiteTestRules", "TestIntervals" };

    public ClientDashboardResponse For(Account account)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var sites = new Dictionary<string, string>(StringComparer.Ordinal);
        var units = new List<(string Uid, JsonObject Row)>();
        var lastTested = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var rules = new Dictionary<(string Site, string Modality), int?>();
        var standard = new Dictionary<string, int?>(StringComparer.Ordinal);   // by TestIntervals Uid

        foreach (var change in pull.ReadAll(account, Tables))
        {
            var row = change.Row!;
            switch (change.Table)
            {
                case "Sites":
                    sites[change.Uid] = Text(row, "SiteName") ?? "Unnamed site";
                    break;
                case "Units":
                    units.Add((change.Uid, row));
                    break;
                case "TestSessions":
                    if (string.Equals(Text(row, "Status"), "Complete", StringComparison.Ordinal)
                        && SyncPayload.LinkUid(row, "UnitID") is { } unit && Date(row, "TestDate") is { } tested
                        && (!lastTested.TryGetValue(unit, out var known) || tested > known))
                        lastTested[unit] = tested;
                    break;
                case "SiteTestRules":
                    if (SyncPayload.LinkUid(row, "SiteID") is { } site)
                        rules[(site, Modality(Text(row, "Modality")))] = Number(row, "IntervalMonths");
                    break;
                case "TestIntervals":
                    // The modality is the row's local key and is not on the wire; the Uid is made from it (StandardUid).
                    standard[change.Uid] = Number(row, "IntervalMonths");
                    break;
            }
        }

        var bySite = units
            .Select(u => (Site: SyncPayload.LinkUid(u.Row, "SiteID"), Unit: Evaluate(u.Uid, u.Row)))
            .Where(u => u.Site is not null && sites.ContainsKey(u.Site))
            .GroupBy(u => u.Site!, u => u.Unit);

        var result = bySite
            .Select(g =>
            {
                var live = g.Where(u => u.State != UnitDueState.Retired).ToList();
                var ordered = live.OrderBy(u => UnitDueState.Urgency(u.State)).ThenBy(u => u.NextDue ?? DateOnly.MaxValue)
                    .ThenBy(u => u.Label, StringComparer.OrdinalIgnoreCase).ToList();
                return new ClientDashboardSite(g.Key, sites[g.Key], live.Count, live.Count(u => UnitDueState.IsOverdue(u.State)),
                    live.Count(u => u.State == UnitDueState.DueSoon), ordered.Take(ClientDashboardSite.MaxUnits).ToList());
            })
            .Concat(sites.Keys.Except(units.Select(u => SyncPayload.LinkUid(u.Row, "SiteID")).OfType<string>(), StringComparer.Ordinal)
                .Select(s => new ClientDashboardSite(s, sites[s], 0, 0, 0, [])))
            .OrderBy(s => s.SiteName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ClientDashboardResponse(today, result);

        ClientDashboardUnit Evaluate(string uid, JsonObject row)
        {
            var modality = Text(row, "Modality");
            var site = SyncPayload.LinkUid(row, "SiteID") ?? string.Empty;
            var key = Modality(modality);
            var months = DueRules.IntervalFor(Number(row, "TestIntervalMonths"),
                key.Length > 0 && rules.TryGetValue((site, key), out var own) ? own : null,
                rules.TryGetValue((site, string.Empty), out var any) ? any : null,
                key.Length > 0 && standard.TryGetValue(StandardUid(key), out var std) ? std : null);
            DateOnly? last = lastTested.TryGetValue(uid, out var t) ? t : null;
            var retired = string.Equals(Text(row, "ServiceStatus"), "Retired", StringComparison.OrdinalIgnoreCase);
            return new ClientDashboardUnit(uid, Label(row), modality, Text(row, "Room"), DueRules.StateOf(last, months, today, retired), last,
                retired ? null : DueRules.NextDue(last, months));
        }
    }

    /// <summary>"Acme X1", else the serial number, else the modality.</summary>
    private static string Label(JsonObject row)
    {
        var makeModel = string.Join(" ", new[] { Text(row, "Make"), Text(row, "Model") }.Where(s => s is not null));
        return makeModel.Length > 0 ? makeModel : Text(row, "SerialNumber") ?? Text(row, "Modality") ?? "Unit";
    }

    /// <summary>The Uid of a modality's <c>TestIntervals</c> row (the desktop app's <c>SyncStore.IntervalUid</c>).</summary>
    public static string StandardUid(string modality) => SyncUid.Deterministic("TestIntervals", modality.Trim().ToLowerInvariant());

    /// <summary>A modality as a rule key: trimmed, upper case, empty for none (a rule for every modality).</summary>
    private static string Modality(string? modality) => modality?.Trim().ToUpperInvariant() ?? string.Empty;

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static int? Number(JsonObject row, string column) => row[column] switch
    {
        JsonValue v when v.TryGetValue<int>(out var i) => i,
        JsonValue v when v.TryGetValue<long>(out var l) && l is >= int.MinValue and <= int.MaxValue => (int)l,
        JsonValue v when v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) => p,
        _ => null
    };

    private static DateOnly? Date(JsonObject row, string column) =>
        Text(row, column) is { } s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d)
            ? DateOnly.FromDateTime(d)
            : null;
}
