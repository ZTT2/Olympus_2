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
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Services.Dicom;

/// <summary>What the MR writer writes: one simulated MR study (every output series) and where the files go.</summary>
/// <param name="Study">The simulated study (series in output order).</param>
/// <param name="UnitModelName">The simulated unit's name (Manufacturer's Model Name gets "Simulated " in front).</param>
/// <param name="StudyDescription">Study Description, e.g. "MR head, stroke".</param>
/// <param name="OutputFolder">An empty or new folder for the study's files.</param>
public sealed record MrDicomRequest(MrStudyResult Study, string UnitModelName, string StudyDescription, string OutputFolder)
{
    /// <summary>Study date and time (UTC); null means now.</summary>
    public DateTime? StudyDateTimeUtc { get; init; }

    /// <summary>The study's stored key: when set, the study-level identifiers derive from it; null mints fresh ones.</summary>
    public string? StudyKey { get; init; }

    /// <summary>Series Number of the first output series; the others follow in order.</summary>
    public int FirstSeriesNumber { get; init; } = 1;
}

/// <summary>The files of one written series, one per slice in slice order.</summary>
public sealed record MrDicomSeriesFiles(int SeriesNumber, string SeriesUid, string Description, IReadOnlyList<string> Files);

/// <summary>The series written and the study-level identifiers they share.</summary>
public sealed record MrDicomResult(string StudyUid, string FrameOfReferenceUid, IReadOnlyList<MrDicomSeriesFiles> Series);

/// <summary>
/// Writes a simulated MR study (Sim Rad MR) as MR Image Storage objects, one file per slice per output series, in
/// <c>&lt;OutputFolder&gt;/&lt;series number, 3 digits&gt;/&lt;instance, 4 digits&gt;.dcm</c>. Every series shares the Study Instance UID
/// and the Frame of Reference UID. The simulation markers are those of the CT and DX writers: Synthetic Data YES, SIMULATED in
/// Image Type, the simulated patient name and identifiers, the Olympus private creator and the burned-in SIMULATED band.
/// </summary>
/// <remarks>
/// <para><b>Pixels.</b> Unsigned 16-bit, 12 bits stored, no rescale (the MR Image module has none; stored values are the scanner's
/// arbitrary units). Magnitude series are scaled linearly per series so the series' 99.9th percentile is
/// <see cref="TargetPercentileValue"/>, clipped to 0–4095; the scale goes in Image Comments. An ADC map is stored as scanners do, in
/// units of 10⁻⁶ mm²/s directly (the pipeline's unit), clipped to 0–4095. Window Center/Width per image cover its 1st to 99.5th
/// percentile.</para>
/// <para><b>Geometry.</b> Rows run anterior → posterior and columns patient right → left, so the row direction cosines (along a
/// row, increasing column) are +x = (1, 0, 0) and the column direction cosines (down a column, increasing row) are
/// (0, cos p, −sin p) for pitch p. The pipeline puts pixel n at (n − N/2) × spacing from the slice centre (the FFT convention),
/// so the top-left pixel centre is the slice centre − (Columns/2)·Δcol·row direction − (Rows/2)·Δrow·column direction.</para>
/// </remarks>
public static class DicomMrWriter
{
    public const string MrImageStorage = "1.2.840.10008.5.1.4.1.1.4";

    /// <summary>Stored value of a magnitude series' 99.9th percentile.</summary>
    public const double TargetPercentileValue = 4000;

    /// <summary>Largest stored value (12 bits).</summary>
    public const ushort MaxStoredValue = 4095;

    /// <summary>Proton gyromagnetic ratio / 2π, MHz/T (CODATA 2018).</summary>
    public const double ProtonGammaMHzPerTesla = 42.577478;

    public static async Task<MrDicomResult> WriteAsync(MrDicomRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);
        DicomSetup.EnsureInitialised();
        Directory.CreateDirectory(request.OutputFolder);
        if (Directory.EnumerateFileSystemEntries(request.OutputFolder).Any())
            throw new IOException("The output folder is not empty; simulated images are never mixed with other files: " + request.OutputFolder);

