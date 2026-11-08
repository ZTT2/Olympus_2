-- Schema of Olympus commit 47d81a1, written by make_schema_fixture.py. Do not edit by hand.

-- Data/AppSettings.cs
CREATE TABLE IF NOT EXISTS AppSettings (
 Key TEXT NOT NULL PRIMARY KEY,
 Value TEXT);

-- Data/DatabaseSchema.cs
CREATE TABLE IF NOT EXISTS Sites (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 FacilityName TEXT NOT NULL,
 SiteName TEXT NOT NULL,
 AddressLine1 TEXT NOT NULL,
 AddressLine2 TEXT,
 City TEXT NOT NULL,
 State TEXT NOT NULL,
 ZIP TEXT NOT NULL,
 Photopath TEXT,
 Shortcode TEXT NOT NULL,
 CurrentTestStatus TEXT,
 Owner TEXT);

-- Data/DatabaseSchema.cs
CREATE TABLE IF NOT EXISTS Units (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 SiteID TEXT NOT NULL,
 Modality TEXT NOT NULL,
 Make TEXT NOT NULL,
 Model TEXT NOT NULL,
 SerialNumber TEXT NOT NULL,
 ModelNumber TEXT,
 LocalID TEXT,
 Department TEXT,
 Photopath TEXT,
 Room TEXT,
 LastTested DATETIME,
 CurrentStatus TEXT,
 Notes TEXT,
 Owner TEXT,
 ReferenceModelID INTEGER,
 TestIntervalMonths INTEGER);

-- Data/DatabaseSchema.cs
CREATE TABLE IF NOT EXISTS Users (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 FirstName TEXT,
 LastName TEXT,
 Username TEXT NOT NULL,
 Password TEXT NOT NULL,
 PasswordResetFlag INTEGER NOT NULL,
 AccessLevel INTEGER NOT NULL,
 Title TEXT,
 Role TEXT,
 Photopath TEXT,
 AddressLine1 TEXT,
 AddressLine2 TEXT,
 City TEXT,
 State DATETIME,
 ZIP TEXT ,
 OfficeNumber TEXT,
 Email TEXT,
 Phone TEXT,
 LastLoggedIn DATETIME);

-- Models/Audit/AuditTrail.cs
CREATE TABLE IF NOT EXISTS AuditLog (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 At TEXT NOT NULL,
 UserName TEXT NOT NULL,
 Entity TEXT NOT NULL,
 EntityID TEXT NOT NULL,
 Action TEXT NOT NULL,
 Field TEXT,
 OldValue TEXT,
 NewValue TEXT);

-- Models/CalendarTaskRepository.cs
CREATE TABLE IF NOT EXISTS CalendarTaskAttachments (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 TaskID INTEGER NOT NULL REFERENCES CalendarTasks(ID),
 FileName TEXT NOT NULL,
 ContentType TEXT NOT NULL,
 Data BLOB NOT NULL,
 AddedAt TEXT NOT NULL);

-- Models/CalendarTaskRepository.cs
CREATE TABLE IF NOT EXISTS CalendarTasks (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 Name TEXT NOT NULL,
 Description TEXT,
 StartAt TEXT NOT NULL,
 EndAt TEXT NOT NULL,
 Notes TEXT,
 AssignedUserID INTEGER NOT NULL REFERENCES Users(ID),
 CreatedByUserID INTEGER NOT NULL,
 CreatedAt TEXT NOT NULL,
 IsCompleted INTEGER NOT NULL DEFAULT 0,
 CompletedAt TEXT,
 IsApproved INTEGER NOT NULL DEFAULT 0,
 ApprovedByUserID INTEGER,
 ApprovedAt TEXT);

-- Models/ClientAccess.cs
CREATE TABLE IF NOT EXISTS ClientSites (
 UserID INTEGER NOT NULL,
 SiteID INTEGER NOT NULL,
 PRIMARY KEY (UserID, SiteID));

-- Models/ClientAccess.cs
CREATE TABLE IF NOT EXISTS UnitReports (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 UnitID INTEGER NOT NULL,
 Title TEXT NOT NULL,
 ReportType TEXT NOT NULL,
 ReportDate TEXT,
 FilePath TEXT NOT NULL,
 Notes TEXT,
 AddedBy TEXT,
 AddedDate TEXT);

-- Models/Dosimetry/DoseReports.cs
CREATE TABLE IF NOT EXISTS DoseReportUnits (
 ReportID INTEGER NOT NULL,
 UnitID INTEGER NOT NULL,
 PRIMARY KEY (ReportID, UnitID));

