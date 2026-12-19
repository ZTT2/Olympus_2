using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// What an app from before reported unit changes (catalogue 69 or older, or a pull that names no version) gets of them: nothing (Q29); the same for
/// fetal dose requests and an app before catalogue 81 (B3.08). It would list
/// the report as a visit request and offer to schedule it. After its update the app pulls everything again from the start, so it then gets them.
/// </summary>
public static class UnitChangeReadCheck
{
    /// <summary>The first catalogue version whose app knows the reports.</summary>
    public const int FirstCatalogue = 71;

    /// <summary>The first catalogue version whose app knows fetal dose requests (B3.08): an older one would list one as a visit request.</summary>
    public const int FirstFetalCatalogue = 81;

    /// <param name="catalogueVersion">The version the app names; null for an app that names none.</param>
    public static bool IsHidden(StoredRow row, int? catalogueVersion) =>
        !(catalogueVersion >= FirstFetalCatalogue) && string.Equals(row.Table, "ClientRequests", StringComparison.OrdinalIgnoreCase)
        && SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject())["Kind"] is JsonValue v && v.TryGetValue<string>(out var kind)
        && (FetalDoseWrites.IsFetalDose(kind) || (!(catalogueVersion >= FirstCatalogue) && SiteReportWrites.IsUnitChange(kind)));
}
