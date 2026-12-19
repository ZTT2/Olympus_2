using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Nm;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A viewer series as the input of a phantom analysis (<see cref="QaSeries"/>): every greyscale frame in modality units with its
/// geometry and viewer index, and the header values the analyzers read. Off the UI thread: it decodes every frame.
/// </summary>
public static class PhantomQaSeries
{
    /// <summary>The technique names (<see cref="DicomFileReader"/>) the analyzers read, by their <see cref="QaAttributes"/> key.</summary>
    private static readonly (string Technique, string Key)[] Carried =
    {
        ("Slice thickness", QaAttributes.SliceThicknessMm), ("Kernel", QaAttributes.Kernel), ("Gantry tilt", QaAttributes.GantryTiltDeg),
        ("TE", QaAttributes.EchoTimeMs), ("TR", QaAttributes.RepetitionTimeMs), ("Coil", QaAttributes.ReceiveCoil), ("Field strength", QaAttributes.MagneticFieldStrengthT), ("kVp", QaAttributes.Kvp),
        ("Exposure (mAs)", QaAttributes.ExposureMas), ("mA", QaAttributes.TubeCurrentMa),
        ("SID", QaAttributes.SidMm), ("SOD", QaAttributes.SodMm),
        (DicomFileReader.PresentationIntentName, QaAttributes.PresentationIntent), ("Shutter", QaAttributes.ShutterShape),
        (DicomFileReader.PixelIntensityRelationshipName, QaAttributes.PixelIntensityRelationship),
    };

    /// <summary>
    /// The projection modalities (radiography, mammography, fluoroscopy, intraoral and panoramic dental): an image without Image Position
    /// and Orientation (Patient) still has a geometry, its pixel grid from (0, 0, 0) (<see cref="Geometry"/>). The planar ones among them
    /// (RF, XA, <see cref="IsPlanar"/>) take the planar frame instead.
    /// </summary>
    public static readonly IReadOnlySet<string> ProjectionModalities = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DX", "CR", "MG", "RF", "XA", "IO", "PX" };

    /// <summary>
    /// The planar modalities (fluoroscopy RF and XA, ultrasound US): their images have no Image Position (Patient), and ultrasound often
    /// comes as colour. A frame of these is read as its luminance in a flat frame (<see cref="PlanarGeometry"/>).
    /// </summary>
    public static bool IsPlanar(string? modality) => modality is "RF" or "XA" or "US";

    /// <summary>
    /// The planar read of <paramref name="series"/>: a planar modality, or a gamma-camera (NM) series of a few images, one per detector head
    /// (a flood). A longer NM series is a tomographic (SPECT) run, read as a volume.
    /// </summary>
    public static bool IsPlanar(ImportedSeries series) => IsPlanar(series.Modality) || (series.Modality == "NM" && series.FrameCount <= MaxPlanarNmFrames);

    /// <summary>A gamma-camera series of up to this many images is read as planar heads.</summary>
    public const int MaxPlanarNmFrames = 8;