-- Models/Dosimetry/DoseReports.cs
CREATE TABLE IF NOT EXISTS DoseReports (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 SiteID INTEGER NOT NULL,
 PatientMRN TEXT NOT NULL,
 PatientName TEXT,
 ExamType TEXT NOT NULL,
 ExamDate TEXT NOT NULL,
 Physicist TEXT,
 InputsJson TEXT,
 ResultsJson TEXT,
 Method TEXT,
 Notes TEXT,
 CreatedDate TEXT NOT NULL,
 ModifiedDate TEXT NOT NULL);

-- Models/Imaging/ImageSeriesManager.cs
CREATE TABLE IF NOT EXISTS ImageAnnotations (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 Uid TEXT NOT NULL UNIQUE,
 ImageSeriesID INTEGER NOT NULL,
 SliceIndex INTEGER NOT NULL,
 Kind TEXT NOT NULL,
 GeometryJson TEXT NOT NULL,
 Label TEXT NOT NULL DEFAULT '',
 WindowCentre REAL,
 WindowWidth REAL,
 IsKeyImage INTEGER NOT NULL DEFAULT 0,
 ShowInReport INTEGER NOT NULL DEFAULT 0,
 CreatedBy TEXT NOT NULL,
 CreatedAt TEXT NOT NULL);

-- Models/Imaging/ImageSeriesManager.cs
CREATE TABLE IF NOT EXISTS ImageSeries (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 Uid TEXT NOT NULL UNIQUE,
 UnitID INTEGER NOT NULL,
 Kind TEXT NOT NULL,
 ScanSetting TEXT NOT NULL,
 Modality TEXT NOT NULL,
 SeriesDescription TEXT,
 AcquisitionDate TEXT,
 TechniqueJson TEXT NOT NULL DEFAULT '{}',
 Manufacturer TEXT,
 Model TEXT,
 DeviceSerial TEXT,
 StationName TEXT,
 ImageCount INTEGER NOT NULL,
 SizeBytes INTEGER NOT NULL,
 Folder TEXT NOT NULL,
 Anonymised INTEGER NOT NULL,
 BlackedOut INTEGER NOT NULL DEFAULT 0,
 SourceUidHash TEXT NOT NULL,
 IsBaseline INTEGER NOT NULL DEFAULT 0,
 BaselineSince TEXT,
 BaselineUntil TEXT,
 TestSessionID INTEGER,
 TestIssueID INTEGER,
 QcRecordID INTEGER,
 Description TEXT,
 Notes TEXT,
 CreatedBy TEXT NOT NULL,
 CreatedAt TEXT NOT NULL,
 ModifiedAt TEXT NOT NULL);

-- Models/Imaging/ImageSeriesManager.cs
CREATE TABLE IF NOT EXISTS ImageSeriesFiles (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 Uid TEXT NOT NULL UNIQUE,
 ImageSeriesID INTEGER NOT NULL,
 FileIndex INTEGER NOT NULL,
 RelativePath TEXT NOT NULL,
 Sha256 TEXT NOT NULL,
 SizeBytes INTEGER NOT NULL);

-- Models/Imaging/ImageSeriesManager.cs
CREATE TABLE IF NOT EXISTS ImageSeriesTests (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 Uid TEXT NOT NULL UNIQUE,
 ImageSeriesID INTEGER NOT NULL,
 TestSessionID INTEGER NOT NULL,
 TestID TEXT NOT NULL,
 UNIQUE(ImageSeriesID, TestID));

-- Models/PracticeBrand.cs
CREATE TABLE IF NOT EXISTS PracticeBrand (
 Id INTEGER PRIMARY KEY CHECK (Id = 1),
 Name TEXT,
 ContactLines TEXT,
 LogoPath TEXT,
 UpdatedAt TEXT,
 UpdatedBy TEXT);

-- Models/Qc/QualityControl.cs
CREATE TABLE IF NOT EXISTS QcChecks (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 UnitID INTEGER NOT NULL,
 Frequency TEXT NOT NULL,
 Name TEXT NOT NULL,
 LowLimit REAL,
 HighLimit REAL,
 Units TEXT,
 CreatedDate TEXT NOT NULL,
 Active INTEGER NOT NULL DEFAULT 1);

