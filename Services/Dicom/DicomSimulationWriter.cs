using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus.Simulation.Physics.Ct;

namespace Olympus_2.Services.Dicom;

/// <summary>What to write: a reconstructed volume, how it was made and where the files go.</summary>
public sealed record SimulationDicomRequest(
    CtImageVolume Volume,
    string UnitModelName,
    double Kv,
    double Mas,
    string Kernel,
    string PatientPosition,
    string StudyDescription,
    string SeriesDescription,
    string FingerprintJson,
    string OutputFolder)
{
    /// <summary>Study date and time (UTC); null means now.</summary>
    public DateTime? StudyDateTimeUtc { get; init; }

    /// <summary>Dose and acquisition fields for every slice (plan 5.4b); null writes none of them.</summary>
    public SimulationDoseInfo? Dose { get; init; }

    /// <summary>
    /// Image Comments (0020,4000) for every slice, ASCII; null or blank writes none. A limited Siemens-style kernel puts its note here
    /// (plan step 5.7e), e.g. "Br69 limited to MTF50 7.5 of 8.7 lp/cm".
    /// </summary>
    public string? ImageComments { get; init; }

    /// <summary>The iterative reconstruction (method, profile, strength) for the Olympus private block (plan step 5.9g); null for FBP and OS-SART.</summary>
    public SimulationReconstructionInfo? Reconstruction { get; init; }

    /// <summary>
    /// The study's stored Uid. When set, the study-level identifiers (Study Instance UID, Frame of Reference UID, Patient ID, Device
    /// Serial Number) are derived from it, so every series of one simulated study (its acquisition and each Reconstruct…) shares them;
    /// null mints fresh random ones. The Series Instance UID is new for every series either way.
    /// </summary>
    public string? StudyKey { get; init; }

    /// <summary>Series Number (0020,0011): the series' ordinal within the study (1 for the acquisition's).</summary>
    public int SeriesNumber { get; init; } = 1;

    /// <summary>
    /// A reformatted series' geometry (D256): each slice's first-pixel centre and the row and column directions (scanner frame, LPS).
    /// Null for an axial series, which takes its geometry from the volume. With it, Image Type value 3 is REFORMATTED and Slice Location
    /// is each slice's position along the plane's normal (the volume's <see cref="CtImageVolume.SliceCentresZMm"/>).
    /// </summary>
    public CtReformatGeometry? Reformat { get; init; }
}

/// <summary>The geometry of a reformatted series as the writer needs it (D256).</summary>
public sealed record CtReformatGeometry(IReadOnlyList<Olympus.Simulation.Geometry.Vec3> FirstPixelCentresMm, Olympus.Simulation.Geometry.Vec3 RowDirection,
    Olympus.Simulation.Geometry.Vec3 ColumnDirection)
{
    /// <summary>The geometry of <paramref name="reformat"/>.</summary>
    public static CtReformatGeometry Of(CtReformat reformat)
    {
        ArgumentNullException.ThrowIfNull(reformat);
        return new(reformat.FirstPixelCentresMm, reformat.Plane.RowDirection, reformat.Plane.ColumnDirection);
    }
}

/// <summary>
/// An iterative reconstruction as the Olympus private block records it (plan step 5.9g), in the block of the fingerprint (creator
/// "OLYMPUS SIMULATION", group 0033) at the offsets Siemens uses in its own block, so the reader finds both the same way: the profile at
/// (0033,xx11) (LO, "SAFIRE-style", what the corner shows, as Siemens' "SAFIRE2"), the method family at (0033,xx12) (LO) and the strength
/// at (0033,xx43) (UL). ASCII.
/// </summary>
/// <param name="Method">The method family, e.g. "Siemens-style iterative".</param>
/// <param name="Profile">The profile's display name, e.g. "SAFIRE-style".</param>
/// <param name="Strength">Strength 1–5.</param>
public sealed record SimulationReconstructionInfo(string Method, string Profile, int Strength);

