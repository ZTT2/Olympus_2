using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>The accreditation worksheet as CSV (DCM.20): one row per module, series and field, in the ACR's module order.</summary>
public static class AccreditationWorksheetCsv
{
    public static readonly IReadOnlyList<string> Headers =
        ["Module", "Series", "Field id", "Field", "Value", "Unit", "Value text", "Limit", "Result", "Note", "Field list"];

    /// <summary>e.g. "ACR CT accreditation worksheet_2026-12-11.csv".</summary>
    public static string FileName(WorksheetDefinition definition, DateTime made) =>
        $"{GlobalConfig.SafeFileName(definition.Name, "Accreditation worksheet")}_{made.ToIsoDay()}.csv";

    public static string Build(WorksheetDefinition definition, IReadOnlyList<AcceptedSeries> series)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var rows = AccreditationWorksheet.Build(definition, series);
        return CsvWriter.Build(Headers, rows.Select(r => new[]
        {
            r.Module, r.Series, r.FieldId, r.Field,
            r.Value is { } v ? v.ToString("0.####", CultureInfo.InvariantCulture) : string.Empty,
            r.Unit, r.ValueText, r.Limit, r.VerdictText, r.Note, definition.VersionText,
        }));
    }
}