    /// <summary>
    /// Builds the analysis input of <paramref name="series"/>. <paramref name="frameAt"/> gives a viewer index's decoded frame (the
    /// viewer's cache; by default the file is read). Colour frames and frames without position or spacing are left out, except in a
    /// planar series (<see cref="IsPlanar"/>), whose frames are read as luminance in a flat frame.
    /// </summary>
    public static QaSeries From(ImportedSeries series, Func<int, ImageFrame>? frameAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(series);
        frameAt ??= i =>
        {
            var (header, frame) = series.FrameAt(i);
            return DicomPixelLoader.Load(header, frame);
        };
        var read = new List<(QaSlice Slice, double? Echo)>(series.FrameCount);
        // a planar run (a fluoroscopy run, an ultrasound cine) is measured on one frame: decode at most about 16 of them, the middle one included
        int step = IsPlanar(series) ? Math.Max(1, (series.FrameCount + 15) / 16) : 1;
        for (int i = 0; i < series.FrameCount; i++)
        {
            if (i % step != 0 && i != series.FrameCount / 2) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var f = frameAt(i);
            // a colour frame keeps its luminance in Values: a planar image (ultrasound) is measured on it
            if (f.IsColour && !IsPlanar(series) || Geometry(series, i) is not { } g) continue;
            read.Add((new QaSlice(f.Values, f.Height, f.Width, g.RowSpacingMm, g.ColumnSpacingMm, g.Position, g.Orientation, i), g.EchoTimeMs));
        }
        // a multi-echo series (the ACR T2 series, TE 20 and 80) holds every position once per echo: keep the last echo, as the
        // ACR guidance measures the T2 series on its second echo
        double? echo = read.Select(r => r.Echo).Where(e => e is not null).Distinct().Count() > 1 ? read.Max(r => r.Echo) : read.Select(r => r.Echo).FirstOrDefault(e => e is not null);
        var slices = read.Where(r => r.Echo is null || r.Echo == echo || read.All(x => x.Echo is null)).Select(r => r.Slice).ToList();
        var attributes = new Dictionary<string, string>();
        var first = series.FrameCount > 0 ? series.FrameAt(0).Header : null;
        if (first?.Image?.Technique is { } technique)
            foreach (var (name, key) in Carried)
                if (technique.TryGetValue(name, out var value)) attributes[key] = value;
        if (first?.Image?.SliceThicknessMm is { } thickness)
            attributes[QaAttributes.SliceThicknessMm] = thickness.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (first is { IsSimulated: true, FilePath: { Length: > 0 } path } && SimulationFingerprintReader.QuantumNoise(path) is { } quantumNoise)
            attributes[QaAttributes.QuantumNoise] = quantumNoise ? "true" : "false";
        if (series.Description is { Length: > 0 } description) attributes[QaAttributes.SeriesDescription] = description;
        if (!attributes.ContainsKey(QaAttributes.EchoTimeMs) && echo is { } te)
            attributes[QaAttributes.EchoTimeMs] = te.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (first is not null && series.Modality is "PT" or "NM") AddNuclearAttributes(first, attributes);
        if (first is not null && series.Modality == "MR") AddMrAttributes(first, attributes);
        if (first is not null && IsPlanar(series))
        {
            var region = series.Modality == "US" ? UltrasoundRegions.Of(first) : null;
            if (region is not null) attributes[QaAttributes.ImageRegion] = $"{region.X0} {region.Y0} {region.X1} {region.Y1}";
            if (region is null && first.Image is not { RowSpacingMm: > 0, ColumnSpacingMm: > 0 }) attributes[QaAttributes.PixelSpacingKnown] = "false";
        }
        return new QaSeries(series.Modality, first?.Image is null ? string.Empty : series.Modality == "CT" ? "HU" : string.Empty, slices, attributes);
    }

    /// <summary>
    /// The geometry of viewer index <paramref name="index"/>: the file's own position, orientation and spacing, or, for an enhanced
    /// multi-frame object, that frame's functional groups (<see cref="EnhancedGeometry"/>). A projection image (<see cref="ProjectionModalities"/>)
    /// with a pixel spacing (or imager pixel spacing) but no position takes its pixel grid from (0, 0, 0). Null when the frame has none.
    /// </summary>
    public static FrameGeometry? Geometry(ImportedSeries series, int index)
    {
        ArgumentNullException.ThrowIfNull(series);
        var (header, frame) = series.FrameAt(index);
        // a file-level geometry describes a single-frame image; an enhanced object (one frame or many) keeps it per frame
        if (header.FrameCount <= 1 && header.Image is { Position: { Length: >= 3 } p, Orientation: { Length: >= 6 } o, RowSpacingMm: { } rs, ColumnSpacingMm: { } cs })
            return new FrameGeometry(p, o, rs, cs, null);
        // a classic multi-frame object has no functional groups: fall back to its file-level geometry
        return EnhancedGeometry.Of(header, frame)
            ?? (header.Image is { Position: { Length: >= 3 } fp, Orientation: { Length: >= 6 } fo, RowSpacingMm: { } frs, ColumnSpacingMm: { } fcs }
                ? new FrameGeometry(fp, fo, frs, fcs, null) : null)
            ?? (IsPlanar(series) ? PlanarGeometry(header) : null)
            ?? (ProjectionModalities.Contains(series.Modality) && header.Image is { RowSpacingMm: > 0 and var prs, ColumnSpacingMm: > 0 and var pcs }
                ? new FrameGeometry([0, 0, 0], [1, 0, 0, 0, 1, 0], prs, pcs, null) : null);
    }