/// <summary>
/// Dose and acquisition fields of a simulated series, each written only when set: CTDIvol (0018,9345) with its CTDI Phantom Type Code
/// Sequence (0018,9346: DCM 113690 IEC Head / 113691 IEC Body Dosimetry Phantom, CID 4052), X-Ray Tube Current (0018,1151, mA),
/// Exposure Time (0018,1150, ms), Single and Total Collimation Width (0018,9306 / 0018,9307, mm) and Spiral Pitch Factor (0018,9311).
/// Spiral Pitch Factor is for helical scans only: an axial series leaves it out (0 would read as a stationary or a broken value), so
/// <see cref="SpiralPitchFactor"/> stays null there.
/// </summary>
public sealed record SimulationDoseInfo
{
    /// <summary>CTDIvol and the phantom it refers to.</summary>
    public CtdiVolume? CtdiVol { get; init; }

    /// <summary>Tube current, mA.</summary>
    public double? TubeCurrentMa { get; init; }

    /// <summary>Exposure time, ms.</summary>
    public double? ExposureTimeMs { get; init; }

    /// <summary>Width of one detector row at the isocentre (N in N × T: T), mm.</summary>
    public double? SingleCollimationWidthMm { get; init; }

    /// <summary>Total nominal collimation N × T at the isocentre, mm.</summary>
    public double? TotalCollimationWidthMm { get; init; }

    /// <summary>Table feed per rotation / total collimation, helical scans only (null for axial).</summary>
    public double? SpiralPitchFactor { get; init; }
}

/// <summary>The files written and the identifiers generated for them.</summary>
public sealed record SimulationDicomResult(string Folder, IReadOnlyList<string> Files, string StudyUid, string SeriesUid, string PatientId, string DeviceSerial);

/// <summary>
/// Writes a <see cref="CtImageVolume"/> as a CT Image Storage series, one file per slice, a slice at a time. The ONLY
/// class that writes the simulation markers (<see cref="SimulationMarkers"/>; phantom-simulation plan, section 2.7):
/// Synthetic Data = YES, Image Type DERIVED\SECONDARY\AXIAL\SIMULATED (the CT Image IOD requires value 3 AXIAL or LOCALIZER;
/// SIMULATED is value 4), patient SIMULATED^PHANTOM / OLYMPUS-SIM-xxxxxxxx,
/// manufacturer "Olympus simulation", a SIM- device serial, a Contributing Equipment Sequence, fresh 2.25. UIDs, the
/// burned-in band and a private block (creator "OLYMPUS SIMULATION") with the study fingerprint JSON.
/// </summary>
/// <remarks>
/// Pixels are unsigned 16-bit (Pixel Representation 0, 16 bits stored) with Rescale Slope 1 and Rescale Intercept -1024,
/// so stored = HU + 1024 rounded and clamped to 0..65535 (HU below -1024 are clipped). The first
/// <see cref="BurnedInBandRows"/> rows of every slice are overwritten by the burned-in band: full-width stored value
/// <see cref="BandStoredValue"/> (4095, HU 3071, the top of the usual 12-bit CT range, so a min/max auto-window is not
/// stretched to 64 511 HU) with the word SIMULATED in stored value 0, 5x7 letters, a 6-pixel pitch, starting at column <see cref="BandTextColumn"/>
/// and clipped at the right edge. Burned In Annotation (0028,0301) is YES. Images need at least
/// <see cref="MinimumSize"/> rows and columns.
/// </remarks>
public static class DicomSimulationWriter
{
    /// <summary>Rows at the top of each slice taken by the burned-in band (7 rows of letters with 1 row above and 1 below).</summary>
    public const int BurnedInBandRows = 9;

    /// <summary>Column of the first letter's left edge.</summary>
    public const int BandTextColumn = 2;

    /// <summary>Smallest image the band fits on, rows and columns.</summary>
    public const int MinimumSize = 12;

    /// <summary>Rescale intercept: stored 0 is -1024 HU (the usual CT convention).</summary>
    public const double RescaleInterceptHu = -1024;

    /// <summary>Default window centre and width, HU (a soft-tissue window).</summary>
    public const double DefaultWindowCentreHu = 40, DefaultWindowWidthHu = 400;

    public const string PrivateBlockCreator = SimulationMarkers.PrivateCreator;

    /// <summary>The fingerprint JSON element, in private block (0033,10xx).</summary>
    public static readonly DicomTag FingerprintTag = new(0x0033, 0x1001);

    /// <summary>The iterative profile shown in the corner, e.g. "SAFIRE-style" (LO; Siemens' method offset 0x11 in its block).</summary>
    public static readonly DicomTag ReconstructionProfileTag = new(0x0033, 0x1011);

