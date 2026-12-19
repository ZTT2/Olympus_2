using System.Globalization;
using FellowOakDicom;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Tests.Imaging;

/// <summary>Synthetic CT radiation dose structured reports (TID 10011 / 10013) for the RDSR reader and import tests.</summary>
public static class SyntheticRdsr
{
    /// <summary>One CT acquisition of a synthetic report; a null value is left out of the report.</summary>
    public sealed record Acquisition(string? Protocol, string? Region, double? Ctdivol, double? Dlp, int? PhantomCm = 32, double? Kvp = 120,
        double? Ssde = null, bool Localizer = false, string CtdivolUnit = "mGy", double? WedMm = null, double? EffectiveMm = null);

    public static DicomDataset Code(string value, string scheme, string meaning) => new()
    {
        { DicomTag.CodeValue, value }, { DicomTag.CodingSchemeDesignator, scheme }, { DicomTag.CodeMeaning, meaning },
    };

    private static DicomDataset Item(string valueType, DicomDataset concept)
    {
        var item = new DicomDataset { { DicomTag.RelationshipType, "CONTAINS" }, { DicomTag.ValueType, valueType } };
        item.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, concept));
        return item;
    }

    public static DicomDataset Num(string code, string meaning, double value, string unit)
    {
        var item = Item("NUM", Code(code, "DCM", meaning));
        var measured = new DicomDataset { { DicomTag.NumericValue, value.ToString("0.####", CultureInfo.InvariantCulture) } };
        measured.Add(new DicomSequence(DicomTag.MeasurementUnitsCodeSequence, Code(unit, "UCUM", unit)));
        item.Add(new DicomSequence(DicomTag.MeasuredValueSequence, measured));
        return item;
    }

    public static DicomDataset CodeItem(string code, string meaning, DicomDataset value)
    {
        var item = Item("CODE", Code(code, "DCM", meaning));
        item.Add(new DicomSequence(DicomTag.ConceptCodeSequence, value));
        return item;
    }

    public static DicomDataset Text(string code, string meaning, string text)
    {
        var item = Item("TEXT", Code(code, "DCM", meaning));
        item.Add(DicomTag.TextValue, text);
        return item;
    }

    public static DicomDataset Container(string code, string meaning, IEnumerable<DicomDataset> children)
    {
        var item = Item("CONTAINER", Code(code, "DCM", meaning));
        item.Add(DicomTag.ContinuityOfContent, "SEPARATE");
        item.Add(new DicomSequence(DicomTag.ContentSequence, children.ToArray()));
        return item;
    }

    private static DicomDataset AcquisitionItem(Acquisition a)
    {
        var children = new List<DicomDataset>();
        if (a.Protocol is { } p) children.Add(Text("125203", "Acquisition Protocol", p));
        if (a.Region is { } r) children.Add(CodeItem("123014", "Target Region", Code("T-D0010", "SRT", r)));
        children.Add(CodeItem("113820", "CT Acquisition Type", a.Localizer
            ? Code("113805", "DCM", "Constant Angle Acquisition")
            : Code("P5-08001", "SRT", "Spiral Acquisition")));
        if (a.Kvp is { } kv)
            children.Add(Container("113822", "CT Acquisition Parameters", new[]
            {
                Num("113824", "Exposure Time", 5, "s"),
                Container("113831", "CT X-Ray Source Parameters", new[]
                {
                    Text("113832", "Identification of the X-Ray Source", "A"), Num("113733", "KVP", kv, "kV"),
                }),
                // A second source, whose kVp must not replace the first one's.
                Container("113831", "CT X-Ray Source Parameters", new[] { Num("113733", "KVP", 80, "kV") }),
            }));
        var dose = new List<DicomDataset>();
        if (a.Ctdivol is { } c) dose.Add(Num("113830", "Mean CTDIvol", c, a.CtdivolUnit));
        if (a.PhantomCm is { } ph)
            dose.Add(CodeItem("113835", "CTDIw Phantom Type", ph == 16
                ? Code("113690", "DCM", "IEC Head Dosimetry Phantom")
                : Code("113691", "DCM", "IEC Body Dosimetry Phantom")));
        if (a.Dlp is { } d) dose.Add(Num("113838", "DLP", d, "mGy.cm"));
        if (a.Ssde is { } s) dose.Add(Num("113930", "Size Specific Dose Estimation", s, "mGy"));
        // the size behind the SSDE (B4.03); the reader goes by the concept's meaning, so the test codes are placeholders
        if (a.WedMm is { } w) dose.Add(Num("TEST-WED", "Water Equivalent Diameter", w, "mm"));
        if (a.EffectiveMm is { } e) dose.Add(Num("TEST-EFF", "Derived Effective Diameter", e / 10, "cm"));
        if (dose.Count > 0) children.Add(Container("113829", "CT Dose", dose));
        return Container("113819", "CT Acquisition", children);
    }

    /// <summary>A CT dose report: DLP total (when given), the acquisitions, the device observer serial in the content.</summary>
    public static DicomDataset Ct(string studyUid, IEnumerable<Acquisition> acquisitions, double? dlpTotal = null, string? deviceSerial = null,
        string? observerSerial = null, string? accession = "ACC-1", DateTime? studyDate = null, string? stationName = null)
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SOPClassUID, RdsrReader.RdsrSopClass },
            { DicomTag.SOPInstanceUID, DicomUID.Generate().UID },
            { DicomTag.StudyInstanceUID, studyUid },
            { DicomTag.SeriesInstanceUID, DicomUID.Generate().UID },
            { DicomTag.Modality, "SR" },
            { DicomTag.StudyDate, (studyDate ?? new DateTime(2026, 11, 2)).ToString("yyyyMMdd", CultureInfo.InvariantCulture) },
            { DicomTag.PatientName, "DOE^JANE" },
            { DicomTag.PatientID, "MRN-777" },
            { DicomTag.Manufacturer, "SIEMENS" },
            { DicomTag.ValueType, "CONTAINER" },
        };
        if (accession is not null) ds.Add(DicomTag.AccessionNumber, accession);
        if (deviceSerial is not null) ds.Add(DicomTag.DeviceSerialNumber, deviceSerial);
        if (stationName is not null) ds.Add(DicomTag.StationName, stationName);
        ds.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, Code("113701", "DCM", "X-Ray Radiation Dose Report")));

        var content = new List<DicomDataset>
        {
            CodeItem("121058", "Procedure reported", Code("P5-08000", "SRT", "Computed Tomography X-Ray")),
        };
        if (observerSerial is not null) content.Add(Text("121012", "Device Observer Serial Number", observerSerial));
        if (dlpTotal is { } total)
            content.Add(Container("113811", "CT Accumulated Dose Data", new[]
            {
                Num("113812", "Total Number of Irradiation Events", 3, "{events}"), Num("113813", "CT Dose Length Product Total", total, "mGy.cm"),
            }));
        content.AddRange(acquisitions.Select(AcquisitionItem));
        ds.Add(new DicomSequence(DicomTag.ContentSequence, content.ToArray()));
        return ds;
    }

    /// <summary>A routine abdomen-pelvis report: a localizer and one helical scan.</summary>
    public static DicomDataset AbdomenPelvis(string studyUid, double ctdivol = 10, double dlp = 480, string? deviceSerial = "CT-12345",
        string protocol = "Abd Pelvis Routine") =>
        Ct(studyUid, new[]
        {
            new Acquisition("Topogram", "Abdomen and Pelvis", 0.1, 2.5, Kvp: 120, Localizer: true),
            new Acquisition(protocol, "Abdomen and Pelvis", ctdivol, dlp, Ssde: ctdivol * 1.3),
        }, dlpTotal: dlp + 2.5, deviceSerial: deviceSerial);

    public static string Save(DicomDataset ds, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        new DicomFile(ds).Save(path);
        return path;
    }
}
