using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// The <see cref="SyntheticDicom"/> builders that only tests call (RGB, multi-frame, ultrasound and undecodable slices), as static
/// extension members: tests still write <c>SyntheticDicom.RgbSlice()</c>. Moved out of the application unchanged (WP-61); they use the
/// internal <c>Base</c> and <c>SetGrey16</c> of the app's builder.
/// </summary>
public static class SyntheticDicomBuilders
{
    private const string UsMultiframeStorage = "1.2.840.10008.5.1.4.1.1.3.1";
    private const string SecondaryCapture = "1.2.840.10008.5.1.4.1.1.7";
    private const string UsImageStorage = "1.2.840.10008.5.1.4.1.1.6.1";

    extension(SyntheticDicom)
    {
        /// <summary>A small RGB secondary capture; pixel i has colour (i, 2i, 3i) mod 256.</summary>
        public static DicomDataset RgbSlice(int rows = 4, int cols = 4)
        {
            var ds = SyntheticDicom.Base(SecondaryCapture, "OT", null, null, null);
            ds.AddOrUpdate(DicomTag.Rows, (ushort)rows);
            ds.AddOrUpdate(DicomTag.Columns, (ushort)cols);
            ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
            ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
            ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
            ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
            ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)3);
            ds.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
            ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
            var bytes = new byte[rows * cols * 3];
            for (var i = 0; i < rows * cols; i++)
            {
                bytes[i * 3] = (byte)(i % 256);
                bytes[i * 3 + 1] = (byte)(2 * i % 256);
                bytes[i * 3 + 2] = (byte)(3 * i % 256);
            }
            var pd = DicomPixelData.Create(ds, true);
            pd.AddFrame(new MemoryByteBuffer(bytes));
            return ds;
        }

        /// <summary>A multi-frame greyscale object; every pixel of frame f has the value f × 10.</summary>
        public static DicomDataset MultiFrame(int frames, string modality = "US", int rows = 4, int cols = 4)
        {
            var ds = SyntheticDicom.Base(UsMultiframeStorage, modality, null, null, null);
            ds.AddOrUpdate(DicomTag.NumberOfFrames, frames.ToString(CultureInfo.InvariantCulture));
            var all = new ushort[rows * cols * frames];
            for (var f = 0; f < frames; f++)
            for (var i = 0; i < rows * cols; i++)
                all[f * rows * cols + i] = (ushort)(f * 10);
            SyntheticDicom.SetGrey16(ds, rows, cols, all, signed: false, frames: frames);
            return ds;
        }

        /// <summary>
        /// A 32 × 32 8-bit ultrasound image (every pixel 100). <paramref name="burnedIn"/> sets Burned In Annotation
        /// (omitted when null); <paramref name="withRegions"/> adds a Sequence of Ultrasound Regions covering x, y = 8…23.
        /// </summary>
        public static DicomDataset UltrasoundSlice(string? burnedIn, bool withRegions)
        {
            const int size = 32;
            var ds = SyntheticDicom.Base(UsImageStorage, "US", null, null, null);
            if (burnedIn is not null) ds.AddOrUpdate(DicomTag.BurnedInAnnotation, burnedIn);
            if (withRegions)
            {
                var region = new DicomDataset
                {
                    new DicomUnsignedLong(DicomTag.RegionLocationMinX0, 8u),
                    new DicomUnsignedLong(DicomTag.RegionLocationMinY0, 8u),
                    new DicomUnsignedLong(DicomTag.RegionLocationMaxX1, 23u),
                    new DicomUnsignedLong(DicomTag.RegionLocationMaxY1, 23u),
                };
                ds.AddOrUpdate(new DicomSequence(DicomTag.SequenceOfUltrasoundRegions, region));
            }
            ds.AddOrUpdate(DicomTag.Rows, (ushort)size);
            ds.AddOrUpdate(DicomTag.Columns, (ushort)size);
            ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
            ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
            ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
            ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
            ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
            ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
            var pd = DicomPixelData.Create(ds, true);
            pd.AddFrame(new MemoryByteBuffer(Enumerable.Repeat((byte)100, size * size).ToArray()));
            return ds;
        }

        /// <summary>
        /// A CT slice that declares JPEG 2000 compression but holds bytes no codec can decode.
        /// </summary>
        public static DicomDataset UndecodableSlice()
        {
            var ds = SyntheticDicom.Base(SyntheticDicom.CtImageStorage, "CT", null, null, DicomTransferSyntax.JPEG2000Lossless);
            ds.AddOrUpdate(DicomTag.Rows, (ushort)4);
            ds.AddOrUpdate(DicomTag.Columns, (ushort)4);
            ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
            ds.AddOrUpdate(DicomTag.BitsStored, (ushort)16);
            ds.AddOrUpdate(DicomTag.HighBit, (ushort)15);
            ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
            ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
            ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
            var pd = DicomPixelData.Create(ds, true);
            pd.AddFrame(new MemoryByteBuffer(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }));
            return ds;
        }
    }
}
