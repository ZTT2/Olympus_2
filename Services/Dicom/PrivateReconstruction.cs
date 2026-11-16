using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// The reconstruction method and strength a scanner records in a private block (Siemens: "SAFIRE2" and 3), shown as the technique
/// value <see cref="TechniqueName"/> ("SAFIRE2 3"). A block is found by its private creator and the elements by their offset in that
/// block, in any block of the group, never by a fixed tag. Both header readers feed the same <see cref="Collector"/>, so they give the
/// same value by construction. Siemens' block today; Olympus's own simulation block (plan step 5.9g) becomes a second <see cref="Source"/>.
/// </summary>
internal static class PrivateReconstruction
{
    /// <summary>The technique name of the value (corner text, header summary, a saved series' <c>TechniqueJson</c>).</summary>
    public const string TechniqueName = "Reconstruction";

    /// <summary>A private block that holds a reconstruction method and strength: its group, creator and the two element offsets.</summary>
    public sealed record Source(ushort Group, string Creator, byte MethodOffset, byte StrengthOffset);

    /// <summary>
    /// Siemens CT: (0029,xx11) method (LO, e.g. "SAFIRE2") and (0029,xx43) strength (UL, e.g. 3) under the creator
    /// "SIEMENS CT EXAM IMAGE". Read from a SOMATOM go.Top series of the user's (2026-11-15); an FBP image (a topogram) has the
    /// creator without the two elements.
    /// </summary>
    public static readonly Source Siemens = new(0x0029, "SIEMENS CT EXAM IMAGE", 0x11, 0x43);

    /// <summary>
    /// Olympus's own simulation block (plan step 5.9g): (0033,xx11) the iterative profile (LO, e.g. "SAFIRE-style") and (0033,xx43) the
    /// strength (UL) under <see cref="SimulationMarkers.PrivateCreator"/>, written by <see cref="DicomSimulationWriter"/> next to the
    /// fingerprint at Siemens' offsets, so a simulated iterative image shows "SAFIRE-style 3" (step 5.9h, Olympus half).
    /// </summary>
    public static readonly Source Olympus = new(0x0033, SimulationMarkers.PrivateCreator, 0x11, 0x43);

    /// <summary>Every block the reader looks for (Siemens' first: a file met with both gives Siemens' value).</summary>
    public static readonly IReadOnlyList<Source> Sources = new[] { Siemens, Olympus };

    /// <summary>Highest element of a private creator slot, (gggg,00FF); block elements are above it.</summary>
    private const ushort LastCreatorElement = 0xFF;

    /// <summary>The source whose creator <paramref name="creator"/> names in a creator slot of <paramref name="group"/>; null for any other.</summary>
    public static Source? SourceOf(ushort group, string? creator)
    {
        var text = creator?.Trim();
        foreach (var source in Sources)
            if (source.Group == group && string.Equals(text, source.Creator, StringComparison.Ordinal)) return source;
        return null;
    }

    /// <summary>"SAFIRE2 3", the method alone when there is no strength, or null when there is no method.</summary>
    public static string? Text(string? method, string? strength) =>
        method is null ? null : strength is null ? method : method + " " + strength;

    /// <summary>The value in a data set read by fo-dicom (private elements included); null when no block holds a method.</summary>
    public static string? Of(DicomDataset ds)
    {
        Collector? collector = null;
        foreach (var item in ds)
            if (SimulationMarkers.IsCreatorSlot(item.Tag.Group, item.Tag.Element) && item is DicomElement creator && creator.ValueRepresentation == DicomVR.LO)
                (collector ??= new Collector()).NoteCreator(item.Tag.Group, item.Tag.Element, CreatorText(creator));
        if (collector is null) return null;
        foreach (var item in ds)
        {
            if (item is not DicomElement e || !collector.Wants(item.Tag.Group, item.Tag.Element)) continue;
            if (e.ValueRepresentation.IsString) collector.NoteElement(item.Tag.Group, item.Tag.Element, e.ValueRepresentation.Code, StringOf(e));
            else collector.NoteElement(item.Tag.Group, item.Tag.Element, e.ValueRepresentation.Code, e.Buffer.Data);
        }
        return collector.Result;
    }