    /// <summary>The iterative method family (LO).</summary>
    public static readonly DicomTag ReconstructionMethodTag = new(0x0033, 0x1012);

    /// <summary>The iterative strength (UL; Siemens' strength offset 0x43 in its block).</summary>
    public static readonly DicomTag ReconstructionStrengthTag = new(0x0033, 0x1043);

    private const string CtImageStorage = "1.2.840.10008.5.1.4.1.1.2";
    private const int GlyphRows = 7, GlyphColumns = 5, GlyphPitch = 6;
    private const ushort Saturated = ushort.MaxValue;

    /// <summary>Stored value of the burned-in band: 4095 (HU 3071 with the -1024 intercept), the top of the 12-bit CT range.</summary>
    public const ushort BandStoredValue = 4095;

    /// <summary>Value 3 of Image Type: the CT Image IOD (C.8.2.1.1.1) requires AXIAL or LOCALIZER.</summary>
    private const string ImageTypeAxial = "AXIAL";

    /// <summary>
    /// Value 3 of a reformatted series (D256): REFORMATTED, as scanners write their multiplanar reformats (the CT Image IOD's defined terms
    /// are AXIAL and LOCALIZER; readers take the plane from Image Orientation (Patient)).
    /// </summary>
    private const string ImageTypeReformatted = "REFORMATTED";
    private static readonly string[] PatientPositions = { "HFS", "HFP", "HFDR", "HFDL", "FFS", "FFP", "FFDR", "FFDL" };

