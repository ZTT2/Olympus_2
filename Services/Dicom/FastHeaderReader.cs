using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FellowOakDicom;
using FellowOakDicom.IO.Buffer;
using Microsoft.Win32.SafeHandles;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads the header of an ordinary image file several times faster than fo-dicom's reader: one open, one read
/// of the start of the file, a walk over the elements up to the pixel data. The elements it finds are put in
/// an fo-dicom data set and handed to the same code that builds a <see cref="DicomHeader"/> from a file read by
/// fo-dicom, so the values are the same by construction (and pinned by tests).
///
/// It only handles what it is sure of: a Part 10 image file whose data set is explicit VR little endian (which
/// covers every compressed syntax too), plain ASCII text, and none of the sequences the header is built from.
/// For anything else it returns null and fo-dicom reads the file, as before.
///
/// Simulation markers: it sees every marker in a plain element (Synthetic Data, Image Type, Patient Name and ID, Manufacturer, Device
/// Serial Number) and the private creator slot (explicit VR LO only). It does not read sequence items: a Contributing Equipment Sequence
/// whose bytes contain "Olympus simulation" sends the file to fo-dicom. Implicit VR files never take this path (fo-dicom reads them in
/// full and sees every marker, the private creator included).
///
/// Private reconstruction (Siemens' method and strength, <see cref="PrivateReconstruction"/>): the creator slots and the two elements are
/// fed to the same collector fo-dicom's data set is read with, and the value is handed over out of band; private elements still never
/// go into the data set.
/// </summary>
internal static class FastHeaderReader
{
    private const int FirstRead = 64 * 1024;
    private const int LargestHeader = 4 * 1024 * 1024;
    private const uint Undefined = 0xFFFFFFFF;
    private const uint PixelData = 0x7FE00010;

    private const string ImplicitLittleEndian = "1.2.840.10008.1.2";
    private const string ExplicitBigEndian = "1.2.840.10008.1.2.2";
    private const string Deflated = "1.2.840.10008.1.2.1.99";

    private const int Ok = 0;
    private const int NeedMoreData = -1;
    private const int Malformed = -2;

    /// <summary>Sequences the header is built from: a file that has one is read by fo-dicom.</summary>
    private static readonly HashSet<uint> NeededSequences = new()
    {
        0x00540016,   // Radiopharmaceutical Information Sequence
        0x0040A043,   // Concept Name Code Sequence (structured reports)
        0x00283000,   // Modality LUT Sequence
        0x00283010,   // VOI LUT Sequence
        0x52009229,   // Shared Functional Groups Sequence (enhanced multi-frame rescale and window)
        0x52009230,   // Per-frame Functional Groups Sequence
    };

    /// <summary>
    /// Contributing Equipment Sequence: its items are not read here, so when its bytes contain the simulation manufacturer text the file
    /// goes to fo-dicom, whose <see cref="SimulationMarkers.IsSimulated"/> checks the items exactly.
    /// </summary>
    private const uint ContributingEquipmentSequence = 0x0018A001;

    private static readonly byte[] SimulationManufacturerBytes = Encoding.ASCII.GetBytes(SimulationMarkers.Manufacturer.ToLowerInvariant());

    /// <summary>
    /// True when <paramref name="data"/> holds the simulation manufacturer text in any ASCII letter case, as
    /// <see cref="SimulationMarkers.IsSimulated"/> compares it. A stray match only sends the file to fo-dicom.
    /// </summary>
    private static bool HasSimulationText(ReadOnlySpan<byte> data)
    {
        var needle = SimulationManufacturerBytes;
        for (var i = 0; i + needle.Length <= data.Length; i++)
        {
            var j = 0;
            while (j < needle.Length && (data[i + j] | 0x20) == needle[j]) j++;
            if (j == needle.Length) return true;
        }

        return false;
    }

    /// <summary>
    /// The header of the image file at <paramref name="path"/>, or null when fo-dicom must read it. With
    /// <paramref name="decode"/>, a single-frame image whose pixels need no codec is also decoded, through the
    /// handle that is already open.
    /// </summary>
    public static DicomHeader? TryRead(string path, bool decode, out ImageFrame? frame)
    {
        frame = null;
        byte[]? rented = null;
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.SequentialScan);
            var fileLength = RandomAccess.GetLength(handle);
            if (fileLength < 140) return null;

