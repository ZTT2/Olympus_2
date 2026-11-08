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
}
