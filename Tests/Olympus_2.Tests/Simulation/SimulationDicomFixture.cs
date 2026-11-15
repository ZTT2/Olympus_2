using System.Text.Json;
using System.Text.RegularExpressions;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Tests.Simulation;

/// <summary>A tiny simulated volume, its writer request and the tag normalisation used by the golden test.</summary>
internal static class SimulationDicomFixture
{
    public const int Size = 16;
    public const string FingerprintJson = "{\"phantom\":\"golden\",\"seed\":7}";

    /// <summary>3 slices of 16 x 16: background 40 + 10 x slice HU, and a 4 x 4 block (rows 10..13, columns 6..9) of 200 + slice HU.</summary>
    public static CtImageVolume Volume()
    {
        var hu = new float[3 * Size * Size];
        for (var s = 0; s < 3; s++)
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
            hu[(s * Size + y) * Size + x] = y is >= 10 and <= 13 && x is >= 6 and <= 9 ? 200 + s : 40 + 10 * s;
        return new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = 0.75, SliceThicknessMm = 2.5, FirstPixelCentreMm = (-5.625, -5.625),
            SliceCentresZMm = new[] { 10.0, 12.5, 15.0 }, Hu = hu, Method = "FBP", Kernel = "Standard",
        };
    }

    public static SimulationDicomRequest Request(string folder, CtImageVolume? volume = null, string patientPosition = "HFS") =>
        new(volume ?? Volume(), "Test Scanner 64", 120, 250, "Standard", patientPosition, "Simulated study", "Simulated CT", FingerprintJson, folder)
        {
            StudyDateTimeUtc = new DateTime(2026, 11, 15, 8, 30, 0, DateTimeKind.Utc),
            Dose = DoseInfo,
        };

    /// <summary>Axial 64 × 0.625 mm, 250 mA for 1 s (the request's 250 mAs), CTDIvol,32 12.5 mGy; no Spiral Pitch Factor (axial).</summary>
    public static SimulationDoseInfo DoseInfo { get; } = new()
    {
        CtdiVol = new CtdiVolume(12.5, CtdiPhantomSize.Body32), TubeCurrentMa = 250, ExposureTimeMs = 1000,
        SingleCollimationWidthMm = 0.625, TotalCollimationWidthMm = 40,
    };

    /// <summary>Every tag of the file as "(gggg,eeee)|name|VR|depth|value", with what changes from run to run replaced by a placeholder.</summary>
    public static List<string> Normalised(string file)
    {
        var rows = new List<string>();
        foreach (var r in DicomFileReader.ReadTags(file))
        {
            var value = r.Value;
            if (r.Tag == "(0002,0000)") value = "<length>";   // depends on the length of the generated UIDs
            else if (r.Vr is "DA" or "TM" or "DT" && value.Length > 0) value = "<date-time>";
            else if (r.Vr == "UI" && !value.StartsWith("1.2.840.10008.", StringComparison.Ordinal)) value = "<uid>";
            else if (r.Tag is "(0018,1020)" or "(0002,0013)") value = "<version>";
            else if (r.Tag == "(0010,0020)") value = Regex.Replace(value, "[0-9A-F]{8}$", "<id>");
            else if (r.Tag == "(0018,1000)") value = Regex.Replace(value, "[0-9A-F]{8}$", "<id>");
            rows.Add($"{r.Tag}|{r.Name}|{r.Vr}|{r.Depth}|{value}");
        }
        return rows;
    }

    /// <summary>
    /// Every SIMULATED marker the writer puts in a file (plan 2.7): Synthetic Data, Image Type, patient name and ID, manufacturer
    /// and model, SIM- serial, burned-in annotation and band, private block with <paramref name="fingerprintJson"/>, Contributing
    /// Equipment and 2.25. UIDs; and the reader's check finds it.
    /// </summary>
    public static void AssertEveryMarker(DicomDataset ds, string unitModelName, string fingerprintJson)
    {
        Assert.Equal("YES", ds.GetString(SimulationMarkers.SyntheticData));
        Assert.Equal(new[] { "DERIVED", "SECONDARY", "AXIAL", "SIMULATED" }, ds.GetValues<string>(DicomTag.ImageType));
        Assert.Equal("SIMULATED^PHANTOM", ds.GetString(DicomTag.PatientName));
        Assert.StartsWith("OLYMPUS-SIM-", ds.GetString(DicomTag.PatientID));
        Assert.Equal("Olympus simulation", ds.GetString(DicomTag.Manufacturer));
        Assert.Equal("Simulated " + unitModelName, ds.GetString(DicomTag.ManufacturerModelName));
        Assert.StartsWith("SIM-", ds.GetString(DicomTag.DeviceSerialNumber));
        Assert.Equal("YES", ds.GetString(DicomTag.BurnedInAnnotation));
        Assert.Equal("OLYMPUS SIMULATION", ds.GetString(new DicomTag(0x0033, 0x0010)));
        // A re-read data set files the element under its private creator, so it is found by group and element number.
        var fingerprint = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1001);
        Assert.Equal(fingerprintJson, fingerprint.Get<string>(0));
        var seq = ds.GetSequence(DicomTag.ContributingEquipmentSequence);
        Assert.Equal("Olympus simulation", seq.Items.Single().GetString(DicomTag.ManufacturerModelName));
        foreach (var uid in new[] { DicomTag.StudyInstanceUID, DicomTag.SeriesInstanceUID, DicomTag.SOPInstanceUID, DicomTag.FrameOfReferenceUID })
            Assert.StartsWith("2.25.", ds.GetString(uid));
        // The burned-in band: the first pixel (row 0, column 0) is the band's stored value (little-endian 16-bit).
        var pixels = DicomPixelData.Create(ds).GetFrame(0).Data;
        Assert.Equal(DicomSimulationWriter.BandStoredValue, (ushort)(pixels[0] | pixels[1] << 8));
        Assert.True(SimulationMarkers.IsSimulated(ds));
    }

    public static string GoldenPath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "simulation", "golden-3-slice-16.json");

    public static string ToJson(IReadOnlyList<List<string>> slices) =>
        JsonSerializer.Serialize(slices, new JsonSerializerOptions { WriteIndented = true });
}
