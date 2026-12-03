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
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Services.Dicom;

/// <summary>What the DX writer writes: one simulated radiograph and where the files go.</summary>
/// <param name="Radiograph">The radiograph (images, technique, doses).</param>
/// <param name="UnitModelName">The simulated unit's name (Manufacturer's Model Name gets "Simulated " in front).</param>
/// <param name="StudyDescription">Study Description, e.g. "Chest X-ray, PA and lateral".</param>
/// <param name="OutputFolder">An empty or new folder for this exposure's files.</param>
public sealed record DxDicomRequest(RadiographResult Radiograph, string UnitModelName, string StudyDescription, string OutputFolder)
{
    /// <summary>Study date and time (UTC); null means now.</summary>
    public DateTime? StudyDateTimeUtc { get; init; }

    /// <summary>
    /// The study's stored key: when set, the study-level identifiers derive from it so several exposures (PA and lateral) share one study;
    /// null mints fresh ones.
    /// </summary>
    public string? StudyKey { get; init; }

    /// <summary>Series number of this exposure's for-presentation image; for-processing and the dose report take the next two (D14).</summary>
    public int FirstSeriesNumber { get; init; } = 1;
}

/// <summary>The files written: for-presentation image, for-processing image, dose report, and the shared study UID.</summary>
public sealed record DxDicomResult(string ForPresentationFile, string ForProcessingFile, string DoseReportFile, string StudyUid, string ForPresentationSeriesUid);

/// <summary>
/// Writes a simulated radiograph (Sim Rad DX, D14) as three objects of one study: a Digital X-Ray Image for presentation (12-bit,
/// MONOCHROME2, processed), a Digital X-Ray Image for processing (16-bit, linear in receptor kerma, 1 unit = 10 nGy RQA5-equivalent),
/// and an X-Ray Radiation Dose SR (TID 10001, one projection irradiation event; organ and effective doses as content items coded in
/// the private scheme <see cref="OlympusScheme"/>). The simulation markers are those of the CT writer: Synthetic Data YES, SIMULATED in
/// Image Type, the simulated patient name and identifiers, the Olympus private creator, and the burned-in SIMULATED band in the
/// images' top rows, so the series guard refuses them as patient data.
/// </summary>
public static class DicomDxWriter
{
    public const string DxForPresentation = "1.2.840.10008.5.1.4.1.1.1.1";
    public const string DxForProcessing = "1.2.840.10008.5.1.4.1.1.1.1.1";
    public const string XRayRadiationDoseSr = "1.2.840.10008.5.1.4.1.1.88.67";
    public const string ComprehensiveSrTemplateIdentifier = "10001";

    /// <summary>Private coding scheme of the Olympus content items (DICOM reserves designators starting "99" for private schemes).</summary>
    public const string OlympusScheme = "99OLYMPUS";

