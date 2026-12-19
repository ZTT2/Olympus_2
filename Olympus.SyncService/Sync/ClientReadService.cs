using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The client read endpoints (<c>GET /client/dashboard</c>, <c>/client/units</c>, <c>/client/units/{uid}</c>), for a client that
/// has no local copy of the rows (the browser client). They read only what the account's pull gives it
/// (<see cref="PullService.Read"/>: the same scope, row filters and client-hidden columns), so they can show no site, unit or
/// test the account could not pull. A unit's last test is its latest completed session (the desktop app derives
/// <c>Units.LastTested</c> the same way). Due states are worked out on the date the caller gives (<see cref="ClientDate"/>).
/// </summary>
public sealed class ClientReadService(PullService pull)
{
    private static readonly IReadOnlySet<string> Tables =
        new HashSet<string>(StringComparer.Ordinal) { "Sites", "Units", "TestSessions", "SiteTestRules", "TestIntervals", "OnCallRota", "Users" };

    public ClientDashboardResponse Dashboard(Account account, DateOnly today)
    {
        var view = Load(account);
        var result = view.Units
            .Where(u => view.Sites.ContainsKey(u.Site))
            .GroupBy(u => u.Site)
            .Select(g =>
            {
                var live = g.Select(u => view.Evaluate(u, today)).Where(u => u.State != UnitDueState.Retired).ToList();
                var ordered = Urgent(live, u => u.State, u => u.NextDue, u => u.Label).ToList();
                return new ClientDashboardSite(g.Key, view.Sites[g.Key], live.Count, live.Count(u => UnitDueState.IsOverdue(u.State)),
                    live.Count(u => u.State == UnitDueState.DueSoon),
                    ordered.Take(ClientDashboardSite.MaxUnits).Select(u => new ClientDashboardUnit(u.UnitUid, u.Label, u.Modality, u.Room, u.State,
                        u.LastTested, u.NextDue)).ToList());
            })
            .Concat(view.Sites.Keys.Except(view.Units.Select(u => u.Site), StringComparer.Ordinal)
                .Select(s => new ClientDashboardSite(s, view.Sites[s], 0, 0, 0, [])))
            .OrderBy(s => s.SiteName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // The weeks either side of the service's UTC week too: the client picks its own local week.
        var week = ClientOnCall.Monday(today);
        var onCall = view.OnCall.Where(o => o.Week >= week.AddDays(-7) && o.Week <= week.AddDays(7)).Select(o => o.Line).ToList();
        return new ClientDashboardResponse(today, result, onCall, view.Language);
    }

    public ClientUnitsResponse Units(Account account, DateOnly today)
    {
        var view = Load(account);
        var units = view.Units.Where(u => view.Sites.ContainsKey(u.Site)).Select(u => view.Evaluate(u, today))
            .GroupBy(u => u.SiteName, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => Urgent(g, u => u.State, u => u.NextDue, u => u.Label))
            .ToList();
        return new ClientUnitsResponse(today, units);
    }

    /// <summary>The unit, or null when it does not exist or the account may not see it (the two look the same).</summary>
    public ClientUnitDetail? Unit(Account account, string unitUid, DateOnly today)
    {
        var view = Load(account);
        if (view.Units.FirstOrDefault(u => u.Uid == unitUid) is not { } unit || !view.Sites.ContainsKey(unit.Site)) return null;
        var tests = view.Sessions.Where(s => s.Unit == unitUid)
            .OrderByDescending(s => s.Date ?? DateOnly.MinValue)
            .Take(ClientUnitDetail.MaxTests)
            .Select(s => new ClientUnitTest(s.Uid, s.Date, Text(s.Row, "TestType"), Text(s.Row, "ProtocolName"), Text(s.Row, "OverallResult")))
            .ToList();
        return new ClientUnitDetail(today, view.Evaluate(unit, today), Text(unit.Row, "Make"), Text(unit.Row, "Model"), Text(unit.Row, "Department"),
            Text(unit.Row, "LocalID"), Text(unit.Row, "ServiceStatus"), view.IntervalFor(unit), tests);
    }

    /// <summary>Most urgent first: by due state, then next due date, then label.</summary>
    private static IEnumerable<T> Urgent<T>(IEnumerable<T> units, Func<T, string> state, Func<T, DateOnly?> next, Func<T, string> label) =>
        units.OrderBy(u => UnitDueState.Urgency(state(u))).ThenBy(u => next(u) ?? DateOnly.MaxValue).ThenBy(label, StringComparer.OrdinalIgnoreCase);

    private ClientView Load(Account account) =>
        Load(pull.ReadAll(account, Tables).Select(c => (c.Table, c.Uid, c.Row!)), account.UserUid);

    /// <summary>
    /// The sites, units, completed sessions and intervals of <paramref name="rows"/> (table, Uid, row), with merged duplicates read as
    /// their kept record. The practice API (B3.30) reads the whole row store through it; the client endpoints read an account's pull.
    /// <paramref name="ownUserUid"/>: the account's own <c>Users</c> record, for its language; null reads none.
    /// </summary>
    internal static ClientView Load(IEnumerable<(string Table, string Uid, JsonObject Row)> rows, string? ownUserUid)
    {
        var view = new ClientView();
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (table, uid, row) in rows)
        {
            switch (table)
            {
                case "Sites" or "Units" when MergedRecords.TargetOf(row) is { } kept:
                    merged[uid] = kept;   // a duplicate: its records are read as the kept record's (Q72)
                    break;
                case "Sites":
                    view.Sites[uid] = Text(row, "SiteName") ?? "Unnamed site";
                    view.SiteRows[uid] = row;
                    if (ArchivedSites.IsArchived(row)) view.Archived.Add(uid);
                    break;
                case "Units":
                    if (SyncPayload.LinkUid(row, "SiteID") is { } unitSite) view.Units.Add(new UnitRow(uid, unitSite, row));
                    break;
                case "TestSessions":
                    if (string.Equals(Text(row, "Status"), "Complete", StringComparison.Ordinal) && SyncPayload.LinkUid(row, "UnitID") is { } unit)
                        view.Sessions.Add(new SessionRow(uid, unit, Date(row, "TestDate"), row));
                    break;
                case "SiteTestRules":
                    if (SyncPayload.LinkUid(row, "SiteID") is { } site)
                        view.Rules[(site, Modality(Text(row, "Modality")))] = Number(row, "IntervalMonths");
                    break;
                case "OnCallRota":
                    if (Date(row, "WeekStart") is { } weekStart && Text(row, "PersonName") is { Length: > 0 } person)
                        view.OnCall.Add((weekStart, new ClientOnCall(person, Text(row, "Phone"), Text(row, "Hours"), weekStart)));
                    break;
                case "Users":
                    // The account's own record: the language of its client pages (B3.10). Other people's records are not read.
                    if (ownUserUid is { } own && uid == own && Text(row, ClientLanguages.Column) is { } language && ClientLanguages.IsKnown(language))
                        view.Language = language == ClientLanguages.English ? null : language;
                    break;
                case "TestIntervals":
                    // The modality is the row's local key and is not on the wire; the Uid is made from it (StandardUid).
                    view.Standard[uid] = Number(row, "IntervalMonths");
                    break;
            }
        }

        for (var i = 0; merged.Count > 0 && i < view.Units.Count; i++) view.Units[i] = view.Units[i] with { Site = MergedRecords.Follow(merged, view.Units[i].Site) };
        for (var i = 0; merged.Count > 0 && i < view.Sessions.Count; i++) view.Sessions[i] = view.Sessions[i] with { Unit = MergedRecords.Follow(merged, view.Sessions[i].Unit) };
        foreach (var rule in view.Rules.Where(r => merged.ContainsKey(r.Key.Item1)).ToList()) view.Rules.TryAdd((MergedRecords.Follow(merged, rule.Key.Item1), rule.Key.Item2), rule.Value);

        foreach (var session in view.Sessions)
            if (session.Date is { } tested && (!view.LastTested.TryGetValue(session.Unit, out var known) || tested > known))
                view.LastTested[session.Unit] = tested;
        return view;
    }

