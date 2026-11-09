using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

public class DicomFileReaderTests
{
    private static string WriteCt(TempFolder t, string name = "ct.dcm")
    {
        var path = t.File(name);
        new DicomFile(SyntheticDicom.CtSlice(size: 64, spacing: 0.5, z: 10)).Save(path);
        return path;
    }

    [Fact]
    public void Reads_ct_image_header_geometry_and_technique()
    {
        using var t = new TempFolder();
        var r = DicomFileReader.Read(WriteCt(t));
        Assert.Null(r.SkipReason);
        var h = r.Header!;
        Assert.Equal("Image", h.Kind);
        Assert.Equal("CT", h.Modality);
        Assert.Equal(1, h.FrameCount);
        Assert.Equal(64, h.Image!.Rows);
        Assert.Equal(0.5, h.Image.RowSpacingMm);
        Assert.Equal(0.5, h.Image.ColumnSpacingMm);
        // Centre of the first pixel: half a 0.5 mm pixel inside the 32 mm field.
        Assert.Equal(new[] { -15.75, -15.75, 10.0 }, h.Image.Position);
        Assert.Equal("120", h.Image.Technique["kVp"]);
        Assert.Equal(120, h.Kvp);
    }

    [Fact]
    public void Patient_name_is_read()
    {
        using var t = new TempFolder();
        Assert.Equal("TEST^PHANTOM", DicomFileReader.Read(WriteCt(t)).Header!.PatientName);
    }

    [Fact]
    public void Text_file_is_skipped_as_not_dicom()
    {
        using var t = new TempFolder();
        var path = t.File("notes.txt");
        File.WriteAllText(path, "hello, this is not an image");
        var r = DicomFileReader.Read(path);
        Assert.Null(r.Header);
        Assert.Equal("Not a DICOM file", r.SkipReason);
    }

    [Fact]
    public void Truncated_file_is_skipped()
    {
        using var t = new TempFolder();
        var full = File.ReadAllBytes(WriteCt(t));
        var path = t.File("bad.dcm");
        File.WriteAllBytes(path, full[..200]);
        var r = DicomFileReader.Read(path);
        Assert.Null(r.Header);
        Assert.False(string.IsNullOrEmpty(r.SkipReason));
    }

    [Fact]
    public void ReadTags_lists_kvp_row()
    {
        using var t = new TempFolder();
        var rows = DicomFileReader.ReadTags(WriteCt(t));
        var kvp = Assert.Single(rows, r => r.Tag == "(0018,0060)");
        Assert.Equal("120", kvp.Value);
        Assert.Equal("DS", kvp.Vr);
    }

    /// <summary>A CT slice with a private element, and a two-level nested sequence.</summary>
    private static string WriteNested(TempFolder t)
    {
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5, z: 10);
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x0010), "OLYMPUS TEST"));
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x1001, "OLYMPUS TEST"), "x"));
        var inner = new DicomDataset { { DicomTag.ReferencedSOPInstanceUID, "1.2.3" } };
        var outer = new DicomDataset { { DicomTag.ReferencedSOPClassUID, "1.2.840.10008.5.1.4.1.1.2" } };
        outer.Add(new DicomSequence(DicomTag.ReferencedInstanceSequence, inner));
        ds.AddOrUpdate(new DicomSequence(DicomTag.ReferencedImageSequence, outer));
        var path = t.File("nested.dcm");
        new DicomFile(ds).Save(path);
        return path;
    }

    [Fact]
    public void ReadTags_gives_depth_and_group()
    {
        using var t = new TempFolder();
        var rows = DicomFileReader.ReadTags(WriteNested(t));

        var kvp = Assert.Single(rows, r => r.Tag == "(0018,0060)");
        Assert.Equal(0, kvp.Depth);
        Assert.Equal("Acquisition", kvp.Group);

        var inner = Assert.Single(rows, r => r.Tag == "(0008,1155)");
        Assert.Equal(2, inner.Depth);
        Assert.Equal("Identification", inner.Group);

        var outer = Assert.Single(rows, r => r.Tag == "(0008,1150)");
        Assert.Equal(1, outer.Depth);

        Assert.DoesNotContain(rows, r => r.Tag.StartsWith(">", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadTags_marks_private_and_binary()
    {
        using var t = new TempFolder();
        var rows = DicomFileReader.ReadTags(WriteNested(t));

        Assert.Contains(rows, r => r.Tag.StartsWith("(0009,") && r.Group == "Private");

        var pixels = Assert.Single(rows, r => r.Tag == "(7FE0,0010)");
        Assert.Equal("Pixel data", pixels.Group);
        Assert.True(pixels.IsBinary);
        Assert.StartsWith("Binary, ", pixels.Value);

        var sequence = Assert.Single(rows, r => r.Tag == "(0008,1140)");
        Assert.True(sequence.IsSequence);
        Assert.Equal("1 item", sequence.Value);
    }

    [Fact]
    public void ReadTags_names_unknown_tags_and_gives_a_plural_item_count()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5, z: 10);
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x0010), "OLYMPUS TEST"));
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x1001, "OLYMPUS TEST"), "x"));
        ds.Add(new DicomLongString(new DicomTag(0x0034, 0x1001), "y"));
        var two = new DicomSequence(DicomTag.ReferencedImageSequence,
            new DicomDataset { { DicomTag.ReferencedSOPInstanceUID, "1.2.3" } },
            new DicomDataset { { DicomTag.ReferencedSOPInstanceUID, "1.2.4" } });
        ds.AddOrUpdate(two);
        var path = t.File("unknown.dcm");
        new DicomFile(ds).Save(path);

        var rows = DicomFileReader.ReadTags(path);

        var priv = Assert.Single(rows, r => r.Tag == "(0009,1001)");
        Assert.Equal("Private tag", priv.Name);
        Assert.True(priv.IsUnnamed);
        var unknown = Assert.Single(rows, r => r.Tag == "(0034,1001)");
        Assert.Equal("Unknown tag", unknown.Name);
        Assert.True(unknown.IsUnnamed);
        var kvp = Assert.Single(rows, r => r.Tag == "(0018,0060)");
        Assert.False(kvp.IsUnnamed);
        Assert.Equal("2 items", Assert.Single(rows, r => r.Tag == "(0008,1140)").Value);
    }

    [Fact]
    public void Header_has_transfer_syntax_and_patient_orientation()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 64, spacing: 0.5, z: 10);
        ds.AddOrUpdate(DicomTag.PatientOrientation, "L", "F");
        var path = t.File("orientation.dcm");
        new DicomFile(ds).Save(path);

        var h = DicomFileReader.Read(path).Header!;
        Assert.Equal("L\\F", h.Image!.PatientOrientation);
        Assert.False(h.IsLossy);
        Assert.False(string.IsNullOrEmpty(h.TransferSyntaxName));
    }
}
