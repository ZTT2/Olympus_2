using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Models;

namespace Olympus_2.Services.Dicom;

/// <summary>One labelled value in the header summary.</summary>
/// <param name="Label">The row label shown on the left.</param>
/// <param name="Value">The formatted value, with its unit where it has one.</param>
/// <param name="IsWarning">True when the value needs attention, for example a lossy transfer syntax.</param>
public sealed record HeaderSummaryRow(string Label, string Value, bool IsWarning = false);

/// <summary>A titled group of header summary rows.</summary>
public sealed record HeaderSummarySection(string Title, IReadOnlyList<HeaderSummaryRow> Rows);

/// <summary>
/// Builds the header summary the DICOM Viewer's Header tab opens on: the few values of the shown slice that a
/// medical physicist usually needs, in sections. Pure: it reads only the header already in memory, never the
/// file, and never the patient name or patient ID.
/// </summary>
public static class DicomHeaderSummary
{
    /// <summary>The summary sections for one slice. Rows without a value and sections without rows are left out.</summary>
    /// <param name="header">The header of the slice shown.</param>
    /// <param name="sliceNumber">The 1-based position of the slice in the series.</param>
    /// <param name="sliceCount">The number of slices in the series.</param>
    /// <param name="positionText">The slice position as shown in the viewer; empty when unknown.</param>
    public static IReadOnlyList<HeaderSummarySection> Build(DicomHeader header, int sliceNumber, int sliceCount, string positionText)
    {
        var sections = new List<HeaderSummarySection>();
        AddSection(sections, "Series", SeriesRows(header, sliceNumber, sliceCount));
        AddSection(sections, "Device", DeviceRows(header));
        AddSection(sections, "Technique", TechniqueRows(header));
        AddSection(sections, "Exposure index", ExposureIndexRows(header));
        AddSection(sections, "Dose", DoseRows(header));
        if (header.Image is { } image)
        {
            AddSection(sections, "Image", ImageRows(header, image, positionText));
        }

        return sections;
    }

    /// <summary>Plain text of the sections: each title on its own line, then one "Label\tValue" line per row.</summary>
    /// <param name="sections">The sections built by <see cref="Build"/>.</param>
    public static string ToText(IReadOnlyList<HeaderSummarySection> sections)
    {
        var text = new StringBuilder();
        foreach (var section in sections)
        {
            if (text.Length > 0) text.Append('\n');
            text.Append(section.Title).Append('\n');
            foreach (var row in section.Rows)
            {
                text.Append(row.Label).Append('\t').Append(row.Value).Append('\n');
            }
        }

        return text.ToString();
    }

