using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Sync;

/// <summary>The sync catalogue (design OLY-19 §4.2, §16.2): shape, and that it names every table and column.</summary>
public class SyncSchemaTests
{
    /// <summary>The tables and columns of a new, fully migrated database, as the app creates them.</summary>
    private static Dictionary<string, List<string>> DatabaseColumns(TestDatabase db)
    {
        using var connection = db.Open();
        var tables = Db.Query(connection,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name", r => r.GetString(0));
        return tables.ToDictionary(t => t, t => Db.Query(connection, $"PRAGMA table_info({t})", r => r.GetString(1)));
    }

    [Fact]
    public void Every_table_and_column_in_a_new_database_is_classified_and_every_classified_column_exists()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var actual = DatabaseColumns(db);
        var problems = new List<string>();
        foreach (var (table, columns) in actual)
        {
            if (SyncSchema.IsLocalTable(table)) continue;
            var def = SyncSchema.Find(table);
            if (def is null)
            {
                problems.Add($"table {table} has no entry in SyncSchema");
                continue;
            }

            problems.AddRange(columns.Where(c => def.Column(c) is null).Select(c => $"column {table}.{c} is not classified"));
        }

        foreach (var table in SyncSchema.Tables)
        {
            if (!actual.TryGetValue(table.Name, out var columns))
            {
                problems.Add($"table {table.Name} is in SyncSchema but not in the database");
                continue;
            }

            problems.AddRange(table.Columns.Where(c => !columns.Contains(c.Name, StringComparer.OrdinalIgnoreCase))
                .Select(c => $"column {table.Name}.{c.Name} is in SyncSchema but not in the database"));
            if (table.IsRecord && !columns.Contains(SyncSchema.UidColumn, StringComparer.OrdinalIgnoreCase))
                problems.Add($"table {table.Name} has no Uid column");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_catalogue_has_the_shape_of_the_design()
    {
        // plus WindowLevelPresets (DICOM Viewer custom presets) in each count but the children,
        // and TaskBoards and TaskBoardColumns (task boards) in each count but the children,
        // and the five simulation tables (D90) in each count but the children;
        // and the five Sim Med tables (D152): four records with a Uid from the sync step and one child (SimMedRunTrainees); SimulatedStudies and SimulationReconstructions
        // declare their own Uid, so only Phantoms, SimulatedUnits and UserSimulationSettings are in UidTables
        Assert.Equal(189, SyncSchema.Tables.Count);                                   // ClinicalNoiseUnits, ClinicalNoiseSeries (B4.06); B3 G2 DoseExplainers, FetalDoseRequests, UnitDisplayFactors; B3 G4 radiation and MR safety (six tables); B3 G1 SiteKeys, LoneWorkerCheckIns, OnCallRota, UnitDowntime; RegulatoryRequirements (D382); Regulations (D381); EngineerFixes (QoL E2); ProblemReports (QoL E1); SiteGroupImages (D378); UnitDownMarks, VisitRatings (QoL D2); HealthSystems (QoL D1); PastResultImports (QoL C2); OpenTestTimes (QoL C1, local); TimeOff, TimeOffNotes, PublicHolidays and WorkCover (QoL B2); PracticeNotices, ScheduledSends, VisitReminders, Reminders and Watches (QoL B1); PracticeNotices, ScheduledSends, VisitReminders, Reminders, Watches (QoL B1); QcChecklists and QcChecklistVersions (QC.06); AccountPreferences (SET.17, SET.09); VisitAnswers and RequestedDocuments (wave 6 client writes); 39 in the design plus PracticeBrand (OLY-50), DoseNotificationLevels, TestLibrary and UserReleaseNotices, ReportTemplates and ReportTemplateVersions, ServiceCalls and ReportDeliveries (ADD-010), ReferenceComponents and UnitComponents (D117), ReleaseItemTemplates (D141), SiteDocuments (D245), SimRadScanScores (D270, local only), ClinicalProtocols, CbtNodes, StandardFindings, InstrumentKits, InstrumentKitItems, InstrumentBookings, CheckSourceReadings, TestReviews, DoseMonitoringStudies, ProtocolReviews, VisitTravel, InstrumentCalibrations, CalendarTaskUnits, Conversations, Messages, MessageReads, MessageAttachments, QuickReplies (D309), SiteFloorMaps, UnitMapMarkers, FloorMapNotes (floor maps), RecordAttachments, QcClosedDays, QcHolds, RecordTags, RecordComments, TaskTemplates, TaskBoardRules, TimeEntries, SignInHistory (ADM.09, local only)
        Assert.Equal(27, SyncSchema.Tables.Count(t => t.IsChild));                   // aggregate children get no Uid (§4.1); UserReleaseNotices, ReleaseItemTemplates, InstrumentKitItems, CalendarTaskUnits and SimMedRunReadings are five
        Assert.Equal(162, SyncSchema.Tables.Count(t => t.IsRecord));                  // ClinicalNoiseUnits, ClinicalNoiseSeries (B4.06); B3 G2 DoseExplainers, FetalDoseRequests, UnitDisplayFactors; B3 G4 radiation and MR safety (six tables); B3 G1 SiteKeys, LoneWorkerCheckIns, OnCallRota, UnitDowntime; RegulatoryRequirements (D382); Regulations (D381); EngineerFixes (QoL E2); ProblemReports (QoL E1); SiteGroupImages (D378); UnitDownMarks, VisitRatings (QoL D2); HealthSystems (QoL D1); PastResultImports (QoL C2); TimeOff, TimeOffNotes, PublicHolidays, WorkCover (QoL B2); PracticeNotices, ScheduledSends, VisitReminders, Reminders, Watches (QoL B1); conflict units: QcChecklists and QcChecklistVersions; AccountPreferences; VisitAnswers and RequestedDocuments; 24 in the design plus PracticeBrand, ServiceCalls and ReportDeliveries, ReferenceComponents and UnitComponents, ClinicalProtocols, CbtProgress, the three floor map tables, RecordAttachments, SignInHistory
        Assert.Equal(157, SyncSchema.UidTables.Count());                              // ClinicalNoiseUnits, ClinicalNoiseSeries (B4.06); B3 G2 DoseExplainers, FetalDoseRequests, UnitDisplayFactors; B3 G4 radiation and MR safety (six tables); B3 G1 SiteKeys, LoneWorkerCheckIns, OnCallRota, UnitDowntime; RegulatoryRequirements (D382); Regulations (D381); EngineerFixes (QoL E2); ProblemReports (QoL E1); SiteGroupImages (D378); UnitDownMarks, VisitRatings (QoL D2); HealthSystems (QoL D1); PastResultImports (QoL C2); TimeOff, TimeOffNotes, PublicHolidays, WorkCover (QoL B2); PracticeNotices, ScheduledSends, VisitReminders, Reminders, Watches (QoL B1); QcChecklists and QcChecklistVersions; AccountPreferences; VisitAnswers and RequestedDocuments; 22 in the design plus PracticeBrand, ServiceCalls and ReportDeliveries, ReferenceComponents and UnitComponents, ClinicalProtocols, CbtProgress, the three floor map tables, RecordAttachments; ImageSeries and ImageAnnotations have one
        Assert.DoesNotContain(SyncSchema.UidTables, t => t.Name is "ImageSeries" or "ImageAnnotations" or "SimulatedStudies" or "SimulationReconstructions" or "SimRadScanScores");
        Assert.Equal(84, SyncSchema.Version);                                        // 84: ClinicalNoiseUnits, ClinicalNoiseSeries (B4.06); 83: DoseMonitoringStudies.PatientSizeMm, PatientSizeSource, local only (B4.03); 82: ImageSeriesFiles.PixelSha256, SopUidHash and ImageSeries.RecycleNote (B4.13); 81: B3 G2 UnitDisplayFactors, FetalDoseRequests, DoseExplainers; 80: B3 G4 radiation and MR safety tables, UnitMapMarkers.BoreAngle; 79: SiteKeys, LoneWorkerCheckIns, OnCallRota, UnitDowntime (B3 G1); 78: RegulatoryRequirements (D382); 77: Regulations (D381); 76: EngineerFixes (QoL E2); 75: ProblemReports (QoL E1); 74: SiteGroupImages (D378); 72: agreements and money (QoL D3, 7 tables and 4 child tables); 71: UnitDownMarks, VisitRatings, Users.ClientModalities, Conversations.Modality, the unit columns of ClientRequests (QoL D2); 70: HealthSystems.ParentID and Kind (nested site groups); 69: Sites and Units MergedIntoID, MergedDate, MergedBy, MergedValues, Sites archive columns, HealthSystemID, HealthSystems (QoL D1); 68: PastResultImports, the import marks and ComparedImports of TestSessions (Q37, Q38); 67: Units.Features, DetectorSerial and TubeSerial, calibration uncertainty columns, OpenTestTimes (QoL C1); 66: TimeOff, TimeOffNotes, PublicHolidays, WorkCover, TestSessions.DraftHolders (QoL B2); 65: PracticeNotices, ScheduledSends, VisitReminders, Reminders, Watches (QoL B1); 64: trainee CBT rows (CbtSaved, RecordComments on CbtNode) sync own rows only (D338); 63: RequirementDatasetVerified (SUI.04); 61:QcRecords.ImportedDate, ImportedBy (QC.10 import marker), ShieldingDesigns push from 60 (SHD.03); 60: QC checklists and procedure cards (QC.06), ScanLane (SHD.12); 59: AccountPreferences, suite approval columns and key (SET.17, SET.09, SUI.13); 58: Messages.Via (email bridge, MSG.20); 57: Users.PermissionOverrides (ADM.16); 56: calendar app registration keys (BRD.19); 55: Users.SeniorReviewer, PeerReviewReviewers (reviewer rule, D326); 54: VisitAnswers, RequestedDocuments (wave 6 client writes); 53: Users.SuspendedDate, ActiveUntil, SignInHistory (Administration ideas); 52: RecordComments owner and private rows, CbtSaved owner and natural key, CbtRelatedLinks and CbtTestLinks natural keys (CBT sync review); 51: natural keys on SiteAccess and SiteTestRules; 50:CbtSaved, CbtTextVersions, CbtRelatedLinks, CbtTestLinks, CbtNodes.Chapters (CBT ideas); 49: SiteAccess, SiteTestRules, SiteContacts.Receives (Site Workspace); 48: TrainingDrillResults and TrainingFlashcards owner UserID (D318 write rules); 47: TeamChannels, Conversations.TaskID, Messages.Notice (Messages ideas); 46: TrainingCases, TrainingDrillResults, TrainingSignOffs, TrainingFlashcards (Sim Physics); 45: ReportSnippets (RPT.07); 44: Resources (DocumentBookmarks, DocumentCitations, ResourcePins, ResourceCollections, ResourceCollectionItems (child), ResourceShares, ReferenceSoftwareVersions); 43: TimeEntries, TestSessions.RoomConditions (TST.03, TST.06); 42: DoseReportNotifications (child), DoseSiteNotificationLevels, DoseExamPresets; 41: Test Equipment (TestInstruments and InstrumentCalibrations columns, InstrumentLogEntries, SourceLicenceLimits); 40: Boards (CalendarTasks columns, RecordTags, RecordComments, TaskTemplates, TaskBoardRules); 39: QcClosedDays, QcHolds (QC.08, QC.14); 38: Units.WarrantyEndDate, ServiceContractEndDate (EQM.13); 37: RecordAttachments, follow-up tracking columns; 36: floor maps; 35: Messages (D309); 34: TestIssues.QcRecordID (QC-05); 33: CbtProgress, SimMedRunReadings; 32: CalendarTasks.Kind, CalendarTaskUnits; 31: InstrumentCalibrations; 30: DoseReports.FollowUpPlan (local only); 29: VisitTravel; 28: TestReviews, Users.SupervisorID, PeerReviewRequired (D306), DoseMonitoringStudies, ProtocolReviews; 27: Sites.Latitude, Longitude (Site Map); 26: InstrumentKits, InstrumentKitItems, InstrumentBookings, CheckSourceReadings; client writes (D305): ClientRequests, QcRecordReviews, TestIssues.ClientResponse*, QcRecords.ReviewState, Users.CanEnterDailyQc; 25: TestIssues.ServiceCallID, Units.RetiredDate, RetiredReason, ReplacedByUnitID; 24: StandardFindings, SiteDocuments.ExpiryDate; 23: client dashboard filters and client-hidden columns (ADD-014); 22: CbtNodes.Icon; 21: CbtNodes; 20: component seed marker syncs (D282); 19: ClinicalProtocols; 7: QcChecks.WorkingDays (D128); 8: TestSessions.FormulaRules (WP-69); 9: ReleaseItemTemplates (D141); 10: ShieldingDesigns group A, JSON paths (D145); 11: client row filters, RefuseLockedDelete (D147); 12: Sim Med storage (D152); 13: seed markers sync (D166); 14: a child row's own Uid travels (D200); 15: DoseNotificationLevels; 17: SimRadScanScores local only (D270); 18: Units service status and lifecycle fields
        Assert.Equal(SyncSchema.Tables.Count, SyncSchema.Tables.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void The_requirement_mapping_and_verification_are_protected_from_older_apps_and_non_administrators()
    {
        // SUI.04: the mapping lives in the suite Definition JSON, so an older app may not push a suite version (it would drop it).
        Assert.Equal(63, SyncSchema.MinimumPushVersion("TestSuiteVersions"));
        Assert.Contains("RequirementDatasetVerified", (IEnumerable<string>)Olympus.Sync.Contracts.AdministratorTables.SettingKeys);
        Assert.Empty(Olympus.Sync.Contracts.AdministratorTables.SettingKeys.Except(SyncSchema.Find("AppSettings")!.SyncedKeys!));
    }

    [Fact]
    public void Every_table_is_declared_consistently()
    {
        foreach (var table in SyncSchema.Tables)
        {
            var keys = table.Columns.Count(c => c.Kind == ColumnKind.LocalKey);              // ID, Key, Modality or Id
            if (table.IsRecord) Assert.Equal(1, keys);
            else Assert.True(keys <= 1, $"{table.Name} has {keys} local keys");              // a child may have a composite key
            Assert.Equal(table.Columns.Count, table.Columns.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            if (table.IsChild)
            {
                var parent = SyncSchema.Find(table.Parent!);
                Assert.True(parent is { IsChild: false }, $"{table.Name}: parent {table.Parent} is not a record");
                Assert.True(table.Column(table.ParentColumn!) is { Kind: ColumnKind.Link } link && link.Target == table.Parent,
                    $"{table.Name}.{table.ParentColumn} must link to {table.Parent}");
                Assert.Equal(parent!.Group, table.Group);
                Assert.NotNull(table.SortKey);
                Assert.NotNull(table.Column(table.SortKey!));
            }

            foreach (var link in table.Columns.Where(c => c.Kind == ColumnKind.Link))
                Assert.True(SyncSchema.Find(link.Target!) is not null, $"{table.Name}.{link.Name} links to unknown table {link.Target}");
            foreach (var path in table.Columns.Where(c => c.Kind == ColumnKind.Path))
                Assert.False(string.IsNullOrEmpty(path.Rule), $"{table.Name}.{path.Name} needs a folder rule");
            foreach (var key in table.NaturalKey ?? Array.Empty<string>())
                Assert.True(table.Column(key) is not null, $"{table.Name}: natural key column {key} is not declared");
            if (table.SitePath is { } site)
                Assert.True(table.Column(Regex.Match(site, @"^\w+").Value) is not null, $"{table.Name}: site path {site} starts with an unknown column");
            if (table.VersionColumn is { } version) Assert.NotNull(table.Column(version));
            if (table.Group == SyncGroup.LockedRecords && !table.IsChild)
                Assert.True(table.LockPredicate is not null && table.VersionColumn is not null, $"{table.Name}: a locked root has both");
            else
                Assert.Null(table.VersionColumn);                                                 // a group C lock predicate (published) has no version
            if (table.LockPredicate is { } lockText) Assert.NotNull(RowPredicate.Parse(lockText));
            if (table.ClientRows is { } clientText) Assert.NotNull(RowPredicate.Parse(clientText));
        }
    }

    [Fact]
    public void A_local_only_column_is_nullable_or_has_a_placeholder()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var connection = db.Open();
        foreach (var table in SyncSchema.Tables)
            foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.LocalOnly))
            {
                var notNull = Db.Query(connection, $"PRAGMA table_info({table.Name})", r => (Name: r.GetString(1), NotNull: r.GetInt32(3) == 1))
                    .Single(c => c.Name == column.Name).NotNull;
                Assert.True(!notNull || column.Placeholder is not null, $"{table.Name}.{column.Name} is NOT NULL and local only: it needs a placeholder");
            }
    }

    [Fact]
    public void A_client_hidden_column_is_nullable_has_a_default_or_has_a_placeholder()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var connection = db.Open();
        foreach (var table in SyncSchema.Tables)
            foreach (var column in table.Columns.Where(c => c.ClientHidden))
            {
                var info = Db.Query(connection, $"PRAGMA table_info({table.Name})",
                        r => (Name: r.GetString(1), NotNull: r.GetInt32(3) == 1, HasDefault: !r.IsDBNull(4)))
                    .Single(c => c.Name == column.Name);
                Assert.True(!info.NotNull || info.HasDefault || column.Placeholder is not null,
                    $"{table.Name}.{column.Name} is NOT NULL and hidden from clients: it needs a placeholder");
            }
    }

    [Fact]
    public void The_client_dashboard_decision_is_in_the_catalogue()
    {
        // ADD-014: a client sees a planned visit's date, site and units, and a told follow-up without its owner or resolution.
        var tasks = SyncSchema.Find("CalendarTasks")!;
        foreach (var name in new[] { "Name", "Description", "Notes", "AssignedUserID", "CreatedByUserID", "AssignedUserName", "FollowUpID" })
            Assert.True(tasks.Column(name)!.ClientHidden, $"CalendarTasks.{name} is hidden from clients");
        foreach (var name in new[] { "StartAt", "EndAt", "UnitID", "SiteID", "IsScheduled", "IsCompleted" })
            Assert.False(tasks.Column(name)!.ClientHidden, $"CalendarTasks.{name} reaches clients");
        Assert.True(SyncSchema.Find("CalendarTaskAttachments")!.HiddenFromClients);
        Assert.Null(tasks.ParentLink);                                               // deleting a site or unit keeps its tasks

        var issues = SyncSchema.Find("TestIssues")!;
        Assert.True(issues.Column("Responsible")!.ClientHidden);
        Assert.True(issues.Column("Resolution")!.ClientHidden);
        Assert.True(SyncSchema.Find("SiteContacts")!.Column("Receives")!.ClientHidden);   // who receives notices (SWS.14): staff only
        Assert.NotNull(SyncSchema.Find("Messages")!.Column("Via"));                       // a reply that came by email (MSG.20)
        Assert.False(SyncSchema.Find("Messages")!.Column("Via")!.ClientHidden);         // the site sees which answers came by email
        Assert.False(issues.Column("Severity")!.ClientHidden);
        Assert.Equal(ColumnKind.Link, issues.Column("QcRecordID")!.Kind);               // QC-05: a follow-up logged from a QC value
        Assert.Equal("QcRecords", issues.Column("QcRecordID")!.Target);
        Assert.Contains("QcRecordID>QcRecords.UnitID>Units.SiteID", issues.SitePath);
    }

    [Fact]
    public void Clinical_image_noise_keeps_its_UID_hash_local_and_its_units_by_unit()
    {
        var series = SyncSchema.Find("ClinicalNoiseSeries")!;
        Assert.Equal(ColumnKind.LocalOnly, series.Column("SeriesUidHash")!.Kind);   // B4.06: a plain SHA-256 of a UID stays on the installation
        Assert.Null(series.ClientRows);                                               // staff only
        var units = SyncSchema.Find("ClinicalNoiseUnits")!;
        Assert.Equal(new[] { "UnitID" }, units.NaturalKey);
        Assert.Null(units.ClientRows);
    }

    [Fact]
    public void Board_decisions_D1_and_D7_are_in_the_catalogue()
    {
        var dose = SyncSchema.Find("DoseReports")!;
        foreach (var name in new[] { "PatientMRN", "PatientName", "PatientDOB", "Notes", "FollowUpPlan" })
            Assert.Equal(ColumnKind.LocalOnly, dose.Column(name)!.Kind);
        foreach (var name in new[] { "PatientAgeYears", "PatientWeightKg", "PatientSizeMm", "PatientSizeSource" })   // D314, D389
            Assert.Equal(ColumnKind.LocalOnly, SyncSchema.Find("DoseMonitoringStudies")!.Column(name)!.Kind);
        Assert.Equal("", dose.Column("PatientMRN")!.Placeholder);                          // NOT NULL: the applier writes ""
        Assert.Equal("year", dose.Column("ExamDate")!.Transform);

        Assert.Equal("Kind = 'Artifact'", SyncSchema.Find("ImageSeries")!.LocalOnlyRows);
        Assert.NotNull(SyncSchema.Find("ImageAnnotations")!.LocalOnlyRows);
        Assert.Equal(ColumnKind.LocalOnly, SyncSchema.Find("Users")!.Column("LastLoggedIn")!.Kind);
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column("AccessLevel")!.Push);
        // A trainee's supervisor (D306) is a link only an administrator pushes.
        Assert.True(SyncSchema.Find("Users")!.Column("SupervisorID") is { Kind: ColumnKind.Link, Target: "Users", Optional: true, Push: PushLevel.AdministratorOnly });
        // A senior reviewer (D326) is a mark only an administrator pushes; the reviewer rule is an administrator-only setting.
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column("SeniorReviewer")!.Push);
        Assert.Contains("PeerReviewReviewers", AdministratorTables.SettingKeys.ToArray());
        // The calendar app registration (BRD.19) is set by administrators only, for every computer.
        Assert.Contains("CalendarMicrosoftClientId", AdministratorTables.SettingKeys.ToArray());
        Assert.Contains("CalendarGoogleClientSecret", AdministratorTables.SettingKeys.ToArray());
        // Permission overrides (ADM.16) are a column only an administrator pushes.
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column(PermissionOverrides.Column)!.Push);
        // The default release and the seed markers (D166); the seed error texts stay local.
        Assert.Equal(new[]
        {
            "DefaultReleaseID", "SuiteSeedCompleted", "PracticeDefaultsCompleted", "PracticeMakeTemplatesCompleted", "PracticeShotTableCompleted",
            "PracticeReportLayoutCompleted", "PracticeReportLeftoversCompleted", "ReportTemplateSeedCompleted", "ReferenceModelSeedVersion", "ReferenceComponentSeedVersion",
            "StandardFindingsSeedCompleted", "PeerReviewRequired", "PeerReviewReviewers", "MessageAnswerDays", "SuitePublishApproval", "RequirementDatasetVerified", "DevicePartTags",
            "CalendarMicrosoftClientId", "CalendarMicrosoftTenant", "CalendarGoogleClientId", "CalendarGoogleClientSecret", "CalendarRedirectUri", "PublicHolidaysEnabled", "PublicHolidayRegion", "VisitForecastEnabled",
            "SiteUnitTagPalette", "BadgeInvestigationLevels", "CeCreditsPerCbtItem", "NmWipeActionLevels", "ExpiringLinksEnabled", "FetalDosePatientDetails",
            "MoneyPhysicistsSeePrices", "MoneyCurrency", "MoneyTaxLabel", "MoneyTaxRate", "MoneyPaymentText", "MoneyPaymentDays", "MoneyFirstInvoiceNumber", "MoneyFirstCreditNumber", "MoneyFirstQuoteNumber"
        }, SyncSchema.Find("AppSettings")!.SyncedKeys!.ToArray());
        Assert.DoesNotContain("SuiteSeedLastError", SyncSchema.Find("AppSettings")!.SyncedKeys!);
        Assert.Contains(Olympus_2.Models.Records.SiteUnitTags.SettingKey, SyncSchema.Find("AppSettings")!.SyncedKeys!);
        Assert.DoesNotContain(Olympus_2.Models.Records.SiteUnitTags.SettingKey, AppSettingScope.ClientKeys);   // the practice's own words about a client
        Assert.Equal(SyncGroup.LockedRecords, SyncSchema.Find("TestResults")!.Group);      // a child follows its root
    }

    [Fact]
    public void Password_hashes_never_sync_and_a_pulled_account_gets_a_local_password_that_never_verifies()
    {
        // Q20 (c): the hash, its salt and its work factor are all in Users.Password, which stays on the installation.
        var users = SyncSchema.Find("Users")!;
        var password = users.Column("Password")!;
        Assert.Equal(ColumnKind.LocalOnly, password.Kind);
        Assert.Equal(PasswordHasher.Unusable, password.Placeholder);
        // The reset flag stays local as well: a pulled 0 must not clear a forced change set on this installation.
        Assert.Equal(ColumnKind.LocalOnly, users.Column("PasswordResetFlag")!.Kind);
        Assert.DoesNotContain(users.Columns, c => c.Kind != ColumnKind.LocalOnly
                                                  && Regex.IsMatch(c.Name, "password|hash|salt|iteration", RegexOptions.IgnoreCase));

        // The placeholder is hash-shaped, so the start-up upgrade of plain-text passwords leaves it alone, and nothing verifies.
        // It carries the default work factor, so a check against it takes as long as against a real hash and it needs no rehash.
        Assert.True(PasswordHasher.IsHash(PasswordHasher.Unusable));
        Assert.StartsWith($"{PasswordHasher.Prefix}{PasswordHasher.DefaultIterations}$", PasswordHasher.Unusable, StringComparison.Ordinal);
        // NeedsRehash compares with the current work factor (lowered in tests); at the default it is equal, so no rehash either.
        Assert.False(PasswordHasher.NeedsRehash(PasswordHasher.Unusable));
        foreach (var guess in new[] { "", "Admin", "password", PasswordHasher.Unusable })
            Assert.False(PasswordHasher.Verify(guess, PasswordHasher.Unusable));

        using var db = TestDatabase.Create();
        using (var connection = db.Open())
            Db.Execute(connection, """
                                   INSERT INTO Users (FirstName, Username, Password, PasswordResetFlag, AccessLevel)
                                   VALUES ('Pulled', 'pulled.user', $p, 0, 1)
                                   """, ("$p", PasswordHasher.Unusable));
        Assert.Equal(0, Olympus_2.Models.UserManager.UpgradeStoredPasswords());
        Assert.Null(Olympus_2.Models.UserManager.Authenticate("pulled.user", "Admin", recordSignIn: false));
    }

    [Fact]
    public void Every_column_with_a_version_of_its_own_is_in_the_catalogue() =>
        Assert.All(NewerColumns.All, c => Assert.NotNull(SyncSchema.Find(c.Split('.')[0])!.Column(c.Split('.')[1])));

    [Fact]
    public void When_each_test_was_open_never_leaves_the_computer() =>
        Assert.Equal("1 = 1", SyncSchema.Find("OpenTestTimes")!.LocalOnlyRows);   // Q19

    [Fact]
    public void Simulated_studies_and_reconstructions_are_local_only_and_the_simulation_definitions_sync()
    {
        // D90: studies and their reconstructions stay on the installation in v1; phantoms, simulated units and the
        // per-account settings are group B records; the settings are not client-pushable (unlike WindowLevelPresets).
        foreach (var name in new[] { "SimulatedStudies", "SimulationReconstructions" })
        {
            var table = SyncSchema.Find(name)!;
            Assert.Equal("1 = 1", table.LocalOnlyRows);
            Assert.True(table.UidBeforeSync, $"{name} declares its own Uid");
            Assert.True(table.IsRecord);
        }

        foreach (var name in new[] { "Phantoms", "SimulatedUnits", "UserSimulationSettings" })
        {
            var table = SyncSchema.Find(name)!;
            Assert.Equal(SyncGroup.EditableRecords, table.Group);
            Assert.Null(table.LocalOnlyRows);
            Assert.False(table.UidBeforeSync);
            Assert.False(table.ClientCanPush);
        }

        Assert.Equal("Simulation/Studies/{Uid}", SyncSchema.Find("SimulationReconstructions")!.Column("Path")!.Rule);
        Assert.Equal("Units", SyncSchema.Find("SimulatedUnits")!.Column("SourceUnitID")!.Target);
        Assert.True(SyncSchema.Find("SimulatedStudies")!.Column("PhantomID")!.Optional);
        Assert.Equal("SimulatedStudies", SyncSchema.AuditEntityTable("SimulatedStudy"));
    }

    [Fact]
    public void Input_pages_add_no_sync_column_and_keep_the_columns_the_sync_needs()
    {
        // S§8.2, S§8.3: no new column or table for Input Pages; the stored InputData, Definition and SchemaVersion stay.
        Assert.NotNull(SyncSchema.Find("TestResults")!.Column("InputData"));
        Assert.NotNull(SyncSchema.Find("TestSuiteVersions")!.Column("Definition"));
        Assert.NotNull(SyncSchema.Find("TestSuiteVersions")!.Column("SchemaVersion"));
        foreach (var table in SyncSchema.Tables)
            foreach (var column in table.Columns)
                Assert.False(column.Name.StartsWith("Pages", StringComparison.OrdinalIgnoreCase), $"{table.Name}.{column.Name} is a Pages column");
    }

    [Fact]
    public void Entity_names_in_the_audit_log_point_at_record_tables()
    {
        Assert.Equal("Sites", SyncSchema.AuditEntityTable("Site"));
        Assert.Null(SyncSchema.AuditEntityTable("TestResult"));                            // a child: no Uid
        Assert.Null(SyncSchema.AuditEntityTable("AssetBackup"));
        foreach (var (entity, table) in SyncSchema.AuditEntities)
            Assert.True(SyncSchema.Find(table) is { IsRecord: true }, $"{entity} → {table}");
    }
}