-- Models/Qc/QualityControl.cs
CREATE TABLE IF NOT EXISTS QcRecords (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 CheckID INTEGER NOT NULL,
 UnitID INTEGER NOT NULL,
 PerformedDate TEXT NOT NULL,
 PerformedBy TEXT,
 ResultValue REAL,
 Status TEXT NOT NULL,
 Notes TEXT);

-- Models/ReferenceDataManager.cs
CREATE TABLE IF NOT EXISTS ReferenceUnitModels (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 Modality TEXT NOT NULL,
 Make TEXT NOT NULL,
 Model TEXT NOT NULL,
 UnitType TEXT,
 Data TEXT,
 Notes TEXT,
 CreatedDate TEXT,
 ModifiedDate TEXT);

-- Models/ReferenceDataManager.cs
CREATE TABLE IF NOT EXISTS Resources (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 Modality TEXT NOT NULL,
 SubType TEXT NOT NULL,
 Title TEXT NOT NULL,
 FilePath TEXT,
 Url TEXT,
 Publisher TEXT,
 Year TEXT,
 Description TEXT,
 AddedDate TEXT);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingInspectionItems (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 VerificationID INTEGER NOT NULL,
 BarrierKey TEXT NOT NULL,
 ItemCode TEXT NOT NULL,
 ItemName TEXT,
 Result TEXT,
 Notes TEXT,
 SortOrder INTEGER NOT NULL DEFAULT 0);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingVerificationBarriers (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 VerificationID INTEGER NOT NULL,
 BarrierKey TEXT NOT NULL,
 BarrierName TEXT,
 Material TEXT,
 SpecifiedThickness TEXT,
 RequiredLeadEquivalent REAL,
 Result TEXT,
 ResultReason TEXT,
 Notes TEXT);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingVerificationPhotos (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 VerificationID INTEGER NOT NULL,
 OwnerKind TEXT NOT NULL,
 BarrierKey TEXT,
 OwnerKey TEXT,
 FilePath TEXT NOT NULL,
 Caption TEXT,
 SortOrder INTEGER NOT NULL DEFAULT 0,
 AddedDate TEXT);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingVerificationPoints (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 VerificationID INTEGER NOT NULL,
 BarrierKey TEXT NOT NULL,
 Label TEXT,
 X REAL,
 Y REAL,
 SourceDistance REAL,
 DetectorDistance REAL,
 OpenDistance REAL,
 OpenReading REAL,
 ShieldedReading REAL,
 PointBackground REAL,
 CountTimeSeconds REAL,
 Notes TEXT,
 SortOrder INTEGER NOT NULL DEFAULT 0,
 Transmission REAL,
 InferredLeadEquivalent REAL,
 SpecifiedLeadEquivalent REAL,
 BelowDetection INTEGER NOT NULL DEFAULT 0,
 MeetsRequired INTEGER,
 Result TEXT,
 ResultReason TEXT);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingVerifications (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 DesignID INTEGER NOT NULL,
 UnitID INTEGER NOT NULL,
 Date TEXT NOT NULL,
 Surveyor TEXT,
 Method TEXT NOT NULL,
 Status TEXT NOT NULL DEFAULT 'Draft',
 Result TEXT,
 ResultReason TEXT,
 Notes TEXT,
 SourceInstrumentID INTEGER,
 SourceName TEXT,
 SourceNuclide TEXT,
 SourceActivity REAL,
 SourceActivityUnit TEXT,
 SourceReferenceDate TEXT,
 MeterInstrumentID INTEGER,
 MeterName TEXT,
 MeterSerialNumber TEXT,
 MeterCalibrationDue TEXT,
 MeterMaxReading REAL,
 ReadingUnit TEXT NOT NULL,
 DetectionMode TEXT NOT NULL,
 Background REAL,
 ReferenceTolerancePercent REAL NOT NULL DEFAULT 20,
 PassFraction REAL NOT NULL DEFAULT 0.9,
 XrayKvp INTEGER,
 XrayMas REAL,
 XrayFiltration TEXT,
 Version INTEGER NOT NULL DEFAULT 1,
 SignedBy TEXT,
 SignedCredentials TEXT,
 SignedDate TEXT,
 CreatedDate TEXT,
 ModifiedDate TEXT);

-- Models/Shielding/ShieldingVerificationManager.cs
CREATE TABLE IF NOT EXISTS ShieldingVoids (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 VerificationID INTEGER NOT NULL,
 VoidKey TEXT NOT NULL,
 BarrierKey TEXT NOT NULL,
 Label TEXT,
 X REAL,
 Y REAL,
 HeightAboveFloor REAL,
 Description TEXT,
 Reading REAL,
 ApproximateSize TEXT,
 Notes TEXT,
 SortOrder INTEGER NOT NULL DEFAULT 0);