    private static List<HeaderSummaryRow> SeriesRows(DicomHeader header, int sliceNumber, int sliceCount)
    {
        var rows = new List<HeaderSummaryRow>();
        Add(rows, "Description", header.SeriesDescription);
        Add(rows, "Modality", header.Modality);
        Add(rows, "Study date", header.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(rows, "Study", header.StudyDescription);
        Add(rows, "Series number", header.SeriesNumber?.ToString(CultureInfo.InvariantCulture));
        Add(rows, "Image", $"{sliceNumber} of {sliceCount}");
        return rows;
    }

    private static List<HeaderSummaryRow> DeviceRows(DicomHeader header)
    {
        var rows = new List<HeaderSummaryRow>();
        var model = string.Join(" ", new[] { header.Manufacturer.NullIfBlank(), header.Model.NullIfBlank() }.Where(v => v is not null));
        Add(rows, "Model", model);
        Add(rows, "Station", header.StationName);
        Add(rows, "Serial number", header.DeviceSerial);
        return rows;
    }

    private static List<HeaderSummaryRow> TechniqueRows(DicomHeader header)
    {
        var rows = new List<HeaderSummaryRow>();
        if (header.Image is null) return rows;

        var order = TechniqueFormat.CornerOrder.ToList();
        var entries = header.Image.Technique
            .Where(p => p.Key != "CTDIvol" && !ExposureNames.Contains(p.Key))
            .OrderBy(p => order.Contains(p.Key) ? order.IndexOf(p.Key) : order.Count);
        foreach (var entry in entries)
        {
            if (entry.Value.NullIfBlank() is { } raw)
            {
                rows.Add(new HeaderSummaryRow(entry.Key, TechniqueFormat.Value(entry.Key, raw)));
            }
        }

        return rows;
    }

    private static readonly HashSet<string> ExposureNames =
        [Models.Imaging.ExposureIndexReading.EiName, Models.Imaging.ExposureIndexReading.TargetName, Models.Imaging.ExposureIndexReading.DiName];

    /// <summary>EI, target EI and DI of a DX, CR or mammography image (DCM.14); the DI is flagged outside ±1.</summary>
    private static List<HeaderSummaryRow> ExposureIndexRows(DicomHeader header)
    {
        var rows = new List<HeaderSummaryRow>();
        if (Models.Imaging.ExposureIndexReading.From(header.Image?.Technique) is not { } ei) return rows;
        var c = CultureInfo.CurrentCulture;
        if (ei.Ei is { } value) rows.Add(new HeaderSummaryRow("EI", value.ToString("0", c)));
        if (ei.TargetEi is { } target) rows.Add(new HeaderSummaryRow("Target EI", target.ToString("0", c)));
        if (ei.Di is { } di)
            rows.Add(new HeaderSummaryRow("DI", di.ToString("+0.0;-0.0;0.0", c) + (ei.IsOutside ? " · outside ±1" : string.Empty), ei.IsOutside));
        return rows;
    }

    /// <summary>
    /// CTDIvol and DLP, each flagged when above the diagnostic reference level of the exam the series names (DCM.15:
    /// <see cref="Models.Dosimetry.DoseReferenceLevels.For"/> from the series and study descriptions), with the DRL as a row.
    /// </summary>
    private static void AddCtDoseRows(List<HeaderSummaryRow> rows, DicomHeader header)
    {
        var drl = header.Ctdivol is null && header.Dlp is null ? null
            : Models.Dosimetry.DoseReferenceLevels.For(header.SeriesDescription, header.StudyDescription);
        var c = CultureInfo.CurrentCulture;
        if (header.Ctdivol is { } ctdivol)
        {
            var above = drl is { } d && ctdivol > d.CtdivolMgy;
            rows.Add(new HeaderSummaryRow("CTDIvol", TechniqueFormat.CtdivolText(ctdivol) + (above ? " · above DRL" : string.Empty), above));
        }
        if (header.Dlp is { } dlp)
        {
            var above = drl is { } d && dlp > d.DlpMgyCm;
            rows.Add(new HeaderSummaryRow("DLP", dlp.ToString("0.#", c) + " mGy·cm" + (above ? " · above DRL" : string.Empty), above));
        }
        if (drl is not null)
            rows.Add(new HeaderSummaryRow($"DRL ({drl.Exam})", $"{drl.CtdivolMgy.ToString("0.#", c)} mGy · {drl.DlpMgyCm.ToString("0", c)} mGy·cm ({drl.PhantomCm} cm phantom)"));
    }

    private static List<HeaderSummaryRow> DoseRows(DicomHeader header)
    {
        var rows = new List<HeaderSummaryRow>();
        AddCtDoseRows(rows, header);
        AddNumber(rows, "KAP", header.Kap, "Gy·cm²");
        AddNumber(rows, "Organ dose", header.OrganDose, "mGy");
        AddNumber(rows, "Entrance dose", header.EntranceDose, "mGy");
        AddNumber(rows, "Exposure time", header.ExposureTimeMs, "ms");
        AddNumber(rows, "Compression force", header.CompressionForce, "N");
        AddNumber(rows, "Body part thickness", header.BodyPartThickness, "mm");
        Add(rows, "Radionuclide", header.Radionuclide);
        AddNumber(rows, "Administered activity", header.AdministeredActivity, "MBq");
        return rows;
    }

    private static List<HeaderSummaryRow> ImageRows(DicomHeader header, DicomImageInfo image, string positionText)
    {
        var rows = new List<HeaderSummaryRow>();
        rows.Add(new HeaderSummaryRow("Matrix", $"{image.Columns} × {image.Rows}"));
        if (image.RowSpacingMm is { } rowSpacing && image.ColumnSpacingMm is { } columnSpacing)
        {
            rows.Add(new HeaderSummaryRow("Pixel spacing", $"{Number(rowSpacing)} × {Number(columnSpacing)} mm"));
        }

        Add(rows, "Slice position", positionText);
        rows.Add(new HeaderSummaryRow("Bits stored", image.BitsStored.ToString(CultureInfo.InvariantCulture)));

        var rescale = $"slope {Number(image.RescaleSlope)}, intercept {Number(image.RescaleIntercept)}";
        if (image.RescaleType.NullIfBlank() is { } type)
        {
            rescale += $" ({type})";
        }

        rows.Add(new HeaderSummaryRow("Rescale", rescale));
        Add(rows, "Photometric", image.Photometric);
        Add(rows, "Transfer syntax", header.TransferSyntaxName, header.IsLossy);
        Add(rows, "Burned-in annotation", header.BurnedInAnnotation,
            string.Equals(header.BurnedInAnnotation.NullIfBlank(), "YES", StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    private static void AddSection(List<HeaderSummarySection> sections, string title, List<HeaderSummaryRow> rows)
    {
        if (rows.Count > 0)
        {
            sections.Add(new HeaderSummarySection(title, rows));
        }
    }

    private static void AddNumber(List<HeaderSummaryRow> rows, string label, double? value, string unit)
    {
        if (value is { } v)
        {
            rows.Add(new HeaderSummaryRow(label, Number(v) + " " + unit));
        }
    }

    private static void Add(List<HeaderSummaryRow> rows, string label, string? value, bool warning = false)
    {
        if (value.NullIfBlank() is { } v)
        {
            rows.Add(new HeaderSummaryRow(label, v, warning));
        }
    }

    private static string Number(double value) => value.ToString("0.######", CultureInfo.CurrentCulture);
}
