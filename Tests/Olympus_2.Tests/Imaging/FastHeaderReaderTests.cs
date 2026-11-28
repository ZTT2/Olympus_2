using System.Text.Json;
using FellowOakDicom;
using FellowOakDicom.IO.Writer;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The fast header reader must give the header fo-dicom gives for the same file, value for value, or decline
/// the file (null) so that fo-dicom reads it.
/// </summary>
public class FastHeaderReaderTests
{
    /// <summary>A header as text, so arrays and the technique dictionary compare by value.</summary>
    internal static string Json(DicomHeader header) => JsonSerializer.Serialize(header);

    /// <summary>
    /// The two headers are equal. Only the place of the pixel data may differ: fo-dicom does not report it for
    /// pixel data under 1 KB, which it reads into memory.
    /// </summary>
    internal static void AssertSameHeader(DicomHeader reference, DicomHeader fast)
    {
        if (reference.NativePixels is null) fast = fast with { NativePixels = null };
        Assert.Equal(Json(reference), Json(fast));
    }

    private static string Save(TempFolder t, DicomDataset ds, string name = "x.dcm", DicomWriteOptions? options = null)
    {
        var path = t.File(name);
        new DicomFile(ds).Save(path, options);
        return path;
    }

    private static DicomDataset Transcoded(DicomDataset ds, DicomTransferSyntax to) =>
        new FellowOakDicom.Imaging.Codec.DicomTranscoder(ds.InternalTransferSyntax, to).Transcode(ds);

    private static DicomHeader AssertFastMatches(string path)
    {
        var reference = DicomFileReader.ReadWithFoDicom(path).Header;
        Assert.NotNull(reference);
        var fast = FastHeaderReader.TryRead(path, decode: false, out var frame);
        Assert.NotNull(fast);
        Assert.Null(frame);
        AssertSameHeader(reference, fast);
        return fast;
    }

    /// <summary>The fast reader declines the file, and reading it gives exactly what fo-dicom gives.</summary>
    private static void AssertDeclined(string path)
    {
        Assert.Null(FastHeaderReader.TryRead(path, decode: true, out var frame));
        Assert.Null(frame);
        var reference = DicomFileReader.ReadWithFoDicom(path);
        var read = DicomFileReader.Read(path);
        Assert.Equal(reference.SkipReason, read.SkipReason);
        Assert.Equal(reference.Header is null ? null : Json(reference.Header), read.Header is null ? null : Json(read.Header));
    }

    public static TheoryData<string> Images => new()
    {
        "ct", "ct-large", "mono", "mono-signed-12", "mono1", "mono-no-spacing", "rgb", "multi-frame", "ultrasound",
        "ultrasound-regions", "ultrasound-burned-in",
    };