-- Models/ShieldingManager.cs
CREATE TABLE IF NOT EXISTS ShieldingBarriers (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 DesignID INTEGER NOT NULL,
 Name TEXT NOT NULL,
 BarrierType TEXT,
 AdjacentArea TEXT,
 Material TEXT,
 Distance REAL,
 OccupancyFactor REAL,
 UseFactor REAL,
 DesignGoal REAL,
 Thickness TEXT,
 Notes TEXT);

-- Models/ShieldingManager.cs
CREATE TABLE IF NOT EXISTS ShieldingDesigns (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 UnitID INTEGER NOT NULL,
 Name TEXT NOT NULL,
 Revision INTEGER,
 DesignType TEXT,
 Status TEXT,
 Designer TEXT,
 WorkloadDistribution TEXT,
 PatientsPerWeek REAL,
 WorkloadPerPatient REAL,
 Notes TEXT,
 CreatedDate TEXT,
 ModifiedDate TEXT);

-- Models/SitePointsOfContact.cs
CREATE TABLE IF NOT EXISTS SiteContacts (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 SiteID INTEGER NOT NULL,
 Name TEXT NOT NULL,
 Role TEXT,
 Phone TEXT,
 Email TEXT,
 Notes TEXT,
 IsPrimary INTEGER NOT NULL DEFAULT 0);

-- Models/Testing/InstrumentManager.cs
CREATE TABLE IF NOT EXISTS TestInstruments (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 Name TEXT NOT NULL,
 Category TEXT,
 Make TEXT,
 Model TEXT,
 SerialNumber TEXT,
 CalibrationDate TEXT,
 CalibrationDue TEXT,
 CalibratedBy TEXT,
 CertificateNumber TEXT,
 Notes TEXT,
 Retired INTEGER NOT NULL DEFAULT 0,
 CreatedDate TEXT,
 ModifiedDate TEXT);

-- Models/Testing/InstrumentManager.cs
CREATE TABLE IF NOT EXISTS TestSessionInstruments (
 SessionID INTEGER NOT NULL,
 InstrumentID INTEGER NOT NULL,
 Name TEXT NOT NULL,
 MakeModel TEXT,
 SerialNumber TEXT,
 CalibrationDue TEXT,
 PRIMARY KEY (SessionID, InstrumentID));

-- Models/Testing/Suites/ReleaseManager.cs
CREATE TABLE IF NOT EXISTS ReleaseItems (
 ReleaseID INTEGER NOT NULL,
 Modality TEXT NOT NULL,
 SuiteVersionID INTEGER NOT NULL,
 PRIMARY KEY (ReleaseID, Modality));

-- Models/Testing/Suites/ReleaseManager.cs
CREATE TABLE IF NOT EXISTS Releases (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 Name TEXT NOT NULL UNIQUE,
 State TEXT NOT NULL,
 Notes TEXT,
 ReportTemplate TEXT NOT NULL DEFAULT 'standard',
 CreatedDate TEXT,
 CreatedBy TEXT,
 PublishedDate TEXT,
 PublishedBy TEXT,
 RetiredDate TEXT,
 RetiredBy TEXT);

-- Models/Testing/Suites/ReleaseManager.cs
CREATE TABLE IF NOT EXISTS UserReleasePins (
 UserID INTEGER NOT NULL PRIMARY KEY,
 ReleaseID INTEGER NOT NULL,
 PinnedDate TEXT,
 PinnedBy TEXT);

-- Models/Testing/Suites/SuiteManager.cs
CREATE TABLE IF NOT EXISTS TestSuiteVersions (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 SuiteID INTEGER NOT NULL,
 VersionNumber INTEGER,
 State TEXT NOT NULL,
 SchemaVersion INTEGER NOT NULL,
 Definition TEXT NOT NULL,
 ContentHash TEXT,
 BasedOnVersionID INTEGER,
 ChangeNote TEXT,
 Source TEXT,
 CreatedDate TEXT,
 CreatedBy TEXT,
 ModifiedDate TEXT,
 PublishedDate TEXT,
 PublishedBy TEXT,
 RetiredDate TEXT,
 RetiredBy TEXT);

-- Models/Testing/Suites/SuiteManager.cs
CREATE TABLE IF NOT EXISTS TestSuites (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 Modality TEXT NOT NULL UNIQUE,
 Name TEXT NOT NULL,
 Description TEXT,
 CreatedDate TEXT,
 CreatedBy TEXT);

