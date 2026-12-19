using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// A client account's area (Q77): the modalities it may see at its sites. Stored by an administrator in
/// <c>Users.ClientModalities</c> as a JSON list of modality names; null (never set) and <see cref="NoLimit"/> mean every modality.
/// </summary>
public sealed class ClientArea
{
    private readonly FrozenSet<string> _modalities;

    private ClientArea(IEnumerable<string> modalities) => _modalities = modalities.ToFrozenSet(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Modalities => _modalities;

    /// <summary>
    /// Stored when an administrator takes a limit away. A null does not do that: a whole row with nulls comes from any ordinary edit of an
    /// account, and the service then keeps the limit.
    /// </summary>
    public const string NoLimit = "All";

    /// <summary>The area of a stored value: null for no limit. A value that can't be read, or names nothing known, allows nothing.</summary>
    public static ClientArea? Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored) || stored == NoLimit) return null;
        try
        {
            var names = JsonSerializer.Deserialize<string[]>(stored) ?? [];
            return new ClientArea(names.Select(ModalityNames.Canonical).OfType<string>());
        }
        catch (JsonException)
        {
            return new ClientArea([]);
        }
    }

    /// <summary>The area of a <c>Users</c> row (synced columns), or null for no limit.</summary>
    public static ClientArea? Of(JsonObject? userRow) => userRow?[ClientAreas.Column] switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var text) => Parse(text),
        _ => new ClientArea([])
    };

    /// <summary>What to store for these modalities: <see cref="NoLimit"/> (every modality) for none, else the JSON list in the fixed order.</summary>
    public static string Store(IEnumerable<string> modalities)
    {
        var names = modalities.Select(ModalityNames.Canonical).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return names.Count == 0 ? NoLimit : JsonSerializer.Serialize(ModalityNames.All.Where(names.Contains).ToArray());
    }

    /// <summary>
    /// True when the modality (any spelling, or a group's name that covers one of the area) is in the area. An empty or unknown
    /// modality is not.
    /// </summary>
    public bool Includes(string? modality) => ModalityNames.Covered(modality).Any(_modalities.Contains);
}

/// <summary>
/// How a table's rows are tied to a unit or a modality (Q77), worked out from the catalogue: the required link to the unit when
/// there is one, else the units of its child rows, else every link to a record that is itself tied, and the modality column for a
/// row that names no unit.
/// </summary>
/// <param name="UnitLink">A required link to <c>Units</c>: it alone decides.</param>
/// <param name="ChildUnits">Child tables that name units, with the link column.</param>
/// <param name="Links">The links to other tied records (and an optional link to a unit); each must be in the area.</param>
/// <param name="ModalityColumn">The column naming a modality, which counts when the row names no unit itself.</param>
/// <param name="AnyUnit">A row of several units is in the area when one of them is (a visit); else all of them must be.</param>
/// <param name="ShowWhenNone">A row tied to nothing shows to every account of the site; else it is hidden from a limited one.</param>
/// <param name="OwnColumn">A row tied to nothing still shows to the account this link names (its own request or conversation).</param>
public sealed record AreaTie(
    string Table,
    string? UnitLink,
    IReadOnlyList<(string Child, string Column)> ChildUnits,
    IReadOnlyList<ColumnDef> Links,
    string? ModalityColumn,
    bool AnyUnit,
    bool ShowWhenNone,
    string? OwnColumn)
{
    /// <summary>True when the record's parent alone decides (a test's unit, a result's test), so the record's values need not be read.</summary>
    public bool ParentDecides { get; init; }
}

/// <summary>
/// The rules of a client account's area (Q77) over the sync catalogue. A client-visible table is either tied to a unit or a modality
/// (<see cref="TieOf"/>, derived), or listed in <see cref="Open"/> with the reason why a limited account still gets it. A table that is neither
/// gives a limited account nothing, and a test fails until it is decided.
/// </summary>
public static class ClientAreas
{
    /// <summary>The <c>Users</c> column (set by administrators only): a JSON list of modality names, null for every modality.</summary>
    public const string Column = "ClientModalities";