public class SyncUidTests
{
    [Fact]
    public void A_new_uid_is_32_lowercase_hex_characters()
    {
        var uid = SyncUid.New();
        Assert.True(SyncUid.IsValid(uid));
        Assert.Equal(32, uid.Length);
        Assert.NotEqual(uid, SyncUid.New());
        Assert.False(SyncUid.IsValid(uid.ToUpperInvariant()));
        Assert.False(SyncUid.IsValid(uid[..31]));
        Assert.False(SyncUid.IsValid(null));
    }

    [Fact]
    public void A_deterministic_uid_is_the_first_32_hex_characters_of_sha256()
    {
        // sha256("olympus:Users:Admin") and friends, computed outside the app (python3 hashlib).
        Assert.Equal("c20f1b5eaba7e027e260e65eba577aa6", SyncUid.Deterministic("Users", "Admin"));
        Assert.Equal("b0f263b2bb8c706925740d2e7241f369", SyncUid.Deterministic("TestIntervals", "ct"));
        Assert.Equal("b95b21a2745b00ae15e342527e9d1e9b", SyncUid.Deterministic("AppSettings", "DefaultReleaseID"));
        Assert.Equal("df4693bff5d6b408f681202ecb77eb44", SyncUid.Deterministic("TestSuites", "CT"));
        Assert.Equal(SyncUid.Deterministic("Users", "Admin"), SyncUid.Deterministic("Users", "Admin"));
        Assert.NotEqual(SyncUid.Deterministic("Users", "Admin"), SyncUid.Deterministic("Sites", "Admin"));
    }

    [Fact]
    public void The_interval_uid_ignores_case_and_spaces_of_the_modality()
    {
        Assert.Equal(SyncStore.IntervalUid("CT"), SyncStore.IntervalUid(" ct "));
        Assert.Equal("b0f263b2bb8c706925740d2e7241f369", SyncStore.IntervalUid("CT"));
    }
}
