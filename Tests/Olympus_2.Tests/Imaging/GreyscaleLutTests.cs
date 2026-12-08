using FellowOakDicom;
using FellowOakDicom.IO.Buffer;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The grey-scale pixel pipeline of PS3.3 C.11: per-frame rescale of enhanced objects, Modality LUT, VOI LUT and VOI LUT
/// Function, every header window as a preset, Presentation LUT Shape and PALETTE COLOR.
/// </summary>
public class GreyscaleLutTests
{
    private static string Save(TempFolder t, DicomDataset ds)
    {
        var path = t.File("x.dcm");
        new DicomFile(ds).Save(path);
        return path;
    }

    private static ImageFrame Load(DicomDataset ds, int frame = 0)
    {
        using var t = new TempFolder();
        var header = DicomFileReader.Read(Save(t, ds)).Header!;
        return DicomPixelLoader.Load(header, frame);
    }

    private static DicomDataset LutItem(ushort[] descriptor, ushort[] data, string? explanation = null)
    {
        var item = new DicomDataset();
        item.Add(new DicomUnsignedShort(DicomTag.LUTDescriptor, descriptor));
        item.Add(new DicomOtherWord(DicomTag.LUTData, data));
        if (explanation is not null) item.Add(DicomTag.LUTExplanation, explanation);
        return item;
    }

    // ------------------------------------------------------------------ the tables

    [Fact]
    public void Lookup_clamps_below_and_above_the_table()
    {
        var lut = new GreyscaleLut(10, 12, new ushort[] { 100, 200, 300 });
        Assert.Equal(100, lut.Lookup(-5));
        Assert.Equal(200, lut.Lookup(11));
        Assert.Equal(300, lut.Lookup(500));
        Assert.Equal(4095, lut.OutputMax);
        Assert.Equal(0, lut.MapToByte(0) - (byte)Math.Round(100 * 255.0 / 4095));
    }

    [Fact]
    public void Descriptor_count_of_zero_means_65536_and_a_large_first_value_is_signed_for_signed_input()
    {
        var lut = GreyscaleLut.FromDescriptor(new[] { 0, 64536, 16 }, new ushort[65536], signedInput: true)!;
        Assert.Equal(65536, lut.Data.Length);
        Assert.Equal(-1000, lut.FirstMapped);
        Assert.Equal(64536, GreyscaleLut.FromDescriptor(new[] { 4, 64536, 16 }, new ushort[4], signedInput: false)!.FirstMapped);
    }