    /// <summary>5x7 glyphs of SIMULATED, one string of 7 row bit-patterns ('1' = ink) per letter.</summary>
    private static readonly string[][] Glyphs =
    {
        new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },   // S
        new[] { "01110", "00100", "00100", "00100", "00100", "00100", "01110" },   // I
        new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },   // M
        new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" },   // U
        new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },   // L
        new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },   // A
        new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },   // T
        new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },   // E
        new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" },   // D
    };

    /// <summary>Writes the series into <see cref="SimulationDicomRequest.OutputFolder"/> (created; it must be empty if it exists).</summary>
    public static async Task<SimulationDicomResult> WriteAsync(SimulationDicomRequest r, IProgress<int>? slicesDone, CancellationToken ct)
    {
        Validate(r);
        r = WithDicomNames(r);
        DicomSetup.EnsureInitialised();
        var v = r.Volume;
        Directory.CreateDirectory(r.OutputFolder);
        if (Directory.EnumerateFileSystemEntries(r.OutputFolder).Any())
            throw new IOException("The output folder is not empty; simulated images are never mixed with other files: " + r.OutputFolder);

        var ids = IdentifiersFor(r.StudyKey);
        var when = r.StudyDateTimeUtc ?? DateTime.UtcNow;
        var files = new List<string>();
        for (var i = 0; i < v.SliceCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            var ds = BuildSlice(r, ids, when, i);
            var path = Path.Combine(r.OutputFolder, (i + 1).ToString("0000", CultureInfo.InvariantCulture) + ".dcm");
            await new DicomFile(ds).SaveAsync(path).ConfigureAwait(false);
            files.Add(path);
            slicesDone?.Report(i + 1);
        }
        return new SimulationDicomResult(r.OutputFolder, files, ids.Study, ids.Series, ids.PatientId, ids.Serial);
    }

    private sealed record Identifiers(string Study, string Series, string FrameOfReference, string PatientId, string Serial);

    /// <summary>
    /// The identifiers of one series: new random ones, or (with <paramref name="studyKey"/>) the study-level ones derived from it by
    /// SHA-256 with a fixed label each, the same on every write; the Series Instance UID is always new.
    /// </summary>
    private static Identifiers IdentifiersFor(string? studyKey)
    {
        if (string.IsNullOrEmpty(studyKey))
        {
            var random = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            return new Identifiers(Uid(), Uid(), Uid(), SimulationMarkers.PatientIdPrefix + random, SimulationMarkers.SerialPrefix + random);
        }
        byte[] Hash(string label) => System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(studyKey + "|" + label));
        string Derived(string label) => "2.25." + new System.Numerics.BigInteger(Hash(label).AsSpan(0, 16), isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture);
        var shortId = Convert.ToHexString(Hash("id"), 0, 4);   // 8 upper-case hex characters, like the random one
        return new Identifiers(Derived("study"), Uid(), Derived("frame-of-reference"), SimulationMarkers.PatientIdPrefix + shortId, SimulationMarkers.SerialPrefix + shortId);
    }

    private static string Uid() => DicomUIDGenerator.GenerateDerivedFromUUID().UID;   // 2.25.<uuid as a decimal integer>

    private static void Validate(SimulationDicomRequest r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var v = r.Volume;
        if (v.SliceCount < 1) throw new ArgumentException("The volume has no slices.", nameof(r));
        if (v.Columns < MinimumSize || v.Rows < MinimumSize || v.Columns > ushort.MaxValue || v.Rows > ushort.MaxValue)
            throw new ArgumentException($"Images must be {MinimumSize} to {ushort.MaxValue} pixels in each direction.", nameof(r));
        if ((long)v.Columns * v.Rows * v.SliceCount != v.Hu.LongLength) throw new ArgumentException("The pixel count does not match the volume size.", nameof(r));
        if (r.Reformat is { } reformat && reformat.FirstPixelCentresMm.Count != v.SliceCount)
            throw new ArgumentException("A reformat needs one first-pixel position per slice.", nameof(r));
        if (!PatientPositions.Contains(r.PatientPosition)) throw new ArgumentException("Unknown patient position: " + r.PatientPosition, nameof(r));
        if (string.IsNullOrWhiteSpace(r.OutputFolder)) throw new ArgumentException("No output folder.", nameof(r));
        // The writer sets no Specific Character Set, so the kernel name and the comments must be ASCII (the default repertoire).
        if (!IsAscii(r.Kernel) || r.Kernel.Length > MaxShortStringLength)
            throw new ArgumentException($"The kernel name must be ASCII and at most {MaxShortStringLength} characters (SH): {r.Kernel}", nameof(r));
        if (r.ImageComments is { } comments && !IsAscii(comments)) throw new ArgumentException("Image Comments must be ASCII: " + comments, nameof(r));
        if (r.Reconstruction is { } recon && (!IsAscii(recon.Profile) || !IsAscii(recon.Method) || recon.Profile.Length > MaxLongStringLength
            || recon.Method.Length > MaxLongStringLength || recon.Strength is < 1 or > 5))
            throw new ArgumentException($"The reconstruction must be ASCII (at most {MaxLongStringLength} characters, LO) with a strength 1-5: {recon}", nameof(r));
    }

    /// <summary>Longest Short String (SH) value, characters (PS3.5 6.2): Convolution Kernel is SH.</summary>
    private const int MaxShortStringLength = 16;

    /// <summary>Longest Long String (LO) value, characters (PS3.5 6.2).</summary>
    private const int MaxLongStringLength = 64;

    private static bool IsAscii(string? s) => s is null || s.All(c => c is >= ' ' and <= '~');

    /// <summary>The text before the unit's name in Manufacturer's Model Name.</summary>
    private const string ModelNamePrefix = "Simulated ";

    /// <summary>
    /// The request with its study and series description and unit name made fit for LO (A15-14), before any slice is built: ASCII
    /// (the writer sets no Specific Character Set) and, with <see cref="ModelNamePrefix"/> in front of the unit's name, at most 64 characters.
    /// </summary>
    private static SimulationDicomRequest WithDicomNames(SimulationDicomRequest r) => r with
    {
        StudyDescription = ToAsciiLongString(r.StudyDescription),
        SeriesDescription = ToAsciiLongString(r.SeriesDescription),
        UnitModelName = ToAsciiLongString(r.UnitModelName, MaxLongStringLength - ModelNamePrefix.Length),
    };

    /// <summary>A malformed name (a lone surrogate) makes <c>Normalize</c> throw: each one becomes U+FFFD, which then reads as "?".</summary>
    private static string WithoutLoneSurrogates(string value)
    {
        var text = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) text.Append(value[i]).Append(value[++i]);
            else text.Append(char.IsSurrogate(value[i]) ? '\uFFFD' : value[i]);
        }
        return text.ToString();
    }

    /// <summary>Letters that do not decompose into a base letter and a mark, with their usual ASCII spelling.</summary>
    private static readonly Dictionary<int, string> Transliterations = new()
    {
        ['ß'] = "ss", ['æ'] = "ae", ['Æ'] = "AE", ['œ'] = "oe", ['Œ'] = "OE", ['ø'] = "o", ['Ø'] = "O", ['đ'] = "d", ['Đ'] = "D",
        ['ð'] = "d", ['Ð'] = "D", ['ł'] = "l", ['Ł'] = "L", ['þ'] = "th", ['Þ'] = "Th", ['µ'] = "u",
    };

    /// <summary>
    /// <paramref name="value"/> as a Long String (LO) the writer can store: accents transliterated (é to e, Å to A, ß to ss; others
    /// to "?"), control characters and tabs to a space, the backslash (LO's value separator) to "/", trimmed and cut to
    /// <paramref name="maxLength"/> characters (no trailing space). Deterministic and culture-independent.
    /// </summary>
    public static string ToAsciiLongString(string? value, int maxLength = MaxLongStringLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var text = new StringBuilder(value.Length);
        foreach (var rune in WithoutLoneSurrogates(value).Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (rune.Value is >= ' ' and <= '~') text.Append(rune.Value == '\\' ? '/' : (char)rune.Value);
            else if (rune.Value is < ' ' or 0x7F) text.Append(' ');
            else if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark) continue;
            else text.Append(Transliterations.TryGetValue(rune.Value, out var ascii) ? ascii : "?");
        }
        var trimmed = text.ToString().Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd();
    }

    private static DicomDataset BuildSlice(SimulationDicomRequest r, Identifiers ids, DateTime whenUtc, int slice)
    {
        var v = r.Volume;
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        var date = whenUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var time = whenUtc.ToString("HHmmss", CultureInfo.InvariantCulture);

        ds.AddOrUpdate(DicomTag.ImageType, "DERIVED", "SECONDARY", r.Reformat is null ? ImageTypeAxial : ImageTypeReformatted, SimulationMarkers.ImageTypeToken);
        ds.AddOrUpdate(DicomTag.SOPClassUID, CtImageStorage);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, Uid());
        ds.AddOrUpdate(DicomTag.StudyDate, date);
        ds.AddOrUpdate(DicomTag.SeriesDate, date);
        ds.AddOrUpdate(DicomTag.ContentDate, date);
        ds.AddOrUpdate(DicomTag.AcquisitionDate, date);
        ds.AddOrUpdate(DicomTag.StudyTime, time);
        ds.AddOrUpdate(DicomTag.SeriesTime, time);
        ds.AddOrUpdate(DicomTag.ContentTime, time);
        ds.AddOrUpdate(DicomTag.AcquisitionTime, time);
        ds.AddOrUpdate(DicomTag.AccessionNumber, string.Empty);
        ds.AddOrUpdate(DicomTag.Modality, "CT");
        ds.Add(new DicomCodeString(SimulationMarkers.SyntheticData, SimulationMarkers.SyntheticDataYes));
        ds.AddOrUpdate(DicomTag.Manufacturer, SimulationMarkers.Manufacturer);
        ds.AddOrUpdate(DicomTag.ReferringPhysicianName, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyDescription, r.StudyDescription);
        ds.AddOrUpdate(DicomTag.SeriesDescription, r.SeriesDescription);
        ds.AddOrUpdate(DicomTag.ManufacturerModelName, ModelNamePrefix + r.UnitModelName);
        ds.AddOrUpdate(DicomTag.DeviceSerialNumber, ids.Serial);
        ds.AddOrUpdate(DicomTag.SoftwareVersions, ProgramVersion());
        ds.AddOrUpdate(DicomTag.PatientName, SimulationMarkers.PatientName);
        ds.AddOrUpdate(DicomTag.PatientID, ids.PatientId);
        ds.AddOrUpdate(DicomTag.PatientBirthDate, string.Empty);
        ds.AddOrUpdate(DicomTag.PatientSex, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyInstanceUID, ids.Study);
        ds.AddOrUpdate(DicomTag.SeriesInstanceUID, ids.Series);
        ds.AddOrUpdate(DicomTag.StudyID, "1");
        ds.AddOrUpdate(DicomTag.SeriesNumber, r.SeriesNumber.ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.InstanceNumber, (slice + 1).ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.FrameOfReferenceUID, ids.FrameOfReference);
        ds.AddOrUpdate(DicomTag.PositionReferenceIndicator, string.Empty);
        ds.AddOrUpdate(DicomTag.BurnedInAnnotation, "YES");

        ds.AddOrUpdate(DicomTag.KVP, Ds(r.Kv));
        ds.AddOrUpdate(DicomTag.Exposure, Ds(Math.Round(r.Mas)));
        if (r.Dose is { } dose) AddDose(ds, dose);
        ds.AddOrUpdate(DicomTag.ConvolutionKernel, string.IsNullOrWhiteSpace(r.Kernel) ? "NONE" : r.Kernel);
        if (!string.IsNullOrWhiteSpace(r.ImageComments)) ds.AddOrUpdate(DicomTag.ImageComments, r.ImageComments);
        ds.AddOrUpdate(DicomTag.ReconstructionDiameter, Ds(v.FieldOfViewMm));
        ds.AddOrUpdate(DicomTag.PatientPosition, r.PatientPosition);
        ds.AddOrUpdate(DicomTag.SliceThickness, Ds(v.SliceThicknessMm));
        if (v.SliceCount > 1) ds.AddOrUpdate(DicomTag.SpacingBetweenSlices, Ds(Math.Abs(v.SliceCentresZMm[1] - v.SliceCentresZMm[0])));
        ds.AddOrUpdate(DicomTag.PixelSpacing, Ds(v.PixelSpacingMm), Ds(v.PixelSpacingMm));
        if (r.Reformat is { } reformat)
        {
            // D256: the plane's own geometry; the row and column directions rounded to 6 decimals (a DS of at most 16 characters)
            var p = reformat.FirstPixelCentresMm[slice];
            ds.AddOrUpdate(DicomTag.ImagePositionPatient, Ds(p.X), Ds(p.Y), Ds(p.Z));
            ds.AddOrUpdate(DicomTag.ImageOrientationPatient, Ds(reformat.RowDirection.X), Ds(reformat.RowDirection.Y), Ds(reformat.RowDirection.Z),
                Ds(reformat.ColumnDirection.X), Ds(reformat.ColumnDirection.Y), Ds(reformat.ColumnDirection.Z));
        }
        else
        {
            // Image Position (Patient) is the centre of the first pixel; rows run along +y, columns along +x (no flip needed).
            ds.AddOrUpdate(DicomTag.ImagePositionPatient, Ds(v.FirstPixelCentreMm.X), Ds(v.FirstPixelCentreMm.Y), Ds(v.SliceCentresZMm[slice]));
            ds.AddOrUpdate(DicomTag.ImageOrientationPatient, "1", "0", "0", "0", "1", "0");
        }
        ds.AddOrUpdate(DicomTag.SliceLocation, Ds(v.SliceCentresZMm[slice]));
        ds.AddOrUpdate(DicomTag.RescaleIntercept, Ds(RescaleInterceptHu));
        ds.AddOrUpdate(DicomTag.RescaleSlope, "1");
        ds.AddOrUpdate(DicomTag.RescaleType, "HU");
        ds.AddOrUpdate(DicomTag.WindowCenter, Ds(DefaultWindowCentreHu));
        ds.AddOrUpdate(DicomTag.WindowWidth, Ds(DefaultWindowWidthHu));

        ds.Add(new DicomSequence(DicomTag.ContributingEquipmentSequence, ContributingEquipment(whenUtc)));
        ds.Add(new DicomLongString(new DicomTag(0x0033, 0x0010), PrivateBlockCreator));
        ds.Add(new DicomUnlimitedText(FingerprintTag, r.FingerprintJson ?? string.Empty));
        if (r.Reconstruction is { } recon)
        {
            ds.Add(new DicomLongString(ReconstructionProfileTag, recon.Profile));
            ds.Add(new DicomLongString(ReconstructionMethodTag, recon.Method));
            ds.Add(new DicomUnsignedLong(ReconstructionStrengthTag, (uint)recon.Strength));
        }

        AddPixels(ds, v, slice);
        return ds;
    }

    /// <summary>The dose fields of <see cref="SimulationDoseInfo"/> that are set (CT Image module, PS3.3 C.8.2.1).</summary>
    private static void AddDose(DicomDataset ds, SimulationDoseInfo d)
    {
        if (d.TubeCurrentMa is { } ma) ds.AddOrUpdate(DicomTag.XRayTubeCurrent, Math.Round(ma).ToString(CultureInfo.InvariantCulture));
        if (d.ExposureTimeMs is { } ms) ds.AddOrUpdate(DicomTag.ExposureTime, Math.Round(ms).ToString(CultureInfo.InvariantCulture));
        if (d.SingleCollimationWidthMm is { } single) ds.AddOrUpdate(DicomTag.SingleCollimationWidth, single);
        if (d.TotalCollimationWidthMm is { } total) ds.AddOrUpdate(DicomTag.TotalCollimationWidth, total);
        if (d.SpiralPitchFactor is { } pitch) ds.AddOrUpdate(DicomTag.SpiralPitchFactor, pitch);
        if (d.CtdiVol is not { } ctdi) return;
        ds.AddOrUpdate(DicomTag.CTDIvol, ctdi.ValueMGy);
        // CID 4052 Phantom Devices (PS3.16)
        (string code, string meaning) = ctdi.Phantom == CtdiPhantomSize.Head16 ? ("113690", "IEC Head Dosimetry Phantom") : ("113691", "IEC Body Dosimetry Phantom");
        ds.Add(new DicomSequence(DicomTag.CTDIPhantomTypeCodeSequence, new DicomDataset
        {
            { DicomTag.CodeValue, code }, { DicomTag.CodingSchemeDesignator, "DCM" }, { DicomTag.CodeMeaning, meaning },
        }));
    }

    private static DicomDataset ContributingEquipment(DateTime whenUtc) => new(
        new DicomSequence(DicomTag.PurposeOfReferenceCodeSequence, new DicomDataset
        {
            { DicomTag.CodeValue, "109103" }, { DicomTag.CodingSchemeDesignator, "DCM" }, { DicomTag.CodeMeaning, "Modifying Equipment" },
        }),
        new DicomLongString(DicomTag.Manufacturer, "Olympus"),
        new DicomLongString(DicomTag.ManufacturerModelName, SimulationMarkers.Manufacturer),
        new DicomLongString(DicomTag.SoftwareVersions, ProgramVersion()),
        new DicomShortText(DicomTag.ContributionDescription, "Simulated CT image formation from a synthetic phantom; not a patient or a real scanner."),
        new DicomDateTime(DicomTag.ContributionDateTime, whenUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)));

    internal static string ProgramVersion() =>
        typeof(DicomSimulationWriter).Assembly.GetName().Version?.ToString(3) is { } version ? "Olympus " + version : "Olympus";

    private static void AddPixels(DicomDataset ds, CtImageVolume v, int slice)
    {
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)v.Rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)v.Columns);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)16);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)15);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);

        var stored = new ushort[v.Rows * v.Columns];
        var offset = slice * stored.Length;
        for (var i = 0; i < stored.Length; i++)
        {
            var hu = v.Hu[offset + i];
            // NaN would round to an undefined integer; show it as the lowest stored value.
            stored[i] = float.IsNaN(hu) ? (ushort)0 : (ushort)Math.Clamp(Math.Round(hu - RescaleInterceptHu), 0, Saturated);
        }
        BurnBand(stored, v.Columns);

        var bytes = new byte[stored.Length * sizeof(ushort)];
        for (var i = 0; i < stored.Length; i++)
        {
            bytes[2 * i] = (byte)(stored[i] & 0xFF);   // little endian
            bytes[2 * i + 1] = (byte)(stored[i] >> 8);
        }
        DicomPixelData.Create(ds, true).AddFrame(new MemoryByteBuffer(bytes));
    }

    /// <summary>
    /// Overwrites the top <see cref="BurnedInBandRows"/> rows with the band (<paramref name="bandValue"/>, by default <see cref="BandStoredValue"/>)
    /// and the word SIMULATED in stored value 0. Shared with the DX writer.
    /// </summary>
    internal static void BurnBand(ushort[] stored, int columns, ushort bandValue = BandStoredValue)
    {
        Array.Fill(stored, bandValue, 0, BurnedInBandRows * columns);
        for (var letter = 0; letter < Glyphs.Length; letter++)
        for (var row = 0; row < GlyphRows; row++)
        for (var col = 0; col < GlyphColumns; col++)
        {
            var x = BandTextColumn + letter * GlyphPitch + col;
            if (x < columns && Glyphs[letter][row][col] == '1') stored[(1 + row) * columns + x] = 0;
        }
    }

    /// <summary>A DICOM decimal string: at most 16 characters, invariant culture.</summary>
    internal static string Ds(double value)
    {
        var text = value.ToString("0.######", CultureInfo.InvariantCulture);
        return text.Length <= 16 ? text : value.ToString("G10", CultureInfo.InvariantCulture);
    }
}
