using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// <c>GET /client/units/{uid}/room</c> (B3.35, the browser client's experimental Room View): the walls of the unit's newest approved shielding
/// design with the lead each requires and the result of the latest signed verification, and an MR unit's 5 G line from its reference model.
/// It reads only what the account's pull gives it (<see cref="PullService.ReadAll"/>: the same scope and row filters), so it reveals nothing new.
/// </summary>
public sealed class ClientRoomService(PullService pull)
{
    private static readonly IReadOnlySet<string> Tables =
        new HashSet<string>(StringComparer.Ordinal) { "Units", "ShieldingDesigns", "ShieldingVerifications", "ReferenceUnitModels" };

    /// <summary>The unit's room, or null when the account cannot pull the unit.</summary>
    public ClientRoomResponse? Room(Account account, string unitUid)
    {
        JsonObject? unit = null;
        var designs = new List<(string Uid, JsonObject Row, JsonObject? Children)>();
        var verifications = new List<(JsonObject Row, JsonObject? Children)>();
        var models = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var change in pull.ReadAll(account, Tables))
        {
            var row = change.Row!;
            switch (change.Table)
            {
                case "Units" when change.Uid == unitUid:
                    unit = row;
                    break;
                case "ShieldingDesigns" when SyncPayload.LinkUid(row, "UnitID") == unitUid && Text(row, "Status") == "Approved":
                    designs.Add((change.Uid, row, change.Children));
                    break;
                case "ShieldingVerifications" when SyncPayload.LinkUid(row, "UnitID") == unitUid && Text(row, "Status") == "Signed":
                    verifications.Add((row, change.Children));
                    break;
                case "ReferenceUnitModels":
                    models[change.Uid] = row;
                    break;
            }
        }

        if (unit is null) return null;
        var label = new[] { Text(unit, "Make"), Text(unit, "Model"), Text(unit, "Room") }.Where(t => t is not null).ToList() is { Count: > 0 } parts
            ? string.Join(" · ", parts)
            : "Unit";
        var design = designs.OrderByDescending(d => Text(d.Row, "CreatedDate"), StringComparer.Ordinal).FirstOrDefault();
        var walls = new List<ClientRoomWall>();
        if (design.Row is not null)
        {
            var verification = verifications.Where(v => SyncPayload.LinkUid(v.Row, "DesignID") == design.Uid)
                .OrderByDescending(v => Text(v.Row, "Date"), StringComparer.Ordinal).FirstOrDefault();
            var results = (verification.Children?["ShieldingVerificationBarriers"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Where(b => Text(b, "BarrierKey") is not null)
                .GroupBy(b => Text(b, "BarrierKey")!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Text(g.First(), "Result"), StringComparer.OrdinalIgnoreCase);
            var barriers = (design.Children?["ShieldingBarriers"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            var letters = ClientRoom.UsesLetterScheme(barriers.Select(b => Text(b, "Name")));
            foreach (var barrier in barriers)
            {
                var name = Text(barrier, "Name") ?? "Barrier";
                // As ShieldingVerificationBarrier.From: the key is the wall id, else the name; the specified thickness as written, else the
                // design thickness; the required lead equivalent, else a lead barrier's required thickness.
                var key = Text(barrier, "WallId") ?? Text(barrier, "Name") ?? string.Empty;
                var material = Text(barrier, "Material");
                var thickness = Text(barrier, "SpecifiedThickness") ?? Text(barrier, "Thickness");
                var specified = thickness is null ? null : material is null ? thickness : $"{thickness} {material}";
                var required = Real(barrier, "RequiredLeadEquivalent")
                               ?? (material?.Contains("lead", StringComparison.OrdinalIgnoreCase) == true ? Real(barrier, "RequiredThickness") : null);
                walls.Add(new ClientRoomWall(name, Text(barrier, "AdjacentArea"), ClientRoom.BearingOf(name, letters), required, specified,
                    results.GetValueOrDefault(key)));
            }
        }

        ClientFringeLine? fringe = null;
        if (SyncPayload.LinkUid(unit, "ReferenceModelID") is { } modelUid && models.TryGetValue(modelUid, out var model))
            fringe = Fringe(Text(model, "Data"));
        return new ClientRoomResponse(label, design.Row is null ? null : Text(design.Row, "Name"), walls, fringe);
    }

    /// <summary>The main fringe line from a reference model's values (keys as the desktop app's MR safety layer reads them).</summary>
    public static ClientFringeLine? Fringe(string? data)
    {
        if (string.IsNullOrWhiteSpace(data)) return null;
        Dictionary<string, string?>? values;
        try
        {
            values = JsonSerializer.Deserialize<Dictionary<string, string?>>(data);
        }
        catch (JsonException)
        {
            return null;
        }

        if (values is null) return null;
        var byKey = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
        double? Number(string key) => byKey.TryGetValue(key, out var v) && double.TryParse(v?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                                                                         && double.IsFinite(d) && d > 0 ? d : null;
        if (Number("fringeField") is not { } radial || Number("fringeAxial") is not { } axial) return null;
        var label = byKey.TryGetValue("fringeContour", out var contour) && contour?.Contains("0.9", StringComparison.Ordinal) == true
            ? "9 G line (0.9 mT)" : "5 G line (0.5 mT)";
        return new ClientFringeLine(label, radial, axial);
    }

    private static string? Text(JsonObject row, string column) => row[column] switch
    {
        JsonValue v when v.TryGetValue<string>(out var s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim(),
        JsonValue v when v.TryGetValue<double>(out var d) && double.IsFinite(d) => d.ToString(CultureInfo.InvariantCulture),
        _ => null
    };

    private static double? Real(JsonObject row, string column) => row[column] switch
    {
        JsonValue v when v.TryGetValue<double>(out var d) && double.IsFinite(d) => d,
        JsonValue v when v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null
    };
}