-- Models/Testing/TestIssues.cs
CREATE TABLE IF NOT EXISTS TestIssues (
 ID INTEGER PRIMARY KEY AUTOINCREMENT,
 SessionID INTEGER NOT NULL,
 TestID TEXT NOT NULL,
 TestName TEXT NOT NULL,
 Severity TEXT NOT NULL DEFAULT 'Major',
 NotifiedDate TEXT,
 Responsible TEXT,
 OpenedDate TEXT NOT NULL,
 ResolvedDate TEXT,
 Resolution TEXT,
 RetestSessionID INTEGER,
 UNIQUE (SessionID, TestID));

-- Models/Testing/TestManager.cs
CREATE TABLE IF NOT EXISTS TestResults (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 SessionID INTEGER NOT NULL,
 TestID TEXT NOT NULL,
 TestName TEXT NOT NULL,
 Section TEXT,
 Method TEXT,
 ResultValue REAL,
 ResultUnit TEXT,
 Decimals INTEGER NOT NULL DEFAULT 2,
 Status TEXT NOT NULL,
 LimitMin REAL,
 LimitMax REAL,
 Notes TEXT,
 InputData TEXT,
 SortOrder INTEGER NOT NULL DEFAULT 0);

-- Models/Testing/TestManager.cs
CREATE TABLE IF NOT EXISTS TestSessions (
 ID INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
 UnitID INTEGER NOT NULL,
 UnitType TEXT NOT NULL,
 ProtocolName TEXT,
 ProtocolVersion INTEGER NOT NULL DEFAULT 1,
 TestDate TEXT NOT NULL,
 TestType TEXT,
 Physicist TEXT,
 Status TEXT NOT NULL,
 OverallResult TEXT,
 Notes TEXT,
 CreatedDate TEXT,
 ModifiedDate TEXT);

-- Models/Testing/TestSchedule.cs
CREATE TABLE IF NOT EXISTS TestIntervals (
 Modality TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
 IntervalMonths INTEGER NOT NULL);

-- Columns added by later versions (applied to older databases)
ALTER TABLE DoseReports ADD COLUMN PatientDOB TEXT;
ALTER TABLE ShieldingVerifications ADD COLUMN SourceCalibrationDue TEXT;
ALTER TABLE ShieldingVerificationPoints ADD COLUMN PointKey TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN ThicknessResult TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN InspectionStage TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN InspectionHeight REAL;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN InspectionFullHeight INTEGER;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN InspectionResult TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidTestResult TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidTestMethod TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidTestCoverage TEXT;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidBaseline REAL;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidThresholdFactor REAL;
ALTER TABLE ShieldingVerificationBarriers ADD COLUMN VoidThreshold REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN FloorplanImagePath TEXT;
ALTER TABLE ShieldingDesigns ADD COLUMN FloorplanData TEXT;
ALTER TABLE ShieldingDesigns ADD COLUMN BeamKvp INTEGER;
ALTER TABLE ShieldingDesigns ADD COLUMN TubeOutput REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN CalculationMethod TEXT;
ALTER TABLE ShieldingDesigns ADD COLUMN HeadProceduresPerWeek REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN BodyProceduresPerWeek REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN HeadDlp REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN BodyDlp REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN CtKvp INTEGER;
ALTER TABLE ShieldingDesigns ADD COLUMN CtContrastRepeatPercent REAL;
ALTER TABLE ShieldingDesigns ADD COLUMN NmHourlyCheck INTEGER;
ALTER TABLE ShieldingDesigns ADD COLUMN OutsideDesigner TEXT;
ALTER TABLE ShieldingDesigns ADD COLUMN OutsideCompany TEXT;
ALTER TABLE ShieldingDesigns ADD COLUMN OutsideReportReference TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN SpecifiedThickness TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN RequiredByDesigner TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN WallId TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN Preshielding TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN PreshieldingCustom REAL;
ALTER TABLE ShieldingBarriers ADD COLUMN SecondaryKerma TEXT;
ALTER TABLE ShieldingBarriers ADD COLUMN RequiredThickness REAL;
ALTER TABLE ShieldingBarriers ADD COLUMN RequiredLeadEquivalent REAL;
ALTER TABLE TestInstruments ADD COLUMN Nuclide TEXT;
ALTER TABLE TestInstruments ADD COLUMN Activity REAL;
ALTER TABLE TestInstruments ADD COLUMN ActivityUnit TEXT;
ALTER TABLE TestInstruments ADD COLUMN ActivityReferenceDate TEXT;
ALTER TABLE TestInstruments ADD COLUMN MaxReading REAL;
ALTER TABLE TestInstruments ADD COLUMN ReadingUnit TEXT;
ALTER TABLE TestSessions ADD COLUMN SuiteVersionID INTEGER;
ALTER TABLE TestSessions ADD COLUMN ReleaseID INTEGER;
ALTER TABLE TestSessions ADD COLUMN OverrideMake TEXT;
ALTER TABLE TestSessions ADD COLUMN OverrideModel TEXT;
ALTER TABLE TestSessions ADD COLUMN AssignmentSource TEXT;
ALTER TABLE TestSessions ADD COLUMN ReportTemplate TEXT;
ALTER TABLE TestIssues ADD COLUMN VerificationID INTEGER;
ALTER TABLE TestSessions ADD COLUMN Version INTEGER NOT NULL DEFAULT 1;
ALTER TABLE TestSessions ADD COLUMN SignedBy TEXT;
ALTER TABLE TestSessions ADD COLUMN SignedCredentials TEXT;
ALTER TABLE TestSessions ADD COLUMN SignedDate TEXT;
ALTER TABLE TestSessions ADD COLUMN RetestOfSessionID INTEGER;