    public static async Task<DxDicomResult> WriteAsync(DxDicomRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RadiographResult r = request.Radiograph;
        if (r.Columns > ushort.MaxValue || r.Rows > ushort.MaxValue || r.Columns < DicomSimulationWriter.MinimumSize || r.Rows < DicomSimulationWriter.MinimumSize)
            throw new ArgumentException("The radiograph's size is outside what DICOM rows and columns allow.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.OutputFolder)) throw new ArgumentException("No output folder.", nameof(request));
        DicomSetup.EnsureInitialised();
        Directory.CreateDirectory(request.OutputFolder);
        if (Directory.EnumerateFileSystemEntries(request.OutputFolder).Any())
            throw new IOException("The output folder is not empty; simulated images are never mixed with other files: " + request.OutputFolder);

        DateTime when = request.StudyDateTimeUtc ?? DateTime.UtcNow;
        Ids ids = IdsFor(request.StudyKey);
        string presentationSeries = Uid(), processingSeries = Uid(), doseSeries = Uid();
        string presentationSop = Uid(), processingSop = Uid();

        DicomDataset present = Image(request, ids, when, presentationSeries, presentationSop, request.FirstSeriesNumber, forPresentation: true);
        DicomDataset process = Image(request, ids, when, processingSeries, processingSop, request.FirstSeriesNumber + 1, forPresentation: false);
        DicomDataset dose = DoseReport(request, ids, when, doseSeries, request.FirstSeriesNumber + 2, [presentationSop, processingSop]);

        string Path(string name) => System.IO.Path.Combine(request.OutputFolder, name);
        cancellationToken.ThrowIfCancellationRequested();
        await new DicomFile(present).SaveAsync(Path("0001.dcm")).ConfigureAwait(false);
        await new DicomFile(process).SaveAsync(Path("0002.dcm")).ConfigureAwait(false);
        await new DicomFile(dose).SaveAsync(Path("0003.dcm")).ConfigureAwait(false);
        return new DxDicomResult(Path("0001.dcm"), Path("0002.dcm"), Path("0003.dcm"), ids.Study, presentationSeries);
    }

    private sealed record Ids(string Study, string PatientId, string Serial);

    private static Ids IdsFor(string? studyKey)
    {
        if (string.IsNullOrEmpty(studyKey))
        {
            string random = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            return new Ids(Uid(), SimulationMarkers.PatientIdPrefix + random, SimulationMarkers.SerialPrefix + random);
        }
        byte[] Hash(string label) => System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(studyKey + "|" + label));
        string study = "2.25." + new System.Numerics.BigInteger(Hash("study").AsSpan(0, 16), isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture);
        string shortId = Convert.ToHexString(Hash("id"), 0, 4);
        return new Ids(study, SimulationMarkers.PatientIdPrefix + shortId, SimulationMarkers.SerialPrefix + shortId);
    }

    private static string Uid() => DicomUIDGenerator.GenerateDerivedFromUUID().UID;

    private static string Ds(double v) => DicomSimulationWriter.Ds(v);

    /// <summary>Patient, study, equipment and marker attributes shared by the three objects.</summary>
    private static void Common(DicomDataset ds, DxDicomRequest q, Ids ids, DateTime when, string seriesUid, int seriesNumber, string modality, string seriesDescription)
    {
        string date = when.ToString("yyyyMMdd", CultureInfo.InvariantCulture), time = when.ToString("HHmmss", CultureInfo.InvariantCulture);
        ds.AddOrUpdate(DicomTag.StudyDate, date);
        ds.AddOrUpdate(DicomTag.SeriesDate, date);
        ds.AddOrUpdate(DicomTag.ContentDate, date);
        ds.AddOrUpdate(DicomTag.StudyTime, time);
        ds.AddOrUpdate(DicomTag.SeriesTime, time);
        ds.AddOrUpdate(DicomTag.ContentTime, time);
        ds.AddOrUpdate(DicomTag.AccessionNumber, string.Empty);
        ds.AddOrUpdate(DicomTag.Modality, modality);
        ds.Add(new DicomCodeString(SimulationMarkers.SyntheticData, SimulationMarkers.SyntheticDataYes));
        ds.AddOrUpdate(DicomTag.Manufacturer, SimulationMarkers.Manufacturer);
        ds.AddOrUpdate(DicomTag.ManufacturerModelName, DicomSimulationWriter.ToAsciiLongString("Simulated " + q.UnitModelName));
        ds.AddOrUpdate(DicomTag.DeviceSerialNumber, ids.Serial);
        ds.AddOrUpdate(DicomTag.SoftwareVersions, DicomSimulationWriter.ProgramVersion());
        ds.AddOrUpdate(DicomTag.ReferringPhysicianName, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyDescription, DicomSimulationWriter.ToAsciiLongString(q.StudyDescription));
        ds.AddOrUpdate(DicomTag.SeriesDescription, DicomSimulationWriter.ToAsciiLongString(seriesDescription));
        ds.AddOrUpdate(DicomTag.PatientName, SimulationMarkers.PatientName);
        ds.AddOrUpdate(DicomTag.PatientID, ids.PatientId);
        ds.AddOrUpdate(DicomTag.PatientBirthDate, string.Empty);
        ds.AddOrUpdate(DicomTag.PatientSex, string.Empty);
        ds.AddOrUpdate(DicomTag.StudyInstanceUID, ids.Study);
        ds.AddOrUpdate(DicomTag.SeriesInstanceUID, seriesUid);
        ds.AddOrUpdate(DicomTag.StudyID, "1");
        ds.AddOrUpdate(DicomTag.SeriesNumber, seriesNumber.ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.InstanceNumber, "1");
        ds.Add(new DicomLongString(new DicomTag(0x0033, 0x0010), SimulationMarkers.PrivateCreator));
    }