    internal sealed record UnitRow(string Uid, string Site, JsonObject Row);

    internal sealed record SessionRow(string Uid, string Unit, DateOnly? Date, JsonObject Row);

    /// <summary>What one account may see of sites, units, completed sessions and intervals.</summary>
    internal sealed class ClientView
    {
        public Dictionary<string, string> Sites { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, JsonObject> SiteRows { get; } = new(StringComparer.Ordinal);
        public List<UnitRow> Units { get; } = [];
        public List<SessionRow> Sessions { get; } = [];
        public List<(DateOnly Week, ClientOnCall Line)> OnCall { get; } = [];
        public Dictionary<string, DateOnly> LastTested { get; } = new(StringComparer.Ordinal);
        public Dictionary<(string Site, string Modality), int?> Rules { get; } = new();
        public Dictionary<string, int?> Standard { get; } = new(StringComparer.Ordinal);   // by TestIntervals Uid

        /// <summary>The account's language (B3.10), null for English.</summary>
        public string? Language { get; set; }

        /// <summary>Archived sites (Q75): their units and tests can be read, but nothing is due.</summary>
        public HashSet<string> Archived { get; } = new(StringComparer.Ordinal);

        public int? IntervalFor(UnitRow unit)
        {
            if (Archived.Contains(unit.Site)) return null;
            var key = Modality(Text(unit.Row, "Modality"));
            return DueRules.IntervalFor(Number(unit.Row, "TestIntervalMonths"),
                key.Length > 0 && Rules.TryGetValue((unit.Site, key), out var own) ? own : null,
                Rules.TryGetValue((unit.Site, string.Empty), out var any) ? any : null,
                key.Length > 0 && Standard.TryGetValue(StandardUid(key), out var std) ? std : null);
        }

        public ClientUnitSummary Evaluate(UnitRow unit, DateOnly today)
        {
            var months = IntervalFor(unit);
            DateOnly? last = LastTested.TryGetValue(unit.Uid, out var t) ? t : null;
            var retired = string.Equals(Text(unit.Row, "ServiceStatus"), "Retired", StringComparison.OrdinalIgnoreCase);
            var outOfService = string.Equals(Text(unit.Row, "ServiceStatus"), "Out of service", StringComparison.OrdinalIgnoreCase);
            return new ClientUnitSummary(unit.Uid, unit.Site, Sites.GetValueOrDefault(unit.Site, "Unnamed site"), Label(unit.Row),
                Text(unit.Row, "Modality"), Text(unit.Row, "Room"), Text(unit.Row, "SerialNumber"),
                DueRules.StateOf(last, months, today, retired, outOfService), last, retired || outOfService ? null : DueRules.NextDue(last, months));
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

    internal static string? Text(JsonObject row, string column) =>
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
