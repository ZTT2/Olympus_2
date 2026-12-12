namespace Olympus_2.Tests.Sync;

/// <summary>
/// The column order of the tables that gain columns after their CREATE TABLE, recorded from the code as it was before
/// WP-60 replaced the inline "column missing, then ALTER" blocks with <c>Db.EnsureColumns</c> (the old code produced
/// exactly these lists). SQLite appends each added column, so the order is the order of the calls; a reordered call
/// would change the stored schema silently. The text has one line per table.
/// </summary>
internal static class FixtureColumnOrder
{
    /// <summary>A database built from nothing.</summary>
    public const string NewDatabase = """
AuditLog: ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, EntityUid, Uid
CalendarTasks: ID, Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, CompletedAt, IsApproved, ApprovedByUserID, ApprovedAt, BoardID, ColumnID, CardOrder, IsScheduled, UnitID, SiteID, FollowUpID, AssignedUserName, Kind, Uid
DoseReports: ID, SiteID, PatientMRN, PatientName, ExamType, ExamDate, Physicist, InputsJson, ResultsJson, Method, Notes, CreatedDate, ModifiedDate, PatientDOB, FollowUpPlan, Uid
ImageAnnotations: ID, Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth, IsKeyImage, ShowInReport, Lut, CreatedBy, CreatedAt
ImageSeriesFiles: ID, Uid, ImageSeriesID, FileIndex, RelativePath, Sha256, SizeBytes, FrameCount
QcChecks: ID, UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Uid
ReleaseItems: ReleaseID, Modality, SuiteVersionID, TemplateVersionID
ShieldingBarriers: ID, DesignID, Name, BarrierType, AdjacentArea, Material, Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Notes, SpecifiedThickness, RequiredByDesigner, WallId, Preshielding, PreshieldingCustom, SecondaryKerma, RequiredThickness, RequiredLeadEquivalent
ShieldingDesigns: ID, UnitID, Name, Revision, DesignType, Status, Designer, WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, CreatedDate, ModifiedDate, FloorplanImagePath, FloorplanData, BeamKvp, TubeOutput, CalculationMethod, HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck, OutsideDesigner, OutsideCompany, OutsideReportReference, Version, Uid
ShieldingVerificationBarriers: ID, VerificationID, BarrierKey, BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes, ThicknessResult, InspectionStage, InspectionHeight, InspectionFullHeight, InspectionResult, VoidTestResult, VoidTestMethod, VoidTestCoverage, VoidBaseline, VoidThresholdFactor, VoidThreshold
ShieldingVerificationPoints: ID, VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason, PointKey
ShieldingVerifications: ID, DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes, SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate, MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading, ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration, Version, SignedBy, SignedCredentials, SignedDate, CreatedDate, ModifiedDate, FloorplanSnapshot, SourceCalibrationDue, SourceReferenceTime, SurveyTime, Uid
TestInstruments: ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, Retired, CreatedDate, ModifiedDate, Nuclide, Activity, ActivityUnit, ActivityReferenceDate, ActivityReferenceTime, MaxReading, ReadingUnit, Uid
TestIssues: ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID, VerificationID, ServiceCallID, ClientResponse, ClientResponseDate, ClientResponseNote, ClientResponseBy, QcRecordID, DueDate, WaitingOn, RemindDate, ClinicalImpact, ClinicalImpactNote, RootCauseID, WaitingNote, Uid
TestSessions: ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes, CreatedDate, ModifiedDate, Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID, CreatedByUserID, RoomConditions, Uid, TemplateVersionID, SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate, UnitAttributes, FormulaRules
Units: ID, SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths, ManufactureDate, ServiceStatus, InstallDate, AcceptanceTestDate, SoftwareVersion, Location, ServiceContact, ServiceContract, RetiredDate, RetiredReason, ReplacedByUnitID, WarrantyEndDate, ServiceContractEndDate, Uid
""";

