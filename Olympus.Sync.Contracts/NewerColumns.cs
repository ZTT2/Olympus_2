using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The catalogue version each column of an existing table came with, from version 66 on (a column that came with its table needs no entry).
/// An app updated a moment ago sends its changes before it pulls everything again, and has no value yet for a column its earlier version
/// passed by: such an empty value says nothing, so it is left out and the service keeps its own. Add a line here for every new column.
/// </summary>
public static class NewerColumns
{
    private static readonly FrozenDictionary<string, int> Since = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["TestSessions.DraftHolders"] = 66,
        ["Units.Features"] = 67, ["Units.DetectorSerial"] = 67, ["Units.TubeSerial"] = 67,
        ["TestIssues.UnitID"] = 67, ["TestIssues.FindingKey"] = 67,
        ["TestInstruments.CalibrationUncertainty"] = 67, ["TestInstruments.UncertaintyCoverage"] = 67,
        ["InstrumentCalibrations.CalibrationUncertainty"] = 67, ["InstrumentCalibrations.UncertaintyCoverage"] = 67,
        ["ImageSeries.SoftwareVersion"] = 67, ["ImageSeries.DetectorSerial"] = 67, ["ImageSeries.TubeSerial"] = 67, ["ImageSeries.PartsChecked"] = 67,
        ["TestSessions.ImportID"] = 68, ["TestSessions.ImportedDate"] = 68, ["TestSessions.ImportedByUserID"] = 68,
        ["TestSessions.ImportedBy"] = 68, ["TestSessions.OriginalDateText"] = 68, ["TestSessions.ComparedImports"] = 68,
        ["Users.ClientModalities"] = 71, ["Conversations.Modality"] = 71, ["ClientRequests.Modality"] = 71, ["ClientRequests.Make"] = 71, ["ClientRequests.Model"] = 71,
        ["ClientRequests.SerialNumber"] = 71, ["ClientRequests.Room"] = 71, ["ClientRequests.EventDate"] = 71,
        ["Units.MergedIntoID"] = 69, ["Units.MergedDate"] = 69, ["Units.MergedBy"] = 69, ["Units.MergedValues"] = 69,
        ["Sites.MergedIntoID"] = 69, ["Sites.MergedDate"] = 69, ["Sites.MergedBy"] = 69, ["Sites.MergedValues"] = 69,
        ["Sites.ArchivedDate"] = 69, ["Sites.ArchivedBy"] = 69, ["Sites.ArchivedReason"] = 69, ["Sites.HealthSystemID"] = 69,
        ["ImageSeries.RecycleNote"] = 79, ["ImageSeriesFiles.PixelSha256"] = 79, ["ImageSeriesFiles.SopUidHash"] = 79,
        ["HealthSystems.ParentID"] = 70, ["HealthSystems.Kind"] = 70,
        ["DoseMonitoringStudies.PatientSizeMm"] = 80, ["DoseMonitoringStudies.PatientSizeSource"] = 80
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> All => Since.Keys;

    /// <summary>Takes the empty values of the columns newer than <paramref name="pulledWith"/> out of a row to send.</summary>
    public static void LeaveOutUnknown(TableDef table, JsonObject row, int pulledWith)
    {
        foreach (var column in row.Where(p => p.Value is null && Since.GetValueOrDefault($"{table.Name}.{p.Key}") > pulledWith).Select(p => p.Key).ToList())
            row.Remove(column);
    }
}