    private static DicomDataset Image(string kind) => kind switch
    {
        "ct" => SyntheticDicom.CtSlice(size: 64, spacing: 0.5),
        "ct-large" => SyntheticDicom.CtSlice(size: 256, spacing: 0.7, z: -12.5),
        "mono" => SyntheticDicom.MonoSlice(rows: 32, cols: 32, slope: 2, intercept: -1024),
        "mono-signed-12" => SyntheticDicom.MonoSlice(signed: true, rows: 32, cols: 32, bitsStored: 12, modality: "CT"),
        "mono1" => SyntheticDicom.MonoSlice("MONOCHROME1", rows: 4, cols: 4),
        "mono-no-spacing" => SyntheticDicom.MonoSlice(rows: 32, cols: 32, withSpacing: false),
        "rgb" => SyntheticDicom.RgbSlice(32, 32),
        "multi-frame" => SyntheticDicom.MultiFrame(3, rows: 32, cols: 32),
        "ultrasound" => SyntheticDicom.UltrasoundSlice(null, withRegions: false),
        "ultrasound-regions" => SyntheticDicom.UltrasoundSlice("NO", withRegions: true),
        "ultrasound-burned-in" => SyntheticDicom.UltrasoundSlice("YES", withRegions: false),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(Images))]
    public void The_fast_reader_gives_the_header_fo_dicom_gives(string kind)
    {
        using var t = new TempFolder();
        var header = AssertFastMatches(Save(t, Image(kind)));
        Assert.Equal("Image", header.Kind);
        Assert.NotNull(header.Image);
    }

    [Theory]
    [MemberData(nameof(Images))]
    public void Sequences_of_undefined_length_are_stepped_over(string kind)
    {
        using var t = new TempFolder();
        var ds = Image(kind);
        // A sequence the header does not read, nested two deep, written without lengths.
        ds.AddOrUpdate(new DicomSequence(DicomTag.ReferencedStudySequence, new DicomDataset
        {
            { DicomTag.ReferencedSOPClassUID, "1.2.840.10008.3.1.2.3.1" },
            { DicomTag.ReferencedSOPInstanceUID, "1.2.3.4" },
            new DicomSequence(DicomTag.PurposeOfReferenceCodeSequence, new DicomDataset { { DicomTag.CodeValue, "121322" } }),
        }, new DicomDataset { { DicomTag.ReferencedSOPInstanceUID, "1.2.3.5" } }));
        AssertFastMatches(Save(t, ds, options: new DicomWriteOptions { ExplicitLengthSequences = false, ExplicitLengthSequenceItems = false }));
        AssertFastMatches(Save(t, ds, "explicit.dcm", new DicomWriteOptions { ExplicitLengthSequences = true, ExplicitLengthSequenceItems = true }));
    }

    [Fact]
    public void A_whole_series_reads_the_same_through_both_readers()
    {
        using var t = new TempFolder();
        var files = SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "ct"), 4, size: 64)
            .Concat(SyntheticDicom.WriteMrSeries(Path.Combine(t.Path, "mr"), 3, size: 64, weighting: "T2"));
        foreach (var file in files) AssertFastMatches(file);
    }

    [Fact]
    public void With_decode_the_frame_is_read_through_the_same_open_file_and_matches_fo_dicom()
    {
        using var t = new TempFolder();
        var path = Save(t, SyntheticDicom.CtSlice(size: 64, spacing: 0.5));
        var header = FastHeaderReader.TryRead(path, decode: true, out var frame);
        Assert.NotNull(header);
        Assert.NotNull(frame);
        var reference = DicomPixelLoader.LoadWithFoDicom(header, 0);
        Assert.True(frame.Values.AsSpan().SequenceEqual(reference.Values));
        Assert.Equal((reference.Width, reference.Height, reference.Units), (frame.Width, frame.Height, frame.Units));

        // Not decoded here: more than one frame, colour, a compressed syntax.
        Assert.NotNull(FastHeaderReader.TryRead(Save(t, SyntheticDicom.MultiFrame(3, rows: 32, cols: 32), "m.dcm"), true, out var multi));
        Assert.Null(multi);
        Assert.NotNull(FastHeaderReader.TryRead(Save(t, SyntheticDicom.RgbSlice(32, 32), "c.dcm"), true, out var colour));
        Assert.Null(colour);
    }

    [Fact]
    public void A_compressed_file_has_the_same_header_and_no_place_for_native_pixels()
    {
        using var t = new TempFolder();
        var path = Save(t, SyntheticDicom.UndecodableSlice());
        var reference = DicomFileReader.ReadWithFoDicom(path).Header!;
        if (FastHeaderReader.TryRead(path, decode: true, out var frame) is { } fast)
        {
            AssertSameHeader(reference, fast);
            Assert.Null(fast.NativePixels);
            Assert.Null(frame);
        }
        Assert.Equal(Json(reference), Json(DicomFileReader.Read(path).Header!));
    }

    [Theory]
    [InlineData("Olympus simulation")]
    [InlineData("OLYMPUS SIMULATION")]
    public void A_contributing_equipment_marker_in_any_letter_case_is_left_to_fo_dicom(string manufacturer)
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5);
        var item = new DicomDataset { { DicomTag.Manufacturer, manufacturer } };
        ds.Add(new DicomSequence(DicomTag.ContributingEquipmentSequence, item));
        var path = Save(t, ds);
        AssertDeclined(path);
        Assert.True(DicomFileReader.Read(path).Header!.IsSimulated);
    }

    [Fact]
    public void Text_outside_plain_ascii_is_left_to_fo_dicom()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5);
        ds.AddOrUpdate(DicomTag.SpecificCharacterSet, "ISO_IR 192");
        ds.AddOrUpdate(new DicomPersonName(DicomTag.PatientName, new[] { System.Text.Encoding.UTF8 }, new FellowOakDicom.IO.Buffer.MemoryByteBuffer(System.Text.Encoding.UTF8.GetBytes("MÃ¼ller^ZoÃ« "))));
        var path = Save(t, ds);
        AssertDeclined(path);
        Assert.Equal("MÃ¼ller^ZoÃ«", DicomFileReader.Read(path).Header!.PatientName);
    }

    [Fact]
    public void Implicit_vr_files_reports_and_files_without_pixel_data_are_left_to_fo_dicom()
    {
        using var t = new TempFolder();
        var ct = SyntheticDicom.CtSlice(size: 64, spacing: 0.5);
        AssertDeclined(Save(t, Transcoded(ct, DicomTransferSyntax.ImplicitVRLittleEndian), "implicit.dcm"));
        AssertDeclined(Save(t, Transcoded(ct, DicomTransferSyntax.ExplicitVRBigEndian), "big-endian.dcm"));

        var report = new DicomDataset
        {
            { DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.88.67" },
            { DicomTag.SOPInstanceUID, "1.2.3.4.5" },
            { DicomTag.Modality, "SR" },
        };
        AssertDeclined(Save(t, report, "sr.dcm"));

        var noPixels = SyntheticDicom.CtSlice(size: 64, spacing: 0.5);
        noPixels.Remove(DicomTag.PixelData);
        AssertDeclined(Save(t, noPixels, "no-pixels.dcm"));

        var nuclear = SyntheticDicom.MonoSlice(rows: 32, cols: 32, modality: "CT");
        nuclear.AddOrUpdate(new DicomSequence(DicomTag.RadiopharmaceuticalInformationSequence, new DicomDataset
        {
            { DicomTag.Radiopharmaceutical, "FDG" }, { DicomTag.RadionuclideTotalDose, "370000000" },
        }));
        var path = Save(t, nuclear, "nm.dcm");
        AssertDeclined(path);
        Assert.Equal("FDG", DicomFileReader.Read(path).Header!.Radionuclide);
    }

    [Fact]
    public void Files_that_are_not_dicom_or_cut_short_give_the_same_skip_reason_as_before()
    {
        using var t = new TempFolder();
        var text = t.File("notes.txt");
        File.WriteAllText(text, new string('x', 4000));
        AssertDeclined(text);

        var empty = t.File("empty.dcm");
        File.WriteAllBytes(empty, Array.Empty<byte>());
        AssertDeclined(empty);

        // Cut in the middle of the header: no pixel data is reached.
        var cut = Save(t, SyntheticDicom.CtSlice(size: 64, spacing: 0.5), "cut.dcm");
        using (var stream = new FileStream(cut, FileMode.Open, FileAccess.Write)) stream.SetLength(400);
        AssertDeclined(cut);

        Assert.Equal(DicomFileReader.DicomDirIndex, DicomFileReader.Read(t.File("DICOMDIR")).SkipReason);
        AssertDeclined(t.File("missing.dcm"));
    }

    [Fact]
    public void A_header_longer_than_the_first_read_is_still_read()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5);
        ds.AddOrUpdate(new DicomOtherByte(DicomTag.EncapsulatedDocument, new byte[200 * 1024]));   // 200 KB before the pixel data
        AssertFastMatches(Save(t, ds));
    }

    [Fact]
    public void Turning_the_fast_reader_off_reads_everything_with_fo_dicom()
    {
        using var t = new TempFolder();
        var path = Save(t, SyntheticDicom.CtSlice(size: 64, spacing: 0.5));
        try
        {
            DicomFileReader.UseFastReader = false;
            var read = DicomFileReader.Read(path, decode: true, out var frame);
            Assert.Null(frame);
            Assert.Equal(Json(DicomFileReader.ReadWithFoDicom(path).Header!), Json(read.Header!));
        }
        finally { DicomFileReader.UseFastReader = true; }
    }

    [Theory]
    [InlineData((byte)0x10, true, true, SiemensReconstructionFixture.Expected)]
    [InlineData((byte)0x12, true, true, SiemensReconstructionFixture.Expected)]
    [InlineData((byte)0x10, true, false, SiemensReconstructionFixture.Method)]
    [InlineData((byte)0x10, false, false, null)]
    public void The_fast_reader_gives_the_reconstruction_fo_dicom_gives(byte block, bool withMethod, bool withStrength, string? expected)
    {
        // A go.Top-like file (plan step 5.9h): the fast reader reads the Siemens block out of band and still puts no private element
        // in the data set, so the whole header, technique included, matches fo-dicom's.
        using var t = new TempFolder();
        var ds = SiemensReconstructionFixture.With(SyntheticDicom.CtSlice(size: 64, spacing: 0.5), block, withMethod, withStrength);
        var fast = AssertFastMatches(Save(t, ds));
        Assert.Equal(expected, fast.Image!.Technique.TryGetValue(PrivateReconstruction.TechniqueName, out var value) ? value : null);
    }
}