        DateTime when = request.StudyDateTimeUtc ?? DateTime.UtcNow;
        Ids ids = IdsFor(request.StudyKey);
        var written = new List<MrDicomSeriesFiles>();
        for (int s = 0; s < request.Study.Series.Count; s++)
        {
            MrSeriesResult series = request.Study.Series[s];
            int number = request.FirstSeriesNumber + s;
            string seriesUid = Uid();
            string folder = Path.Combine(request.OutputFolder, number.ToString("000", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            Kind kind = KindOf(series);
            double scale = kind == Kind.Adc ? 1 : ScaleFor(series);
            var files = new List<string>();
            for (int k = 0; k < series.Images.Count; k++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DicomDataset ds = Slice(request, ids, when, series, kind, scale, seriesUid, number, k);
                string path = Path.Combine(folder, (k + 1).ToString("0000", CultureInfo.InvariantCulture) + ".dcm");
                await new DicomFile(ds).SaveAsync(path).ConfigureAwait(false);
                files.Add(path);
            }
            written.Add(new MrDicomSeriesFiles(number, seriesUid, series.Description, files));
        }
        return new MrDicomResult(ids.Study, ids.FrameOfReference, written);
    }

    private static void Validate(MrDicomRequest q)
    {
        if (q.Study is null || q.Study.Series.Count == 0) throw new ArgumentException("The study has no series.", nameof(q));
        if (string.IsNullOrWhiteSpace(q.OutputFolder)) throw new ArgumentException("No output folder.", nameof(q));
        foreach (MrSeriesResult s in q.Study.Series)
        {
            if (s.Images.Count == 0) throw new ArgumentException($"Series {s.Description} has no images.", nameof(q));
            foreach (MrImage i in s.Images)
            {
                if (i.Rows < DicomSimulationWriter.MinimumSize || i.Columns < DicomSimulationWriter.MinimumSize || i.Rows > ushort.MaxValue || i.Columns > ushort.MaxValue)
                    throw new ArgumentException($"Images must be {DicomSimulationWriter.MinimumSize} to {ushort.MaxValue} pixels in each direction.", nameof(q));
                if (i.Pixels.Length != i.Rows * i.Columns) throw new ArgumentException("The pixel count does not match the image size.", nameof(q));
            }
        }
    }

    private enum Kind { Magnitude, DiffusionTrace, Adc, SwiProcessed }

    /// <summary>
    /// The kind of output series. The pipeline yields an SWI series twice: the processed images under the series name, then the
    /// magnitude images with " magnitude" after it.
    /// </summary>
    private static Kind KindOf(MrSeriesResult s) => s.Series.Kind switch
    {
        MrSequenceKind.DiffusionEpi => s.IsDerived ? Kind.Adc : Kind.DiffusionTrace,
        MrSequenceKind.SusceptibilityWeighted when !s.Description.EndsWith(" magnitude", StringComparison.Ordinal) => Kind.SwiProcessed,
        _ => Kind.Magnitude,
    };

    private sealed record Ids(string Study, string FrameOfReference, string PatientId, string Serial);

    private static Ids IdsFor(string? studyKey)
    {
        if (string.IsNullOrEmpty(studyKey))
        {
            string random = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            return new Ids(Uid(), Uid(), SimulationMarkers.PatientIdPrefix + random, SimulationMarkers.SerialPrefix + random);
        }
        byte[] Hash(string label) => System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(studyKey + "|" + label));
        string Derived(string label) => "2.25." + new System.Numerics.BigInteger(Hash(label).AsSpan(0, 16), isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture);
        string shortId = Convert.ToHexString(Hash("id"), 0, 4);
        return new Ids(Derived("study"), Derived("frame-of-reference"), SimulationMarkers.PatientIdPrefix + shortId, SimulationMarkers.SerialPrefix + shortId);
    }

    private static string Uid() => DicomUIDGenerator.GenerateDerivedFromUUID().UID;

