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
            SimulationDicomFixture.AssertEveryMarker(ds, "Test Scanner 64", SimulationDicomFixture.FingerprintJson);
            Assert.Equal(result.PatientId, ds.GetString(DicomTag.PatientID));
        }
        // Instance UIDs differ, the study, series and frame of reference are shared.
        var sops = result.Files.Select(f => DicomFile.Open(f).Dataset.GetString(DicomTag.SOPInstanceUID)).Distinct().Count();
        Assert.Equal(3, sops);
    }

    [Fact]
    public async Task A_reformat_carries_its_plane_and_is_marked_reformatted()
    {
        using var t = new TempFolder();
        SimulationDicomRequest axial = SimulationDicomFixture.Request(Path.Combine(t.Path, "out"));
        var positions = Enumerable.Range(0, axial.Volume.SliceCount).Select(i => new Olympus.Simulation.Geometry.Vec3(-10, -20 + i, 30)).ToList();
        var request = axial with
        {
            Reformat = new CtReformatGeometry(positions, new Olympus.Simulation.Geometry.Vec3(1, 0, 0), new Olympus.Simulation.Geometry.Vec3(0, 0, -1)),
        };
        var result = await DicomSimulationWriter.WriteAsync(request, null, TestContext.Current.CancellationToken);
        var ds = DicomFile.Open(result.Files[1]).Dataset;
        Assert.Equal(new[] { 1.0, 0, 0, 0, 0, -1 }, ds.GetValues<decimal>(DicomTag.ImageOrientationPatient).Select(d => (double)d));
        Assert.Equal(new[] { -10.0, -19, 30 }, ds.GetValues<decimal>(DicomTag.ImagePositionPatient).Select(d => (double)d));
        Assert.Equal("REFORMATTED", ds.GetValues<string>(DicomTag.ImageType)[2]);
        Assert.Equal("SIMULATED", ds.GetValues<string>(DicomTag.ImageType)[3]);
        await Assert.ThrowsAsync<ArgumentException>(() => DicomSimulationWriter.WriteAsync(request with
        {
            OutputFolder = Path.Combine(t.Path, "bad"), Reformat = request.Reformat! with { FirstPixelCentresMm = positions.Take(1).ToList() },
        }, null, TestContext.Current.CancellationToken));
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

    /// <summary>A15-14: a 120-character accented study name, a 100-character series name and an 80-character accented unit name.</summary>
    [Fact]
    public async Task Long_accented_names_are_written_as_ASCII_cut_to_64_characters_in_every_slice()
    {
        using var t = new TempFolder();
        var study = string.Concat(Enumerable.Repeat("Étude à l'œil ", 9))[..120];
        var series = string.Concat(Enumerable.Repeat("Série Ångström µ ", 7))[..100];
        var unit = string.Concat(Enumerable.Repeat("Scanner Çé ß/ø ", 6))[..80];
        var request = SimulationDicomFixture.Request(Path.Combine(t.Path, "out")) with { StudyDescription = study, SeriesDescription = series, UnitModelName = unit };

        var result = await DicomSimulationWriter.WriteAsync(request, null, TestContext.Current.CancellationToken);

        var expectedStudy = string.Concat(Enumerable.Repeat("Etude a l'oeil ", 9))[..64].TrimEnd();
        var expectedSeries = string.Concat(Enumerable.Repeat("Serie Angstrom u ", 7))[..64].TrimEnd();
        var expectedModel = ("Simulated " + string.Concat(Enumerable.Repeat("Scanner Ce ss/o ", 6)))[..64].TrimEnd();
        Assert.Equal(3, result.Files.Count);
        foreach (var file in result.Files)
        {
            var ds = DicomFile.Open(file).Dataset;
            Assert.Equal(expectedStudy, ds.GetString(DicomTag.StudyDescription));
            Assert.Equal(expectedSeries, ds.GetString(DicomTag.SeriesDescription));
            Assert.Equal(expectedModel, ds.GetString(DicomTag.ManufacturerModelName));
            Assert.All(new[] { DicomTag.StudyDescription, DicomTag.SeriesDescription, DicomTag.ManufacturerModelName },
                tag => Assert.True(ds.GetString(tag).Length <= 64 && ds.GetString(tag).All(c => c is >= ' ' and <= '~')));
        }
    }

    [Fact]
    public void ToAsciiLongString_survives_a_malformed_name_with_lone_surrogates()
    {
        var lone = "a" + (char)0xD800 + "b" + (char)0xDC00 + "c" + char.ConvertFromUtf32(0x1F600);   // lone high, lone low, then a valid pair
        Assert.Equal("a?b?c?", DicomSimulationWriter.ToAsciiLongString(lone));
    }

    [Fact]
    public async Task A_study_key_gives_every_series_of_the_study_the_same_study_identifiers_and_each_its_own_series()
    {
        using var t = new TempFolder();
        var request = SimulationDicomFixture.Request(Path.Combine(t.Path, "a")) with { StudyKey = "study-uid-1" };
        var first = await DicomSimulationWriter.WriteAsync(request, null, TestContext.Current.CancellationToken);
        var second = await DicomSimulationWriter.WriteAsync(request with { OutputFolder = Path.Combine(t.Path, "b"), SeriesNumber = 2 }, null, TestContext.Current.CancellationToken);
        var other = await DicomSimulationWriter.WriteAsync(request with { OutputFolder = Path.Combine(t.Path, "c"), StudyKey = "study-uid-2" }, null, TestContext.Current.CancellationToken);

        Assert.Equal((first.StudyUid, first.PatientId, first.DeviceSerial), (second.StudyUid, second.PatientId, second.DeviceSerial));
        Assert.NotEqual(first.SeriesUid, second.SeriesUid);
        Assert.NotEqual(first.StudyUid, other.StudyUid);
        Assert.NotEqual(first.PatientId, other.PatientId);
        Assert.Matches(@"^2\.25\.\d{1,39}$", first.StudyUid);
        var (a, b) = (DicomFile.Open(first.Files[0]).Dataset, DicomFile.Open(second.Files[0]).Dataset);
        Assert.Equal(a.GetString(DicomTag.FrameOfReferenceUID), b.GetString(DicomTag.FrameOfReferenceUID));
        Assert.NotEqual(a.GetString(DicomTag.FrameOfReferenceUID), a.GetString(DicomTag.StudyInstanceUID));
        Assert.Equal(["1", "2"], [a.GetString(DicomTag.SeriesNumber), b.GetString(DicomTag.SeriesNumber)]);
    }

    [Theory]
    [InlineData("{\"recipeSettings\":{\"quantumNoise\":false}}", "false")]
    [InlineData("{\"recipeSettings\":{\"quantumNoise\":true}}", "true")]
    [InlineData("{\"phantom\":\"golden\"}", null)]
    public async Task The_phantom_analysis_input_of_a_simulated_series_carries_its_quantum_noise_flag(string fingerprint, string? expected)
    {
        using var t = new TempFolder();
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(t.Path) with { FingerprintJson = fingerprint }, null, TestContext.Current.CancellationToken);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, TestContext.Current.CancellationToken);

        var qa = Olympus_2.Services.Imaging.PhantomQaSeries.From(Assert.Single(scan.Series), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(expected, qa.Attributes.GetValueOrDefault(Olympus.PhantomQa.QaAttributes.QuantumNoise));
    }

    [Theory]
    [InlineData("Crâne é", 64, "Crane e")]
    [InlineData("Œuvre Ærø Straße", 64, "OEuvre AEro Strasse")]
    [InlineData("a\\b\tc", 64, "a/b c")]
    [InlineData("  padded  ", 64, "padded")]
    [InlineData("abcdefghij", 4, "abcd")]
    [InlineData("ab  cdefg", 4, "ab")]
    [InlineData("日本", 64, "??")]
    public void ToAsciiLongString_transliterates_replaces_and_cuts(string value, int max, string expected) =>
        Assert.Equal(expected, DicomSimulationWriter.ToAsciiLongString(value, max));

    private static double Mean(Olympus_2.Models.Imaging.ImageFrame f, int x0, int y0, int w, int h)
    {
        double sum = 0;
        for (var y = y0; y < y0 + h; y++)
        for (var x = x0; x < x0 + w; x++) sum += f.ValueAt(x, y);
        return sum / (w * h);
    }
}
