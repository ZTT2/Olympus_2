using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

public class PixelLoaderTests
{
    private static ImageFrame Load(DicomDataset ds, int frame = 0)
    {
        using var t = new TempFolder();
        var path = t.File("x.dcm");
        new DicomFile(ds).Save(path);
        var header = DicomFileReader.Read(path).Header!;
        return DicomPixelLoader.Load(header, frame);
    }

    [Fact]
    public void Ct_values_are_in_hu()
    {
        var f = Load(SyntheticDicom.CtSlice(size: 64, spacing: 0.5));
        Assert.Equal(100, f.ValueAt(32, 32), 3);
        Assert.Equal(-1000, f.ValueAt(0, 0), 3);
        Assert.Equal("HU", f.Units);
        Assert.Equal(0.5, f.RowSpacingMm);
    }

    [Fact]
    public void Rescale_slope_is_applied()
    {
        var f = Load(SyntheticDicom.MonoSlice(pixels: new[] { 562, 0, 0, 0 }, rows: 2, cols: 2, slope: 2, intercept: -1024));
        Assert.Equal(100, f.ValueAt(0, 0), 3);
    }

    [Fact]
    public void Signed_pixels_read_negative()
    {
        var f = Load(SyntheticDicom.MonoSlice(signed: true, pixels: new[] { -5, 7, 0, 0 }, rows: 2, cols: 2));
        Assert.Equal(-5, f.ValueAt(0, 0), 3);
        Assert.Equal(7, f.ValueAt(1, 0), 3);
    }

    [Fact]
    public void Monochrome1_keeps_values_and_is_displayed_inverted()
    {
        var f = Load(SyntheticDicom.MonoSlice(photometric: "MONOCHROME1", pixels: new[] { 0, 100, 0, 0 }, rows: 2, cols: 2, bitsStored: 8));
        Assert.Equal(0, f.ValueAt(0, 0), 3);
        Assert.Equal(100, f.ValueAt(1, 0), 3);
        Assert.True(f.InvertDisplay);
    }

    [Fact]
    public void Rgb_frame_keeps_colour_and_luminance()
    {
        var f = Load(SyntheticDicom.RgbSlice());
        Assert.True(f.IsColour);
        Assert.Equal(0x010203u, f.Rgb![1]);
        Assert.Equal(0.299 * 1 + 0.587 * 2 + 0.114 * 3, f.ValueAt(1, 0), 3);
    }

    [Fact]
    public void Multiframe_loads_requested_frame()
    {
        var f = Load(SyntheticDicom.MultiFrame(4), frame: 3);
        Assert.Equal(30, f.ValueAt(0, 0), 3);
    }

    [Fact]
    public void Undecodable_transfer_syntax_throws_a_DicomPixelException()
    {
        var e = Assert.Throws<DicomPixelException>(() => Load(SyntheticDicom.UndecodableSlice()));
        Assert.True(e.Message.StartsWith("Codec not available") || e.Message.StartsWith("Could not decode"), e.Message);
    }

    [Fact]
    public void Missing_spacing_is_null()
    {
        var f = Load(SyntheticDicom.MonoSlice(withSpacing: false));
        Assert.Null(f.RowSpacingMm);
        Assert.Null(f.ColumnSpacingMm);
    }
}