    private static string Ds(double v) => DicomSimulationWriter.Ds(v);

    /// <summary>The value at fraction <paramref name="q"/> (0–1) of the sorted values (nearest rank).</summary>
    private static double Percentile(float[] sorted, double q) => sorted.Length == 0 ? 0 : sorted[(int)Math.Round(q * (sorted.Length - 1))];

    /// <summary>Stored units per magnitude unit: the series' 99.9th percentile maps to <see cref="TargetPercentileValue"/>.</summary>
    private static double ScaleFor(MrSeriesResult s)
    {
        float[] all = s.Images.SelectMany(i => i.Pixels).Where(float.IsFinite).ToArray();
        Array.Sort(all);
        double p = Percentile(all, 0.999);
        return p > 0 ? TargetPercentileValue / p : 1;
    }

    private static DicomDataset Slice(MrDicomRequest q, Ids ids, DateTime when, MrSeriesResult s, Kind kind, double scale, string seriesUid, int seriesNumber, int k)
    {
        MrSeries p = s.Series;
        MrImage image = s.Images[k];
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        string date = when.ToString("yyyyMMdd", CultureInfo.InvariantCulture), time = when.ToString("HHmmss", CultureInfo.InvariantCulture);

        ds.AddOrUpdate(DicomTag.SOPClassUID, MrImageStorage);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, Uid());
        ds.AddOrUpdate(DicomTag.ImageType, kind switch
        {
            Kind.DiffusionTrace => new[] { "ORIGINAL", "PRIMARY", "DIFFUSION", "TRACEW", SimulationMarkers.ImageTypeToken },
            Kind.Adc => new[] { "DERIVED", "PRIMARY", "DIFFUSION", "ADC", SimulationMarkers.ImageTypeToken },
            Kind.SwiProcessed => new[] { "DERIVED", "PRIMARY", "SWI", SimulationMarkers.ImageTypeToken },
            _ => new[] { "ORIGINAL", "PRIMARY", "", SimulationMarkers.ImageTypeToken },
        });
        ds.AddOrUpdate(DicomTag.StudyDate, date);
        ds.AddOrUpdate(DicomTag.SeriesDate, date);
        ds.AddOrUpdate(DicomTag.ContentDate, date);
        ds.AddOrUpdate(DicomTag.AcquisitionDate, date);
        ds.AddOrUpdate(DicomTag.StudyTime, time);
        ds.AddOrUpdate(DicomTag.SeriesTime, time);
        ds.AddOrUpdate(DicomTag.ContentTime, time);
        ds.AddOrUpdate(DicomTag.AcquisitionTime, time);
        ds.AddOrUpdate(DicomTag.AccessionNumber, string.Empty);
        ds.AddOrUpdate(DicomTag.Modality, "MR");
        ds.Add(new DicomCodeString(SimulationMarkers.SyntheticData, SimulationMarkers.SyntheticDataYes));
        ds.AddOrUpdate(DicomTag.Manufacturer, SimulationMarkers.Manufacturer);
        ds.AddOrUpdate(DicomTag.ManufacturerModelName, DicomSimulationWriter.ToAsciiLongString("Simulated " + q.UnitModelName));
        ds.AddOrUpdate(DicomTag.DeviceSerialNumber, ids.Serial);
        ds.AddOrUpdate(DicomTag.SoftwareVersions, DicomSimulationWriter.ProgramVersion());
        ds.AddOrUpdate(DicomTag.ReferringPhysicianName, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyDescription, DicomSimulationWriter.ToAsciiLongString(q.StudyDescription));
        ds.AddOrUpdate(DicomTag.SeriesDescription, DicomSimulationWriter.ToAsciiLongString(s.Description));
        ds.AddOrUpdate(DicomTag.PatientName, SimulationMarkers.PatientName);
        ds.AddOrUpdate(DicomTag.PatientID, ids.PatientId);
        ds.AddOrUpdate(DicomTag.PatientBirthDate, string.Empty);
        ds.AddOrUpdate(DicomTag.PatientSex, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyInstanceUID, ids.Study);
        ds.AddOrUpdate(DicomTag.SeriesInstanceUID, seriesUid);
        ds.AddOrUpdate(DicomTag.StudyID, "1");
        ds.AddOrUpdate(DicomTag.SeriesNumber, seriesNumber.ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.InstanceNumber, (k + 1).ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.FrameOfReferenceUID, ids.FrameOfReference);
        ds.AddOrUpdate(DicomTag.PositionReferenceIndicator, string.Empty);
        ds.AddOrUpdate(DicomTag.BurnedInAnnotation, "YES");
        ds.AddOrUpdate(DicomTag.BodyPartExamined, "HEAD");
        ds.AddOrUpdate(DicomTag.PatientPosition, Olympus.Simulation.Geometry.Scanner.ScannerPatientPositions.DicomCode(q.Study.Pose)); // D257
        ds.Add(new DicomLongString(new DicomTag(0x0033, 0x0010), SimulationMarkers.PrivateCreator));

