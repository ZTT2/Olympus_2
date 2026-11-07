using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Canonical quantities Olympus reads from DICOM headers, the tags they come from and their unit
/// conversions. Values are returned in Olympus units: kVp, mAs, ms, mGy, mGy·cm, Gy·cm², N, mm, MBq.
/// DLP and Ka,r exist only in dose structured reports (RDSR), so they read as null from image headers.
/// </summary>
public static class DicomTagMap
{
    public static IReadOnlyList<string> Quantities { get; } = new[]
    {
        "kVp", "mAs", "Exposure time", "CTDIvol", "DLP", "Ka,r", "KAP", "Organ dose", "Entrance dose", "Administered activity",
    };

    private static readonly Dictionary<(string From, string To), double> Factors = new()
    {
        [("dGy·cm²", "Gy·cm²")] = 0.1,
        [("µAs", "mAs")] = 0.001,
        [("dGy", "mGy")] = 100,
        [("Bq", "MBq")] = 1e-6,
    };

    /// <summary>Converts between the units DICOM uses and the ones Olympus shows.</summary>
    public static double Convert(double value, string fromUnit, string toUnit)
    {
        if (fromUnit == toUnit) return value;
        if (Factors.TryGetValue((fromUnit, toUnit), out var f)) return value * f;
        throw new ArgumentException($"No conversion from {fromUnit} to {toUnit}.");
    }

    /// <summary>The quantity's value in Olympus units, or null when the header doesn't hold it.</summary>
    public static double? Read(DicomDataset ds, string quantity) => quantity switch
    {
        "kVp" => Number(ds, DicomTag.KVP),
        "mAs" => Number(ds, DicomTag.Exposure) ?? Scaled(ds, DicomTag.ExposureInuAs, "µAs", "mAs"),
        "Exposure time" => Number(ds, DicomTag.ExposureTime),
        "CTDIvol" => Number(ds, DicomTag.CTDIvol),
        "DLP" => null,
        "Ka,r" => null,
        "KAP" => Scaled(ds, DicomTag.ImageAndFluoroscopyAreaDoseProduct, "dGy·cm²", "Gy·cm²"),
        "Organ dose" => Scaled(ds, DicomTag.OrganDose, "dGy", "mGy"),
        "Entrance dose" => Scaled(ds, DicomTag.EntranceDose, "dGy", "mGy"),
        "Administered activity" => Activity(ds),
        _ => throw new ArgumentException($"Unknown DICOM quantity '{quantity}'.", nameof(quantity)),
    };

    /// <summary>A numeric header value, whatever its value representation; null when absent or unreadable.</summary>
    public static double? Number(DicomDataset ds, DicomTag tag)
    {
        if (!ds.Contains(tag)) return null;
        try
        {
            var text = ds.GetString(tag);
            if (string.IsNullOrWhiteSpace(text)) return null;
            var first = text.Split('\\')[0].Trim();
            return double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        }
        catch (DicomDataException)
        {
            return ds.TryGetSingleValue<double>(tag, out var v) ? v : null;
        }
    }

    private static double? Scaled(DicomDataset ds, DicomTag tag, string from, string to) =>
        Number(ds, tag) is { } v ? Convert(v, from, to) : null;

    private static double? Activity(DicomDataset ds)
    {
        if (!ds.TryGetSequence(DicomTag.RadiopharmaceuticalInformationSequence, out var seq) || seq.Items.Count == 0) return null;
        return Scaled(seq.Items[0], DicomTag.RadionuclideTotalDose, "Bq", "MBq");
    }
}
