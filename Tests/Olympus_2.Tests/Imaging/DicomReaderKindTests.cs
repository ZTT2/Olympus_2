using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// <see cref="DicomHeader.Kind"/> for structured reports (the Rdsr rule in <see cref="DicomFileReader"/>) and the
/// "Not an image" skip in <see cref="DicomSeriesLoader"/> (OLY-78 audit H9).
/// </summary>
public class DicomReaderKindTests
{
    private const string RdsrSopClass = "1.2.840.10008.5.1.4.1.1.88.67";
    private const string EnhancedSrSopClass = "1.2.840.10008.5.1.4.1.1.88.22";
    private const string ComprehensiveSrSopClass = "1.2.840.10008.5.1.4.1.1.88.33";
    private const string BasicTextSrSopClass = "1.2.840.10008.5.1.4.1.1.88.11";

    /// <summary>A report with no pixel data. <paramref name="conceptCode"/> is the first ConceptNameCodeSequence code, when given.</summary>
    private static string WriteSr(TempFolder t, string name, string sopClass, string? conceptCode = null)
    {
        var ds = new DicomDataset
        {
            { DicomTag.SOPClassUID, sopClass },
            { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID },
            { DicomTag.StudyInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID },
            { DicomTag.SeriesInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID },
            { DicomTag.Modality, "SR" }
        };
        if (conceptCode is not null)
            ds.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, new DicomDataset
            {
                { DicomTag.CodeValue, conceptCode },
                { DicomTag.CodingSchemeDesignator, "DCM" },
                { DicomTag.CodeMeaning, "Report title" }
            }));

        var path = t.File(name);
        new DicomFile(ds).Save(path);
        return path;
    }

    [Fact]
    public void The_X_ray_radiation_dose_SR_class_is_an_Rdsr_without_an_image()
    {
        using var t = new TempFolder();

        var r = DicomFileReader.Read(WriteSr(t, "rdsr.dcm", RdsrSopClass));

        Assert.Null(r.SkipReason);
        Assert.Equal("Rdsr", r.Header!.Kind);
        Assert.Equal(RdsrSopClass, r.Header.SopClassUid);
        Assert.Equal("SR", r.Header.Modality);
        Assert.Equal(0, r.Header.FrameCount);
        Assert.Null(r.Header.Image);
    }

    [Theory]
    [InlineData(EnhancedSrSopClass)]
    [InlineData(ComprehensiveSrSopClass)]
    public void A_general_SR_titled_113701_is_an_Rdsr(string sopClass)
    {
        using var t = new TempFolder();

        var r = DicomFileReader.Read(WriteSr(t, "general.dcm", sopClass, conceptCode: "113701"));

        Assert.Equal("Rdsr", r.Header!.Kind);
    }

    [Theory]
    [InlineData(EnhancedSrSopClass, "121022")]   // another report title
    [InlineData(EnhancedSrSopClass, null)]       // no title at all
    [InlineData(BasicTextSrSopClass, "113701")]  // the title alone is not enough outside the general SR classes
    public void Any_other_report_is_Other(string sopClass, string? conceptCode)
    {
        using var t = new TempFolder();

        var r = DicomFileReader.Read(WriteSr(t, "other.dcm", sopClass, conceptCode));

        Assert.Equal("Other", r.Header!.Kind);
        Assert.Equal(0, r.Header.FrameCount);
        Assert.Null(r.Header.Image);
    }

    [Fact]
    public void An_image_file_stays_an_Image()
    {
        using var t = new TempFolder();
        var path = t.File("ct.dcm");
        new DicomFile(SyntheticDicom.CtSlice(size: 64)).Save(path);

        Assert.Equal("Image", DicomFileReader.Read(path).Header!.Kind);
    }

    [Fact]
    public async Task The_loader_skips_reports_as_not_an_image_and_names_their_kind()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2);
        var rdsr = WriteSr(t, "rdsr.dcm", RdsrSopClass);
        var other = WriteSr(t, "text.dcm", BasicTextSrSopClass);

        var result = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);

        Assert.Single(result.Series);
        Assert.Equal(2, result.Series[0].Slices.Count);
        Assert.Equal(2, result.Skipped.Count);
        Assert.Equal("Not an image (Rdsr)", result.Skipped.Single(s => s.Path == rdsr).Reason);
        Assert.Equal("Not an image (Other)", result.Skipped.Single(s => s.Path == other).Reason);
    }
}
