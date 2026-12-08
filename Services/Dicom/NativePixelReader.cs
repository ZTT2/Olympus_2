using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads one frame of uncompressed greyscale pixel data straight from its place in the file
/// (<see cref="DicomHeader.NativePixels"/>, found by the scan) and converts it to modality units in one pass.
/// It exists for speed: no second parse of the file and no call per pixel. It returns null for anything it
/// does not handle, and <see cref="DicomPixelLoader"/> then uses fo-dicom, which also reports the errors.
/// The values are the same as fo-dicom's for the same file (pinned by tests).
/// </summary>
internal static class NativePixelReader
{
    /// <param name="open">The file, when the caller already has it open (the header reader); else it is opened here.</param>
    public static float[]? TryRead(DicomHeader header, DicomImageInfo info, int frameIndex, Microsoft.Win32.SafeHandles.SafeFileHandle? open = null)
    {
        if (header.NativePixels is not { } p || !BitConverter.IsLittleEndian) return null;
        if (p.SamplesPerPixel != 1 || !info.Photometric.StartsWith("MONOCHROME", StringComparison.OrdinalIgnoreCase)) return null;
        if (p.BitsAllocated != 16 && !(p.BitsAllocated == 8 && !info.Signed)) return null;
        if (info.BitsStored < 1 || info.BitsStored > p.BitsAllocated || p.HighBit != info.BitsStored - 1) return null;
        if (info.Rows <= 0 || info.Columns <= 0) return null;
        if (info.ModalityLut is not null) return null;   // fo-dicom's path applies the table
        if (frameIndex < 0 || frameIndex >= Math.Max(1, header.FrameCount)) return null;

        var count = (long)info.Rows * info.Columns;
        var frameBytes = count * (p.BitsAllocated / 8);
        if (count > Array.MaxLength || frameBytes > Array.MaxLength || p.Length < frameBytes * (frameIndex + 1)) return null;

        var bytes = ArrayPool<byte>.Shared.Rent((int)frameBytes);
        try
        {
            var raw = bytes.AsSpan(0, (int)frameBytes);
            if (!ReadExactly(open, header.FilePath, p.Offset + frameBytes * frameIndex, raw)) return null;

            var values = GC.AllocateUninitializedArray<float>((int)count);
            var (slope, intercept) = info.RescaleOf(frameIndex);
            if (p.BitsAllocated == 8) ConvertBytes(raw, values, info.BitsStored, slope, intercept);
            else if (info.Signed) ConvertSigned(MemoryMarshal.Cast<byte, short>(raw), values, p.HighBit, slope, intercept);
            else ConvertUnsigned(MemoryMarshal.Cast<byte, ushort>(raw), values, info.BitsStored, slope, intercept);
            return values;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    private static bool ReadExactly(Microsoft.Win32.SafeHandles.SafeFileHandle? open, string path, long offset, Span<byte> into)
    {
        try
        {
            using var own = open is null ? File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.SequentialScan) : null;
            var handle = open ?? own!;
            var done = 0;
            while (done < into.Length)
            {
                var read = RandomAccess.Read(handle, into[done..], offset + done);
                if (read <= 0) return false;   // shorter than its header says: let fo-dicom report it
                done += read;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The arithmetic below is done in double and then narrowed, exactly as the fo-dicom path does, so both give
    // the same float for every pixel.

    private static void ConvertUnsigned(ReadOnlySpan<ushort> raw, Span<float> values, int bitsStored, double slope, double intercept)
    {
        var mask = bitsStored >= 16 ? 0xFFFF : (1 << bitsStored) - 1;
        for (var i = 0; i < values.Length; i++)
            values[i] = (float)((raw[i] & mask) * slope + intercept);
    }

    private static void ConvertSigned(ReadOnlySpan<short> raw, Span<float> values, int highBit, double slope, double intercept)
    {
        if (highBit >= 15)
        {
            for (var i = 0; i < values.Length; i++)
                values[i] = (float)(raw[i] * slope + intercept);
            return;
        }

        // Fewer bits stored than allocated: the bits above the sign bit are not part of the value, so the sign
        // bit is moved to the top and brought back down (sign extension).
        var shift = 15 - highBit;
        for (var i = 0; i < values.Length; i++)
        {
            var value = (short)(raw[i] << shift) >> shift;
            values[i] = (float)(value * slope + intercept);
        }
    }

    private static void ConvertBytes(ReadOnlySpan<byte> raw, Span<float> values, int bitsStored, double slope, double intercept)
    {
        var mask = bitsStored >= 8 ? 0xFF : (1 << bitsStored) - 1;
        for (var i = 0; i < values.Length; i++)
            values[i] = (float)((raw[i] & mask) * slope + intercept);
    }
}