            var wanted = (int)Math.Min(fileLength, FirstRead);
            rented = ArrayPool<byte>.Shared.Rent(wanted);
            var loaded = Fill(handle, rented, 0, wanted);
            var parsed = Parse(rented.AsSpan(0, loaded), fileLength);
            if (parsed.NeedMore && fileLength > loaded)
            {
                // A long header (large private elements, an icon image): read more of the file, once.
                wanted = (int)Math.Min(fileLength, LargestHeader);
                var bigger = ArrayPool<byte>.Shared.Rent(wanted);
                rented.AsSpan(0, loaded).CopyTo(bigger);
                ArrayPool<byte>.Shared.Return(rented);
                rented = bigger;
                loaded += Fill(handle, rented, loaded, wanted - loaded);
                parsed = Parse(rented.AsSpan(0, loaded), fileLength);
            }
            if (parsed.Items is null || parsed.Syntax is null) return null;

            var header = DicomFileReader.BuildHeader(path, new DicomDataset().NotValidated().Add(parsed.Items), parsed.MetaSopClass, parsed.Syntax,
                hasPixelData: true, parsed.PixelOffset, parsed.PixelLength, parsed.SimulationCreator, parsed.Reconstruction);
            if (header.Kind != "Image" || header.Image is not { } info) return null;   // reports and the like: fo-dicom decides

