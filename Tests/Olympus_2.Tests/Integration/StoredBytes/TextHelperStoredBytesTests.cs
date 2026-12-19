using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-63 characterisation: the managers that trim a typed text and store NULL for a blank one (the private helpers and the
/// inline ternaries that now call <c>TextTools.NullIfBlank</c>) store the same bytes after the change: padded text trimmed,
/// whitespace-only text NULL (never empty text), inner spacing untouched. The expected text was recorded on the code
/// before the change.
/// </summary>
public class TextHelperStoredBytesTests
{
    /// <summary>Recorded on the code before WP-63.</summary>
    private const string ServiceCallStored = """
        -- ServiceCalls
        ID=integer:1
        UnitID=integer:1
        OpenedDate=text:'2026-11-02T00:00:00.0000000'
        ClosedDate=null:NULL
        Vendor=text:'GE  Healthcare'
        Description=text:'Tube arcing'
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ServiceCalls
        ID=integer:2
        UnitID=integer:1
        OpenedDate=text:'2026-11-03T00:00:00.0000000'
        ClosedDate=null:NULL
        Vendor=text:'Siemens'
        Description=text:'Fixed'
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ServiceCall'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Unit S/N SN-1, GE  Healthcare, opened 2026-11-02'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ServiceCall'
        EntityID=text:'2'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Unit S/N SN-1, Siemens, opened 2026-11-03'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ServiceCall'
        EntityID=text:'2'
        Action=text:'Changed'
        Field=text:'Description'
        OldValue=null:NULL
        NewValue=text:'Fixed'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        """;

    /// <summary>Recorded on the code before WP-63.</summary>
    private const string SiteContactStored = """
        -- SiteContacts
        ID=integer:1
        SiteID=integer:1
        Name=text:'Pat Jones'
        Role=text:'Chief   physicist'
        Phone=null:NULL
        Email=text:'pat@example.org'
        Notes=null:NULL
        IsPrimary=integer:1
        Receives=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'SiteContact'
        EntityID=text:'1'
        Action=text:'Created'
        Field=text:'Name'
        OldValue=null:NULL
        NewValue=text:'Pat Jones'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        """;

    /// <summary>Recorded on the code before WP-63.</summary>
    private const string InstrumentStored = """
        -- TestInstruments
        ID=integer:1
        Name=text:'Dose calibrator'
        Category=null:NULL
        Make=null:NULL
        Model=null:NULL
        SerialNumber=null:NULL
        CalibrationDate=null:NULL
        CalibrationDue=null:NULL
        CalibratedBy=null:NULL
        CertificateNumber=null:NULL
        Notes=null:NULL
        Retired=integer:0
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        Nuclide=null:NULL
        Activity=null:NULL
        ActivityUnit=null:NULL
        ActivityReferenceDate=null:NULL
        ActivityReferenceTime=null:NULL
        MaxReading=null:NULL
        ReadingUnit=null:NULL
        CalibrationLeadDays=null:NULL
        LabSentDate=null:NULL
        LabReturnDue=null:NULL
        PairedInstrumentID=null:NULL
        CalibrationCoefficient=null:NULL
        CoefficientUnit=null:NULL
        ReferenceTemperature=null:NULL
        ReferencePressure=null:NULL
        QualityFactors=null:NULL
        CalibratedKvpMin=null:NULL
        CalibratedKvpMax=null:NULL
        CalibratedRateMin=null:NULL
        CalibratedRateMax=null:NULL
        CalibratedRateUnit=null:NULL
        BeamQualities=null:NULL
        ExemptActivity=null:NULL
        ConstancyReference=null:NULL
        ConstancyUnit=null:NULL
        ConstancyTolerance=null:NULL
        CalibrationUncertainty=null:NULL
        UncertaintyCoverage=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- TestInstruments
        ID=integer:2
        Name=text:'Survey meter'
        Category=null:NULL
        Make=null:NULL
        Model=null:NULL
        SerialNumber=null:NULL
        CalibrationDate=null:NULL
        CalibrationDue=null:NULL
        CalibratedBy=null:NULL
        CertificateNumber=null:NULL
        Notes=null:NULL
        Retired=integer:0
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        Nuclide=null:NULL
        Activity=null:NULL
        ActivityUnit=null:NULL
        ActivityReferenceDate=null:NULL
        ActivityReferenceTime=null:NULL
        MaxReading=null:NULL
        ReadingUnit=null:NULL
        CalibrationLeadDays=null:NULL
        LabSentDate=null:NULL
        LabReturnDue=null:NULL
        PairedInstrumentID=null:NULL
        CalibrationCoefficient=null:NULL
        CoefficientUnit=null:NULL
        ReferenceTemperature=null:NULL
        ReferencePressure=null:NULL
        QualityFactors=null:NULL
        CalibratedKvpMin=null:NULL
        CalibratedKvpMax=null:NULL
        CalibratedRateMin=null:NULL
        CalibratedRateMax=null:NULL
        CalibratedRateUnit=null:NULL
        BeamQualities=null:NULL
        ExemptActivity=null:NULL
        ConstancyReference=null:NULL
        ConstancyUnit=null:NULL
        ConstancyTolerance=null:NULL
        CalibrationUncertainty=null:NULL
        UncertaintyCoverage=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:1
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'TestInstrument'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Dose calibrator, '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'TestInstrument'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Nuclide'
        OldValue=text:'Tc-99m'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        """;

    /// <summary>Recorded on the code before WP-63.</summary>
    private const string QcStored = """
        -- QcChecks
        ID=integer:1
        UnitID=integer:1
        Frequency=text:'Daily'
        Name=text:'Water HU'
        LowLimit=real:-7.0
        HighLimit=real:7.0
        Units=text:'HU'
        CreatedDate=text:'9999-99-99T99:99:99.9999999-99:99'
        Active=integer:1
        WorkingDays=integer:31
        Procedure=null:NULL
        ChecklistVersionID=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- QcChecks
        ID=integer:2
        UnitID=integer:1
        Frequency=text:'Daily'
        Name=text:'Artifacts'
        LowLimit=null:NULL
        HighLimit=null:NULL
        Units=null:NULL
        CreatedDate=text:'9999-99-99T99:99:99.9999999-99:99'
        Active=integer:1
        WorkingDays=integer:31
        Procedure=null:NULL
        ChecklistVersionID=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- QcRecords
        ID=integer:1
        CheckID=integer:1
        UnitID=integer:1
        PerformedDate=text:'2026-11-02'
        PerformedBy=text:'Tester'
        ResultValue=real:1.5
        Status=text:'Pass'
        Notes=text:'looked fine'
        ReviewState=null:NULL
        EnteredByUserID=null:NULL
        ImportedDate=null:NULL
        ImportedBy=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- QcRecords
        ID=integer:2
        CheckID=integer:2
        UnitID=integer:1
        PerformedDate=text:'2026-11-02'
        PerformedBy=text:'Tester'
        ResultValue=real:0.0
        Status=text:'Recorded'
        Notes=null:NULL
        ReviewState=null:NULL
        EnteredByUserID=null:NULL
        ImportedDate=null:NULL
        ImportedBy=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        """;

    [Fact]
    public void Service_call_vendor_and_description_are_trimmed_and_a_blank_description_is_NULL()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var first = ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 11, 2), null, "  GE  Healthcare ", " Tube arcing ");
        var second = ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 11, 3), null, "Siemens", "   ");
        ServiceCalls.Update(second, new DateTime(2026, 11, 3), null, "Siemens", "\t Fixed\r\n");

        StoredRows.Same(ServiceCallStored, StoredRows.Dump("ServiceCalls", clock: ["CreatedDate"]) + StoredRows.Audit("ServiceCall", first) + StoredRows.Audit("ServiceCall", second));
    }

    [Fact]
    public void Site_contact_text_is_trimmed_and_blank_text_is_NULL()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var id = SiteContacts.Save(new SiteContact
        {
            SiteId = site.SiteID!.Value, Name = " Pat Jones ", Role = "  Chief   physicist ", Phone = "   ", Email = " pat@example.org ", Notes = "",
            IsPrimary = true
        });

        StoredRows.Same(SiteContactStored, StoredRows.Dump("SiteContacts") + StoredRows.Audit("SiteContact", id));
    }

    [Fact]
    public void Instrument_nuclide_is_trimmed_and_a_blank_nuclide_is_NULL()
    {
        using var db = TestDatabase.Create();
        var padded = new TestInstrument { Name = " Dose calibrator ", Nuclide = " Tc-99m " };
        var blank = new TestInstrument { Name = "Survey meter", Nuclide = "   " };
        InstrumentManager.Save(padded);
        InstrumentManager.Save(blank);
        padded.Nuclide = "  ";
        InstrumentManager.Save(padded);

        StoredRows.Same(InstrumentStored, StoredRows.Dump("TestInstruments", clock: ["CreatedDate", "ModifiedDate"])
                                          + StoredRows.Audit("TestInstrument", padded.Id));
    }

    [Fact]
    public void Qc_check_units_and_record_notes_are_trimmed_and_blank_text_is_NULL()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var padded = new QcCheck { UnitId = unit.id!.Value, Name = " Water HU ", Units = " HU ", LowLimit = -7, HighLimit = 7 };
        var blank = new QcCheck { UnitId = unit.id!.Value, Name = "Artifacts", Units = "  " };
        var paddedId = QualityControl.AddCheck(padded);
        var blankId = QualityControl.AddCheck(blank);
        QualityControl.Record(paddedId, new DateTime(2026, 11, 2), 1.5, " Tester ", "  looked fine ");
        QualityControl.Record(blankId, new DateTime(2026, 11, 2), 0, "Tester", "   ");

        StoredRows.Same(QcStored, StoredRows.Dump("QcChecks", clock: ["CreatedDate"]) + StoredRows.Dump("QcRecords"));
    }
}
