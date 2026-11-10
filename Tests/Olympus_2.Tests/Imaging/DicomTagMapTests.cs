using FellowOakDicom;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Tests.Imaging;

public class DicomTagMapTests
{
    [Theory]
    [InlineData(25.0, "dGy·cm²", "Gy·cm²", 2.5)]
    [InlineData(1500.0, "µAs", "mAs", 1.5)]
    [InlineData(12.0, "dGy", "mGy", 1200.0)]
    [InlineData(10.5, "mGy", "mGy", 10.5)]
    public void Conversions_match_hand_values(double v, string from, string to, double expected)
        => Assert.Equal(expected, DicomTagMap.Convert(v, from, to), 6);

    [Fact]
    public void Unknown_conversion_throws() =>
        Assert.Throws<ArgumentException>(() => DicomTagMap.Convert(1, "furlong", "mGy"));

    [Fact]
    public void Reads_kvp_and_kap_from_a_hand_built_dataset()
    {
        var ds = new DicomDataset { { DicomTag.KVP, "120" }, { DicomTag.ImageAndFluoroscopyAreaDoseProduct, "25" } };
        Assert.Equal(120, DicomTagMap.Read(ds, "kVp"));
        Assert.Equal(2.5, DicomTagMap.Read(ds, "KAP")!.Value, 6);
        Assert.Null(DicomTagMap.Read(ds, "CTDIvol"));
    }

    [Fact]
    public void Exposure_in_microampere_seconds_is_converted_to_mas()
    {
        var ds = new DicomDataset { { DicomTag.ExposureInuAs, 1500 } };
        Assert.Equal(1.5, DicomTagMap.Read(ds, "mAs")!.Value, 6);
    }

    [Fact]
    public void Every_quantity_is_listed() =>
        Assert.Equal(new[] { "kVp", "mAs", "Exposure time", "CTDIvol", "DLP", "Ka,r", "KAP", "Organ dose", "Entrance dose", "Administered activity" },
            DicomTagMap.Quantities);

    [Fact]
    public void Setup_is_idempotent()
    {
        DicomSetup.EnsureInitialised();
        var codecs = DicomSetup.CodecsAvailable;
        DicomSetup.EnsureInitialised();
        Assert.Equal(codecs, DicomSetup.CodecsAvailable);
        Assert.Equal("KVP", DicomTag.KVP.DictionaryEntry.Keyword);
    }
}
