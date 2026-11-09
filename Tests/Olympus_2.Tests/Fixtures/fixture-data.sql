-- Hand-written rows for the frozen schema fixtures (design OLY-19 §16.6). Valid for both schema files: it only
-- uses tables and columns that exist in both. The default "Admin" account was renamed to "chief" on purpose: the
-- upgrade must not seed a new "Admin" (design §4.5). Two reference models share make, model and modality so the
-- unit link has to choose one (the lowest Uid, §4.4). Audit entry 4 names a site that no longer exists.

INSERT INTO Sites (ID, FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode) VALUES
    (1, 'North Hospital', 'North', '1 Main St', 'Springfield', 'IL', '62701', 'NTH'),
    (2, 'South Clinic', 'South', '2 Side St', 'Shelbyville', 'IL', '62565', 'STH');

INSERT INTO Users (ID, Username, Password, PasswordResetFlag, AccessLevel, FirstName, LastName) VALUES
    (1, 'chief', 'plain-old-password', 0, 0, 'Chief', 'Physicist'),
    (2, 'jdoe', 'plain-old-password', 0, 1, 'Jane', 'Doe'),
    (3, 'client.north', 'plain-old-password', 0, 2, 'Nora', 'Client');

INSERT INTO ClientSites (UserID, SiteID) VALUES (3, 1);

INSERT INTO ReferenceUnitModels (ID, Modality, Make, Model) VALUES
    (1, 'CT', 'Acme', 'Scan 1'),
    (2, 'CT', 'Acme', 'Scan 1');

INSERT INTO Units (ID, SiteID, Modality, Make, Model, SerialNumber) VALUES
    (1, '1', 'CT', 'Acme', 'Scan 1', 'SN-0001'),
    (2, '2', 'MRI', 'Other', 'Mag 3', 'SN-0002');

INSERT INTO TestSessions (ID, UnitID, UnitType, TestDate, Status) VALUES
    (1, 1, 'CT', '2026-03-01', 'Completed');
INSERT INTO TestResults (ID, SessionID, TestID, TestName, Status) VALUES
    (1, 1, 'CT-01', 'Slice thickness', 'Fail'),
    (2, 1, 'CT-02', 'CT number accuracy', 'Pass');
INSERT INTO TestIssues (ID, SessionID, TestID, TestName, OpenedDate) VALUES
    (1, 1, 'CT-01', 'Slice thickness', '2026-03-01');

INSERT INTO ShieldingDesigns (ID, UnitID, Name) VALUES (1, 1, 'CT room design');
INSERT INTO ShieldingVerifications (ID, DesignID, UnitID, Date, Method, ReadingUnit, DetectionMode) VALUES
    (1, 1, 1, '2026-04-01', 'Transmission', 'uSv/h', 'Survey');
INSERT INTO TestIssues (ID, SessionID, TestID, TestName, OpenedDate, VerificationID) VALUES
    (2, 0, 'verification:1:north-wall', 'Shielding verification · North wall', '2026-04-01', 1);

INSERT INTO TestIntervals (Modality, IntervalMonths) VALUES ('CT', 12), ('MRI', 6);

INSERT INTO QcChecks (ID, UnitID, Frequency, Name, CreatedDate) VALUES (1, 1, 'Daily', 'Water phantom', '2026-01-01');
INSERT INTO QcRecords (ID, CheckID, UnitID, PerformedDate, Status) VALUES (1, 1, 1, '2026-01-02', 'Pass');

INSERT INTO DoseReports (ID, SiteID, PatientMRN, ExamType, ExamDate, CreatedDate, ModifiedDate) VALUES
    (1, 1, 'MRN-1', 'CT abdomen', '2026-02-02', '2026-02-02', '2026-02-02');

INSERT INTO AuditLog (ID, At, UserName, Entity, EntityID, Action) VALUES
    (1, '2026-01-01T00:00:00.0000000Z', 'chief', 'Site', '1', 'Created'),
    (2, '2026-01-01T00:00:00.0000000Z', 'chief', 'Unit', '1', 'Created'),
    (3, '2026-03-01T00:00:00.0000000Z', 'jdoe', 'TestSession', '1', 'Created'),
    (4, '2026-03-01T00:00:00.0000000Z', 'jdoe', 'Site', '99', 'Deleted');