    private static (string View, string BodyPart) ViewNames(RadiographView v) => v switch
    {
        RadiographView.ChestApPortable => ("AP", "CHEST"),
        RadiographView.ChestPa => ("PA", "CHEST"),
        RadiographView.ChestLateral => ("LL", "CHEST"),
        RadiographView.PelvisAp => ("AP", "PELVIS"),
        _ => ("", ""),
    };

    private static DicomDataset Image(DxDicomRequest q, Ids ids, DateTime when, string seriesUid, string sopUid, int seriesNumber, bool forPresentation)
    {
        RadiographResult r = q.Radiograph;
        (string view, string bodyPart) = ViewNames(r.View);
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        string description = $"{bodyPart} {view} {(forPresentation ? "FOR PRESENTATION" : "FOR PROCESSING")}";
        Common(ds, q, ids, when, seriesUid, seriesNumber, "DX", description);
        ds.AddOrUpdate(DicomTag.SOPClassUID, forPresentation ? DxForPresentation : DxForProcessing);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, sopUid);
        ds.AddOrUpdate(DicomTag.ImageType, "ORIGINAL", "PRIMARY", "", SimulationMarkers.ImageTypeToken);
        ds.AddOrUpdate(DicomTag.PresentationIntentType, forPresentation ? "FOR PRESENTATION" : "FOR PROCESSING");
        ds.AddOrUpdate(DicomTag.AcquisitionDate, when.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.AcquisitionTime, when.ToString("HHmmss", CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.BurnedInAnnotation, "YES");
        ds.AddOrUpdate(DicomTag.BodyPartExamined, bodyPart);
        ds.AddOrUpdate(DicomTag.ViewPosition, view);
        ds.AddOrUpdate(DicomTag.PatientOrientation, r.PatientOrientation.Split('\\'));
        ds.AddOrUpdate(DicomTag.ImageLaterality, "U");
        ds.AddOrUpdate(DicomTag.PositionerType, "NONE");

        // Technique and dose (DX Series, DX Positioning, X-Ray Acquisition Dose, X-Ray Generation, X-Ray Grid, X-Ray Filtration).
        ds.AddOrUpdate(DicomTag.KVP, Ds(r.Technique.Kvp));
        ds.AddOrUpdate(DicomTag.Exposure, ((int)Math.Round(r.Mas)).ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.ExposureInuAs, (int)Math.Round(r.Mas * 1000));
        ds.AddOrUpdate(DicomTag.ExposureControlMode, r.Mode == ExposureMode.Aec ? "AUTOMATIC" : "MANUAL");
        ds.AddOrUpdate(DicomTag.DistanceSourceToDetector, Ds(r.Geometry.SourceToImageMm));
        ds.AddOrUpdate(DicomTag.DistanceSourceToPatient, Ds(r.SourceToSkinMm));
        ds.AddOrUpdate(DicomTag.EstimatedRadiographicMagnificationFactor, Ds(r.Geometry.SourceToImageMm / r.SourceToSkinMm));
        ds.AddOrUpdate(DicomTag.ImageAndFluoroscopyAreaDoseProduct, Ds(r.DapGyCm2 * 10.0)); // dGy·cm²
        ds.AddOrUpdate(DicomTag.EntranceDoseInmGy, Ds(r.IncidentAirKermaMGy));
        ds.AddOrUpdate(DicomTag.ExposureIndex, Ds(r.ExposureIndex));
        ds.AddOrUpdate(DicomTag.TargetExposureIndex, Ds(r.TargetExposureIndex));
        ds.AddOrUpdate(DicomTag.DeviationIndex, Ds(r.DeviationIndex));
        ds.AddOrUpdate(DicomTag.AnodeTargetMaterial, "TUNGSTEN");
        ds.AddOrUpdate(DicomTag.FilterMaterial, "ALUMINUM");
        ds.AddOrUpdate(DicomTag.FilterThicknessMinimum, Ds(r.Technique.FiltrationAlMm));
        ds.AddOrUpdate(DicomTag.FilterThicknessMaximum, Ds(r.Technique.FiltrationAlMm));
        ds.AddOrUpdate(DicomTag.Grid, r.Grid ? new[] { "FOCUSED", "RECIPROCATING" } : new[] { "NONE" });
        ds.AddOrUpdate(DicomTag.DetectorType, "SCINTILLATOR");
        ds.AddOrUpdate(DicomTag.DetectorConfiguration, "AREA");
        ds.AddOrUpdate(DicomTag.ImagerPixelSpacing, Ds(r.Geometry.PitchMm), Ds(r.Geometry.PitchMm));

        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)r.Rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)r.Columns);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.RescaleIntercept, "0");
        ds.AddOrUpdate(DicomTag.RescaleSlope, "1");
        ds.AddOrUpdate(DicomTag.RescaleType, "US");
        ushort[] stored;
        if (forPresentation)
        {
            ds.AddOrUpdate(DicomTag.BitsStored, (ushort)12);
            ds.AddOrUpdate(DicomTag.HighBit, (ushort)11);
            ds.AddOrUpdate(DicomTag.PixelIntensityRelationship, "LOG");
            ds.AddOrUpdate(DicomTag.PixelIntensityRelationshipSign, (short)-1); // higher values: less x-ray intensity
            ds.AddOrUpdate(DicomTag.WindowCenter, Ds(RadiographProcessing.MaxPresentationValue / 2.0));
            ds.AddOrUpdate(DicomTag.WindowWidth, Ds(RadiographProcessing.MaxPresentationValue + 1));
            stored = (ushort[])r.ForPresentation.Clone();
            DicomSimulationWriter.BurnBand(stored, r.Columns, RadiographProcessing.MaxPresentationValue);
        }
        else
        {
            ds.AddOrUpdate(DicomTag.BitsStored, (ushort)16);
            ds.AddOrUpdate(DicomTag.HighBit, (ushort)15);
            ds.AddOrUpdate(DicomTag.PixelIntensityRelationship, "LIN");
            ds.AddOrUpdate(DicomTag.PixelIntensityRelationshipSign, (short)1);
            ds.AddOrUpdate(DicomTag.ImageComments, FormattableString.Invariant(
                $"Linear in receptor air kerma: 1 unit = {1000.0 / RadiographProcessing.ForProcessingUnitsPerMicroGray:G3} nGy (RQA5-equivalent)"));
            stored = (ushort[])r.ForProcessing.Clone();
            DicomSimulationWriter.BurnBand(stored, r.Columns, ushort.MaxValue);
        }
        var bytes = new byte[stored.Length * 2];
        Buffer.BlockCopy(stored, 0, bytes, 0, bytes.Length); // little-endian machines only (as the readers)
        DicomPixelData.Create(ds, true).AddFrame(new MemoryByteBuffer(bytes));
        return ds;
    }

    // ---- Dose SR (TID 10001) ----

    private static DicomDataset Code(string value, string scheme, string meaning) => new()
    {
        { DicomTag.CodeValue, value }, { DicomTag.CodingSchemeDesignator, scheme }, { DicomTag.CodeMeaning, meaning },
    };

    private static DicomDataset Item(string relationship, string valueType, DicomDataset concept)
    {
        var item = new DicomDataset { { DicomTag.RelationshipType, relationship }, { DicomTag.ValueType, valueType } };
        item.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, concept));
        return item;
    }

    private static DicomDataset Num(DicomDataset concept, double value, DicomDataset unit, string relationship = "CONTAINS")
    {
        DicomDataset item = Item(relationship, "NUM", concept);
        var measured = new DicomDataset { { DicomTag.NumericValue, Ds(value) } };
        measured.Add(new DicomSequence(DicomTag.MeasurementUnitsCodeSequence, unit));
        item.Add(new DicomSequence(DicomTag.MeasuredValueSequence, measured));
        return item;
    }

    private static DicomDataset CodeItem(DicomDataset concept, DicomDataset value, string relationship = "CONTAINS")
    {
        DicomDataset item = Item(relationship, "CODE", concept);
        item.Add(new DicomSequence(DicomTag.ConceptCodeSequence, value));
        return item;
    }

    private static DicomDataset Text(DicomDataset concept, string text, string relationship = "CONTAINS")
    {
        DicomDataset item = Item(relationship, "TEXT", concept);
        item.Add(DicomTag.TextValue, text);
        return item;
    }

    private static DicomDataset Container(DicomDataset concept, string relationship, params DicomDataset[] children)
    {
        DicomDataset item = Item(relationship, "CONTAINER", concept);
        item.Add(DicomTag.ContinuityOfContent, "SEPARATE");
        item.Add(new DicomSequence(DicomTag.ContentSequence, children));
        return item;
    }

    private static DicomDataset Ucum(string code, string meaning) => Code(code, "UCUM", meaning);

    private static DicomDataset DoseReport(DxDicomRequest q, Ids ids, DateTime when, string seriesUid, int seriesNumber, string[] imageSops)
    {
        RadiographResult r = q.Radiograph;
        (string view, string bodyPart) = ViewNames(r.View);
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        Common(ds, q, ids, when, seriesUid, seriesNumber, "SR", "X-Ray Radiation Dose Report");
        ds.AddOrUpdate(DicomTag.SOPClassUID, XRayRadiationDoseSr);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, Uid());
        ds.AddOrUpdate(DicomTag.CompletionFlag, "COMPLETE");
        ds.AddOrUpdate(DicomTag.VerificationFlag, "UNVERIFIED");
        ds.AddOrUpdate(DicomTag.ValueType, "CONTAINER");
        ds.AddOrUpdate(DicomTag.ContinuityOfContent, "SEPARATE");
        ds.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, Code("113701", "DCM", "X-Ray Radiation Dose Report")));
        ds.Add(new DicomSequence(DicomTag.ContentTemplateSequence, new DicomDataset
        {
            { DicomTag.MappingResource, "DCMR" }, { DicomTag.TemplateIdentifier, ComprehensiveSrTemplateIdentifier },
        }));
        ds.Add(new DicomSequence(DicomTag.ReferencedPerformedProcedureStepSequence));
        ds.Add(new DicomSequence(DicomTag.PerformedProcedureCodeSequence));

        DicomDataset gy = Ucum("Gy", "Gy"), gym2 = Ucum("Gy.m2", "Gy.m2"), kv = Ucum("kV", "kV"), uas = Ucum("uA.s", "uA.s"), mm = Ucum("mm", "mm"),
            m2 = Ucum("m2", "m2"), msv = Ucum("mSv", "mSv"), mgy = Ucum("mGy", "mGy");
        double fieldAreaM2 = r.FieldWidthMm * r.FieldHeightMm * 1e-6; // at the image receptor
        string target = bodyPart == "CHEST" ? "Chest" : "Pelvis";
        DicomDataset targetCode = bodyPart == "CHEST" ? Code("T-D3000", "SRT", "Chest") : Code("T-D6000", "SRT", "Pelvis");

        var organs = new List<DicomDataset>();
        for (int i = 0; i < r.OrganDoses.Tissues.Count; i++)
        {
            TissueDose t = r.OrganDoses.Tissues[i];
            organs.Add(Num(Code(FormattableString.Invariant($"ORGAN{i + 1:D2}"), OlympusScheme, t.Tissue + " absorbed dose (simulated)"), t.DoseMGy, mgy));
        }
        organs.Add(Num(Code("EFFECTIVE-DOSE", OlympusScheme, "Effective dose, ICRP 103 (simulated)"), r.OrganDoses.EffectiveDoseMSv, msv));
        organs.Add(Num(Code("ESAK", OlympusScheme, "Entrance surface air kerma with backscatter (simulated)"), r.EntranceSurfaceAirKermaMGy, mgy));
        organs.Add(Text(Code("DOSE-METHOD", OlympusScheme, "Dose method"), r.OrganDoses.Method));

        var eventItems = new List<DicomDataset>
        {
            CodeItem(Code("113764", "DCM", "Acquisition Plane"), Code("113622", "DCM", "Single Plane")),
            Item("CONTAINS", "UIDREF", Code("113769", "DCM", "Irradiation Event UID")),
            CodeItem(Code("113721", "DCM", "Irradiation Event Type"), Code("113611", "DCM", "Stationary Acquisition")),
            CodeItem(Code("123014", "DCM", "Target Region"), targetCode),
            Num(Code("122130", "DCM", "Dose Area Product"), r.DapGyCm2 * 1e-4, gym2),
            Num(Code("113738", "DCM", "Dose (RP)"), r.IncidentAirKermaMGy * 1e-3, gy),
            Num(Code("113733", "DCM", "KVP"), r.Technique.Kvp, kv),
            Num(Code("113736", "DCM", "Exposure"), r.Mas * 1000.0, uas),
            Num(Code("113750", "DCM", "Distance Source to Detector"), r.Geometry.SourceToImageMm, mm),
            Num(Code("113790", "DCM", "Collimated Field Area"), fieldAreaM2, m2),
            Text(Code("125203", "DCM", "Acquisition Protocol"), $"{target} {view} (simulated)"),
        };
        eventItems[1].Add(DicomTag.UID, Uid());
        foreach (DicomDataset o in organs) eventItems.Add(o);

        DicomDataset accumulated = Container(Code("113702", "DCM", "Accumulated X-Ray Dose Data"), "CONTAINS",
            CodeItem(Code("113764", "DCM", "Acquisition Plane"), Code("113622", "DCM", "Single Plane"), "HAS CONCEPT MOD"),
            Container(Code("113704", "DCM", "Projection X-Ray"), "CONTAINS",
                Num(Code("113722", "DCM", "Dose Area Product Total"), r.DapGyCm2 * 1e-4, gym2),
                Num(Code("113725", "DCM", "Dose (RP) Total"), r.IncidentAirKermaMGy * 1e-3, gy)));

        var content = new List<DicomDataset>
        {
            CodeItem(Code("121058", "DCM", "Procedure reported"), Code("113704", "DCM", "Projection X-Ray"), "HAS CONCEPT MOD"),
            CodeItem(Code("113705", "DCM", "Scope of Accumulation"), Code("113014", "DCM", "Study"), "HAS OBS CONTEXT"),
            accumulated,
            Container(Code("113706", "DCM", "Irradiation Event X-Ray Data"), "CONTAINS", eventItems.ToArray()),
            Text(Code("121106", "DCM", "Comment"), "Simulated exposure of a synthetic phantom; not a patient. Images: " + string.Join(", ", imageSops)),
        };
        ds.Add(new DicomSequence(DicomTag.ContentSequence, content.ToArray()));
        return ds;
    }
}
