using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Imaging;

/// <summary>One row of the measurements table (DCM.13): one measurement of one slice.</summary>
public sealed record MeasurementRow(string Name, int Slice, double? Mean, double? Sd, double? AreaMm2, string Value, string Units);

/// <summary>
/// The measurements of a series as a table (DCM.13): name, slice (1-based), mean, SD, area and the measurement's own value
/// (length, angle, FWHM, probe). Pure; written out as CSV or as tab-separated text that pastes into a spreadsheet.
/// </summary>
public static class MeasurementTable
{
    public static readonly IReadOnlyList<string> Headers = ["Name", "Slice", "Mean", "SD", "Area (mm²)", "Value", "Units"];

    /// <summary>Rows of every measured annotation, by slice then in drawing order; transient (analysis) ROIs and unmeasured shapes are left out.</summary>
    public static IReadOnlyList<MeasurementRow> Rows(IEnumerable<(int SliceIndex, Annotation Annotation)> annotations)
    {
        var rows = new List<MeasurementRow>();
        foreach (var (slice, a) in annotations.OrderBy(x => x.SliceIndex))
        {
            if (a.IsTransient) continue;
            var name = string.IsNullOrWhiteSpace(a.Label) ? a.Kind.ToString() : a.Label.Trim();
            if (a.Stats is { } s)
            {
                rows.Add(new MeasurementRow(name, slice + 1, s.Mean, s.StandardDeviation, s.AreaMm2, string.Empty,
                    a.Values.FirstOrDefault(v => v.Name == "Mean")?.Unit ?? string.Empty));
                continue;
            }
            if (a.Kind == AnnotationKind.Text)
            {
                if (a.Label.Trim().Length > 0) rows.Add(new MeasurementRow("Text", slice + 1, null, null, null, a.Label.Trim(), string.Empty));
                continue;
            }
            if (a.Values.Count == 0) continue;
            var main = a.Kind == AnnotationKind.Profile && a.Values.FirstOrDefault(v => v.Name == "FWHM") is { } fwhm ? fwhm : a.Values[0];
            rows.Add(new MeasurementRow(name, slice + 1, null, null, null, main.Value.ToString("0.##", CultureInfo.InvariantCulture), main.Unit));
        }
        return rows;
    }

    private static IEnumerable<string?> Cells(MeasurementRow r, CultureInfo culture) =>
    [
        r.Name, r.Slice.ToString(culture),
        r.Mean?.ToString("0.0#", culture), r.Sd?.ToString("0.0#", culture), r.AreaMm2?.ToString("0.0", culture),
        r.Value, r.Units,
    ];

    /// <summary>CSV with invariant numbers.</summary>
    public static string Csv(IReadOnlyList<MeasurementRow> rows) =>
        Services.CsvWriter.Build(Headers, rows.Select(r => Cells(r, CultureInfo.InvariantCulture)));

    /// <summary>Tab-separated text with a header line, numbers in <paramref name="culture"/>: pastes as a table into a spreadsheet or Word.</summary>
    public static string PasteText(IReadOnlyList<MeasurementRow> rows, CultureInfo culture)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join('\t', Headers)).Append('\n');
        foreach (var r in rows)
            sb.Append(string.Join('\t', Cells(r, culture).Select(c => (c ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ')))).Append('\n');
        return sb.ToString();
    }
}