-- Indexes
CREATE INDEX IF NOT EXISTS IX_AuditLog_Entity ON AuditLog(Entity, EntityID);
CREATE INDEX IF NOT EXISTS IX_DoseReports_Site ON DoseReports(SiteID, ExamDate);
CREATE INDEX IF NOT EXISTS IX_ImageAnnotations_Series ON ImageAnnotations(ImageSeriesID, SliceIndex);
CREATE INDEX IF NOT EXISTS IX_ImageSeriesFiles_Series ON ImageSeriesFiles(ImageSeriesID);
CREATE INDEX IF NOT EXISTS IX_ImageSeries_Session ON ImageSeries(TestSessionID);
CREATE INDEX IF NOT EXISTS IX_ImageSeries_Unit ON ImageSeries(UnitID);
CREATE INDEX IF NOT EXISTS IX_ImageSeries_UnitSetting ON ImageSeries(UnitID, ScanSetting);
CREATE INDEX IF NOT EXISTS IX_QcChecks_Unit ON QcChecks(UnitID);
CREATE INDEX IF NOT EXISTS IX_QcRecords_Check ON QcRecords(CheckID, PerformedDate);
CREATE INDEX IF NOT EXISTS IX_ReferenceUnitModels_Modality ON ReferenceUnitModels(Modality);
CREATE INDEX IF NOT EXISTS IX_Resources_Modality ON Resources(Modality);
CREATE INDEX IF NOT EXISTS IX_ShieldingBarriers_DesignID ON ShieldingBarriers(DesignID);
CREATE INDEX IF NOT EXISTS IX_ShieldingDesigns_UnitID ON ShieldingDesigns(UnitID);
CREATE INDEX IF NOT EXISTS IX_ShieldingInspectionItems_VerificationID ON ShieldingInspectionItems(VerificationID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationBarriers_VerificationID ON ShieldingVerificationBarriers(VerificationID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationPhotos_VerificationID ON ShieldingVerificationPhotos(VerificationID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVerificationPoints_VerificationID ON ShieldingVerificationPoints(VerificationID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVerifications_DesignID ON ShieldingVerifications(DesignID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVerifications_UnitID ON ShieldingVerifications(UnitID);
CREATE INDEX IF NOT EXISTS IX_ShieldingVoids_VerificationID ON ShieldingVoids(VerificationID);
CREATE INDEX IF NOT EXISTS IX_SiteContacts_Site ON SiteContacts(SiteID);
CREATE INDEX IF NOT EXISTS IX_TestResults_Session ON TestResults(SessionID);
CREATE INDEX IF NOT EXISTS IX_TestSessions_Unit ON TestSessions(UnitID, TestDate);
CREATE INDEX IF NOT EXISTS IX_Units_Reference ON Units(ReferenceModelID);
CREATE INDEX IF NOT EXISTS IX_Units_Site ON Units(SiteID);
CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_Number ON TestSuiteVersions(SuiteID, VersionNumber);
CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_OneDraft ON TestSuiteVersions(SuiteID) WHERE State = 'Draft';
