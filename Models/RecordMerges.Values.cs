using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Sync;

namespace Olympus_2.Models;

/// <summary>The values a merge can take from the duplicate, how they read, and how the merge remembers them for Undo.</summary>
public static partial class RecordMerges
{
    private sealed record Field(string Column, string Label, string? AuditName = null, bool Both = false);

    private sealed record FieldChange(Field Field, object? Before, object? After);

    private static readonly Field[] SiteFields =
    [
        new("SiteName", "Site name"), new("FacilityName", "Facility"), new("Shortcode", "Short code"), new("AddressLine1", "Address"), new("AddressLine2", "Address line 2"),
        new("City", "City"), new("State", "State"), new("ZIP", "ZIP"), new("Owner", "Primary physicist"), new("Latitude", "Latitude"), new("Longitude", "Longitude"),
        new("HealthSystemID", "Site group", HealthSystems.SiteField), new("Photopath", "Photo")
    ];

    private static readonly Field[] UnitFields =
    [
        new("SiteID", "Site", "Site"), new("Room", "Room"), new("Make", "Make"), new("Model", "Model"), new("SerialNumber", "Serial number"), new("ModelNumber", "Model number"),
        new("LocalID", "Local ID"), new("Department", "Department"), new("Location", "Location"), new("Owner", "Primary physicist"),
        new("ReferenceModelID", "Reference model", "ReferenceModel"), new("TestIntervalMonths", "Test interval (months)"), new("ServiceStatus", "Service status"),
        new("ManufactureDate", "Manufacture date"), new("InstallDate", "Install date"), new("AcceptanceTestDate", "Acceptance test date"),
        new("SoftwareVersion", "Software version"), new("ServiceContact", "Service contact"), new("ServiceContract", "Service contract"),
        new("WarrantyEndDate", "Warranty ends"), new("ServiceContractEndDate", "Service contract ends"), new("Notes", "Notes", null, Both: true), new("Photopath", "Photo")
    ];

    /// <summary>Records a site has one of (per <paramref name="Key"/>): when both sites have one, the person chooses whose counts.</summary>
    private sealed record Card(string Table, string Label, string[] Key, string[] Values);

    private static readonly Card[] SiteCards =
    [
        new("SiteAccess", "Access and rules card", [], ["Parking", "Entry", "Ppe", "MriRules", "ContactHours", "DoorCodes", "RoomHours"]),
        new("SiteTestRules", "Site test rules", ["Modality"], ["IntervalMonths", "RequiredTests", "Reason"]),
        new("DoseSiteNotificationLevels", "Dose notification levels", ["ExamType"], ["Levels"]),
        new("VisitReminders", "Visit prep list", ["Scope"], ["Enabled", "PrepList"])
    ];

    private static Field[] Fields(MergeKind kind) => kind == MergeKind.Site ? SiteFields : UnitFields;

    internal static string? NameOf(SqliteTransaction transaction, MergeKind kind, int id) =>
        kind == MergeKind.Site
            ? Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault()
            : AuditTrail.UnitLabel(transaction, id);

    private static Dictionary<string, object?>? Row(SqliteTransaction transaction, string table, string key, object? value) =>
        Db.Query(transaction, $"SELECT * FROM {table} WHERE {key} = $k", ReadRow, ("$k", value)).FirstOrDefault();