    /// <summary>Columns that name a modality of Olympus. <c>ImageSeries.Modality</c> is a DICOM code and is not one: its unit decides.</summary>
    private static readonly FrozenDictionary<string, string> ModalityColumns = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Units"] = "Modality", ["SiteTestRules"] = "Modality", ["ClientRequests"] = "Modality", ["Conversations"] = "Modality",
        ["ClinicalProtocols"] = "Kind", ["Resources"] = "Modality"
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Tables whose row covers several units, where one in the area is enough: a visit to a site's CT and MR units is a visit for both.</summary>
    private static readonly FrozenSet<string> AnyUnitTables = new[] { "CalendarTasks" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// A rule for every modality and a document about none are for the whole site: the practice wrote or shared them for all of it.
    /// </summary>
    private static readonly FrozenSet<string> ShownWhenNone = new[] { "SiteTestRules", "Resources" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The client-visible tables that a limit leaves alone, each with the reason.</summary>
    public static IReadOnlyDictionary<string, string> Open { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Sites"] = "the site's own name and address",
        ["SiteContacts"] = "the site's own people; no unit",
        ["SiteFloorMaps"] = "the drawing of the site's floor; the units on it are UnitMapMarkers, which are limited",
        ["PracticeBrand"] = "the practice's name and logo",
        ["OnCallRota"] = "the practice's own on-call physicist of the week, no site data",
        ["AppSettings"] = "practice rules, no site data",
        ["TestIntervals"] = "the practice's standard intervals, no site data",
        ["ReferenceUnitModels"] = "reference data, no site data",
        ["ReferenceComponents"] = "reference data, no site data",
        ["Releases"] = "the practice's releases, which link suites of every modality",
        ["TestSuites"] = "the practice's suites, no site data; a release links them all",
        ["TestSuiteVersions"] = "the practice's suites, no site data; a release links them all",
        ["ReportTemplates"] = "the practice's report layouts, no site data",
        ["ReportTemplateVersions"] = "the practice's report layouts, no site data",
        ["ReportSnippets"] = "the practice's shared report texts, no site data",
        ["SimMedScenarios"] = "training, no site data",
        ["SimMedDrugs"] = "training, no site data",
        ["SimMedComorbidities"] = "training, no site data",
        ["SimMedRuns"] = "the account's own training",
        ["WindowLevelPresets"] = "the account's own viewer presets",
        ["Users"] = "the account's own profile"
    };

    private static readonly FrozenDictionary<string, AreaTie> Ties = Build();

    /// <summary>The site's overall test status counts every unit of the site, so a limited account gets none.</summary>
    private const string SiteStatus = "CurrentTestStatus";

    private static readonly FrozenDictionary<string, IReadOnlyList<(string Name, bool IsLink)>> Trimmed = Ties.Values
        .Select(t => (t.Table, Columns: (IReadOnlyList<(string, bool)>)SyncSchema.Find(t.Table)!.Columns
            .Where(c => c is { Kind: ColumnKind.Link, ClientHidden: false, Optional: true, Target: not null } && c.Name != t.UnitLink && Ties.ContainsKey(c.Target)
                        && (c.Target == t.Table || t.AnyUnit || t.UnitLink is not null))
            .Select(c => (c.Name, true)).ToList()))
        .Where(t => t.Columns.Count > 0)
        .Append(("Sites", [(SiteStatus, false)]))
        .ToFrozenDictionary(t => t.Table, t => t.Columns, StringComparer.Ordinal);

    /// <summary>
    /// Columns that may name something outside the area of an account that gets the row (the unit that replaced this one, one unit of a visit to
    /// several): a limited account gets them empty then. A computer such an account shares with staff may lack them, so staff work there never
    /// sends the gap (<c>PassedRows</c>).
    /// </summary>
    public static IReadOnlyList<(string Name, bool IsLink)> TrimmedColumns(string table) => Trimmed.GetValueOrDefault(table) ?? [];

    /// <summary>How the table's rows are tied to a unit or a modality, or null when they are not.</summary>
    public static AreaTie? TieOf(string table) => Ties.GetValueOrDefault(table);

    /// <summary>The tied tables.</summary>
    public static IEnumerable<string> TiedTables => Ties.Keys;

    /// <summary>
    /// What ties a row to its area, as text: two versions of a record with the same text are in the same area. A change of it makes
    /// the limited accounts pull their scope again.
    /// </summary>
    public static string Signature(AreaTie tie, JsonObject payload)
    {
        var row = SyncPayload.Row(payload);
        var parts = new JsonArray();
        foreach (var column in tie.UnitLink is { } unit ? [unit] : tie.Links.Select(l => l.Name).Append(tie.ModalityColumn).OfType<string>())
            parts.Add(row[column]?.DeepClone());
        if (tie.Table == "Units") parts.Add(row["MergedIntoID"]?.DeepClone());   // a duplicate is in the area of the unit that stays (Q72)
        if (tie.UnitLink is null)
            foreach (var (child, column) in tie.ChildUnits)
                foreach (var uid in UnitsOfChild(payload, child, column).Order(StringComparer.Ordinal)) parts.Add((JsonNode)uid);
        return SyncPayload.Canonical(parts);
    }

    /// <summary>The units the child rows of a record name.</summary>
    public static IEnumerable<string> UnitsOfChild(JsonObject payload, string child, string column) =>
        SyncPayload.Children(payload)?[child] is JsonArray rows
            ? rows.OfType<JsonObject>().Select(r => SyncPayload.LinkUid(r, column)).OfType<string>().Distinct(StringComparer.Ordinal)
            : [];

    private static FrozenDictionary<string, AreaTie> Build()
    {
        // The records of a site (and the shared documents), in rounds until no more table links a tied one.
        var candidates = SyncSchema.Tables.Where(t => t.IsRecord && !Open.ContainsKey(t.Name) && (t.SitePath is not null || ModalityColumns.ContainsKey(t.Name))).ToList();
        var tied = new HashSet<string>(ModalityColumns.Keys, StringComparer.Ordinal);
        int before;
        do
        {
            before = tied.Count;
            foreach (var table in candidates.Where(t => TiedLinks(t, tied).Any() || ChildUnitsOf(t).Count > 0)) tied.Add(table.Name);
        } while (tied.Count > before);

        return candidates.Where(t => tied.Contains(t.Name)).ToFrozenDictionary(t => t.Name, t =>
        {
            var unit = t.Columns.FirstOrDefault(c => c is { Kind: ColumnKind.Link, Optional: false, Target: "Units" })?.Name;
            var tie = new AreaTie(t.Name, unit, unit is null ? ChildUnitsOf(t) : [], unit is null ? TiedLinks(t, tied).ToList() : [],
                unit is null ? ModalityColumns.GetValueOrDefault(t.Name) : null, AnyUnitTables.Contains(t.Name), ShownWhenNone.Contains(t.Name),
                ClientWrites.Find(t.Name, ClientWriteKind.Insert)?.OwnColumn);
            var only = unit ?? (tie is { ChildUnits.Count: 0, ModalityColumn: null, Links: [{ Optional: false } link] } ? link.Name : null);
            return tie with { ParentDecides = only is not null && t.ParentLink?.Name == only };
        }, StringComparer.Ordinal);
    }

    /// <summary>
    /// The links that tie a row: to a tied record of another table. A link hidden from clients does not count (they can't see what it
    /// names), nor a link to the same table (the test a retest is for, the unit that replaced one).
    /// </summary>
    private static IEnumerable<ColumnDef> TiedLinks(TableDef table, HashSet<string> tied) =>
        table.Columns.Where(c => c is { Kind: ColumnKind.Link, ClientHidden: false, Target: not null } && c.Target != table.Name && tied.Contains(c.Target));

    private static List<(string Child, string Column)> ChildUnitsOf(TableDef table) =>
        SyncSchema.ChildrenOf(table.Name)
            .SelectMany(c => c.Columns.Where(l => l is { Kind: ColumnKind.Link, Target: "Units" }).Select(l => (c.Name, l.Name))).ToList();
}
