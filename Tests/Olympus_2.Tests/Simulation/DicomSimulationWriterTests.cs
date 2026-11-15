using System.Text.Json;
using FellowOakDicom;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;

namespace Olympus_2.Tests.Simulation;

/// <summary>The simulated-DICOM writer: markers, geometry, pixels and a golden tag listing (plan 3.6).</summary>
public class DicomSimulationWriterTests
{
    private static async Task<(SimulationDicomResult Result, TempFolder Folder)> Write(string patientPosition = "HFS")
    {
        var t = new TempFolder();
        var result = await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(Path.Combine(t.Path, "out"), patientPosition: patientPosition), null,
            TestContext.Current.CancellationToken);
        return (result, t);
    }

    [Fact]
    public async Task Tag_listing_of_every_slice_matches_the_golden_file()
    {
        var (result, t) = await Write();
        using var _ = t;
        var actual = result.Files.Select(SimulationDicomFixture.Normalised).ToList();
        Assert.Equal(3, actual.Count);

        if (!File.Exists(SimulationDicomFixture.GoldenPath))
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "olympus-sim-golden.actual.json"), SimulationDicomFixture.ToJson(actual));
            Assert.Fail("The golden file is missing; the actual listing was written to the temp folder for review.");
        }
        var golden = JsonSerializer.Deserialize<List<List<string>>>(File.ReadAllText(SimulationDicomFixture.GoldenPath))!;
        Assert.Equal(golden.Count, actual.Count);
        for (var i = 0; i < golden.Count; i++) Assert.Equal(golden[i], actual[i]);
    }

    [Fact]
    public async Task Every_simulated_marker_is_present_in_every_file()
    {
        var (result, t) = await Write();
        using var _ = t;
        Assert.Equal(3, result.Files.Count);
        foreach (var file in result.Files)
        {
            var ds = (await DicomFile.OpenAsync(file, FileReadOption.ReadAll)).Dataset;
            Assert.Equal("YES", ds.GetString(SimulationMarkers.SyntheticData));
            Assert.Equal(new[] { "DERIVED", "SECONDARY", "AXIAL", "SIMULATED" }, ds.GetValues<string>(DicomTag.ImageType));
            Assert.Equal("SIMULATED^PHANTOM", ds.GetString(DicomTag.PatientName));
            Assert.Equal(result.PatientId, ds.GetString(DicomTag.PatientID));
            Assert.StartsWith("OLYMPUS-SIM-", result.PatientId);
            Assert.Equal("Olympus simulation", ds.GetString(DicomTag.Manufacturer));
            Assert.Equal("Simulated Test Scanner 64", ds.GetString(DicomTag.ManufacturerModelName));
            Assert.StartsWith("SIM-", ds.GetString(DicomTag.DeviceSerialNumber));
            Assert.Equal("YES", ds.GetString(DicomTag.BurnedInAnnotation));
            Assert.Equal("OLYMPUS SIMULATION", ds.GetString(new DicomTag(0x0033, 0x0010)));
            // A re-read data set files the element under its private creator, so it is found by group and element number.
            var fingerprint = ds.OfType<DicomElement>().Single(e => e.Tag.Group == 0x0033 && e.Tag.Element == 0x1001);
            Assert.Equal(SimulationDicomFixture.FingerprintJson, fingerprint.Get<string>(0));
            var seq = ds.GetSequence(DicomTag.ContributingEquipmentSequence);
            Assert.Equal("Olympus simulation", seq.Items.Single().GetString(DicomTag.ManufacturerModelName));
            foreach (var uid in new[] { DicomTag.StudyInstanceUID, DicomTag.SeriesInstanceUID, DicomTag.SOPInstanceUID, DicomTag.FrameOfReferenceUID })
                Assert.StartsWith("2.25.", ds.GetString(uid));
        }
        // Instance UIDs differ, the study, series and frame of reference are shared.
        var sops = result.Files.Select(f => DicomFile.Open(f).Dataset.GetString(DicomTag.SOPInstanceUID)).Distinct().Count();
        Assert.Equal(3, sops);
    }

    [Fact]
    public async Task Geometry_and_technique_follow_the_volume_and_request()
    {
        var (result, t) = await Write("FFS");
        using var _ = t;
        var ds = DicomFile.Open(result.Files[2]).Dataset;
        Assert.Equal("FFS", ds.GetString(DicomTag.PatientPosition));
        Assert.Equal(new[] { -5.625, -5.625, 15.0 }, ds.GetValues<decimal>(DicomTag.ImagePositionPatient).Select(d => (double)d));
        Assert.Equal(new[] { 1.0, 0, 0, 0, 1, 0 }, ds.GetValues<decimal>(DicomTag.ImageOrientationPatient).Select(d => (double)d));
        Assert.Equal(0.75, (double)ds.GetValue<decimal>(DicomTag.PixelSpacing, 0));
        Assert.Equal(2.5, (double)ds.GetValue<decimal>(DicomTag.SliceThickness, 0));
        Assert.Equal(120, (double)ds.GetValue<decimal>(DicomTag.KVP, 0));
        Assert.Equal("Standard", ds.GetString(DicomTag.ConvolutionKernel));
        Assert.Equal(-1024, (double)ds.GetValue<decimal>(DicomTag.RescaleIntercept, 0));
        Assert.Equal(1, (double)ds.GetValue<decimal>(DicomTag.RescaleSlope, 0));
        Assert.Equal(0, ds.GetSingleValue<ushort>(DicomTag.PixelRepresentation));
    }

    [Fact]
    public async Task Dose_fields_are_written_to_every_slice_and_an_axial_series_has_no_spiral_pitch()
    {
        var (result, t) = await Write();
        using var _ = t;
        foreach (var file in result.Files)
        {
            var ds = DicomFile.Open(file).Dataset;
            Assert.Equal(12.5, ds.GetSingleValue<double>(DicomTag.CTDIvol));
            var phantom = ds.GetSequence(DicomTag.CTDIPhantomTypeCodeSequence).Items.Single();
            Assert.Equal("113691", phantom.GetString(DicomTag.CodeValue));
            Assert.Equal("DCM", phantom.GetString(DicomTag.CodingSchemeDesignator));
            Assert.Equal("IEC Body Dosimetry Phantom", phantom.GetString(DicomTag.CodeMeaning));
            Assert.Equal(250, ds.GetSingleValue<int>(DicomTag.XRayTubeCurrent));
            Assert.Equal(1000, ds.GetSingleValue<int>(DicomTag.ExposureTime));
            Assert.Equal(250, ds.GetSingleValue<int>(DicomTag.Exposure));
            Assert.Equal(0.625, ds.GetSingleValue<double>(DicomTag.SingleCollimationWidth));
            Assert.Equal(40, ds.GetSingleValue<double>(DicomTag.TotalCollimationWidth));
            Assert.False(ds.Contains(DicomTag.SpiralPitchFactor));
        }
    }

    [Fact]
    public async Task A_request_without_dose_writes_no_dose_fields_and_a_head_ctdi_names_the_head_phantom()
    {
        using var t = new TempFolder();
        var ct = TestContext.Current.CancellationToken;
        var none = await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(t.File("none")) with { Dose = null }, null, ct);
        var plain = DicomFile.Open(none.Files[0]).Dataset;
        foreach (var tag in new[] { DicomTag.CTDIvol, DicomTag.CTDIPhantomTypeCodeSequence, DicomTag.XRayTubeCurrent, DicomTag.TotalCollimationWidth })
            Assert.False(plain.Contains(tag));
        var head = SimulationDicomFixture.DoseInfo with { CtdiVol = new CtdiVolume(40, CtdiPhantomSize.Head16), SpiralPitchFactor = 0.984 };
        var written = await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(t.File("head")) with { Dose = head }, null, ct);
        var ds = DicomFile.Open(written.Files[0]).Dataset;
        Assert.Equal("113690", ds.GetSequence(DicomTag.CTDIPhantomTypeCodeSequence).Items.Single().GetString(DicomTag.CodeValue));
        Assert.Equal(0.984, ds.GetSingleValue<double>(DicomTag.SpiralPitchFactor));
    }

    [Fact]
    public async Task Loader_reads_the_series_back_and_pixel_roi_means_are_the_written_hu()
    {
        var (result, t) = await Write();
        using var _ = t;
        var scan = await DicomSeriesLoader.ScanAsync(new[] { result.Folder }, null, TestContext.Current.CancellationToken);
        var series = Assert.Single(scan.Series);
        Assert.Equal(3, series.Slices.Count);
        Assert.Equal(new[] { 10.0, 12.5, 15.0 }, series.Slices.Select(h => h.Image!.Position![2]));
        for (var s = 0; s < 3; s++)
        {
            var (header, frameIndex) = series.FrameAt(s);
            var frame = DicomPixelLoader.Load(header, frameIndex);
            Assert.Equal(16, frame.Width);
            Assert.Equal(40 + 10 * s, Mean(frame, 0, 9, 5, 7));    // background, below the band, left of the block
            Assert.Equal(200 + s, Mean(frame, 6, 10, 4, 4));       // the block
        }
    }

    [Fact]
    public async Task Burned_in_band_covers_the_top_rows_with_saturated_pixels_and_letters()
    {
        var (result, t) = await Write();
        using var _ = t;
        var scan = await DicomSeriesLoader.ScanAsync(new[] { result.Folder }, null, TestContext.Current.CancellationToken);
        var frame = DicomPixelLoader.Load(Assert.Single(scan.Series).FrameAt(0).Header, 0);
        const float white = DicomSimulationWriter.BandStoredValue - 1024, ink = -1024;   // HU 3071 and -1024
        Assert.Equal(white, frame.ValueAt(0, 0));
        Assert.Equal(white, frame.ValueAt(15, DicomSimulationWriter.BurnedInBandRows - 1));
        // The S of SIMULATED: its top row is 01111 starting at the band's text column.
        Assert.Equal(white, frame.ValueAt(DicomSimulationWriter.BandTextColumn, 1));
        Assert.Equal(ink, frame.ValueAt(DicomSimulationWriter.BandTextColumn + 1, 1));
        // Below the band the HU are untouched.
        Assert.Equal(40, frame.ValueAt(0, DicomSimulationWriter.BurnedInBandRows));
    }

    [Fact]
    public async Task A_folder_that_already_has_files_is_refused_and_bad_requests_are_rejected()
    {
        using var t = new TempFolder();
        File.WriteAllText(t.File("other.txt"), "x");
        await Assert.ThrowsAsync<IOException>(() =>
            DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(t.Path), null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(t.File("x"), patientPosition: "SIDEWAYS"), null, TestContext.Current.CancellationToken));
    }

    private static double Mean(Olympus_2.Models.Imaging.ImageFrame f, int x0, int y0, int w, int h)
    {
        double sum = 0;
        for (var y = y0; y < y0 + h; y++)
        for (var x = x0; x < x0 + w; x++) sum += f.ValueAt(x, y);
        return sum / (w * h);
    }
}