    private const string From640dd9b = """
AuditLog: ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, EntityUid, Uid
CalendarTasks: ID, Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, CompletedAt, IsApproved, ApprovedByUserID, ApprovedAt, BoardID, ColumnID, CardOrder, IsScheduled, UnitID, SiteID, FollowUpID, AssignedUserName, Kind, Uid
DoseReports: ID, SiteID, PatientMRN, PatientName, ExamType, ExamDate, Physicist, InputsJson, ResultsJson, Method, Notes, CreatedDate, ModifiedDate, PatientDOB, FollowUpPlan, Uid
ImageAnnotations: ID, Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth, IsKeyImage, ShowInReport, CreatedBy, CreatedAt, Lut
ImageSeriesFiles: ID, Uid, ImageSeriesID, FileIndex, RelativePath, Sha256, SizeBytes, FrameCount
QcChecks: ID, UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Uid
ReleaseItems: ReleaseID, Modality, SuiteVersionID, TemplateVersionID
ShieldingBarriers: ID, DesignID, Name, BarrierType, AdjacentArea, Material, Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Notes, SpecifiedThickness, RequiredByDesigner, WallId, Preshielding, PreshieldingCustom, SecondaryKerma, RequiredThickness, RequiredLeadEquivalent
ShieldingDesigns: ID, UnitID, Name, Revision, DesignType, Status, Designer, WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, CreatedDate, ModifiedDate, FloorplanImagePath, FloorplanData, BeamKvp, TubeOutput, CalculationMethod, HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck, OutsideDesigner, OutsideCompany, OutsideReportReference, Version, Uid
ShieldingVerificationBarriers: ID, VerificationID, BarrierKey, BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes, ThicknessResult, InspectionStage, InspectionHeight, InspectionFullHeight, InspectionResult, VoidTestResult, VoidTestMethod, VoidTestCoverage, VoidBaseline, VoidThresholdFactor, VoidThreshold
ShieldingVerificationPoints: ID, VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason, PointKey
ShieldingVerifications: ID, DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes, SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate, MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading, ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration, Version, SignedBy, SignedCredentials, SignedDate, CreatedDate, ModifiedDate, SourceCalibrationDue, SourceReferenceTime, SurveyTime, FloorplanSnapshot, Uid
TestInstruments: ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, Retired, CreatedDate, ModifiedDate, Nuclide, Activity, ActivityUnit, ActivityReferenceDate, MaxReading, ReadingUnit, ActivityReferenceTime, Uid
TestIssues: ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID, VerificationID, ServiceCallID, ClientResponse, ClientResponseDate, ClientResponseNote, ClientResponseBy, QcRecordID, DueDate, WaitingOn, RemindDate, ClinicalImpact, ClinicalImpactNote, RootCauseID, WaitingNote, Uid
TestSessions: ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes, CreatedDate, ModifiedDate, Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID, CreatedByUserID, RoomConditions, Uid, TemplateVersionID, SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate, UnitAttributes, FormulaRules
Units: ID, SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths, ManufactureDate, ServiceStatus, InstallDate, AcceptanceTestDate, SoftwareVersion, Location, ServiceContact, ServiceContract, RetiredDate, RetiredReason, ReplacedByUnitID, WarrantyEndDate, ServiceContractEndDate, Uid
""";

    private const string FromPostOly17 = """
AuditLog: ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, EntityUid, Uid
CalendarTasks: ID, Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, CompletedAt, IsApproved, ApprovedByUserID, ApprovedAt, BoardID, ColumnID, CardOrder, IsScheduled, UnitID, SiteID, FollowUpID, AssignedUserName, Kind, Uid
DoseReports: ID, SiteID, PatientMRN, PatientName, ExamType, ExamDate, Physicist, InputsJson, ResultsJson, Method, Notes, CreatedDate, ModifiedDate, PatientDOB, FollowUpPlan, Uid
ImageAnnotations: ID, Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth, IsKeyImage, ShowInReport, CreatedBy, CreatedAt, Lut
ImageSeriesFiles: ID, Uid, ImageSeriesID, FileIndex, RelativePath, Sha256, SizeBytes, FrameCount
QcChecks: ID, UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays, Uid
ReleaseItems: ReleaseID, Modality, SuiteVersionID, TemplateVersionID
ShieldingBarriers: ID, DesignID, Name, BarrierType, AdjacentArea, Material, Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Notes, SpecifiedThickness, RequiredByDesigner, WallId, Preshielding, PreshieldingCustom, SecondaryKerma, RequiredThickness, RequiredLeadEquivalent
ShieldingDesigns: ID, UnitID, Name, Revision, DesignType, Status, Designer, WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, CreatedDate, ModifiedDate, FloorplanImagePath, FloorplanData, BeamKvp, TubeOutput, CalculationMethod, HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck, OutsideDesigner, OutsideCompany, OutsideReportReference, Version, Uid
ShieldingVerificationBarriers: ID, VerificationID, BarrierKey, BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes, ThicknessResult, InspectionStage, InspectionHeight, InspectionFullHeight, InspectionResult, VoidTestResult, VoidTestMethod, VoidTestCoverage, VoidBaseline, VoidThresholdFactor, VoidThreshold
ShieldingVerificationPoints: ID, VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason, PointKey
ShieldingVerifications: ID, DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes, SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate, MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading, ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration, Version, SignedBy, SignedCredentials, SignedDate, CreatedDate, ModifiedDate, SourceCalibrationDue, SourceReferenceTime, SurveyTime, FloorplanSnapshot, Uid
TestInstruments: ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, Retired, CreatedDate, ModifiedDate, Nuclide, Activity, ActivityUnit, ActivityReferenceDate, MaxReading, ReadingUnit, ActivityReferenceTime, Uid
TestIssues: ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID, VerificationID, ServiceCallID, ClientResponse, ClientResponseDate, ClientResponseNote, ClientResponseBy, QcRecordID, DueDate, WaitingOn, RemindDate, ClinicalImpact, ClinicalImpactNote, RootCauseID, WaitingNote, Uid
TestSessions: ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes, CreatedDate, ModifiedDate, SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate, Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID, CreatedByUserID, RoomConditions, Uid, TemplateVersionID, UnitAttributes, FormulaRules
Units: ID, SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths, ManufactureDate, ServiceStatus, InstallDate, AcceptanceTestDate, SoftwareVersion, Location, ServiceContact, ServiceContract, RetiredDate, RetiredReason, ReplacedByUnitID, WarrantyEndDate, ServiceContractEndDate, Uid
""";

    /// <summary>The same tables after the upgrade of an old database made from the schema file <paramref name="schema"/>.</summary>
    public static string Migrated(string schema) => schema == "schema-640dd9b.sql" ? From640dd9b : FromPostOly17;
}