    /// <summary>
    /// The flat frame of a planar image (<see cref="IsPlanar"/>): pixel (0, 0) at the origin, rows along +y, and the pixel size from Pixel
    /// Spacing or Imager Pixel Spacing, else (ultrasound) the calibrated region (<see cref="UltrasoundRegions"/>), else 1 mm (the analysis
    /// is told, <see cref="QaAttributes.PixelSpacingKnown"/>, and measures no distance).
    /// </summary>
    public static FrameGeometry? PlanarGeometry(DicomHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.Image is null) return null;
        var (rs, cs) = header.Image is { RowSpacingMm: > 0 and var r, ColumnSpacingMm: > 0 and var c } ? (r, c)
            : header.Modality == "US" && UltrasoundRegions.Of(header) is { } region ? (region.DyMm, region.DxMm)
            : (1.0, 1.0);
        return new FrameGeometry([0, 0, 0], [1, 0, 0, 0, 1, 0], rs, cs, null);
    }

    /// <summary>
    /// The SUV inputs of a PET (or NM) file, read from its header (<see cref="NmAttributes"/>): the units, the first radiopharmaceutical's
    /// total dose, start time and half-life, the patient weight, the decay correction and the acquisition (else series) time. Nothing is
    /// kept that identifies the patient. A file that cannot be read adds none of them.
    /// </summary>
    private static void AddNuclearAttributes(DicomHeader first, Dictionary<string, string> attributes)
    {
        if (first.FilePath is not { Length: > 0 } path || !System.IO.File.Exists(path)) return;
        DateOnly? injectionDate = null;
        try
        {
            DicomSetup.EnsureInitialised();
            var ds = FellowOakDicom.DicomFile.Open(path, FellowOakDicom.FileReadOption.SkipLargeTags).Dataset;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            void Put(string key, double? v) { if (v is { } n && double.IsFinite(n)) attributes[key] = n.ToString(inv); }
            if (DicomFileReader.Text(ds, FellowOakDicom.DicomTag.Units) is { Length: > 0 } units) attributes[NmAttributes.Units] = units;
            if (DicomFileReader.Text(ds, FellowOakDicom.DicomTag.DecayCorrection) is { Length: > 0 } decay) attributes[NmAttributes.DecayCorrection] = decay;
            Put(NmAttributes.WeightKg, DicomTagMap.Number(ds, FellowOakDicom.DicomTag.PatientWeight));
            if (ds.TryGetSequence(FellowOakDicom.DicomTag.RadiopharmaceuticalInformationSequence, out var seq) && seq.Items.Count > 0)
            {
                Put(NmAttributes.InjectedDoseBq, DicomTagMap.Number(seq.Items[0], FellowOakDicom.DicomTag.RadionuclideTotalDose));
                Put(NmAttributes.HalfLifeSeconds, DicomTagMap.Number(seq.Items[0], FellowOakDicom.DicomTag.RadionuclideHalfLife));
                // the injection's date and time: Radiopharmaceutical Start DateTime (0018,1078) when present, else the start time alone
                var startDateTime = DicomFileReader.Text(seq.Items[0], FellowOakDicom.DicomTag.RadiopharmaceuticalStartDateTime);
                injectionDate = DateOnlyOf(startDateTime);
                var startTime = startDateTime is { Length: > 8 } ? startDateTime[8..] : DicomFileReader.Text(seq.Items[0], FellowOakDicom.DicomTag.RadiopharmaceuticalStartTime);
                Put(NmAttributes.InjectionSeconds, SecondsOfDay(startTime) ?? SecondsOfDay(DicomFileReader.Text(seq.Items[0], FellowOakDicom.DicomTag.RadiopharmaceuticalStartTime)));
            }
            // Decay Correction START refers to the series' start: the Series Time (else the acquisition time), with the date that goes with it
            var seriesTime = SecondsOfDay(DicomFileReader.Text(ds, FellowOakDicom.DicomTag.SeriesTime));
            var scan = seriesTime ?? SecondsOfDay(DicomFileReader.Text(ds, FellowOakDicom.DicomTag.AcquisitionTime));
            Put(NmAttributes.ScanSeconds, scan);
            var scanDate = seriesTime is not null
                ? DateOnlyOf(DicomFileReader.Text(ds, FellowOakDicom.DicomTag.SeriesDate))
                : DateOnlyOf(DicomFileReader.Text(ds, FellowOakDicom.DicomTag.AcquisitionDate)) ?? DateOnlyOf(DicomFileReader.Text(ds, FellowOakDicom.DicomTag.AcquisitionDateTime));
            if (injectionDate is { } inj && scanDate is { } sc) Put(NmAttributes.DayOffset, sc.DayNumber - inj.DayNumber);
        }
        catch (Exception e) when (e is System.IO.IOException or FellowOakDicom.DicomException or UnauthorizedAccessException)
        {
            // the analysis then says which header value is missing
        }
    }

    /// <summary>The date of a DICOM date (YYYYMMDD) or date-time (YYYYMMDDHHMMSS...); null when it is not one.</summary>
    public static DateOnly? DateOnlyOf(string? text) =>
        text is { Length: >= 8 } t && DateOnly.TryParseExact(t[..8], "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    /// <summary>
    /// The MR header values the readout analyses need (<see cref="QaAttributes.PixelBandwidthHz"/>, <see cref="QaAttributes.ImagingFrequencyMhz"/>,
    /// <see cref="QaAttributes.PhaseEncodingDirection"/>), read from the first file. A file that cannot be read adds none: the analysis then says
    /// which value to type.
    /// </summary>
    private static void AddMrAttributes(DicomHeader first, Dictionary<string, string> attributes)
    {
        if (first.FilePath is not { Length: > 0 } path || !System.IO.File.Exists(path)) return;
        try
        {
            DicomSetup.EnsureInitialised();
            var ds = FellowOakDicom.DicomFile.Open(path, FellowOakDicom.FileReadOption.SkipLargeTags).Dataset;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (DicomTagMap.Number(ds, FellowOakDicom.DicomTag.PixelBandwidth) is { } bw && double.IsFinite(bw)) attributes[QaAttributes.PixelBandwidthHz] = bw.ToString(inv);
            if (DicomTagMap.Number(ds, FellowOakDicom.DicomTag.ImagingFrequency) is { } mhz && double.IsFinite(mhz)) attributes[QaAttributes.ImagingFrequencyMhz] = mhz.ToString(inv);
            if (DicomFileReader.Text(ds, FellowOakDicom.DicomTag.InPlanePhaseEncodingDirection) is { Length: > 0 } pe) attributes[QaAttributes.PhaseEncodingDirection] = pe.Trim().ToUpperInvariant();
        }
        catch (Exception e) when (e is System.IO.IOException or FellowOakDicom.DicomException or UnauthorizedAccessException)
        {
            // the analysis then says which header value is missing
        }
    }

    /// <summary>A DICOM time (HHMMSS[.ffffff]) as seconds after midnight; null when it is not one.</summary>
    public static double? SecondsOfDay(string? time)
    {
        if (string.IsNullOrWhiteSpace(time)) return null;
        var t = time.Trim().Replace(":", string.Empty, StringComparison.Ordinal);
        if (t.Length < 2 || !t.Take(2).All(char.IsAsciiDigit)) return null;
        double h = int.Parse(t[..2], System.Globalization.CultureInfo.InvariantCulture);
        double m = t.Length >= 4 && char.IsAsciiDigit(t[2]) && char.IsAsciiDigit(t[3]) ? int.Parse(t[2..4], System.Globalization.CultureInfo.InvariantCulture) : 0;
        double s = t.Length > 4 && double.TryParse(t[4..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sec) ? sec : 0;
        return h * 3600 + m * 60 + s;
    }

    /// <summary>True when <paramref name="series"/> is a single sagittal image or a few (a localizer): rows along y and columns along z.</summary>
    public static bool IsSagittalLocalizer(ImportedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.FrameCount is < 1 or > 3) return false;
        // any of its images (a three-plane localizer holds an axial and a coronal one too): row direction ≈ ±y, column direction ≈ ±z
        return Enumerable.Range(0, series.FrameCount).Any(i => Geometry(series, i) is { Orientation: var o } && Math.Abs(o[1]) > 0.9 && Math.Abs(o[5]) > 0.9);
    }
}