    private static Dictionary<string, object?> ReadRow(SqliteDataReader r)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) values[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return values;
    }

    private static string Plain(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;

    private static bool IsBlank(object? value) => Plain(value).Length == 0;

    private static bool Same(object? a, object? b) => string.Equals(Plain(a), Plain(b), StringComparison.Ordinal);

    /// <summary>A value as a person reads it: a site, reference model or health system by name, a date as a day, a photo by its file name.</summary>
    private static string? Shown(SqliteTransaction transaction, string column, object? value)
    {
        if (IsBlank(value)) return null;
        var text = Plain(value);
        if (LinkedTable(column) is var (table, name))
            return Db.Query(transaction, $"SELECT {name} FROM {table} WHERE ID = $id", r => r.Str(0), ("$id", text)).FirstOrDefault();
        if (column == "Photopath") return System.IO.Path.GetFileName(text);
        return column.EndsWith("Date", StringComparison.Ordinal) && text.Length >= 10 ? text[..10] : text;
    }

    /// <summary>The table a value is a row ID of, with the SQL of its name. Such a value is remembered as a Uid: row IDs differ between computers.</summary>
    private static (string Table, string Name)? LinkedTable(string column) => column switch
    {
        "SiteID" => ("Sites", "SiteName"),
        "ReferenceModelID" => ("ReferenceUnitModels", "Make || ' ' || Model"),
        "HealthSystemID" => ("HealthSystems", "Name"),
        _ => null
    };

    private static JsonNode? Stored(SqliteTransaction transaction, string column, object? value) =>
        LinkedTable(column) is var (table, _) && !IsBlank(value)
            ? Db.Query(transaction, $"SELECT Uid FROM {table} WHERE ID = $id", r => r.Str(0), ("$id", value)).FirstOrDefault()
            : SyncTranslator.ToJson(value);

    private static object? Restored(SqliteTransaction transaction, string column, JsonNode? value)
    {
        var plain = Value(value);
        return LinkedTable(column) is var (table, _) && plain is string uid
            ? Db.Query(transaction, $"SELECT ID FROM {table} WHERE Uid = $u", r => (object?)r.GetInt64(0), ("$u", uid)).FirstOrDefault()
            : plain;
    }

    private static object? Value(JsonNode? node) => SyncTranslator.FromJson(node);

    /// <summary>What <c>MergedValues</c> keeps for Undo: each changed value before and after the merge.</summary>
    private static JsonObject Remembered(SqliteTransaction transaction, IEnumerable<FieldChange> changes,
        IEnumerable<(Card Card, Dictionary<string, object?> Mine, Dictionary<string, object?> Theirs)> cards)
    {
        var fields = new JsonObject();
        foreach (var change in changes)
            fields[change.Field.Column] = new JsonArray(Stored(transaction, change.Field.Column, change.Before), Stored(transaction, change.Field.Column, change.After));
        var list = new JsonArray();
        foreach (var (card, mine, theirs) in cards)
            list.Add((JsonNode)new JsonObject { ["table"] = card.Table, ["uid"] = Plain(mine["Uid"]), ["before"] = Json(card.Values, mine), ["after"] = Json(card.Values, theirs) });
        return new JsonObject { ["fields"] = fields, ["cards"] = list };
    }

    private static JsonObject Json(string[] columns, Dictionary<string, object?> row)
    {
        var result = new JsonObject();
        foreach (var column in columns) result[column] = SyncTranslator.ToJson(row.GetValueOrDefault(column));
        return result;
    }

    private static JsonObject? Parse(string? json)
    {
        try
        {
            return json is null ? null : JsonNode.Parse(json) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;   // the values stay as they are; the records still go back
        }
    }

    // ------------------------------------------------------------------ cards both sites have

    private static List<(Card Card, Dictionary<string, object?> Mine, Dictionary<string, object?> Theirs)> SharedCards(SqliteTransaction transaction, int keptId, int otherId)
    {
        var result = new List<(Card Card, Dictionary<string, object?> Mine, Dictionary<string, object?> Theirs)>();
        foreach (var card in SiteCards)
        {
            List<Dictionary<string, object?>> Of(int site) => Db.Query(transaction, $"SELECT * FROM {card.Table} WHERE SiteID = $s ORDER BY ID DESC", ReadRow, ("$s", site));
            var mine = Of(keptId);
            foreach (var theirs in Of(otherId))
                if (mine.FirstOrDefault(m => card.Key.All(k => string.Equals(Plain(m.GetValueOrDefault(k)), Plain(theirs.GetValueOrDefault(k)), StringComparison.OrdinalIgnoreCase))) is { } match
                    && !card.Values.All(v => Same(match.GetValueOrDefault(v), theirs.GetValueOrDefault(v)))
                    && !result.Any(r => r.Card == card && r.Mine == match))
                    result.Add((card, match, theirs));
        }

        return result;
    }

    private static string CardKey(Card card, Dictionary<string, object?> row) => card.Table + ":" + string.Join("|", card.Key.Select(k => Plain(row.GetValueOrDefault(k))));

    private static string CardLabel(Card card, Dictionary<string, object?> row) =>
        card.Key.Where(k => k != "Scope").Select(k => Plain(row.GetValueOrDefault(k))).Where(t => t.Length > 0).ToList() is { Count: > 0 } key
            ? $"{card.Label} ({string.Join(", ", key)})"
            : card.Label;

    private static string Summary(Card card, IReadOnlyDictionary<string, object?> row) =>
        string.Join("; ", card.Values.Where(v => !IsBlank(row.GetValueOrDefault(v))).Select(v => $"{MergeLabels.Words(v)}: {Plain(row.GetValueOrDefault(v)).Replace("\n", ", ", StringComparison.Ordinal)}"));
}