    [Fact]
    public void Eight_bit_entries_packed_two_to_a_word_are_unpacked()
    {
        var lut = GreyscaleLut.FromDescriptor(new[] { 4, 0, 8 }, new ushort[] { 0x0201, 0x0403 }, signedInput: false)!;
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, lut.Data);
    }

    [Fact]
    public void A_descriptor_that_does_not_fit_its_data_gives_no_table() =>
        Assert.Null(GreyscaleLut.FromDescriptor(new[] { 10, 0, 12 }, new ushort[3], signedInput: false));

    [Fact]
    public void Tables_with_the_same_entries_are_equal() =>
        Assert.Equal(WindowLevel.FromLut(new GreyscaleLut(0, 8, new ushort[] { 1, 2 })),
            WindowLevel.FromLut(new GreyscaleLut(0, 8, new ushort[] { 1, 2 })));

    // ------------------------------------------------------------------ VOI LUT Function

    [Fact]
    public void Linear_exact_has_no_half_pixel_offsets()
    {
        var wl = new WindowLevel(100, 200, VoiLutFunction.LinearExact);
        Assert.Equal(0, wl.Map(0));
        Assert.Equal(255, wl.Map(201));
        Assert.Equal(128, wl.Map(100));          // exactly half way: 127.5 rounds to even 128
        Assert.Equal(64, wl.Map(50));
    }

    [Fact]
    public void Sigmoid_is_half_grey_at_the_centre_and_follows_the_dicom_curve()
    {
        var wl = new WindowLevel(100, 200, VoiLutFunction.Sigmoid);
        Assert.Equal(128, wl.Map(100));
        Assert.Equal((byte)Math.Round(255 / (1 + Math.Exp(-4 * 50.0 / 200))), wl.Map(150));
        Assert.True(wl.Map(-1000) < 2 && wl.Map(1000) > 253);
    }

    [Fact]
    public void A_drag_keeps_the_function_and_turns_a_voi_lut_into_a_window()
    {
        Assert.Equal(VoiLutFunction.Sigmoid, new WindowLevel(0, 10, VoiLutFunction.Sigmoid).With(5, 20).Function);
        var fromLut = WindowLevel.FromLut(new GreyscaleLut(0, 8, new ushort[256]));
        Assert.Null(fromLut.With(10, 20).Lut);
        Assert.Equal(128, fromLut.Centre);
        Assert.Equal(256, fromLut.Width);
    }

    // ------------------------------------------------------------------ files

    [Fact]
    public void Modality_lut_sequence_replaces_the_rescale()
    {
        var ds = SyntheticDicom.MonoSlice(pixels: new[] { 0, 1, 2, 3 }, rows: 2, cols: 2, modality: "MR");
        ds.Add(DicomTag.ModalityLUTSequence, LutItem(new ushort[] { 4, 0, 16 }, new ushort[] { 10, 20, 40, 80 }));
        var f = Load(ds);
        Assert.Equal(new float[] { 10, 20, 40, 80 }, f.Values);
    }

    [Fact]
    public void Voi_lut_sequence_is_the_default_window_when_the_header_has_no_window()
    {
        var ds = SyntheticDicom.MonoSlice(pixels: new[] { 0, 1, 2, 3 }, rows: 2, cols: 2);
        ds.Add(DicomTag.VOILUTSequence, LutItem(new ushort[] { 4, 0, 8 }, new ushort[] { 255, 0, 128, 255 }, "Film look"));
        var f = Load(ds);
        var wl = WindowLevel.Default(f);
        Assert.NotNull(wl.Lut);
        Assert.Equal(255, wl.Map(0));
        Assert.Equal(0, wl.Map(1));
        var bytes = ImageRenderer.ToBgra(f, wl, invert: false);
        Assert.Equal(new byte[] { 255, 0, 128, 255 }, new[] { bytes[0], bytes[4], bytes[8], bytes[12] });
        Assert.Contains(WindowLevel.HeaderPresets(f), p => p.Name == "Film look" && p.Value.Lut is not null);
    }

    [Fact]
    public void Every_header_window_becomes_a_preset_with_the_files_function()
    {
        var ds = SyntheticDicom.MonoSlice();
        ds.AddOrUpdate(DicomTag.WindowCenter, "40", "-600");
        ds.AddOrUpdate(DicomTag.WindowWidth, "400", "1500");
        ds.AddOrUpdate(DicomTag.WindowCenterWidthExplanation, "SOFT", "LUNG");
        ds.AddOrUpdate(DicomTag.VOILUTFunction, "SIGMOID");
        var f = Load(ds);
        Assert.Equal(new WindowLevel(40, 400, VoiLutFunction.Sigmoid), WindowLevel.Default(f));
        var presets = WindowLevel.HeaderPresets(f);
        Assert.Equal(new[] { "SOFT", "LUNG" }, presets.Select(p => p.Name));
        Assert.Equal(new WindowLevel(-600, 1500, VoiLutFunction.Sigmoid), presets[1].Value);
    }

    [Theory]
    [InlineData("MONOCHROME2", "INVERSE", true)]
    [InlineData("MONOCHROME1", "IDENTITY", false)]
    [InlineData("MONOCHROME1", "INVERSE", true)]
    [InlineData("MONOCHROME2", null, false)]
    public void Presentation_lut_shape_decides_the_polarity_when_present(string photometric, string? shape, bool inverted)
    {
        var ds = SyntheticDicom.MonoSlice(photometric: photometric);
        if (shape is not null) ds.AddOrUpdate(DicomTag.PresentationLUTShape, shape);
        Assert.Equal(inverted, Load(ds).InvertDisplay);
    }

    [Fact]
    public void Enhanced_multiframe_frames_use_their_own_rescale_and_window()
    {
        var ds = SyntheticDicom.Base("1.2.840.10008.5.1.4.1.1.2.1", "CT", null, null, null);
        SyntheticDicom.SetGrey16(ds, 2, 2, new ushort[] { 1024, 1024, 1024, 1024, 1000, 1000, 1000, 1000 }, signed: false, frames: 2);
        ds.AddOrUpdate(DicomTag.NumberOfFrames, "2");
        var shared = new DicomDataset();
        var transform = new DicomDataset { { DicomTag.RescaleSlope, "1" }, { DicomTag.RescaleIntercept, "-1024" }, { DicomTag.RescaleType, "HU" } };
        shared.Add(DicomTag.PixelValueTransformationSequence, transform);
        ds.Add(DicomTag.SharedFunctionalGroupsSequence, shared);
        DicomDataset Frame(string centre, string width) => new()
        {
            { DicomTag.FrameVOILUTSequence, new DicomDataset { { DicomTag.WindowCenter, centre }, { DicomTag.WindowWidth, width } } },
        };
        ds.Add(DicomTag.PerFrameFunctionalGroupsSequence, Frame("40", "400"), Frame("-600", "1500"));

        var first = Load(ds, 0);
        Assert.Equal(0, first.ValueAt(0, 0), 3);
        Assert.Equal("HU", first.Units);
        Assert.Equal(40, first.HeaderWindowCentre);
        var second = Load(ds, 1);
        Assert.Equal(-24, second.ValueAt(0, 0), 3);
        Assert.Equal(new WindowLevel(-600, 1500), WindowLevel.Default(second));
    }

    [Fact]
    public void Palette_colour_takes_its_colours_from_the_palette()
    {
        var ds = SyntheticDicom.MonoSlice(pixels: new[] { 0, 1, 2, 3 }, rows: 2, cols: 2, bitsStored: 8);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "PALETTE COLOR");
        ushort[] descriptor = { 4, 0, 16 };
        ds.Add(new DicomUnsignedShort(DicomTag.RedPaletteColorLookupTableDescriptor, descriptor));
        ds.Add(new DicomUnsignedShort(DicomTag.GreenPaletteColorLookupTableDescriptor, descriptor));
        ds.Add(new DicomUnsignedShort(DicomTag.BluePaletteColorLookupTableDescriptor, descriptor));
        ds.Add(new DicomOtherWord(DicomTag.RedPaletteColorLookupTableData, new ushort[] { 0xFF00, 0, 0, 0x8000 }));
        ds.Add(new DicomOtherWord(DicomTag.GreenPaletteColorLookupTableData, new ushort[] { 0, 0xFF00, 0, 0x8000 }));
        ds.Add(new DicomOtherWord(DicomTag.BluePaletteColorLookupTableData, new ushort[] { 0, 0, 0xFF00, 0x8000 }));
        var f = Load(ds);
        Assert.True(f.IsColour);
        Assert.Equal(new uint[] { 0xFF0000, 0x00FF00, 0x0000FF, 0x808080 }, f.Rgb);
        Assert.Equal(128, f.ValueAt(1, 1), 3);
    }

    [Fact]
    public void Segmented_palette_expands_discrete_and_linear_segments()
    {
        var entries = PaletteColour.Expand(new ushort[] { 0, 2, 0, 10, 1, 3, 40 }, 5);
        Assert.Equal(new ushort[] { 0, 10, 20, 30, 40 }, entries);
        Assert.Null(PaletteColour.Expand(new ushort[] { 2, 1, 0, 0 }, 1));
    }

    [Fact]
    public void Fast_header_reader_leaves_files_with_lut_sequences_to_fo_dicom()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.MonoSlice();
        ds.Add(DicomTag.VOILUTSequence, LutItem(new ushort[] { 4, 0, 8 }, new ushort[] { 0, 1, 2, 3 }));
        Assert.Null(FastHeaderReader.TryRead(Save(t, ds), decode: true, out _));
    }
}
