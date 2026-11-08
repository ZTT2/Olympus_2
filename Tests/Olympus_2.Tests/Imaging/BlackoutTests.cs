using FellowOakDicom;
using FellowOakDicom.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>Black-out of burned-in text before saving (plan B, Task B3). Synthetic DICOM only.</summary>
public class BlackoutTests
{
    private static ushort[] Words(DicomDataset ds, int frame = 0)
    {
        var bytes = DicomPixelData.Create(ds).GetFrame(frame).Data;
        var words = new ushort[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, words, 0, bytes.Length);
        return words;
    }

    private static BlackoutPlan All(params BlackoutRect[] rects) => new(rects, new Dictionary<int, IReadOnlyList<BlackoutRect>>());

    [Fact]
    public void Rule_requires_blackout_for_us_secondary_capture_and_yes()
    {
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "US" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "US", BurnedInAnnotation = "NO" }));   // spec §6: US always
        foreach (var m in new[] { "XA", "RF", "SC", "OT" })
            Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = m }), m);
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "YES" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", SopClassUid = "1.2.840.10008.5.1.4.1.1.7.4" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", ImageType = "DERIVED\\SECONDARY" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "MR", BurnedInAnnotation = "NO", ImageType = "ORIGINAL\\PRIMARY\\SCREEN" }));

        // The header reader carries the flag through from a file.
        using var t = new TempFolder();
        var path = t.File("us.dcm");
        new DicomFile(SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: false)).Save(path);
        var header = DicomFileReader.Read(path).Header!;
        Assert.Equal("YES", header.BurnedInAnnotation);
        Assert.True(DicomBlackout.RequiresBlackout(header));
    }

    [Fact]
    public void Rule_does_not_require_for_ct_with_no()
    {
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", SopClassUid = "1.2.840.10008.5.1.4.1.1.2", ImageType = "ORIGINAL\\PRIMARY\\AXIAL" }));
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT" }));
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "XA", BurnedInAnnotation = "NO" }));
    }

    [Fact]
    public void Pixels_inside_rectangles_are_zeroed_outside_unchanged()
    {
        var source = SyntheticDicom.MonoSlice(pixels: Enumerable.Range(1, 16).ToArray(), rows: 4, cols: 4);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(1, 1, 2, 2)));
        var w = Words(result);
        for (var y = 0; y < 4; y++)
        for (var x = 0; x < 4; x++)
        {
            var inside = x is 1 or 2 && y is 1 or 2;
            Assert.Equal(inside ? 0 : y * 4 + x + 1, w[y * 4 + x]);
        }
        Assert.Equal(Enumerable.Range(1, 16).Select(i => (ushort)i), Words(source));   // the source is untouched
    }

    [Fact]
    public void Signed_pixels_use_the_minimum()
    {
        var source = SyntheticDicom.MonoSlice(signed: true, pixels: new[] { 5, -5, 7, 9 }, rows: 2, cols: 2);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(0, 0, 1, 1)));
        var w = Words(result);
        Assert.Equal(short.MinValue, unchecked((short)w[0]));
        Assert.Equal(-5, unchecked((short)w[1]));
    }

    [Fact]
    public void Rgb_channels_are_zeroed()
    {
        var source = SyntheticDicom.RgbSlice(rows: 2, cols: 2);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(1, 0, 1, 1)));
        var bytes = DicomPixelData.Create(result).GetFrame(0).Data;
        Assert.Equal(new byte[] { 0, 0, 0 }, bytes[3..6]);
        Assert.Equal(new byte[] { 2, 4, 6 }, bytes[6..9]);
    }

    [Fact]
    public void Per_frame_rectangles_apply_to_their_frame_only()
    {
        var source = SyntheticDicom.MultiFrame(3);
        var plan = new BlackoutPlan(Array.Empty<BlackoutRect>(),
            new Dictionary<int, IReadOnlyList<BlackoutRect>> { [12] = new[] { new BlackoutRect(0, 0, 4, 4) } });
        // The object's first frame is frame 10 of the series, so series frame 12 is its third frame.
        var result = DicomBlackout.Apply(source, 10, plan);
        Assert.All(Words(result, 0), v => Assert.Equal(0, v));
        Assert.All(Words(result, 1), v => Assert.Equal(10, v));
        Assert.All(Words(result, 2), v => Assert.Equal(0, v));
        Assert.Equal(3, DicomPixelData.Create(result).NumberOfFrames);
    }

    [Fact]
    public void Burned_in_flag_becomes_NO()
    {
        var source = SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: false);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(0, 0, 2, 2)));
        Assert.Equal("NO", result.GetString(DicomTag.BurnedInAnnotation));
        Assert.Equal("YES", source.GetString(DicomTag.BurnedInAnnotation));
    }

    [Fact]
    public void Ultrasound_regions_suggest_outside_rectangles()
    {
        // 32 × 32 image whose ultrasound region is x, y = 8…23.
        var rects = DicomBlackout.SuggestFromUltrasoundRegions(SyntheticDicom.UltrasoundSlice(burnedIn: null, withRegions: true));
        Assert.Equal(32 * 32 - 16 * 16, rects.Sum(r => r.Width * r.Height));
        Assert.Contains(new BlackoutRect(0, 0, 32, 8), rects);
        Assert.Contains(new BlackoutRect(0, 24, 32, 8), rects);
        Assert.Contains(new BlackoutRect(0, 8, 8, 16), rects);
        Assert.Contains(new BlackoutRect(24, 8, 8, 16), rects);
        Assert.Empty(DicomBlackout.SuggestFromUltrasoundRegions(SyntheticDicom.UltrasoundSlice(burnedIn: null, withRegions: false)));
    }

    [Fact]
    public void Rectangles_outside_the_image_are_clamped()
    {
        var source = SyntheticDicom.MonoSlice(pixels: Enumerable.Range(1, 16).ToArray(), rows: 4, cols: 4);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(-5, -5, 7, 7), new BlackoutRect(10, 10, 5, 5)));
        var w = Words(result);
        Assert.Equal(new ushort[] { 0, 0, 3, 4, 0, 0, 7, 8 }, w[..8]);
        Assert.Equal(Enumerable.Range(9, 8).Select(i => (ushort)i), w[8..]);
    }
}
