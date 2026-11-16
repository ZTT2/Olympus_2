using FellowOakDicom;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// Siemens' reconstruction block as a SOMATOM go.Top writes it. Only these were taken from one of the user's go.Top series
/// (2026-11-15, explicit VR little endian): the creator "SIEMENS CT EXAM IMAGE" in (0029,0010), the method at offset 0x11 (LO,
/// "SAFIRE2" padded to 8 bytes) and the strength at offset 0x43 (UL, 3). The image it is added to is synthetic.
/// </summary>
internal static class SiemensReconstructionFixture
{
    public const string Creator = "SIEMENS CT EXAM IMAGE";
    public const byte MethodOffset = 0x11;
    public const byte StrengthOffset = 0x43;
    public const string Method = "SAFIRE2";
    public const uint Strength = 3;

    /// <summary>The technique value both readers give for the block.</summary>
    public const string Expected = "SAFIRE2 3";

    /// <summary>A go.Top kernel, for the corner text.</summary>
    public const string Kernel = "Br40f";

    /// <summary>
    /// <paramref name="ds"/> with the Siemens block in creator slot <paramref name="block"/> (0x10 on the go.Top), and around it what must
    /// not be read or kept: another element of the same block, another Siemens creator whose block also has an element at offset 0x11,
    /// and a vendor block in another group. Without <paramref name="withMethod"/> the creator is there and the two elements are not, as
    /// on an FBP image (the go.Top's topogram).
    /// </summary>
    public static DicomDataset With(DicomDataset ds, byte block = 0x10, bool withMethod = true, bool withStrength = true, string method = Method)
    {
        ds.AddOrUpdate(DicomTag.ConvolutionKernel, Kernel);
        var other = (byte)(block == 0x10 ? 0x11 : 0x10);
        ds.Add(new DicomLongString(new DicomTag(0x0029, block), Creator));
        ds.Add(new DicomLongString(new DicomTag(0x0029, other), "SIEMENS CT EXAM EQUIPMENT"));
        ds.Add(new DicomLongString(new DicomTag(0x0029, Element(block, 0x10)), "same block, not kept"));
        if (withMethod) ds.Add(new DicomLongString(new DicomTag(0x0029, Element(block, MethodOffset)), method));
        if (withStrength) ds.Add(new DicomUnsignedLong(new DicomTag(0x0029, Element(block, StrengthOffset)), Strength));
        ds.Add(new DicomLongString(new DicomTag(0x0029, Element(other, MethodOffset)), "NOT A METHOD"));
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x0010), "ACME 1.0"));
        ds.Add(new DicomLongString(new DicomTag(0x0009, 0x1011), "vendor secret"));
        return ds;
    }

    /// <summary>The element number of <paramref name="offset"/> in block <paramref name="block"/>: (0029,1011) for 0x10 and 0x11.</summary>
    public static ushort Element(byte block, byte offset) => (ushort)(block << 8 | offset);
}