    /// <summary>
    /// The creator element and the method and strength elements of every <paramref name="source"/> block in <paramref name="ds"/>
    /// (what the anonymiser keeps, D102). Empty when the block is not there.
    /// </summary>
    public static IReadOnlyList<DicomElement> ElementsOf(DicomDataset ds, Source source)
    {
        var blocks = new List<ushort>();
        var kept = new List<DicomElement>();
        foreach (var item in ds)
            if (item.Tag.Group == source.Group && SimulationMarkers.IsCreatorSlot(item.Tag.Group, item.Tag.Element) && item is DicomElement creator
                && creator.ValueRepresentation == DicomVR.LO && SourceOf(item.Tag.Group, CreatorText(creator)) == source)
            {
                blocks.Add(item.Tag.Element);
                kept.Add(creator);
            }
        if (blocks.Count == 0) return kept;
        foreach (var item in ds)
            if (item is DicomElement e && item.Tag.Group == source.Group && item.Tag.Element > LastCreatorElement
                && blocks.Contains((ushort)(item.Tag.Element >> 8))
                && (item.Tag.Element & 0xFF) is var offset && (offset == source.MethodOffset || offset == source.StrengthOffset))
                kept.Add(e);
        return kept;
    }

    /// <summary>The method of an element read by fo-dicom or built in memory (<see cref="MethodText(string, string?)"/>).</summary>
    public static string? MethodOf(DicomElement e) =>
        e.ValueRepresentation.IsString ? MethodText(e.ValueRepresentation.Code, StringOf(e)) : MethodText(e.ValueRepresentation.Code, e.Buffer.Data);

    /// <summary>True for a VR whose value is text (fo-dicom's own rule), so both readers treat the same elements as text.</summary>
    public static bool IsStringVr(string vr) => DicomVR.TryParse(vr, out var parsed) && parsed.IsString;

    /// <summary>The method from a text value (LO on the go.Top): plain printable ASCII, trimmed; null when empty or not plain ASCII.</summary>
    public static string? MethodText(string vr, string? text) => IsTextVr(vr) ? PrintableText(text) : null;

    /// <summary>The method from a binary value: only UN (a file whose VR was lost), read as plain printable ASCII.</summary>
    public static string? MethodText(string vr, ReadOnlySpan<byte> value) => vr == "UN" ? PrintableText(value) : null;

    /// <summary>The strength from a text value (IS, DS or a text VR), trimmed; null when empty or not plain ASCII.</summary>
    public static string? StrengthText(string vr, string? text) => IsTextVr(vr) || vr is "IS" or "DS" ? PrintableText(text) : null;

    /// <summary>
    /// The strength from a binary value (UL on the go.Top; US, SL, SS; UN of 2 or 4 bytes, or UN that reads as digits), little endian,
    /// in invariant digits. Null for anything else.
    /// </summary>
    public static string? StrengthText(string vr, ReadOnlySpan<byte> value)
    {
        switch (vr)
        {
            case "UL" when value.Length >= 4: return BinaryPrimitives.ReadUInt32LittleEndian(value).ToString(CultureInfo.InvariantCulture);
            case "US" when value.Length >= 2: return BinaryPrimitives.ReadUInt16LittleEndian(value).ToString(CultureInfo.InvariantCulture);
            case "SL" when value.Length >= 4: return BinaryPrimitives.ReadInt32LittleEndian(value).ToString(CultureInfo.InvariantCulture);
            case "SS" when value.Length >= 2: return BinaryPrimitives.ReadInt16LittleEndian(value).ToString(CultureInfo.InvariantCulture);
            case "UN":
                if (PrintableText(value) is { } text && IsNumberText(text)) return text;
                if (value.Length == 4) return BinaryPrimitives.ReadUInt32LittleEndian(value).ToString(CultureInfo.InvariantCulture);
                if (value.Length == 2) return BinaryPrimitives.ReadUInt16LittleEndian(value).ToString(CultureInfo.InvariantCulture);
                return null;
            default:
                return null;
        }
    }