        Technique(ds, s, kind);
        Geometry(ds, q.Study, p, image);
        Pixels(ds, image, scale);
        return ds;
    }

    /// <summary>MR Image module acquisition attributes (PS3.3 C.8.3.1) and the diffusion attributes of a trace or ADC image.</summary>
    private static void Technique(DicomDataset ds, MrSeriesResult s, Kind kind)
    {
        MrSeries p = s.Series;
        bool lr = p.PhaseAxis == PhaseEncodeAxis.LeftRight;
        (string[] scanning, string[] variant, string name) = p.Kind switch
        {
            MrSequenceKind.SpinEcho => (new[] { "SE" }, new[] { "NONE" }, "*se2d1"),
            MrSequenceKind.TurboSpinEcho => (new[] { "SE" }, new[] { "SK" }, FormattableString.Invariant($"*tse2d1_{p.EchoTrainLength}")),
            MrSequenceKind.InversionRecoveryTse => (new[] { "IR", "SE" }, new[] { "SK", "MP" }, FormattableString.Invariant($"*tir2d1_{p.EchoTrainLength}")),
            MrSequenceKind.GradientEcho => (new[] { "GR" }, new[] { "SP" }, "*fl2d1"),
            MrSequenceKind.SusceptibilityWeighted => (new[] { "GR" }, new[] { "SP" }, p.ThreeDimensional ? "*swi3d1" : "*swi2d1"),
            MrSequenceKind.DiffusionEpi => (new[] { "EP", "SE" }, new[] { "NONE" }, kind == Kind.Adc || s.BValue is null ? "*ep_adc" : FormattableString.Invariant($"*ep_b{s.BValue:0}t")),
            _ => (new[] { "RM" }, new[] { "NONE" }, "*sim"),
        };
        ds.AddOrUpdate(DicomTag.ScanningSequence, scanning);
        ds.AddOrUpdate(DicomTag.SequenceVariant, variant);
        if (p.FatSuppression) ds.AddOrUpdate(DicomTag.ScanOptions, "FS");
        else ds.AddOrUpdate(DicomTag.ScanOptions, string.Empty);
        // a 3D series' slices are partitions of one slab (SWI), not separately excited sections (PS3.3 C.8.3.1: 2D or 3D)
        ds.AddOrUpdate(DicomTag.MRAcquisitionType, p.ThreeDimensional ? "3D" : "2D");
        ds.AddOrUpdate(DicomTag.SequenceName, name.Length <= 16 ? name : name[..16]);
        ds.AddOrUpdate(DicomTag.AngioFlag, "N");
        ds.AddOrUpdate(DicomTag.RepetitionTime, Ds(p.TrMs));
        ds.AddOrUpdate(DicomTag.EchoTime, Ds(p.TeMs));
        if (p.Kind == MrSequenceKind.InversionRecoveryTse) ds.AddOrUpdate(DicomTag.InversionTime, Ds(p.TiMs));
        bool gradientEcho = p.Kind is MrSequenceKind.GradientEcho or MrSequenceKind.SusceptibilityWeighted;
        ds.AddOrUpdate(DicomTag.FlipAngle, Ds(gradientEcho ? p.FlipDeg : 90));
        // EPI: every phase-encode line (after parallel-imaging reduction) is one echo of the train.
        int echoTrain = p.Kind == MrSequenceKind.DiffusionEpi ? (int)Math.Ceiling((double)p.PhaseMatrix / Math.Max(1, p.Acceleration)) : Math.Max(1, p.EchoTrainLength);
        ds.AddOrUpdate(DicomTag.EchoTrainLength, echoTrain.ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.EchoNumbers, "1");
        ds.AddOrUpdate(DicomTag.NumberOfAverages, Ds(p.Averages));
        ds.AddOrUpdate(DicomTag.MagneticFieldStrength, Ds(p.FieldTesla));
        ds.AddOrUpdate(DicomTag.ImagingFrequency, Ds(ProtonGammaMHzPerTesla * p.FieldTesla));
        ds.AddOrUpdate(DicomTag.ImagedNucleus, "1H");
        ds.AddOrUpdate(DicomTag.PercentSampling, "100");
        ds.AddOrUpdate(DicomTag.PercentPhaseFieldOfView, Ds(100 * p.PhaseFovMm / p.ReadoutFovMm));
        // In-plane Phase Encoding Direction: COL means phase encoded along a column, i.e. down the image, which here is
        // anterior → posterior (rows run A → P); ROW means along a row, i.e. across the image, here right → left. So AP phase is COL
        // and LR phase is ROW (a Siemens axial head A>P reads COL the same way). Acquisition Matrix is frequency rows \ frequency
        // columns \ phase rows \ phase columns with only two non-zero: for COL the frequency samples run along a row and the phase
        // lines down a column (freq \ 0 \ 0 \ phase); for ROW the other way round (0 \ freq \ phase \ 0), as scanners write it.
        // Checked 2026-12-03: dcm2niix (nii_dicom.cpp) maps ROW to the NIfTI phase dimension i (across a row) and COL to j (down a
        // column), and reads the phase lines from whichever of the matrix's values 3 and 4 is non-zero; Siemens headers pair COL with
        // 104\0\0\104 (an EPI series in the University of Washington ResearchWorks archive) and ROW with 0\320\224\0 (a TSE example in
        // the RadiAnt viewer forum, "Number of phase encoding steps", 2019). IXI cannot check it: its NIfTI files leave dim_info at 0.
        ds.AddOrUpdate(DicomTag.InPlanePhaseEncodingDirection, lr ? "ROW" : "COL");
        ushort f = (ushort)p.ReadoutMatrix, ph = (ushort)p.PhaseMatrix;
        ds.AddOrUpdate(DicomTag.AcquisitionMatrix, lr ? new[] { (ushort)0, f, ph, (ushort)0 } : new[] { f, (ushort)0, (ushort)0, ph });
        if (p.Acceleration > 1) ds.AddOrUpdate(DicomTag.ParallelReductionFactorInPlane, (double)p.Acceleration);

        if (kind == Kind.DiffusionTrace && s.BValue is { } b)
        {
            ds.AddOrUpdate(DicomTag.DiffusionBValue, b);
            // A b = 0 image has no diffusion weighting, so no direction (NONE); a b > 0 trace image averages the directions (ISOTROPIC).
            ds.AddOrUpdate(DicomTag.DiffusionDirectionality, b > 0 ? "ISOTROPIC" : "NONE");
        }

        var comments = new StringBuilder(kind == Kind.Adc
            ? "ADC in units of 10^-6 mm2/s, clipped to 0-4095."
            : "Stored value proportional to the simulated magnitude (series 99.9th percentile = 4000).");
        comments.Append(" Parameters: ").Append(p.Source);
        if (p.UnsourcedParameters.Count > 0) comments.Append("; unsourced: ").Append(string.Join(", ", p.UnsourcedParameters));
        ds.AddOrUpdate(DicomTag.ImageComments, ToAsciiText(comments.ToString()));
    }

    /// <summary>Image Comments (LT) as ASCII: × to x, ° to " deg", then the LO cleaning (accents, controls) without its length cut.</summary>
    private static string ToAsciiText(string text) =>
        DicomSimulationWriter.ToAsciiLongString(text.Replace("×", "x", StringComparison.Ordinal).Replace("°", " deg", StringComparison.Ordinal)
            .Replace("⁻", "^-", StringComparison.Ordinal).Replace("²", "2", StringComparison.Ordinal), 10240);

    /// <summary>Image Plane module (PS3.3 C.7.6.2) and the MR slice spacing.</summary>
    private static void Geometry(DicomDataset ds, MrStudyResult study, MrSeries p, MrImage image)
    {
        double pitch = study.PitchDeg * Math.PI / 180;
        // A prescribed slice group's own directions (D253), else the axial tilted by the pitch.
        (double X, double Y, double Z) row = study.RowDirection ?? (1, 0, 0), column = study.ColumnDirection ?? (0, Math.Cos(pitch), -Math.Sin(pitch));
        double a = image.Columns / 2 * image.ColumnSpacingMm, b = image.Rows / 2 * image.RowSpacingMm;
        (double X, double Y, double Z) c = image.CentreMm;
        double x = c.X - a * row.X - b * column.X, y = c.Y - a * row.Y - b * column.Y, z = c.Z - a * row.Z - b * column.Z;
        ds.AddOrUpdate(DicomTag.ImagePositionPatient, Ds(x), Ds(y), Ds(z));
        ds.AddOrUpdate(DicomTag.ImageOrientationPatient, Ds(row.X), Ds(row.Y), Ds(row.Z), Ds(column.X), Ds(column.Y), Ds(column.Z));
        // Pixel Spacing: spacing between rows (adjacent row centres), then between columns.
        ds.AddOrUpdate(DicomTag.PixelSpacing, Ds(image.RowSpacingMm), Ds(image.ColumnSpacingMm));
        ds.AddOrUpdate(DicomTag.SliceThickness, Ds(p.SliceThicknessMm));
        ds.AddOrUpdate(DicomTag.SpacingBetweenSlices, Ds(p.SliceSpacingMm));
        (double X, double Y, double Z) normal = study.SliceNormal;
        ds.AddOrUpdate(DicomTag.SliceLocation, Ds(x * normal.X + y * normal.Y + z * normal.Z));
    }

    private static void Pixels(DicomDataset ds, MrImage image, double scale)
    {
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)image.Rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)image.Columns);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)12);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)11);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);

        var stored = new ushort[image.Pixels.Length];
        for (int i = 0; i < stored.Length; i++)
        {
            float v = image.Pixels[i];
            // NaN (a failed ADC fit) is stored as 0.
            stored[i] = float.IsNaN(v) ? (ushort)0 : (ushort)Math.Clamp(Math.Round(v * scale), 0, MaxStoredValue);
        }
        float[] sorted = stored.Skip(DicomSimulationWriter.BurnedInBandRows * image.Columns).Select(v => (float)v).ToArray();
        Array.Sort(sorted);
        double low = Percentile(sorted, 0.01), high = Percentile(sorted, 0.995);
        ds.AddOrUpdate(DicomTag.WindowCenter, Ds(Math.Round((low + high) / 2)));
        ds.AddOrUpdate(DicomTag.WindowWidth, Ds(Math.Max(1, Math.Round(high - low))));

        DicomSimulationWriter.BurnBand(stored, image.Columns, MaxStoredValue);
        var bytes = new byte[stored.Length * 2];
        Buffer.BlockCopy(stored, 0, bytes, 0, bytes.Length); // little-endian machines only (as the readers)
        DicomPixelData.Create(ds, true).AddFrame(new MemoryByteBuffer(bytes));
    }
}