            if (decode && header.FrameCount == 1) frame = DicomPixelLoader.TryLoadFast(header, info, handle);
            return header;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DicomException or FormatException
                                      or ArgumentException or InvalidOperationException or OverflowException)
        {
            // Whatever surprised this reader, fo-dicom gets the file and gives the answer it always gave.
            frame = null;
            return null;
        }
        finally
        {
            if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static int Fill(SafeFileHandle handle, byte[] into, int from, int count)
    {
        var done = 0;
        while (done < count)
        {
            var read = RandomAccess.Read(handle, into.AsSpan(from + done, count - done), from + done);
            if (read <= 0) break;
            done += read;
        }
        return done;
    }

    private readonly record struct Parsed(List<DicomItem>? Items, DicomTransferSyntax? Syntax, string? MetaSopClass,
        long PixelOffset, long PixelLength, bool NeedMore, bool SimulationCreator = false, string? Reconstruction = null);

    private static readonly Parsed GiveUp = default;
    private static readonly Parsed More = new(null, null, null, 0, 0, NeedMore: true);

    private static Parsed Parse(ReadOnlySpan<byte> data, long fileLength)
    {
        if (data.Length < 140 || data[128] != 'D' || data[129] != 'I' || data[130] != 'C' || data[131] != 'M') return GiveUp;

        // File meta information: always explicit VR little endian, group 0002.
        var pos = 132;
        string? transferSyntax = null, metaSopClass = null;
        while (true)
        {
            if (pos + 8 > data.Length) return More;
            if (BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]) != 0x0002) break;
            switch (Element(data, pos, out var tag, out _, out var start, out var length))
            {
                case NeedMoreData: return More;
                case Malformed: return GiveUp;
            }
            if (length == Undefined) return GiveUp;
            if ((long)start + length > data.Length) return More;
            if (tag == 0x00020010) transferSyntax = Ascii(data.Slice(start, (int)length));
            else if (tag == 0x00020002) metaSopClass = Ascii(data.Slice(start, (int)length));
            pos = start + (int)length;
        }
        if (transferSyntax is null or ImplicitLittleEndian or ExplicitBigEndian or Deflated) return GiveUp;
        if (string.IsNullOrEmpty(metaSopClass)) metaSopClass = null;
        var syntax = DicomTransferSyntax.Parse(transferSyntax);

        var items = new List<DicomItem>(96);
        var simulationCreator = false;
        PrivateReconstruction.Collector? reconstruction = null;
        while (true)
        {
            // Running off the end of the file without meeting pixel data: not an ordinary image.
            if (pos + 8 > data.Length) return pos + 8 > fileLength ? GiveUp : More;
            switch (Element(data, pos, out var tag, out var vr, out var start, out var length))
            {
                case NeedMoreData: return data.Length >= fileLength ? GiveUp : More;
                case Malformed: return GiveUp;
            }

            if (tag == PixelData)
                return new Parsed(items, syntax, metaSopClass, start, length == Undefined ? -1 : length, NeedMore: false, simulationCreator,
                    reconstruction?.Result);
            if (tag >> 16 >= 0x7FE0 || tag >> 16 == 0xFFFE) return GiveUp;   // float pixel data, or a stray item tag

            if (length == Undefined)
            {
                if (NeededSequences.Contains(tag)) return GiveUp;
                var after = SkipUndefined(data, start, 0);
                if (after == NeedMoreData) return data.Length >= fileLength ? GiveUp : More;
                if (after < 0) return GiveUp;
                if (tag == ContributingEquipmentSequence && HasSimulationText(data[start..after])) return GiveUp;
                pos = after;
                continue;
            }

            if ((long)start + length > fileLength) return GiveUp;
            if ((long)start + length > data.Length) return More;
            pos = start + (int)length;
            if (vr == Vr('S', 'Q'))
            {
                if (NeededSequences.Contains(tag)) return GiveUp;
                if (tag == ContributingEquipmentSequence && HasSimulationText(data.Slice(start, (int)length))) return GiveUp;
                continue;
            }

            var group = (ushort)(tag >> 16);
            // Private elements are never read into the header, except to learn whether the simulation block is there and what
            // reconstruction a private block records (out of band, see the class comment).
            if (vr == Vr('L', 'O') && SimulationMarkers.IsCreatorSlot(group, (ushort)tag))
            {
                var creator = Ascii(data.Slice(start, (int)length));
                if (SimulationMarkers.IsSimulationCreator(creator)) simulationCreator = true;
                if (PrivateReconstruction.SourceOf(group, creator) is not null) (reconstruction ??= new PrivateReconstruction.Collector()).NoteCreator(group, (ushort)tag, creator);
            }
            else if (reconstruction is not null && reconstruction.Wants(group, (ushort)tag))
            {
                var code = VrCode(vr);
                var value = data.Slice(start, (int)length);
                if (!PrivateReconstruction.IsStringVr(code)) reconstruction.NoteElement(group, (ushort)tag, code, value);
                else if (PlainText(value)) reconstruction.NoteElement(group, (ushort)tag, code, Ascii(value));
                else return GiveUp;   // text in another character set: fo-dicom decodes it
            }
            if ((group & 1) == 1 || (tag & 0xFFFF) == 0) continue;   // private elements and group lengths are never read
            var item = Create(new DicomTag(group, (ushort)tag), vr, data.Slice(start, (int)length), out var unsure);
            if (unsure) return GiveUp;
            if (item is not null) items.Add(item);
        }
    }

    /// <summary>
    /// One explicit-VR element header at <paramref name="pos"/>: its tag, VR, where its value starts and how long
    /// the value is. Returns <see cref="Ok"/>, <see cref="NeedMoreData"/> or <see cref="Malformed"/>.
    /// </summary>
    private static int Element(ReadOnlySpan<byte> data, int pos, out uint tag, out ushort vr, out int start, out uint length)
    {
        tag = 0; vr = 0; start = 0; length = 0;
        if (pos + 8 > data.Length) return NeedMoreData;
        tag = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]) << 16) | BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 2)..]);
        if (data[pos + 4] is < (byte)'A' or > (byte)'Z' || data[pos + 5] is < (byte)'A' or > (byte)'Z') return Malformed;   // not explicit VR
        vr = (ushort)(data[pos + 4] << 8 | data[pos + 5]);
        if (LongForm(vr))
        {
            if (pos + 12 > data.Length) return NeedMoreData;
            length = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]);
            start = pos + 12;
        }
        else
        {
            length = BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 6)..]);
            start = pos + 8;
        }
        return Ok;
    }

    private static ushort Vr(char a, char b) => (ushort)(a << 8 | b);

    private static string VrCode(ushort vr) => new(new[] { (char)(vr >> 8), (char)(vr & 0xFF) });

    private static bool LongForm(ushort vr) =>
        vr == Vr('O', 'B') || vr == Vr('O', 'W') || vr == Vr('O', 'F') || vr == Vr('O', 'D') || vr == Vr('O', 'L') || vr == Vr('O', 'V')
        || vr == Vr('S', 'Q') || vr == Vr('U', 'N') || vr == Vr('U', 'T') || vr == Vr('U', 'C') || vr == Vr('U', 'R')
        || vr == Vr('S', 'V') || vr == Vr('U', 'V');

    /// <summary>
    /// The position after a sequence (or other value) of undefined length whose content starts at
    /// <paramref name="pos"/>: its items are walked to the sequence delimiter. <see cref="NeedMoreData"/> or
    /// <see cref="Malformed"/> when the data runs out or makes no sense.
    /// </summary>
    private static int SkipUndefined(ReadOnlySpan<byte> data, int pos, int depth)
    {
        if (depth > 16) return Malformed;
        while (true)
        {
            if (pos + 8 > data.Length) return NeedMoreData;
            var group = BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]);
            var element = BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 2)..]);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
            if (group != 0xFFFE) return Malformed;
            pos += 8;
            if (element == 0xE0DD) return pos;                 // sequence delimiter
            if (element != 0xE000) return Malformed;           // must be an item
            if (length != Undefined)
            {
                if ((long)pos + length > data.Length) return NeedMoreData;
                pos += (int)length;
                continue;
            }

            // An item of undefined length: walk its elements to the item delimiter.
            while (true)
            {
                if (pos + 8 > data.Length) return NeedMoreData;
                if (BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]) == 0xFFFE)
                {
                    if (BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 2)..]) != 0xE00D) return Malformed;
                    pos += 8;
                    break;
                }
                var status = Element(data, pos, out _, out _, out var start, out var inner);
                if (status != Ok) return status;
                if (inner == Undefined)
                {
                    pos = SkipUndefined(data, start, depth + 1);
                    if (pos < 0) return pos;
                }
                else
                {
                    if ((long)start + inner > data.Length) return NeedMoreData;
                    pos = start + (int)inner;
                }
            }
        }
    }

    /// <summary>Text elements are only made from plain ASCII bytes, so this is the only encoding needed.</summary>
    private static readonly Encoding[] Ascii7 = { Encoding.ASCII };

    private static string Ascii(ReadOnlySpan<byte> value) => Encoding.ASCII.GetString(value).TrimEnd('\0', ' ');

    /// <summary>
    /// The fo-dicom element for one value, or null for a value the header never reads (binary, long text).
    /// <paramref name="unsure"/> is set when fo-dicom must read the file instead: text that is not plain ASCII
    /// needs the file's character set, and a value representation this reader does not know.
    /// </summary>
    private static DicomItem? Create(DicomTag tag, ushort vr, ReadOnlySpan<byte> value, out bool unsure)
    {
        unsure = false;
        var buffer = value.Length == 0 ? EmptyBuffer.Value : new MemoryByteBuffer(value.ToArray());
        switch ((char)(vr >> 8), (char)(vr & 0xFF))
        {
            case ('C', 'S'): return new DicomCodeString(tag, buffer);
            case ('D', 'S'): return new DicomDecimalString(tag, buffer);
            case ('I', 'S'): return new DicomIntegerString(tag, buffer);
            case ('U', 'I'): return new DicomUniqueIdentifier(tag, buffer);
            case ('D', 'A'): return new DicomDate(tag, buffer);
            case ('T', 'M'): return new DicomTime(tag, buffer);
            case ('D', 'T'): return new DicomDateTime(tag, buffer);
            case ('A', 'S'): return new DicomAgeString(tag, buffer);
            case ('A', 'E'): return new DicomApplicationEntity(tag, buffer);
            case ('U', 'S'): return new DicomUnsignedShort(tag, buffer);
            case ('S', 'S'): return new DicomSignedShort(tag, buffer);
            case ('U', 'L'): return new DicomUnsignedLong(tag, buffer);
            case ('S', 'L'): return new DicomSignedLong(tag, buffer);
            case ('F', 'L'): return new DicomFloatingPointSingle(tag, buffer);
            case ('F', 'D'): return new DicomFloatingPointDouble(tag, buffer);
            case ('L', 'O'): unsure = !PlainText(value); return unsure ? null : new DicomLongString(tag, Ascii7, buffer);
            case ('S', 'H'): unsure = !PlainText(value); return unsure ? null : new DicomShortString(tag, Ascii7, buffer);
            case ('P', 'N'): unsure = !PlainText(value); return unsure ? null : new DicomPersonName(tag, Ascii7, buffer);
            case ('L', 'T') or ('S', 'T') or ('U', 'T') or ('U', 'C') or ('U', 'R'):
            case ('O', 'B') or ('O', 'W') or ('O', 'F') or ('O', 'D') or ('O', 'L') or ('O', 'V'):
            case ('A', 'T') or ('S', 'V') or ('U', 'V'):
                return null;
            default:
                unsure = true;   // UN on a standard element, or a VR newer than this reader
                return null;
        }
    }

    /// <summary>True when every byte is plain ASCII (no other character set, no ISO 2022 escape).</summary>
    private static bool PlainText(ReadOnlySpan<byte> value)
    {
        foreach (var b in value)
            if (b >= 0x80 || b == 0x1B) return false;
        return true;
    }
}