    private static bool IsTextVr(string vr) => vr is "LO" or "SH" or "CS" or "ST" or "LT" or "UT";

    private static bool IsNumberText(string text)
    {
        foreach (var c in text)
            if (!char.IsAsciiDigit(c) && c is not ('.' or '-' or '+')) return false;
        return true;
    }

    /// <summary>The text of a creator slot (decoded by fo-dicom); null when empty.</summary>
    private static string? CreatorText(DicomElement creator) => creator.Count == 0 ? null : creator.Get<string>();

    /// <summary>The whole text value of a string element, as fo-dicom decodes it; null when empty.</summary>
    private static string? StringOf(DicomElement e) => e.Count == 0 ? null : e.Get<string>();

    /// <summary>The bytes as text when every one is printable ASCII (<see cref="PrintableText(string?)"/>).</summary>
    private static string? PrintableText(ReadOnlySpan<byte> value) => PrintableText(Encoding.Latin1.GetString(value));

    /// <summary>The text, padding NULs and spaces trimmed, when every character is printable ASCII; null otherwise or when empty.</summary>
    private static string? PrintableText(string? text)
    {
        var trimmed = text?.Trim('\0', ' ');
        if (string.IsNullOrEmpty(trimmed)) return null;
        foreach (var c in trimmed)
            if (c is < ' ' or > '~') return null;
        return trimmed;
    }

    /// <summary>
    /// Collects the value while elements are met: creator slots first (a file lists them before their block), then the block's
    /// elements. The first block, in the order met, that holds a method gives the value. Used by both header readers.
    /// </summary>
    public sealed class Collector
    {
        private readonly List<(ushort Group, byte Block, Source Source)> _blocks = new(2);
        private readonly List<(string? Method, string? Strength)> _values = new(2);

        /// <summary>A creator slot: remembers the block when the creator is one of <see cref="Sources"/>.</summary>
        public void NoteCreator(ushort group, ushort element, string? creator)
        {
            if (SourceOf(group, creator) is not { } source) return;
            _blocks.Add((group, (byte)element, source));
            _values.Add((null, null));
        }

        /// <summary>True when the element is the method or strength of a remembered block, so its value is worth reading.</summary>
        public bool Wants(ushort group, ushort element) => IndexOf(group, element) >= 0;

        /// <summary>A private element with a text value (decoded by fo-dicom, or plain ASCII read by the fast reader).</summary>
        public void NoteElement(ushort group, ushort element, string vr, string? text)
        {
            var i = IndexOf(group, element);
            if (i < 0) return;
            var isMethod = (byte)element == _blocks[i].Source.MethodOffset;
            Note(i, isMethod ? MethodText(vr, text) : null, isMethod ? null : StrengthText(vr, text));
        }

        /// <summary>A private element with a binary value (a number, or UN).</summary>
        public void NoteElement(ushort group, ushort element, string vr, ReadOnlySpan<byte> value)
        {
            var i = IndexOf(group, element);
            if (i < 0) return;
            var isMethod = (byte)element == _blocks[i].Source.MethodOffset;
            Note(i, isMethod ? MethodText(vr, value) : null, isMethod ? null : StrengthText(vr, value));
        }

        private void Note(int i, string? method, string? strength)
        {
            var (m, s) = _values[i];
            _values[i] = (m ?? method, s ?? strength);
        }

        /// <summary>The remembered block the element is the method or strength of; -1 for any other element.</summary>
        private int IndexOf(ushort group, ushort element)
        {
            if ((group & 1) == 0 || element <= LastCreatorElement) return -1;
            var block = (byte)(element >> 8);
            var offset = (byte)element;
            for (var i = 0; i < _blocks.Count; i++)
            {
                var (g, b, source) = _blocks[i];
                if (g == group && b == block && (offset == source.MethodOffset || offset == source.StrengthOffset)) return i;
            }
            return -1;
        }

        /// <summary>The value, or null when no block holds a method.</summary>
        public string? Result
        {
            get
            {
                foreach (var (method, strength) in _values)
                    if (Text(method, strength) is { } text) return text;
                return null;
            }
        }
    }
}