/// <summary>The words of the merge dialog for the tables that name a site or unit; a table without words of its own reads as its name.</summary>
public static partial class MergeLabels
{
    private static readonly (string Table, string Label)[] Known =
    [
        ("Units", "Units"), ("TestSessions", "Tests"), ("ShieldingDesigns", "Shielding designs"), ("ShieldingVerifications", "Shielding verifications"), ("QcChecks", "QC checks"),
        ("QcRecords", "QC records"), ("DoseReports", "Dose reports"), ("DoseReportUnits", "Dose reports"), ("DoseMonitoringStudies", "Dose monitoring studies"), ("MammoExams", "Mammography exposures"), ("MrSeriesRecords", "MR series records"), ("ContractSpecs", "Contract specifications"), ("CtCenteringSeries", "CT centering series"), ("CtCenteringUnits", "CT centering settings"),
        ("ImageSeries", "Image series"), ("UnitReports", "Unit reports"), ("SiteDocuments", "Site documents"), ("SiteContacts", "Contacts"), ("ServiceCalls", "Service calls"),
        ("ClinicalProtocols", "Clinical protocols"), ("ProtocolReviews", "Protocol reviews"), ("CalendarTasks", "Tasks and visits"), ("CalendarTaskUnits", "Tasks and visits"),
        ("VisitTravel", "Travel entries"), ("Conversations", "Conversations"), ("Messages", "Messages"), ("ClientRequests", "Client requests"), ("ClientSites", "Client accounts"),
        ("SiteFloorMaps", "Floor maps"), ("UnitMapMarkers", "Floor map markers"), ("FloorMapNotes", "Floor map notes"), ("UnitComponents", "Components"), ("QcHolds", "QC holds"),
        ("QcClosedDays", "QC closed days"), ("SiteAccess", "Access and rules"), ("SiteTestRules", "Site test rules"), ("DoseSiteNotificationLevels", "Dose notification levels"),
        ("ResourceShares", "Shared documents"), ("TeamChannels", "Team channels"), ("LeadApronItems", "Lead aprons"), ("SafetyNoticeUnits", "Safety notice units"), ("BadgeResults", "Badge results"), ("TrainingRecords", "Training records"), ("RegulatorInspections", "Regulator inspections"), ("VisitReminders", "Visit prep lists"), ("Watches", "Watches"), ("SimulatedUnits", "Simulated units"),
        ("TestIssues", "Follow-ups"), ("UnitDownMarks", "Marks of a unit down or back"), ("VisitRatings", "Visit ratings"),
        ("ServiceAgreements", "Service agreements"), ("ServiceAgreementLines", "Service agreements"), ("Quotes", "Quotes"), ("QuoteLines", "Quotes"),
        ("Invoices", "Invoices"), ("InvoiceLines", "Invoices"), ("OutsideWork", "Work outside an agreement"), ("VisitExpenses", "Visit expenses"), ("UnitReplacementPlans", "Replacement plans"),
        ("SiteKeys", "Keys and badges"), ("LoneWorkerCheckIns", "Lone-worker check-ins"), ("UnitDowntime", "Unit downtime"), ("UnitDisplayFactors", "Display factors"), ("DoseExplainers", "Patient dose pages"), ("RadiationIncidents", "Radiation incidents"), ("NmSurveys", "NM surveys"), ("DecayStorageItems", "Decay-in-storage waste"), ("MrImplantChecks", "MR implant checks"),
        ("TechniqueCharts", "Technique charts"), ("ScatterMaps", "Scatter maps")
    ];

    public static string Of(string table) => Known.FirstOrDefault(k => k.Table == table).Label ?? Words(table);

    public static int Order(string label) => Array.FindIndex(Known, k => k.Label == label) is var i and >= 0 ? i : int.MaxValue;

    /// <summary>"RequiredTests" as "Required tests".</summary>
    public static string Words(string name)
    {
        var text = CapitalBreak().Replace(name, " ");
        return text.Length == 0 ? text : text[0] + text[1..].ToLowerInvariant();
    }

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex CapitalBreak();
}
