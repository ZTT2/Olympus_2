using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

public class SyntheticDicomTests
{
    [Fact]
    public void Ct_slice_round_trips_through_a_file()
    {
        using var t = new TempFolder();
        var path = t.File("a.dcm");
        new DicomFile(SyntheticDicom.CtSlice()).Save(path);
        var file = DicomFile.Open(path);
        Assert.Equal(64, file.Dataset.GetSingleValue<int>(DicomTag.Rows));
        Assert.Equal("TEST^PHANTOM", file.Dataset.GetString(DicomTag.PatientName));
    }

    [Fact]
    public void Ct_series_has_distinct_positions()
    {
        using var t = new TempFolder();
        var files = SyntheticDicom.WriteCtSeries(t.Path, 5, sliceSpacing: 5);
        Assert.Equal(5, files.Count);
        var z = files.Select(f => DicomFile.Open(f).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2]).OrderBy(v => v).ToArray();
        Assert.Equal(new[] { 0.0, 5, 10, 15, 20 }, z);
    }

    [Fact]
    public void Ct_slice_header_reads_kvp_mas_ctdivol()
    {
        var ds = SyntheticDicom.CtSlice(kvp: 120, mas: 250, ctdivol: 12.3);
        Assert.Equal(120, DicomTagMap.Read(ds, "kVp"));
        Assert.Equal(250, DicomTagMap.Read(ds, "mAs"));
        Assert.Equal(12.3, DicomTagMap.Read(ds, "CTDIvol")!.Value, 3);
    }
}
