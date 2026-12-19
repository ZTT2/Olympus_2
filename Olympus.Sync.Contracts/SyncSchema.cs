using System.Collections.Frozen;

namespace Olympus.Sync.Contracts;

/// <summary>Sync groups of design OLY-19 §4.2: the conflict rule that applies to a table's records.</summary>
public enum SyncGroup
{
    /// <summary>A. Locked records: last write wins while a draft; a signed record changes only by amendment.</summary>
    LockedRecords,

    /// <summary>B. Editable records: last write wins per record (aggregate); the loser is kept in <c>RowHistory</c>.</summary>
    EditableRecords,

    /// <summary>C. Append-only: insert only; a change to an existing row is refused.</summary>
    AppendOnly,

    /// <summary>D. Accounts: group B rules plus the access rules of §10.2.</summary>
    Accounts,

    /// <summary>E. Local only, with synced keys: rows stay on the installation except the keys the catalogue lists.</summary>
    LocalWithSyncedKeys
}

/// <summary>What a column is to sync (design §4.2): every column of every table has exactly one.</summary>
public enum ColumnKind
{
    /// <summary>The installation's own row ID (or key). Never leaves the installation.</summary>
    LocalKey,

    /// <summary>The record's <see cref="SyncUid"/>.</summary>
    Uid,

    /// <summary>Plain data, sent as it is.</summary>
    Synced,

    /// <summary>A local row ID of another table: sent as that row's Uid and translated back on apply (§7).</summary>
    Link,

    /// <summary>A text value with a row ID inside it (a pattern), translated the same way (§7).</summary>
    EmbeddedLink,

    /// <summary>A file path: the wire carries a file reference and the local path is rebuilt by the folder rule (§7, §9).</summary>
    Path,

    /// <summary>
    /// JSON with file paths inside it (design F12): the declared <see cref="ColumnDef.JsonPaths"/> (<see cref="SyncJsonPath"/>)
    /// are translated like a <see cref="Path"/> column by the column's folder rule; the rest of the JSON is sent as it is.
    /// </summary>
    JsonPaths,

    /// <summary>Stays on the installation. The applier writes the placeholder (if any) on insert.</summary>
    LocalOnly,

    /// <summary>Recomputed on every installation after a pull (§5.3); never sent.</summary>
    Derived
}

/// <summary>Who may push a column (§10.2). A client account may push only <see cref="Everyone"/> columns of its own row.</summary>
public enum PushLevel
{
    Everyone,
    AdministratorOnly
}

/// <summary>One classified column. <see cref="Target"/> is the linked table, <see cref="Rule"/> the folder rule or pattern.</summary>
public sealed record ColumnDef(
    string Name,
    ColumnKind Kind,
    string? Target = null,
    bool Optional = false,
    string? Rule = null,
    string? Placeholder = null,
    string? Transform = null,
    PushLevel Push = PushLevel.Everyone,
    IReadOnlyList<string>? JsonPaths = null,
    bool ClientHidden = false);

/// <summary>
/// A required link column held by a record of <see cref="RecordTable"/>: on the root row, or on its aggregate child rows of
/// <see cref="ChildTable"/> (<c>payload.children[ChildTable][].Column</c>).
/// </summary>
public sealed record RequiredLink(string RecordTable, string? ChildTable, string Column);

/// <summary>
/// One table of the catalogue. A child (<see cref="Parent"/> set) has no Uid of its own: on the wire it is an
/// ordered array inside its root's payload (§6.2), ordered by <see cref="SortKey"/>.
/// </summary>
public sealed record TableDef(
    string Name,
    SyncGroup Group,
    IReadOnlyList<ColumnDef> Columns,
    string? Parent = null,
    string? ParentColumn = null,
    string? SortKey = null,
    IReadOnlyList<string>? NaturalKey = null,
    string? SitePath = null,
    string? LockPredicate = null,
    string? VersionColumn = null,
    string? LocalOnlyRows = null,
    bool HasUid = true,
    bool ClientCanPush = false,
    bool UidBeforeSync = false,
    IReadOnlyList<string>? SyncedKeys = null,
    string? Note = null,
    string? ClientRows = null,
    bool RefuseLockedDelete = false,
    string? Owner = null,
    IReadOnlyList<string>? LifecycleColumns = null,
    bool HiddenFromClients = false,
    bool SiteIsParent = true,
    string? PrivateRows = null,
    bool AdministratorsReadPrivate = false)
{
    /// <summary>
    /// Root columns a locked row may still change: its lifecycle (retire a published version or release; archive an Approved
    /// design or take it back to Draft). A change of only these is judged like an editable record (§8.1), not refused (D147).
    /// </summary>
    public bool IsLifecycleColumn(string column) =>
        LifecycleColumns?.Contains(column, StringComparer.OrdinalIgnoreCase) == true;

    public bool IsChild => Parent is not null;

    /// <summary>
    /// The lock predicate parsed (§8.2). For group A: signed. For a group C table that has one: published, after which the row is
    /// append-only; before it, it is edited like group B (a draft suite version, template version or release).
    /// </summary>
    public RowPredicate? Lock => LockPredicate is null ? null : RowPredicate.Parse(LockPredicate);

    /// <summary>
    /// The rows of this table a client account pulls (§10.2), within its sites for a table with a site path; null when client
    /// accounts get none. Copied from the Client Report Viewer's own filters (<c>ClientRowFilterTests</c>).
    /// </summary>
    public RowPredicate? ClientFilter => ClientRows is null ? null : RowPredicate.Parse(ClientRows);

    /// <summary>
    /// The rows of this table that only their owner (<see cref="Owner"/>) pulls, staff included: a private note (CBT.07) reaches
    /// its author's other computers and nobody else's. Null when every row goes to everyone who pulls the table. With
    /// <see cref="AdministratorsReadPrivate"/> administrators pull them too (the note of a time off, Q14).
    /// </summary>
    public RowPredicate? PrivateFilter => PrivateRows is null ? null : RowPredicate.Parse(PrivateRows);

    /// <summary>
    /// The column naming the account a row belongs to (a link to <c>Users</c>; <c>Uid</c> for a <c>Users</c> row itself), for
    /// tables a client account may push (<see cref="ClientCanPush"/>): it pushes and pulls only its own rows (§10.2).
    /// </summary>
    public bool HasOwner => Owner is not null;

    /// <summary>
    /// The record a row belongs to for delete groups and restores (§8.4): the first hop of the site path, else the first
    /// required link to another record table; null for a top-level record. The triggers fill a delete marker's
    /// <c>ParentUid</c> from this column and the sync service its <c>Rows.ParentUid</c>.
    /// </summary>
    public ColumnDef? ParentLink
    {
        get
        {
            ColumnDef? link = null;
            if (SitePath is { } site && SiteIsParent)
            {
                var first = site.Split('>')[0].Split('.')[0];
                link = Column(first) is { Kind: ColumnKind.Link } c && !string.Equals(c.Target, Name, StringComparison.OrdinalIgnoreCase) ? c : null;
            }

            return link ?? Columns.FirstOrDefault(c => c is { Kind: ColumnKind.Link, Optional: false }
                                                      && !string.Equals(c.Target, Name, StringComparison.OrdinalIgnoreCase)
                                                      && SyncSchema.Find(c.Target!) is { IsRecord: true });
        }
    }

    /// <summary>True for a record root or stand-alone row, which has a Uid column (children have none, §4.1).</summary>
    public bool IsRecord => HasUid && Parent is null;

    public ColumnDef? Column(string name) =>
        Columns.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The column that holds the local row ID (or key); null for a child with a composite key and no ID.</summary>
    public string? LocalKeyColumn => Columns.FirstOrDefault(c => c.Kind == ColumnKind.LocalKey)?.Name;
}

/// <summary>
/// The shared catalogue (design OLY-19 §4.2, §10.6): every table once, with every column classified. The app
/// generates triggers and the translator from it and the sync service derives access, site paths, natural keys
/// and lock rules from it. <see cref="Version"/> goes with every request. A test fails on any table or column in
/// the database that has no entry here.
/// <para>
/// Columns are written in a compact form, one word each: <c>Name</c> synced; <c>ID#</c> local key; <c>Uid</c>;
/// <c>Col&gt;Table</c> required link; <c>Col&gt;?Table</c> optional link; <c>Col*pattern</c> embedded link;
/// <c>Col@rule</c> path with its folder rule (<c>[_{hex8}]</c>: an optional suffix of 8 hex characters);
/// <c>Col&amp;rule</c> JSON with paths inside it (listed in <c>jsonPaths</c>), each translated by the folder rule; <c>Col!</c> local only (<c>Col!=text</c> with a placeholder);
/// <c>Col~</c> derived; <c>Col^year</c> synced as a transform; <c>Col$admin</c> pushable by administrators only.
/// A root's <c>clientHidden</c> columns (and a child declared <c>clientHidden</c>) sync to staff but never reach a client
/// account (the client-dashboard decision): the service leaves them out of a client's pull and a new row on the client
/// gets the listed placeholder instead.
/// </para>
/// </summary>
public static partial class SyncSchema
{
    /// <summary>Catalogue version. Change it when a table or column is added, removed or reclassified.</summary>
    public const int Version = 84;  // 84: ContractSpecs (B5.27); staff only; 83: DoseMonitoringStudies.ScanLengthCm, ScanLengthDerived (B5.20), DoseDrlSets (B5.15), CtCenteringSeries and CtCenteringUnits (B5.21); staff only; 82: MammoExams (B5.17), MrSeriesRecords (B5.19), DoseMonitoringStudies.OperatorName local only (B5.22); staff only; 81: B3 dose, clients and reports: UnitDisplayFactors (B3.07, a unit's KAP and Ka,r display factors; staff only), ClientRequests kind Fetal dose and FetalDoseRequests (B3.08, the patient and the letter: the requesting client account and staff only), DoseExplainers (B3.09, a unit's patient dose page; staff only, the service serves the published page at /dose/{Code}), Users.Language (B3.10, the language of an account's client pages; the account may set its own); 78: RegulatoryRequirements (D382): what administrators add to, change in and remove from the table of regulatory requirements; staff read; 77: Regulations (D381): the practice's own regulations and its notes and review dates on the built-in ones; staff only; 76: EngineerFixes (Q91, the expiring link); 75: ProblemReports (QoL E1, Q23): reports of staff to their administrators, private to the sender and administrators; 74: SiteGroupImages (D378, the picture of a site group; staff only); 73: QoL compliance and people (D4; 71 and 72 taken by the clients and money branches): PhysicistCredentials and ContinuingEducation (Q41; private rows of their account, administrators read all), LeadApronItems and LeadApronChecks (Q42), SafetyNotices and SafetyNoticeUnits (Q43), BadgeResults (Q45; confidential: administrators and the physicists an administrator gave the right for that site, BadgeReaders), TrainingRecords (Q46), StateFormMaps (Q50; administrator-only writes), StandardRevisions and StandardReviewItems (Q95), RegulatorInspections and InspectionCitations (Q96), TeamSkills (Q97; administrator-only writes), LogbookEntries (Q98; a trainee pulls its own rows), the synced administrator-only settings BadgeInvestigationLevels and CeCreditsPerCbtItem; all staff only except the trainee own rows of LogbookEntries; 70: nested site groups: HealthSystems.ParentID (the group a group is in; the service refuses a loop, a deleted parent and more than five levels) and Kind; 69: QoL sites (D1): Sites and Units MergedIntoID, MergedDate, MergedBy and MergedValues (a duplicate merged into another record, Q72; the links of other records are never rewritten: each installation and the service follow MergedIntoID), Sites.ArchivedDate, ArchivedBy and ArchivedReason (an archived client, Q75), HealthSystems and Sites.HealthSystemID (the parent organisation of sites, Q31; staff only); 68: imported past results (Q37, Q38): PastResultImports (one row per import, staff only) and TestSessions.ImportID, ImportedDate, ImportedByUserID, ImportedBy and OriginalDateText, the marks of a test with Status Imported (never client-visible; written, never changed and deleted as PastResultWriteCheck says); 67: QoL testing (C1; 66 taken by the planning branch): Units.Features (what a unit has or lacks, Q11; staff only), Units.DetectorSerial and TubeSerial (Q13), CalibrationUncertainty and UncertaintyCoverage on TestInstruments and InstrumentCalibrations (Q40; staff only), TestIssues.UnitID and FindingKey (one finding for several units, Q21; staff only), ImageSeries.SoftwareVersion, DetectorSerial, TubeSerial and PartsChecked (Q13; staff only), the administrator key DevicePartTags and OpenTestTimes (when each test was open, Q19; local only); 66: QoL planning (B2): TimeOff and TimeOffNotes (leave, Q14; the note syncs to its owner and administrators only), PublicHolidays (Q14, administrator-only writes), WorkCover (cover for a colleague, Q16), the settings PublicHolidaysEnabled, PublicHolidayRegion and VisitForecastEnabled, and TestSessions.DraftHolders (everyone who held a draft, Q69; never a reviewer, only grows); staff only; 65: QoL notices (B1): PracticeNotices (the practice notice bar, Q83; administrator-only writes, staff read it), ScheduledSends (Send later, Q34), VisitReminders (the visit reminder with a prep list, Q65; staff only), Reminders (Remind me, Q8) and Watches (Watch a unit or site, Q22), each pulled only by the account that owns the row, staff only; 64: trainee CBT rows sync (D338; 62 and 63 taken by other branches): a trainee account pushes, pulls and deletes its own CbtSaved rows and its own RecordComments questions and private notes on CBT items (owner UserID; staff read them, never change them); 61: QcRecords.ImportedDate and ImportedBy (the import marker of a QC record from Import QC history…, QC.10; client-visible like the record, never set by a client write) and ShieldingDesigns pushed only from 60 (FloorplanWall.Assembly inside FloorplanData, SHD.03); 60: QcChecks.Procedure (a check's procedure card, client-visible like the check) and QcChecks.ChecklistVersionID (hidden from clients), QcChecklists and QcChecklistVersions (the practice's QC checklist library with versions; staff only; natural keys (Name, Modality) and (ChecklistID, VersionNumber), so two offline publishes of one version number conflict) and ShieldingVerificationBarriers.ScanLane, a void test's scan lane as JSON (staff only, like every verification row; verifications push from 59) (W6 leftovers 2: QC.06, QC.13, SHD.12); 59: AccountPreferences (SET.17 roaming appearance, SET.09 work defaults; one row per staff account, staff only), TestSuiteVersions.CreatedByUserID, ApprovalRequestedBy, ApprovalRequestedByUserID, ApprovalRequestedDate, ApprovedBy, ApprovedByUserID, ApprovedDate and ApprovedHash and the synced administrator-only setting SuitePublishApproval (SUI.13 second-admin approval), SyncWriteChecks for AccountPreferences (owner only) and the suite approval check on publish (SUI.13); 58: email bridge (MSG.20, D330): Messages.Via (Email on a reply the sync service posted from its mailbox; client-visible like the message) and the Messages kind of SiteContacts.Receives (a contact who gets a site's practice messages by email; the column stays hidden from clients); mail settings, reply codes, held email and the mail log stay on the service, never synced; 57: permissions (ADM.16, D329): Users.PermissionOverrides, an administrator-only column listing a physicist account's permissions changed from its access level; 56: calendar app registration (BRD.19, D328): five administrator-only AppSettings keys CalendarMicrosoftClientId, CalendarMicrosoftTenant, CalendarGoogleClientId, CalendarGoogleClientSecret, CalendarRedirectUri; 55: reviewer rule (D326): Users.SeniorReviewer (an administrator-only column) and the synced administrator-only setting PeerReviewReviewers (Self, Peer or Senior); 54: wave 6 client writes (D325): VisitAnswers (a site's Confirm or Ask to Move on a planned visit, BRD.17; a client inserts its own; VisitDate is the visit's start it answers; the service stamps AnsweredDate) and RequestedDocuments (documents the practice asks a site for in a conversation, MSG.04; staff add them, a client sends each once with a file on its own message); 53: Administration ideas: Users.SuspendedDate (ADM.03) and Users.ActiveUntil (ADM.10), administrator-only columns, and SignInHistory (ADM.09, local only); 52: CBT sync review: RecordComments name their author as owner and a Private row is pulled only by its author (PrivateRows); CbtSaved names its account as owner, links its CBT item first (its delete goes with the item) and has the natural key (UserID, NodeID); CbtRelatedLinks (NodeID, RelatedID) and CbtTestLinks (NodeID, TestKey) have natural keys; a natural key compares a link by its Uid; 51: natural keys on SiteAccess (SiteID) and SiteTestRules (SiteID, Modality); a natural key's link column compares by the Uid it names; 50:ideas wave CBT: CbtNodes.Chapters (a video's chapters, CBT.06), CbtSaved (My Saved, CBT.08), CbtTextVersions (CBT.10), CbtRelatedLinks (CBT.14) and CbtTestLinks (Read first, CBT.12), all staff only; CBT notes, questions and tags use RecordComments and RecordTags under the entity CbtNode; 49: SiteContacts.Receives (who gets which notice, SWS.14; hidden from clients), SiteAccess (a site's access and rules card, SWS.02; staff only) and SiteTestRules (a site's own test intervals and required tests, SWS.07; clients read their sites' rules); 48: TrainingDrillResults and TrainingFlashcards name their account as owner (a trainee pushes and pulls its own rows; D318 write rules in TrainingWrites); 47: Messages ideas (MSG.03, MSG.05, MSG.07): Conversations.TaskID (the Boards task a conversation was turned into; hidden from clients), Messages.Notice (a visit arrival notice, client-visible, practice-written) and TeamChannels (staff-only team channels; their posts are RecordComments); 46: TrainingCases, TrainingDrillResults, TrainingSignOffs and TrainingFlashcards (the Sim Physics training bench: instructor cases, competency drills and sign-offs, flashcard boxes; SPH.10, SPH.11, SPH.15; staff only); 45: ReportSnippets (shared texts placed in report templates, RPT.07; administrator-only writes, clients read them like published templates); 44: ideas wave Resources (D316): Resources.SharedWithClients (client accounts pull only shared documents), ReferenceUnitModels.Sources (where each spec value came from, RES.05), Resources.ReviewDate and SupersededByID (RES.04), DocumentBookmarks and DocumentCitations (document page references, shared block #23), ResourcePins (pinned and recent documents per account, RES.01), ResourceCollections and ResourceCollectionItems (RES.03), ReferenceSoftwareVersions (RES.13), all staff only, and ResourceShares (documents shared with a client site, RES.14; clients read their sites' rows); 43: TimeEntries (time spent on any record and its parts, shared block 20, TST.03; staff only) and TestSessions.RoomConditions (room temperature, pressure and humidity of a test, TST.06); 42: DoseReportNotifications (who was told about an above-level dose report, DOS.08; staff only), DoseSiteNotificationLevels (a site's own dose notification levels, DOS.11), DoseExamPresets (worksheet exam presets, DOS.07), DoseMonitoringStudies.PatientAgeYears and PatientWeightKg (paediatric size bands, DOS.15; local only: an exact age with the study date gives a birth date); 41: TestInstruments.CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit, ReferenceTemperature, ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin, CalibratedRateMax, CalibratedRateUnit, BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit and ConstancyTolerance; InstrumentCalibrations.CalibrationFactor, Cost and TurnaroundDays; InstrumentLogEntries and SourceLicenceLimits (Test Equipment ideas TEQ.01-13; staff only); 40: ideas wave Boards (D313): CalendarTasks.Checklist, RepeatMonths, BlockedReason, BlockedNote, EstimateHours, ColumnSince and WaitingOnTaskID (hidden from clients), TaskBoards.Labels, TaskBoardColumns.AgeLimitDays, and the shared record blocks RecordTags and RecordComments (tags and comments on any record; staff only), TaskTemplates (task templates) and TaskBoardRules (board rules), both staff only; 39: QcClosedDays and QcHolds (a unit's closed days and QC hold, QC.08 and QC.14; staff write, clients read their sites' rows, D312); 38: Units.WarrantyEndDate and ServiceContractEndDate (warranty and service contract end dates, EQM.13; staff only); 37: RecordAttachments (photos and files on any record, staff only); TestIssues.DueDate, WaitingOn, WaitingNote, RemindDate, ClinicalImpact, ClinicalImpactNote and RootCauseID (follow-up tracking: fix-by day, waiting reason with a reminder, clinical impact, root-cause group; hidden from clients); 36: SiteFloorMaps, UnitMapMarkers and FloorMapNotes (floor maps of a site, their unit markers and room notes; clients read maps and markers only, notes are staff only, D310); 35: Messages (item 30, D309): Conversations, Messages, MessageReads, MessageAttachments, QuickReplies; ClientRequests.AcknowledgedBy, AcknowledgedDate and TestIssueID; the synced setting MessageAnswerDays; 34: TestIssues.QcRecordID (a follow-up logged from an out-of-range QC value, QC-05) and the QC-record path in its site rule; 33: CbtProgress (an account's Done marks in the CBT library, CBT-09; staff only) and SimMedRunReadings (a CBT reading per missed or late expectation of a saved sim run, SMD-09; hidden from clients); 32: CalendarTasks.Kind and CalendarTaskUnits (task kinds and a visit's units, BRD-02; staff only); 31: InstrumentCalibrations (the calibration history of a test instrument, with its certificate file; staff only); 30: DoseReports.FollowUpPlan (local only, DOS-05); 29: VisitTravel (the travel of a site visit: odometer, miles, travel time; staff only); 28: TestReviews (peer review of a test session, D306; ContentHash and RequestID), TestSessions.CreatedByUserID, Users.SupervisorID (a trainee's supervisor) and the synced setting PeerReviewRequired; DoseMonitoringStudies (dose monitoring from RDSR imports); ProtocolReviews (annual protocol reviews of CT and MR units, staff only); 27: Sites.Latitude and Longitude (the Site Map); 26: InstrumentKits and InstrumentKitItems (equipment kits), InstrumentBookings, CheckSourceReadings; client writes (D305): TestIssues.ClientResponse, ClientResponseDate, ClientResponseNote and ClientResponseBy, ClientRequests, Users.CanEnterDailyQc, QcRecords.ReviewState and EnteredByUserID, QcRecordReviews, and client row filters on QcChecks, QcRecords and QcRecordReviews; 25: TestIssues.ServiceCallID, and Units.RetiredDate, RetiredReason and ReplacedByUnitID (Retire Unit) (the service call that fixes a follow-up; hidden from clients); 24: SiteDocuments.ExpiryDate, and StandardFindings (the practice's standard findings and recommendations) and its seed marker StandardFindingsSeedCompleted; 23: client row filters on CalendarTasks (planned visits) and TestIssues (follow-ups the site was told about), client-hidden columns and CalendarTaskAttachments, the client-dashboard decision; 22: CbtNodes.Icon, Color and Format (a CBT section's icon and colour, a text's format, D288); 21: CbtNodes (the CBT library: Medical and Physics sections and content blocks, their files in Cbt/); 20: the built-in component seed marker (ReferenceComponentSeedVersion) syncs, D282; 19: ClinicalProtocols (CT and MR clinical protocols, site libraries and unit copies); 18: Units service status, install and acceptance dates, software version, location, service contact and contract; 17: SimRadScanScores, local only (scanner scan scores, D270); 16: SiteDocuments (documents of a whole site, D245); 15: DoseNotificationLevels (the notification-levels decision); 14: a child row's own Uid travels in its record (series files, series test links), D200; 2: WindowLevelPresets (DICOM Viewer custom window/level presets); 3: TaskBoards, TaskBoardColumns and the board columns of CalendarTasks; 4: phantom simulation (Phantoms, SimulatedUnits, UserSimulationSettings; SimulatedStudies and SimulationReconstructions local only, D90); 5: ImageSeriesFiles.FrameCount (D115); 6: component catalogues (ReferenceComponents, UnitComponents; D117); 7: QcChecks.WorkingDays, D128; 8: TestSessions.FormulaRules, D139; 9: ReleaseItemTemplates (make templates of release items), D141; Users.Password and PasswordResetFlag local only, D137; 10: ShieldingDesigns group A (lock on Approved, Version column), JSON paths of FloorplanData and FloorplanSnapshot, photo rules with the 8-hex suffix, D145; 11: client row filters (ClientRows, Owner), RefuseLockedDelete (signed sessions and verifications, not Approved designs), lock predicates of the draftable group C tables, D147; 12: Sim Med storage (SimMedScenarios, SimMedDrugs, SimMedComorbidities, SimMedRuns, SimMedRunTrainees), D152; 13: the seed markers of AppSettings sync, D166; 63: RequirementDatasetVerified (SUI.04)  72: agreements and money (QoL D3): ServiceAgreements, AgreementPrices, Quotes, Invoices, OutsideWork, VisitExpenses, UnitReplacementPlans (SyncSchema.Money.cs) and the Money settings; 71: clients and vendors (D2): Users.ClientModalities (the area of a client account, Q77), Conversations.Modality (the area a conversation is about, Q77), ClientRequests.Modality, Make, Model, SerialNumber, Room and EventDate (a unit change the site reports, Q29), UnitDownMarks (the site marks a unit down or back, Q76) and VisitRatings (Q48); 70: nested site groups: HealthSystems.ParentID (the group a group is in; the service refuses a loop, a deleted parent and more than five levels) and Kind; 69: QoL sites (D1): Sites and Units MergedIntoID, MergedDate, MergedBy and MergedValues (a duplicate merged into another record, Q72; the links of other records are never rewritten: each installation and the service follow MergedIntoID), Sites.ArchivedDate, ArchivedBy and ArchivedReason (an archived client, Q75), HealthSystems and Sites.HealthSystemID (the parent organisation of sites, Q31; staff only); 68: imported past results (Q37, Q38): PastResultImports (one row per import, staff only) and TestSessions.ImportID, ImportedDate, ImportedByUserID, ImportedBy and OriginalDateText, the marks of a test with Status Imported (never client-visible; written, never changed and deleted as PastResultWriteCheck says); 67: QoL testing (C1; 66 taken by the planning branch): Units.Features (what a unit has or lacks, Q11; staff only), Units.DetectorSerial and TubeSerial (Q13), CalibrationUncertainty and UncertaintyCoverage on TestInstruments and InstrumentCalibrations (Q40; staff only), TestIssues.UnitID and FindingKey (one finding for several units, Q21; staff only), ImageSeries.SoftwareVersion, DetectorSerial, TubeSerial and PartsChecked (Q13; staff only), the administrator key DevicePartTags and OpenTestTimes (when each test was open, Q19; local only); 66: QoL planning (B2): TimeOff and TimeOffNotes (leave, Q14; the note syncs to its owner and administrators only), PublicHolidays (Q14, administrator-only writes), WorkCover (cover for a colleague, Q16), the settings PublicHolidaysEnabled, PublicHolidayRegion and VisitForecastEnabled, and TestSessions.DraftHolders (everyone who held a draft, Q69; never a reviewer, only grows); staff only; 65: QoL notices (B1): PracticeNotices (the practice notice bar, Q83; administrator-only writes, staff read it), ScheduledSends (Send later, Q34), VisitReminders (the visit reminder with a prep list, Q65; staff only), Reminders (Remind me, Q8) and Watches (Watch a unit or site, Q22), each pulled only by the account that owns the row, staff only; 64: trainee CBT rows sync (D338; 62 and 63 taken by other branches): a trainee account pushes, pulls and deletes its own CbtSaved rows and its own RecordComments questions and private notes on CBT items (owner UserID; staff read them, never change them); 61: QcRecords.ImportedDate and ImportedBy (the import marker of a QC record from Import QC history…, QC.10; client-visible like the record, never set by a client write) and ShieldingDesigns pushed only from 60 (FloorplanWall.Assembly inside FloorplanData, SHD.03); 60: QcChecks.Procedure (a check's procedure card, client-visible like the check) and QcChecks.ChecklistVersionID (hidden from clients), QcChecklists and QcChecklistVersions (the practice's QC checklist library with versions; staff only; natural keys (Name, Modality) and (ChecklistID, VersionNumber), so two offline publishes of one version number conflict) and ShieldingVerificationBarriers.ScanLane, a void test's scan lane as JSON (staff only, like every verification row; verifications push from 59) (W6 leftovers 2: QC.06, QC.13, SHD.12); 59: AccountPreferences (SET.17 roaming appearance, SET.09 work defaults; one row per staff account, staff only), TestSuiteVersions.CreatedByUserID, ApprovalRequestedBy, ApprovalRequestedByUserID, ApprovalRequestedDate, ApprovedBy, ApprovedByUserID, ApprovedDate and ApprovedHash and the synced administrator-only setting SuitePublishApproval (SUI.13 second-admin approval), SyncWriteChecks for AccountPreferences (owner only) and the suite approval check on publish (SUI.13); 58: email bridge (MSG.20, D330): Messages.Via (Email on a reply the sync service posted from its mailbox; client-visible like the message) and the Messages kind of SiteContacts.Receives (a contact who gets a site's practice messages by email; the column stays hidden from clients); mail settings, reply codes, held email and the mail log stay on the service, never synced; 57: permissions (ADM.16, D329): Users.PermissionOverrides, an administrator-only column listing a physicist account's permissions changed from its access level; 56: calendar app registration (BRD.19, D328): five administrator-only AppSettings keys CalendarMicrosoftClientId, CalendarMicrosoftTenant, CalendarGoogleClientId, CalendarGoogleClientSecret, CalendarRedirectUri; 55: reviewer rule (D326): Users.SeniorReviewer (an administrator-only column) and the synced administrator-only setting PeerReviewReviewers (Self, Peer or Senior); 54: wave 6 client writes (D325): VisitAnswers (a site's Confirm or Ask to Move on a planned visit, BRD.17; a client inserts its own; VisitDate is the visit's start it answers; the service stamps AnsweredDate) and RequestedDocuments (documents the practice asks a site for in a conversation, MSG.04; staff add them, a client sends each once with a file on its own message); 53: Administration ideas: Users.SuspendedDate (ADM.03) and Users.ActiveUntil (ADM.10), administrator-only columns, and SignInHistory (ADM.09, local only); 52: CBT sync review: RecordComments name their author as owner and a Private row is pulled only by its author (PrivateRows); CbtSaved names its account as owner, links its CBT item first (its delete goes with the item) and has the natural key (UserID, NodeID); CbtRelatedLinks (NodeID, RelatedID) and CbtTestLinks (NodeID, TestKey) have natural keys; a natural key compares a link by its Uid; 51: natural keys on SiteAccess (SiteID) and SiteTestRules (SiteID, Modality); a natural key's link column compares by the Uid it names; 50:ideas wave CBT: CbtNodes.Chapters (a video's chapters, CBT.06), CbtSaved (My Saved, CBT.08), CbtTextVersions (CBT.10), CbtRelatedLinks (CBT.14) and CbtTestLinks (Read first, CBT.12), all staff only; CBT notes, questions and tags use RecordComments and RecordTags under the entity CbtNode; 49: SiteContacts.Receives (who gets which notice, SWS.14; hidden from clients), SiteAccess (a site's access and rules card, SWS.02; staff only) and SiteTestRules (a site's own test intervals and required tests, SWS.07; clients read their sites' rules); 48: TrainingDrillResults and TrainingFlashcards name their account as owner (a trainee pushes and pulls its own rows; D318 write rules in TrainingWrites); 47: Messages ideas (MSG.03, MSG.05, MSG.07): Conversations.TaskID (the Boards task a conversation was turned into; hidden from clients), Messages.Notice (a visit arrival notice, client-visible, practice-written) and TeamChannels (staff-only team channels; their posts are RecordComments); 46: TrainingCases, TrainingDrillResults, TrainingSignOffs and TrainingFlashcards (the Sim Physics training bench: instructor cases, competency drills and sign-offs, flashcard boxes; SPH.10, SPH.11, SPH.15; staff only); 45: ReportSnippets (shared texts placed in report templates, RPT.07; administrator-only writes, clients read them like published templates); 44: ideas wave Resources (D316): Resources.SharedWithClients (client accounts pull only shared documents), ReferenceUnitModels.Sources (where each spec value came from, RES.05), Resources.ReviewDate and SupersededByID (RES.04), DocumentBookmarks and DocumentCitations (document page references, shared block #23), ResourcePins (pinned and recent documents per account, RES.01), ResourceCollections and ResourceCollectionItems (RES.03), ReferenceSoftwareVersions (RES.13), all staff only, and ResourceShares (documents shared with a client site, RES.14; clients read their sites' rows); 43: TimeEntries (time spent on any record and its parts, shared block 20, TST.03; staff only) and TestSessions.RoomConditions (room temperature, pressure and humidity of a test, TST.06); 42: DoseReportNotifications (who was told about an above-level dose report, DOS.08; staff only), DoseSiteNotificationLevels (a site's own dose notification levels, DOS.11), DoseExamPresets (worksheet exam presets, DOS.07), DoseMonitoringStudies.PatientAgeYears and PatientWeightKg (paediatric size bands, DOS.15; local only: an exact age with the study date gives a birth date); 41: TestInstruments.CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit, ReferenceTemperature, ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin, CalibratedRateMax, CalibratedRateUnit, BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit and ConstancyTolerance; InstrumentCalibrations.CalibrationFactor, Cost and TurnaroundDays; InstrumentLogEntries and SourceLicenceLimits (Test Equipment ideas TEQ.01-13; staff only); 40: ideas wave Boards (D313): CalendarTasks.Checklist, RepeatMonths, BlockedReason, BlockedNote, EstimateHours, ColumnSince and WaitingOnTaskID (hidden from clients), TaskBoards.Labels, TaskBoardColumns.AgeLimitDays, and the shared record blocks RecordTags and RecordComments (tags and comments on any record; staff only), TaskTemplates (task templates) and TaskBoardRules (board rules), both staff only; 39: QcClosedDays and QcHolds (a unit's closed days and QC hold, QC.08 and QC.14; staff write, clients read their sites' rows, D312); 38: Units.WarrantyEndDate and ServiceContractEndDate (warranty and service contract end dates, EQM.13; staff only); 37: RecordAttachments (photos and files on any record, staff only); TestIssues.DueDate, WaitingOn, WaitingNote, RemindDate, ClinicalImpact, ClinicalImpactNote and RootCauseID (follow-up tracking: fix-by day, waiting reason with a reminder, clinical impact, root-cause group; hidden from clients); 36: SiteFloorMaps, UnitMapMarkers and FloorMapNotes (floor maps of a site, their unit markers and room notes; clients read maps and markers only, notes are staff only, D310); 35: Messages (item 30, D309): Conversations, Messages, MessageReads, MessageAttachments, QuickReplies; ClientRequests.AcknowledgedBy, AcknowledgedDate and TestIssueID; the synced setting MessageAnswerDays; 34: TestIssues.QcRecordID (a follow-up logged from an out-of-range QC value, QC-05) and the QC-record path in its site rule; 33: CbtProgress (an account's Done marks in the CBT library, CBT-09; staff only) and SimMedRunReadings (a CBT reading per missed or late expectation of a saved sim run, SMD-09; hidden from clients); 32: CalendarTasks.Kind and CalendarTaskUnits (task kinds and a visit's units, BRD-02; staff only); 31: InstrumentCalibrations (the calibration history of a test instrument, with its certificate file; staff only); 30: DoseReports.FollowUpPlan (local only, DOS-05); 29: VisitTravel (the travel of a site visit: odometer, miles, travel time; staff only); 28: TestReviews (peer review of a test session, D306; ContentHash and RequestID), TestSessions.CreatedByUserID, Users.SupervisorID (a trainee's supervisor) and the synced setting PeerReviewRequired; DoseMonitoringStudies (dose monitoring from RDSR imports); ProtocolReviews (annual protocol reviews of CT and MR units, staff only); 27: Sites.Latitude and Longitude (the Site Map); 26: InstrumentKits and InstrumentKitItems (equipment kits), InstrumentBookings, CheckSourceReadings; client writes (D305): TestIssues.ClientResponse, ClientResponseDate, ClientResponseNote and ClientResponseBy, ClientRequests, Users.CanEnterDailyQc, QcRecords.ReviewState and EnteredByUserID, QcRecordReviews, and client row filters on QcChecks, QcRecords and QcRecordReviews; 25: TestIssues.ServiceCallID, and Units.RetiredDate, RetiredReason and ReplacedByUnitID (Retire Unit) (the service call that fixes a follow-up; hidden from clients); 24: SiteDocuments.ExpiryDate, and StandardFindings (the practice's standard findings and recommendations) and its seed marker StandardFindingsSeedCompleted; 23: client row filters on CalendarTasks (planned visits) and TestIssues (follow-ups the site was told about), client-hidden columns and CalendarTaskAttachments, the client-dashboard decision; 22: CbtNodes.Icon, Color and Format (a CBT section's icon and colour, a text's format, D288); 21: CbtNodes (the CBT library: Medical and Physics sections and content blocks, their files in Cbt/); 20: the built-in component seed marker (ReferenceComponentSeedVersion) syncs, D282; 19: ClinicalProtocols (CT and MR clinical protocols, site libraries and unit copies); 18: Units service status, install and acceptance dates, software version, location, service contact and contract; 17: SimRadScanScores, local only (scanner scan scores, D270); 16: SiteDocuments (documents of a whole site, D245); 15: DoseNotificationLevels (the notification-levels decision); 14: a child row's own Uid travels in its record (series files, series test links), D200; 2: WindowLevelPresets (DICOM Viewer custom window/level presets); 3: TaskBoards, TaskBoardColumns and the board columns of CalendarTasks; 4: phantom simulation (Phantoms, SimulatedUnits, UserSimulationSettings; SimulatedStudies and SimulationReconstructions local only, D90); 5: ImageSeriesFiles.FrameCount (D115); 6: component catalogues (ReferenceComponents, UnitComponents; D117); 7: QcChecks.WorkingDays, D128; 8: TestSessions.FormulaRules, D139; 9: ReleaseItemTemplates (make templates of release items), D141; Users.Password and PasswordResetFlag local only, D137; 10: ShieldingDesigns group A (lock on Approved, Version column), JSON paths of FloorplanData and FloorplanSnapshot, photo rules with the 8-hex suffix, D145; 11: client row filters (ClientRows, Owner), RefuseLockedDelete (signed sessions and verifications, not Approved designs), lock predicates of the draftable group C tables, D147; 12: Sim Med storage (SimMedScenarios, SimMedDrugs, SimMedComorbidities, SimMedRuns, SimMedRunTrainees), D152; 13: the seed markers of AppSettings sync, D166; 63: RequirementDatasetVerified (SUI.04) 80: B3 G4 radiation and MR safety: RadiationIncidents, NmSurveys, DecayStorageItems, MrImplantChecks, TechniqueCharts, ScatterMaps (staff only) and UnitMapMarkers.BoreAngle (clients read it with the marker); 79: ideas batch 3, group G1 (field work): SiteKeys (B3.01, the keys, badges, fobs and codes the practice holds for a site and who has each; staff only), LoneWorkerCheckIns (B3.02, a staff member's check-in with a buddy; staff only), OnCallRota (B3.03, the weekly on-call physicist; written by administrators, read by staff and, without the account link, by clients), UnitDowntime (B3.06, a service call or follow-up that took a unit down, or a period typed by hand; staff only); 78: RegulatoryRequirements (D382): what administrators add to, change in and remove from the table of regulatory requirements; staff read; 77: Regulations (D381): the practice's own regulations and its notes and review dates on the built-in ones; staff only; 76: EngineerFixes (Q91, the expiring link); 75: ProblemReports (QoL E1, Q23): reports of staff to their administrators, private to the sender and administrators; 74: SiteGroupImages (D378, the picture of a site group; staff only); 73: QoL compliance and people (D4; 71 and 72 taken by the clients and money branches): PhysicistCredentials and ContinuingEducation (Q41; private rows of their account, administrators read all), LeadApronItems and LeadApronChecks (Q42), SafetyNotices and SafetyNoticeUnits (Q43), BadgeResults (Q45; confidential: administrators and the physicists an administrator gave the right for that site, BadgeReaders), TrainingRecords (Q46), StateFormMaps (Q50; administrator-only writes), StandardRevisions and StandardReviewItems (Q95), RegulatorInspections and InspectionCitations (Q96), TeamSkills (Q97; administrator-only writes), LogbookEntries (Q98; a trainee pulls its own rows), the synced administrator-only settings BadgeInvestigationLevels and CeCreditsPerCbtItem; all staff only except the trainee own rows of LogbookEntries; 70: nested site groups: HealthSystems.ParentID (the group a group is in; the service refuses a loop, a deleted parent and more than five levels) and Kind; 69: QoL sites (D1): Sites and Units MergedIntoID, MergedDate, MergedBy and MergedValues (a duplicate merged into another record, Q72; the links of other records are never rewritten: each installation and the service follow MergedIntoID), Sites.ArchivedDate, ArchivedBy and ArchivedReason (an archived client, Q75), HealthSystems and Sites.HealthSystemID (the parent organisation of sites, Q31; staff only); 68: imported past results (Q37, Q38): PastResultImports (one row per import, staff only) and TestSessions.ImportID, ImportedDate, ImportedByUserID, ImportedBy and OriginalDateText, the marks of a test with Status Imported (never client-visible; written, never changed and deleted as PastResultWriteCheck says); 67: QoL testing (C1; 66 taken by the planning branch): Units.Features (what a unit has or lacks, Q11; staff only), Units.DetectorSerial and TubeSerial (Q13), CalibrationUncertainty and UncertaintyCoverage on TestInstruments and InstrumentCalibrations (Q40; staff only), TestIssues.UnitID and FindingKey (one finding for several units, Q21; staff only), ImageSeries.SoftwareVersion, DetectorSerial, TubeSerial and PartsChecked (Q13; staff only), the administrator key DevicePartTags and OpenTestTimes (when each test was open, Q19; local only); 66: QoL planning (B2): TimeOff and TimeOffNotes (leave, Q14; the note syncs to its owner and administrators only), PublicHolidays (Q14, administrator-only writes), WorkCover (cover for a colleague, Q16), the settings PublicHolidaysEnabled, PublicHolidayRegion and VisitForecastEnabled, and TestSessions.DraftHolders (everyone who held a draft, Q69; never a reviewer, only grows); staff only; 65: QoL notices (B1): PracticeNotices (the practice notice bar, Q83; administrator-only writes, staff read it), ScheduledSends (Send later, Q34), VisitReminders (the visit reminder with a prep list, Q65; staff only), Reminders (Remind me, Q8) and Watches (Watch a unit or site, Q22), each pulled only by the account that owns the row, staff only; 64: trainee CBT rows sync (D338; 62 and 63 taken by other branches): a trainee account pushes, pulls and deletes its own CbtSaved rows and its own RecordComments questions and private notes on CBT items (owner UserID; staff read them, never change them); 61: QcRecords.ImportedDate and ImportedBy (the import marker of a QC record from Import QC history…, QC.10; client-visible like the record, never set by a client write) and ShieldingDesigns pushed only from 60 (FloorplanWall.Assembly inside FloorplanData, SHD.03); 60: QcChecks.Procedure (a check's procedure card, client-visible like the check) and QcChecks.ChecklistVersionID (hidden from clients), QcChecklists and QcChecklistVersions (the practice's QC checklist library with versions; staff only; natural keys (Name, Modality) and (ChecklistID, VersionNumber), so two offline publishes of one version number conflict) and ShieldingVerificationBarriers.ScanLane, a void test's scan lane as JSON (staff only, like every verification row; verifications push from 59) (W6 leftovers 2: QC.06, QC.13, SHD.12); 59: AccountPreferences (SET.17 roaming appearance, SET.09 work defaults; one row per staff account, staff only), TestSuiteVersions.CreatedByUserID, ApprovalRequestedBy, ApprovalRequestedByUserID, ApprovalRequestedDate, ApprovedBy, ApprovedByUserID, ApprovedDate and ApprovedHash and the synced administrator-only setting SuitePublishApproval (SUI.13 second-admin approval), SyncWriteChecks for AccountPreferences (owner only) and the suite approval check on publish (SUI.13); 58: email bridge (MSG.20, D330): Messages.Via (Email on a reply the sync service posted from its mailbox; client-visible like the message) and the Messages kind of SiteContacts.Receives (a contact who gets a site's practice messages by email; the column stays hidden from clients); mail settings, reply codes, held email and the mail log stay on the service, never synced; 57: permissions (ADM.16, D329): Users.PermissionOverrides, an administrator-only column listing a physicist account's permissions changed from its access level; 56: calendar app registration (BRD.19, D328): five administrator-only AppSettings keys CalendarMicrosoftClientId, CalendarMicrosoftTenant, CalendarGoogleClientId, CalendarGoogleClientSecret, CalendarRedirectUri; 55: reviewer rule (D326): Users.SeniorReviewer (an administrator-only column) and the synced administrator-only setting PeerReviewReviewers (Self, Peer or Senior); 54: wave 6 client writes (D325): VisitAnswers (a site's Confirm or Ask to Move on a planned visit, BRD.17; a client inserts its own; VisitDate is the visit's start it answers; the service stamps AnsweredDate) and RequestedDocuments (documents the practice asks a site for in a conversation, MSG.04; staff add them, a client sends each once with a file on its own message); 53: Administration ideas: Users.SuspendedDate (ADM.03) and Users.ActiveUntil (ADM.10), administrator-only columns, and SignInHistory (ADM.09, local only); 52: CBT sync review: RecordComments name their author as owner and a Private row is pulled only by its author (PrivateRows); CbtSaved names its account as owner, links its CBT item first (its delete goes with the item) and has the natural key (UserID, NodeID); CbtRelatedLinks (NodeID, RelatedID) and CbtTestLinks (NodeID, TestKey) have natural keys; a natural key compares a link by its Uid; 51: natural keys on SiteAccess (SiteID) and SiteTestRules (SiteID, Modality); a natural key's link column compares by the Uid it names; 50:ideas wave CBT: CbtNodes.Chapters (a video's chapters, CBT.06), CbtSaved (My Saved, CBT.08), CbtTextVersions (CBT.10), CbtRelatedLinks (CBT.14) and CbtTestLinks (Read first, CBT.12), all staff only; CBT notes, questions and tags use RecordComments and RecordTags under the entity CbtNode; 49: SiteContacts.Receives (who gets which notice, SWS.14; hidden from clients), SiteAccess (a site's access and rules card, SWS.02; staff only) and SiteTestRules (a site's own test intervals and required tests, SWS.07; clients read their sites' rules); 48: TrainingDrillResults and TrainingFlashcards name their account as owner (a trainee pushes and pulls its own rows; D318 write rules in TrainingWrites); 47: Messages ideas (MSG.03, MSG.05, MSG.07): Conversations.TaskID (the Boards task a conversation was turned into; hidden from clients), Messages.Notice (a visit arrival notice, client-visible, practice-written) and TeamChannels (staff-only team channels; their posts are RecordComments); 46: TrainingCases, TrainingDrillResults, TrainingSignOffs and TrainingFlashcards (the Sim Physics training bench: instructor cases, competency drills and sign-offs, flashcard boxes; SPH.10, SPH.11, SPH.15; staff only); 45: ReportSnippets (shared texts placed in report templates, RPT.07; administrator-only writes, clients read them like published templates); 44: ideas wave Resources (D316): Resources.SharedWithClients (client accounts pull only shared documents), ReferenceUnitModels.Sources (where each spec value came from, RES.05), Resources.ReviewDate and SupersededByID (RES.04), DocumentBookmarks and DocumentCitations (document page references, shared block #23), ResourcePins (pinned and recent documents per account, RES.01), ResourceCollections and ResourceCollectionItems (RES.03), ReferenceSoftwareVersions (RES.13), all staff only, and ResourceShares (documents shared with a client site, RES.14; clients read their sites' rows); 43: TimeEntries (time spent on any record and its parts, shared block 20, TST.03; staff only) and TestSessions.RoomConditions (room temperature, pressure and humidity of a test, TST.06); 42: DoseReportNotifications (who was told about an above-level dose report, DOS.08; staff only), DoseSiteNotificationLevels (a site's own dose notification levels, DOS.11), DoseExamPresets (worksheet exam presets, DOS.07), DoseMonitoringStudies.PatientAgeYears and PatientWeightKg (paediatric size bands, DOS.15; local only: an exact age with the study date gives a birth date); 41: TestInstruments.CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit, ReferenceTemperature, ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin, CalibratedRateMax, CalibratedRateUnit, BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit and ConstancyTolerance; InstrumentCalibrations.CalibrationFactor, Cost and TurnaroundDays; InstrumentLogEntries and SourceLicenceLimits (Test Equipment ideas TEQ.01-13; staff only); 40: ideas wave Boards (D313): CalendarTasks.Checklist, RepeatMonths, BlockedReason, BlockedNote, EstimateHours, ColumnSince and WaitingOnTaskID (hidden from clients), TaskBoards.Labels, TaskBoardColumns.AgeLimitDays, and the shared record blocks RecordTags and RecordComments (tags and comments on any record; staff only), TaskTemplates (task templates) and TaskBoardRules (board rules), both staff only; 39: QcClosedDays and QcHolds (a unit's closed days and QC hold, QC.08 and QC.14; staff write, clients read their sites' rows, D312); 38: Units.WarrantyEndDate and ServiceContractEndDate (warranty and service contract end dates, EQM.13; staff only); 37: RecordAttachments (photos and files on any record, staff only); TestIssues.DueDate, WaitingOn, WaitingNote, RemindDate, ClinicalImpact, ClinicalImpactNote and RootCauseID (follow-up tracking: fix-by day, waiting reason with a reminder, clinical impact, root-cause group; hidden from clients); 36: SiteFloorMaps, UnitMapMarkers and FloorMapNotes (floor maps of a site, their unit markers and room notes; clients read maps and markers only, notes are staff only, D310); 35: Messages (item 30, D309): Conversations, Messages, MessageReads, MessageAttachments, QuickReplies; ClientRequests.AcknowledgedBy, AcknowledgedDate and TestIssueID; the synced setting MessageAnswerDays; 34: TestIssues.QcRecordID (a follow-up logged from an out-of-range QC value, QC-05) and the QC-record path in its site rule; 33: CbtProgress (an account's Done marks in the CBT library, CBT-09; staff only) and SimMedRunReadings (a CBT reading per missed or late expectation of a saved sim run, SMD-09; hidden from clients); 32: CalendarTasks.Kind and CalendarTaskUnits (task kinds and a visit's units, BRD-02; staff only); 31: InstrumentCalibrations (the calibration history of a test instrument, with its certificate file; staff only); 30: DoseReports.FollowUpPlan (local only, DOS-05); 29: VisitTravel (the travel of a site visit: odometer, miles, travel time; staff only); 28: TestReviews (peer review of a test session, D306; ContentHash and RequestID), TestSessions.CreatedByUserID, Users.SupervisorID (a trainee's supervisor) and the synced setting PeerReviewRequired; DoseMonitoringStudies (dose monitoring from RDSR imports); ProtocolReviews (annual protocol reviews of CT and MR units, staff only); 27: Sites.Latitude and Longitude (the Site Map); 26: InstrumentKits and InstrumentKitItems (equipment kits), InstrumentBookings, CheckSourceReadings; client writes (D305): TestIssues.ClientResponse, ClientResponseDate, ClientResponseNote and ClientResponseBy, ClientRequests, Users.CanEnterDailyQc, QcRecords.ReviewState and EnteredByUserID, QcRecordReviews, and client row filters on QcChecks, QcRecords and QcRecordReviews; 25: TestIssues.ServiceCallID, and Units.RetiredDate, RetiredReason and ReplacedByUnitID (Retire Unit) (the service call that fixes a follow-up; hidden from clients); 24: SiteDocuments.ExpiryDate, and StandardFindings (the practice's standard findings and recommendations) and its seed marker StandardFindingsSeedCompleted; 23: client row filters on CalendarTasks (planned visits) and TestIssues (follow-ups the site was told about), client-hidden columns and CalendarTaskAttachments, the client-dashboard decision; 22: CbtNodes.Icon, Color and Format (a CBT section's icon and colour, a text's format, D288); 21: CbtNodes (the CBT library: Medical and Physics sections and content blocks, their files in Cbt/); 20: the built-in component seed marker (ReferenceComponentSeedVersion) syncs, D282; 19: ClinicalProtocols (CT and MR clinical protocols, site libraries and unit copies); 18: Units service status, install and acceptance dates, software version, location, service contact and contract; 17: SimRadScanScores, local only (scanner scan scores, D270); 16: SiteDocuments (documents of a whole site, D245); 15: DoseNotificationLevels (the notification-levels decision); 14: a child row's own Uid travels in its record (series files, series test links), D200; 2: WindowLevelPresets (DICOM Viewer custom window/level presets); 3: TaskBoards, TaskBoardColumns and the board columns of CalendarTasks; 4: phantom simulation (Phantoms, SimulatedUnits, UserSimulationSettings; SimulatedStudies and SimulationReconstructions local only, D90); 5: ImageSeriesFiles.FrameCount (D115); 6: component catalogues (ReferenceComponents, UnitComponents; D117); 7: QcChecks.WorkingDays, D128; 8: TestSessions.FormulaRules, D139; 9: ReleaseItemTemplates (make templates of release items), D141; Users.Password and PasswordResetFlag local only, D137; 10: ShieldingDesigns group A (lock on Approved, Version column), JSON paths of FloorplanData and FloorplanSnapshot, photo rules with the 8-hex suffix, D145; 11: client row filters (ClientRows, Owner), RefuseLockedDelete (signed sessions and verifications, not Approved designs), lock predicates of the draftable group C tables, D147; 12: Sim Med storage (SimMedScenarios, SimMedDrugs, SimMedComorbidities, SimMedRuns, SimMedRunTrainees), D152; 13: the seed markers of AppSettings sync, D166; 63: RequirementDatasetVerified (SUI.04)  72: agreements and money (QoL D3): ServiceAgreements, AgreementPrices, Quotes, Invoices, OutsideWork, VisitExpenses, UnitReplacementPlans (SyncSchema.Money.cs) and the Money settings; 71: clients and vendors (D2): Users.ClientModalities (the area of a client account, Q77), Conversations.Modality (the area a conversation is about, Q77), ClientRequests.Modality, Make, Model, SerialNumber, Room and EventDate (a unit change the site reports, Q29), UnitDownMarks (the site marks a unit down or back, Q76) and VisitRatings (Q48); 70: nested site groups: HealthSystems.ParentID (the group a group is in; the service refuses a loop, a deleted parent and more than five levels) and Kind; 69: QoL sites (D1): Sites and Units MergedIntoID, MergedDate, MergedBy and MergedValues (a duplicate merged into another record, Q72; the links of other records are never rewritten: each installation and the service follow MergedIntoID), Sites.ArchivedDate, ArchivedBy and ArchivedReason (an archived client, Q75), HealthSystems and Sites.HealthSystemID (the parent organisation of sites, Q31; staff only); 68: imported past results (Q37, Q38): PastResultImports (one row per import, staff only) and TestSessions.ImportID, ImportedDate, ImportedByUserID, ImportedBy and OriginalDateText, the marks of a test with Status Imported (never client-visible; written, never changed and deleted as PastResultWriteCheck says); 67: QoL testing (C1; 66 taken by the planning branch): Units.Features (what a unit has or lacks, Q11; staff only), Units.DetectorSerial and TubeSerial (Q13), CalibrationUncertainty and UncertaintyCoverage on TestInstruments and InstrumentCalibrations (Q40; staff only), TestIssues.UnitID and FindingKey (one finding for several units, Q21; staff only), ImageSeries.SoftwareVersion, DetectorSerial, TubeSerial and PartsChecked (Q13; staff only), the administrator key DevicePartTags and OpenTestTimes (when each test was open, Q19; local only); 66: QoL planning (B2): TimeOff and TimeOffNotes (leave, Q14; the note syncs to its owner and administrators only), PublicHolidays (Q14, administrator-only writes), WorkCover (cover for a colleague, Q16), the settings PublicHolidaysEnabled, PublicHolidayRegion and VisitForecastEnabled, and TestSessions.DraftHolders (everyone who held a draft, Q69; never a reviewer, only grows); staff only; 65: QoL notices (B1): PracticeNotices (the practice notice bar, Q83; administrator-only writes, staff read it), ScheduledSends (Send later, Q34), VisitReminders (the visit reminder with a prep list, Q65; staff only), Reminders (Remind me, Q8) and Watches (Watch a unit or site, Q22), each pulled only by the account that owns the row, staff only; 64: trainee CBT rows sync (D338; 62 and 63 taken by other branches): a trainee account pushes, pulls and deletes its own CbtSaved rows and its own RecordComments questions and private notes on CBT items (owner UserID; staff read them, never change them); 61: QcRecords.ImportedDate and ImportedBy (the import marker of a QC record from Import QC history…, QC.10; client-visible like the record, never set by a client write) and ShieldingDesigns pushed only from 60 (FloorplanWall.Assembly inside FloorplanData, SHD.03); 60: QcChecks.Procedure (a check's procedure card, client-visible like the check) and QcChecks.ChecklistVersionID (hidden from clients), QcChecklists and QcChecklistVersions (the practice's QC checklist library with versions; staff only; natural keys (Name, Modality) and (ChecklistID, VersionNumber), so two offline publishes of one version number conflict) and ShieldingVerificationBarriers.ScanLane, a void test's scan lane as JSON (staff only, like every verification row; verifications push from 59) (W6 leftovers 2: QC.06, QC.13, SHD.12); 59: AccountPreferences (SET.17 roaming appearance, SET.09 work defaults; one row per staff account, staff only), TestSuiteVersions.CreatedByUserID, ApprovalRequestedBy, ApprovalRequestedByUserID, ApprovalRequestedDate, ApprovedBy, ApprovedByUserID, ApprovedDate and ApprovedHash and the synced administrator-only setting SuitePublishApproval (SUI.13 second-admin approval), SyncWriteChecks for AccountPreferences (owner only) and the suite approval check on publish (SUI.13); 58: email bridge (MSG.20, D330): Messages.Via (Email on a reply the sync service posted from its mailbox; client-visible like the message) and the Messages kind of SiteContacts.Receives (a contact who gets a site's practice messages by email; the column stays hidden from clients); mail settings, reply codes, held email and the mail log stay on the service, never synced; 57: permissions (ADM.16, D329): Users.PermissionOverrides, an administrator-only column listing a physicist account's permissions changed from its access level; 56: calendar app registration (BRD.19, D328): five administrator-only AppSettings keys CalendarMicrosoftClientId, CalendarMicrosoftTenant, CalendarGoogleClientId, CalendarGoogleClientSecret, CalendarRedirectUri; 55: reviewer rule (D326): Users.SeniorReviewer (an administrator-only column) and the synced administrator-only setting PeerReviewReviewers (Self, Peer or Senior); 54: wave 6 client writes (D325): VisitAnswers (a site's Confirm or Ask to Move on a planned visit, BRD.17; a client inserts its own; VisitDate is the visit's start it answers; the service stamps AnsweredDate) and RequestedDocuments (documents the practice asks a site for in a conversation, MSG.04; staff add them, a client sends each once with a file on its own message); 53: Administration ideas: Users.SuspendedDate (ADM.03) and Users.ActiveUntil (ADM.10), administrator-only columns, and SignInHistory (ADM.09, local only); 52: CBT sync review: RecordComments name their author as owner and a Private row is pulled only by its author (PrivateRows); CbtSaved names its account as owner, links its CBT item first (its delete goes with the item) and has the natural key (UserID, NodeID); CbtRelatedLinks (NodeID, RelatedID) and CbtTestLinks (NodeID, TestKey) have natural keys; a natural key compares a link by its Uid; 51: natural keys on SiteAccess (SiteID) and SiteTestRules (SiteID, Modality); a natural key's link column compares by the Uid it names; 50:ideas wave CBT: CbtNodes.Chapters (a video's chapters, CBT.06), CbtSaved (My Saved, CBT.08), CbtTextVersions (CBT.10), CbtRelatedLinks (CBT.14) and CbtTestLinks (Read first, CBT.12), all staff only; CBT notes, questions and tags use RecordComments and RecordTags under the entity CbtNode; 49: SiteContacts.Receives (who gets which notice, SWS.14; hidden from clients), SiteAccess (a site's access and rules card, SWS.02; staff only) and SiteTestRules (a site's own test intervals and required tests, SWS.07; clients read their sites' rules); 48: TrainingDrillResults and TrainingFlashcards name their account as owner (a trainee pushes and pulls its own rows; D318 write rules in TrainingWrites); 47: Messages ideas (MSG.03, MSG.05, MSG.07): Conversations.TaskID (the Boards task a conversation was turned into; hidden from clients), Messages.Notice (a visit arrival notice, client-visible, practice-written) and TeamChannels (staff-only team channels; their posts are RecordComments); 46: TrainingCases, TrainingDrillResults, TrainingSignOffs and TrainingFlashcards (the Sim Physics training bench: instructor cases, competency drills and sign-offs, flashcard boxes; SPH.10, SPH.11, SPH.15; staff only); 45: ReportSnippets (shared texts placed in report templates, RPT.07; administrator-only writes, clients read them like published templates); 44: ideas wave Resources (D316): Resources.SharedWithClients (client accounts pull only shared documents), ReferenceUnitModels.Sources (where each spec value came from, RES.05), Resources.ReviewDate and SupersededByID (RES.04), DocumentBookmarks and DocumentCitations (document page references, shared block #23), ResourcePins (pinned and recent documents per account, RES.01), ResourceCollections and ResourceCollectionItems (RES.03), ReferenceSoftwareVersions (RES.13), all staff only, and ResourceShares (documents shared with a client site, RES.14; clients read their sites' rows); 43: TimeEntries (time spent on any record and its parts, shared block 20, TST.03; staff only) and TestSessions.RoomConditions (room temperature, pressure and humidity of a test, TST.06); 42: DoseReportNotifications (who was told about an above-level dose report, DOS.08; staff only), DoseSiteNotificationLevels (a site's own dose notification levels, DOS.11), DoseExamPresets (worksheet exam presets, DOS.07), DoseMonitoringStudies.PatientAgeYears and PatientWeightKg (paediatric size bands, DOS.15; local only: an exact age with the study date gives a birth date); 41: TestInstruments.CalibrationLeadDays, LabSentDate, LabReturnDue, PairedInstrumentID, CalibrationCoefficient, CoefficientUnit, ReferenceTemperature, ReferencePressure, QualityFactors, CalibratedKvpMin, CalibratedKvpMax, CalibratedRateMin, CalibratedRateMax, CalibratedRateUnit, BeamQualities, ExemptActivity, ConstancyReference, ConstancyUnit and ConstancyTolerance; InstrumentCalibrations.CalibrationFactor, Cost and TurnaroundDays; InstrumentLogEntries and SourceLicenceLimits (Test Equipment ideas TEQ.01-13; staff only); 40: ideas wave Boards (D313): CalendarTasks.Checklist, RepeatMonths, BlockedReason, BlockedNote, EstimateHours, ColumnSince and WaitingOnTaskID (hidden from clients), TaskBoards.Labels, TaskBoardColumns.AgeLimitDays, and the shared record blocks RecordTags and RecordComments (tags and comments on any record; staff only), TaskTemplates (task templates) and TaskBoardRules (board rules), both staff only; 39: QcClosedDays and QcHolds (a unit's closed days and QC hold, QC.08 and QC.14; staff write, clients read their sites' rows, D312); 38: Units.WarrantyEndDate and ServiceContractEndDate (warranty and service contract end dates, EQM.13; staff only); 37: RecordAttachments (photos and files on any record, staff only); TestIssues.DueDate, WaitingOn, WaitingNote, RemindDate, ClinicalImpact, ClinicalImpactNote and RootCauseID (follow-up tracking: fix-by day, waiting reason with a reminder, clinical impact, root-cause group; hidden from clients); 36: SiteFloorMaps, UnitMapMarkers and FloorMapNotes (floor maps of a site, their unit markers and room notes; clients read maps and markers only, notes are staff only, D310); 35: Messages (item 30, D309): Conversations, Messages, MessageReads, MessageAttachments, QuickReplies; ClientRequests.AcknowledgedBy, AcknowledgedDate and TestIssueID; the synced setting MessageAnswerDays; 34: TestIssues.QcRecordID (a follow-up logged from an out-of-range QC value, QC-05) and the QC-record path in its site rule; 33: CbtProgress (an account's Done marks in the CBT library, CBT-09; staff only) and SimMedRunReadings (a CBT reading per missed or late expectation of a saved sim run, SMD-09; hidden from clients); 32: CalendarTasks.Kind and CalendarTaskUnits (task kinds and a visit's units, BRD-02; staff only); 31: InstrumentCalibrations (the calibration history of a test instrument, with its certificate file; staff only); 30: DoseReports.FollowUpPlan (local only, DOS-05); 29: VisitTravel (the travel of a site visit: odometer, miles, travel time; staff only); 28: TestReviews (peer review of a test session, D306; ContentHash and RequestID), TestSessions.CreatedByUserID, Users.SupervisorID (a trainee's supervisor) and the synced setting PeerReviewRequired; DoseMonitoringStudies (dose monitoring from RDSR imports); ProtocolReviews (annual protocol reviews of CT and MR units, staff only); 27: Sites.Latitude and Longitude (the Site Map); 26: InstrumentKits and InstrumentKitItems (equipment kits), InstrumentBookings, CheckSourceReadings; client writes (D305): TestIssues.ClientResponse, ClientResponseDate, ClientResponseNote and ClientResponseBy, ClientRequests, Users.CanEnterDailyQc, QcRecords.ReviewState and EnteredByUserID, QcRecordReviews, and client row filters on QcChecks, QcRecords and QcRecordReviews; 25: TestIssues.ServiceCallID, and Units.RetiredDate, RetiredReason and ReplacedByUnitID (Retire Unit) (the service call that fixes a follow-up; hidden from clients); 24: SiteDocuments.ExpiryDate, and StandardFindings (the practice's standard findings and recommendations) and its seed marker StandardFindingsSeedCompleted; 23: client row filters on CalendarTasks (planned visits) and TestIssues (follow-ups the site was told about), client-hidden columns and CalendarTaskAttachments, the client-dashboard decision; 22: CbtNodes.Icon, Color and Format (a CBT section's icon and colour, a text's format, D288); 21: CbtNodes (the CBT library: Medical and Physics sections and content blocks, their files in Cbt/); 20: the built-in component seed marker (ReferenceComponentSeedVersion) syncs, D282; 19: ClinicalProtocols (CT and MR clinical protocols, site libraries and unit copies); 18: Units service status, install and acceptance dates, software version, location, service contact and contract; 17: SimRadScanScores, local only (scanner scan scores, D270); 16: SiteDocuments (documents of a whole site, D245); 15: DoseNotificationLevels (the notification-levels decision); 14: a child row's own Uid travels in its record (series files, series test links), D200; 2: WindowLevelPresets (DICOM Viewer custom window/level presets); 3: TaskBoards, TaskBoardColumns and the board columns of CalendarTasks; 4: phantom simulation (Phantoms, SimulatedUnits, UserSimulationSettings; SimulatedStudies and SimulationReconstructions local only, D90); 5: ImageSeriesFiles.FrameCount (D115); 6: component catalogues (ReferenceComponents, UnitComponents; D117); 7: QcChecks.WorkingDays, D128; 8: TestSessions.FormulaRules, D139; 9: ReleaseItemTemplates (make templates of release items), D141; Users.Password and PasswordResetFlag local only, D137; 10: ShieldingDesigns group A (lock on Approved, Version column), JSON paths of FloorplanData and FloorplanSnapshot, photo rules with the 8-hex suffix, D145; 11: client row filters (ClientRows, Owner), RefuseLockedDelete (signed sessions and verifications, not Approved designs), lock predicates of the draftable group C tables, D147; 12: Sim Med storage (SimMedScenarios, SimMedDrugs, SimMedComorbidities, SimMedRuns, SimMedRunTrainees), D152; 13: the seed markers of AppSettings sync, D166; 63: RequirementDatasetVerified (SUI.04)

    /// <summary>Tables whose names start with this are the installation's own sync bookkeeping (§4.3): all local.</summary>
    public const string LocalTablePrefix = "Sync";

    /// <summary>The Uid column name.</summary>
    public const string UidColumn = "Uid";

    /// <summary>
    /// A client-hidden Users link's placeholder: the installation's signed-in account (else its first account). The app's
    /// database enforces its foreign keys, so a hidden assignee cannot be a made-up ID.
    /// </summary>
    public const string SignedInUserPlaceholder = "@signed-in";

    private static readonly TableDef[] All = Build();

    private static readonly FrozenDictionary<string, TableDef> ByName =
        All.ToFrozenDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<TableDef> Tables => All;

    public static TableDef? Find(string table) => ByName.GetValueOrDefault(table);

    /// <summary>True for the installation's own <c>Sync*</c> tables and the audit chain's mark (B5.23), which are not in the catalogue.</summary>
    public static bool IsLocalTable(string table) =>
        (table.StartsWith(LocalTablePrefix, StringComparison.OrdinalIgnoreCase) && Find(table) is null)
        || string.Equals(table, "AuditChainMark", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The lowest catalogue version an installation may push an aggregate with (§6.6): raised when the aggregate's child
    /// columns change, because children are replaced whole and an older installation would erase the new column.
    /// </summary>
    public static int MinimumPushVersion(string table) =>
        Find(table)?.Name switch
        {
            "ImageSeries" => 5,   // ImageSeriesFiles.FrameCount
            "Releases" => 9,      // ReleaseItemTemplates
            "CalendarTasks" => 32, // CalendarTaskUnits (a visit's units)
            "SimMedRuns" => 33,    // SimMedRunReadings (a run's CBT readings)
            "ShieldingVerifications" => 60, // ShieldingVerificationBarriers.ScanLane (SHD.12)
            // FloorplanWall.Assembly (SHD.03) lives inside the FloorplanData JSON: an older app re-writes the whole plan without it, and
            // the service cannot merge inside a JSON column, so a Draft design is pushed only by an app that knows the property.
            "ShieldingDesigns" => 60,
            // SuiteTest.Requirements (SUI.04) lives inside the Definition JSON: an older app re-writes a draft without the mapping.
            "TestSuiteVersions" => 63,
            _ => 1
        };

    /// <summary>The aggregate children of a root, in catalogue order.</summary>
    public static IReadOnlyList<TableDef> ChildrenOf(string table) =>
        All.Where(t => string.Equals(t.Parent, table, StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>
    /// Every required link to <paramref name="table"/> held by a record: a root column, or a column of one of its aggregate
    /// children (<see cref="RequiredLink.ChildTable"/> set), never a child's link to its own root. A delete is refused while a
    /// live record outside the delete group holds one of these (§8.4).
    /// </summary>
    public static IReadOnlyList<RequiredLink> RequiredLinksTo(string table) =>
        RequiredLinksByTarget.TryGetValue(table, out var links) ? links : [];

    private static readonly FrozenDictionary<string, RequiredLink[]> RequiredLinksByTarget = All
        .SelectMany(t => t.Columns
            .Where(c => c is { Kind: ColumnKind.Link, Optional: false, Target: not null }
                        && !(t.IsChild && string.Equals(c.Name, t.ParentColumn, StringComparison.OrdinalIgnoreCase)))
            .Select(c => (Target: c.Target!, Link: t.IsChild ? new RequiredLink(t.Parent!, t.Name, c.Name) : new RequiredLink(t.Name, null, c.Name))))
        .Where(x => ByName.GetValueOrDefault(x.Link.RecordTable) is { IsRecord: true })
        .GroupBy(x => x.Target, StringComparer.OrdinalIgnoreCase)
        .ToFrozenDictionary(g => g.Key, g => g.Select(x => x.Link).ToArray(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The tables that get a <c>Uid</c> column in Stage 1b: the record roots and stand-alone rows that don't have one yet.</summary>
    public static IEnumerable<TableDef> UidTables => All.Where(t => t.IsRecord && !t.UidBeforeSync);

    /// <summary>The table an <c>AuditLog.Entity</c> name points at, or null when the entity has no Uid (§4.3).</summary>
    public static string? AuditEntityTable(string? entity) =>
        entity is not null && AuditEntities.TryGetValue(entity, out var table) ? table : null;

    /// <summary>Every <c>AuditLog.Entity</c> name that points at a record table, with that table.</summary>
    public static FrozenDictionary<string, string> AuditEntities { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Site"] = "Sites", ["Unit"] = "Units", ["User"] = "Users", ["ReferenceModel"] = "ReferenceUnitModels", ["ReferenceComponent"] = "ReferenceComponents", ["UnitComponent"] = "UnitComponents",
        ["Resource"] = "Resources", ["ShieldingDesign"] = "ShieldingDesigns", ["ShieldingVerification"] = "ShieldingVerifications",
        ["TestSession"] = "TestSessions", ["QcCheck"] = "QcChecks", ["QcRecord"] = "QcRecords", ["SiteContact"] = "SiteContacts", ["SiteDocument"] = "SiteDocuments",
        ["DoseReport"] = "DoseReports", ["UnitDisplayFactor"] = "UnitDisplayFactors", ["FetalDoseRequest"] = FetalDoseWrites.Table, ["DoseExplainer"] = DoseExplainerPages.Table, ["TestInstrument"] = "TestInstruments", ["TestIssue"] = "TestIssues",
        ["CalendarTask"] = "CalendarTasks", ["UnitReport"] = "UnitReports", ["TaskBoard"] = "TaskBoards", ["ServiceCall"] = "ServiceCalls", ["ClinicalProtocol"] = "ClinicalProtocols", ["ImageSeries"] = "ImageSeries", ["TestSuite"] = "TestSuites",
        ["TestSuiteVersion"] = "TestSuiteVersions", ["Release"] = "Releases", ["ReportTemplateVersion"] = "ReportTemplateVersions", ["ReportSnippet"] = "ReportSnippets",
        ["Phantom"] = "Phantoms", ["SimulatedUnit"] = "SimulatedUnits", ["SimulatedStudy"] = "SimulatedStudies",
        ["SimMedScenario"] = "SimMedScenarios", ["SimMedDrug"] = "SimMedDrugs", ["SimMedComorbidity"] = "SimMedComorbidities", ["SimMedRun"] = "SimMedRuns", ["CbtNode"] = "CbtNodes",
        ["StandardFinding"] = "StandardFindings", ["ClientRequest"] = "ClientRequests", ["Conversation"] = "Conversations", ["TeamChannel"] = "TeamChannels",
        ["Message"] = "Messages", ["QuickReply"] = "QuickReplies", ["SiteFloorMap"] = "SiteFloorMaps", ["FloorMapNote"] = "FloorMapNotes", ["InstrumentLogEntry"] = "InstrumentLogEntries",
        ["TrainingCase"] = "TrainingCases", ["TrainingSignOff"] = "TrainingSignOffs", ["QcChecklist"] = "QcChecklists", ["QcChecklistVersion"] = "QcChecklistVersions",
        ["TimeOff"] = "TimeOff", ["PublicHoliday"] = "PublicHolidays", ["WorkCover"] = "WorkCover", ["ProblemReport"] = "ProblemReports",
        ["PastResultImport"] = "PastResultImports", ["HealthSystem"] = "HealthSystems", ["UnitDownMark"] = "UnitDownMarks", ["VisitRating"] = "VisitRatings",
        ["ServiceAgreement"] = "ServiceAgreements", ["AgreementPrice"] = "AgreementPrices", ["Quote"] = "Quotes", ["Invoice"] = "Invoices", ["OutsideWork"] = "OutsideWork",
        ["VisitExpense"] = "VisitExpenses",
        ["PhysicistCredential"] = "PhysicistCredentials", ["ContinuingEducation"] = "ContinuingEducation", ["LeadApronItem"] = "LeadApronItems", ["LeadApronCheck"] = "LeadApronChecks",
        ["SafetyNotice"] = "SafetyNotices", ["SafetyNoticeUnit"] = "SafetyNoticeUnits", ["TrainingRecord"] = "TrainingRecords", ["StateFormMap"] = "StateFormMaps",
        ["StandardRevision"] = "StandardRevisions", ["Regulation"] = "Regulations", ["RegulatoryRequirement"] = "RegulatoryRequirements", ["StandardReviewItem"] = "StandardReviewItems", ["RegulatorInspection"] = "RegulatorInspections", ["InspectionCitation"] = "InspectionCitations",
        ["RadiationIncident"] = "RadiationIncidents", ["NmSurvey"] = "NmSurveys", ["DecayStorageItem"] = "DecayStorageItems", ["MrImplantCheck"] = "MrImplantChecks",
        ["TechniqueChart"] = "TechniqueCharts", ["ScatterMap"] = "ScatterMaps",
        ["TeamSkill"] = "TeamSkills", ["LogbookEntry"] = "LogbookEntries",
        ["SiteKey"] = "SiteKeys", ["LoneWorkerCheckIn"] = "LoneWorkerCheckIns", ["OnCallRota"] = "OnCallRota", ["UnitDowntime"] = "UnitDowntime", [EngineerFixes.AuditEntity] = EngineerFixes.Table
    }.ToFrozenDictionary();

    // ------------------------------------------------------------------ the catalogue

    private static TableDef[] Build()
    {
        const SyncGroup A = SyncGroup.LockedRecords, B = SyncGroup.EditableRecords, C = SyncGroup.AppendOnly,
            D = SyncGroup.Accounts, E = SyncGroup.LocalWithSyncedKeys;

        TableDef[] tables =
        [
            // ---- group A
            Root("TestSessions", A,
                "ID# UnitID>Units UnitType ProtocolName ProtocolVersion TestDate TestType Physicist Status OverallResult Notes " +
                "CreatedDate ModifiedDate Version SignedBy SignedCredentials SignedDate RetestOfSessionID>?TestSessions " +
                "SuiteVersionID>?TestSuiteVersions ReleaseID>?Releases OverrideMake OverrideModel AssignmentSource ReportTemplate UnitAttributes TemplateVersionID>?ReportTemplateVersions " +
                "FormulaRules CreatedByUserID>?Users RoomConditions DraftHolders " +
                "ImportID>?PastResultImports ImportedDate ImportedByUserID>?Users ImportedBy OriginalDateText ComparedImports",
                site: "UnitID>Units.SiteID", lockPredicate: "SignedDate IS NOT NULL", version: "Version", refuseLockedDelete: true,
                clientRows: "Status = 'Complete'",
                note: "FormulaRules (D139) is the formula rules the test session was saved with: NULL the original rules, 2 the revised ones. " +
                      "CreatedByUserID is the account that started it (D306): a trainee changes only its own. " +
                      "DraftHolders (Q69) is the Uids of the accounts that held the draft: none of them reviews the test, and the list only grows. " +
                      "ImportID, ImportedDate, ImportedByUserID, ImportedBy and OriginalDateText mark an imported test (Status Imported, Q37): never signed, never changed. " +
                      "ComparedImports is the Uids of the imported tests a signed test was compared with, written with its signature.",
                clientHidden: new() { ["DraftHolders"] = null, ["ComparedImports"] = null }),
            Child("TestResults", "TestSessions", "SessionID",
                "ID# SessionID>TestSessions TestID TestName Section Method ResultValue ResultUnit Decimals Status LimitMin LimitMax " +
                "Notes InputData SortOrder", sortKey: "SortOrder"),
            Child("TestSessionInstruments", "TestSessions", "SessionID",
                "SessionID>TestSessions InstrumentID>?TestInstruments Name MakeModel SerialNumber CalibrationDue", sortKey: "InstrumentID"),

            Root("ShieldingVerifications", A,
                "ID# DesignID>ShieldingDesigns UnitID>Units Date Surveyor Method Status Result ResultReason Notes " +
                "SourceInstrumentID>?TestInstruments SourceName SourceNuclide SourceActivity SourceActivityUnit SourceReferenceDate SourceReferenceTime SurveyTime " +
                "SourceCalibrationDue MeterInstrumentID>?TestInstruments MeterName MeterSerialNumber MeterCalibrationDue MeterMaxReading " +
                "ReadingUnit DetectionMode Background ReferenceTolerancePercent PassFraction XrayKvp XrayMas XrayFiltration Version " +
                "SignedBy SignedCredentials SignedDate CreatedDate ModifiedDate FloorplanSnapshot&Shielding/Verifications/{ID}/floorplan-{n}",
                site: "UnitID>Units.SiteID", lockPredicate: "Status = 'Signed'", version: "Version", refuseLockedDelete: true,
                jsonPaths: new()
                {
                    ["FloorplanSnapshot"] = ["$.FloorplanImagePath", "$.FloorplanData|$.UnderlayPath", "$.FloorplanData|$.Items[*].ImagePath"]
                },
                note: "FloorplanSnapshot (D125) holds the design's FloorplanData and FloorplanImagePath as JSON, file paths inside it as in ShieldingDesigns.FloorplanData."),
            Child("ShieldingVerificationBarriers", "ShieldingVerifications", "VerificationID",
                "ID# VerificationID>ShieldingVerifications BarrierKey BarrierName Material SpecifiedThickness RequiredLeadEquivalent Result " +
                "ResultReason Notes ThicknessResult InspectionStage InspectionHeight InspectionFullHeight InspectionResult VoidTestResult " +
                "VoidTestMethod VoidTestCoverage VoidBaseline VoidThresholdFactor VoidThreshold ScanLane", sortKey: "BarrierKey"),
            Child("ShieldingVerificationPoints", "ShieldingVerifications", "VerificationID",
                "ID# VerificationID>ShieldingVerifications BarrierKey Label X Y SourceDistance DetectorDistance OpenDistance OpenReading " +
                "ShieldedReading PointBackground CountTimeSeconds Notes SortOrder Transmission InferredLeadEquivalent " +
                "SpecifiedLeadEquivalent BelowDetection MeetsRequired Result ResultReason PointKey", sortKey: "SortOrder"),
            Child("ShieldingInspectionItems", "ShieldingVerifications", "VerificationID",
                "ID# VerificationID>ShieldingVerifications BarrierKey ItemCode ItemName Result Notes SortOrder", sortKey: "SortOrder"),
            Child("ShieldingVoids", "ShieldingVerifications", "VerificationID",
                "ID# VerificationID>ShieldingVerifications VoidKey BarrierKey Label X Y HeightAboveFloor Description Reading " +
                "ApproximateSize Notes SortOrder", sortKey: "SortOrder"),
            Child("ShieldingVerificationPhotos", "ShieldingVerifications", "VerificationID",
                "ID# VerificationID>ShieldingVerifications OwnerKind BarrierKey OwnerKey FilePath@Shielding/Verifications/{VerificationID} " +
                "Caption SortOrder AddedDate", sortKey: "SortOrder"),

            Root("ShieldingDesigns", A,
                "ID# UnitID>Units Name Revision DesignType Status Designer WorkloadDistribution PatientsPerWeek WorkloadPerPatient Notes " +
                "CreatedDate ModifiedDate FloorplanImagePath@Shielding/{file} FloorplanData&Shielding/{file} BeamKvp TubeOutput CalculationMethod " +
                "HeadProceduresPerWeek BodyProceduresPerWeek HeadDlp BodyDlp CtKvp CtContrastRepeatPercent NmHourlyCheck OutsideDesigner " +
                "OutsideCompany OutsideReportReference Version", site: "UnitID>Units.SiteID",
                lockPredicate: "Status IN ('Approved', 'Archived')", version: "Version", clientRows: "Status = 'Approved'",
                lifecycle: ["Status", "ModifiedDate"],
                jsonPaths: new() { ["FloorplanData"] = ["$.UnderlayPath", "$.Items[*].ImagePath"] },
                note: "An Approved or Archived design is locked (D127); revising makes a new design, so Version stays 1. Archiving and " +
                      "taking a design back to Draft change only its lifecycle columns (D147). FloorplanData holds file paths inside its JSON (design F12)."),
            Child("ShieldingBarriers", "ShieldingDesigns", "DesignID",
                "ID# DesignID>ShieldingDesigns Name BarrierType AdjacentArea Material Distance OccupancyFactor UseFactor DesignGoal Thickness " +
                "Notes SpecifiedThickness RequiredByDesigner WallId Preshielding PreshieldingCustom SecondaryKerma RequiredThickness " +
                "RequiredLeadEquivalent", sortKey: "ID"),

            // ---- group B
            Root("Sites", B,
                "ID# FacilityName SiteName AddressLine1 AddressLine2 City State ZIP Photopath@Sites/{SiteName}_{State}[_{hex8}] Shortcode " +
                "CurrentTestStatus Owner Latitude Longitude MergedIntoID>?Sites MergedDate MergedBy MergedValues ArchivedDate ArchivedBy ArchivedReason HealthSystemID>?HealthSystems",
                natural: new[] { "SiteName" }, site: "ID", clientRows: "1 = 1",
                clientHidden: new() { ["MergedBy"] = null, ["MergedValues"] = null, ["ArchivedBy"] = null, ["ArchivedReason"] = null, ["HealthSystemID"] = null },
                note: "MergedIntoID: the record this duplicate was merged into (Q72); links to it stay as they are and are read as links to that record. ArchivedDate: the client is archived (Q75)."),
            Root("HealthSystems", B, "ID# Name Notes CreatedBy CreatedDate ParentID>?HealthSystems Kind",
                note: "A site group (Q31): sites and other groups. ParentID: the group it is in. Staff only: a client account sees its own sites, never a group or its name."),
            Root("SiteContacts", B, "ID# SiteID>Sites Name Role Phone Email Notes IsPrimary Receives", site: "SiteID", clientRows: "1 = 1",
                clientHidden: new() { ["Receives"] = null },
                note: "Receives: the notices a contact gets (Reports, Follow-ups, Billing; SWS.14), the practice's routing, hidden from clients."),
            Root("SiteAccess", B, "ID# SiteID>Sites Parking Entry Ppe MriRules ContactHours DoorCodes RoomHours ModifiedDate",
                natural: new[] { "SiteID" }, site: "SiteID",
                note: "A site's access and rules card (SWS.02): parking, badge or escort, PPE, MRI zone rules, contact hours, door codes and room "+
                      "availability. One row per site (natural key SiteID; a save updates it in place). Staff only: door codes never go to a client account."),
            Root("SiteKeys", B, "ID# SiteID>Sites Kind Label Identifier HolderUserID>?Users HolderName OutDate DueBackDate ReturnedDate LostDate Notes", site: "SiteID",
                note: "B3.01: a key, badge, fob or code the practice holds for a site: who has it (HolderName, and the account when it is a staff member), the day it was signed out, " +
                      "the day it is due back, the day it came back and the day it was reported lost. Never holds a code's digits. Staff only."),
            Root("LoneWorkerCheckIns", B, "ID# UserID>Users BuddyUserID>?Users SiteID>?Sites Place StartedAt ExpectedEnd State EndedAt SendToken", owner: "UserID",
                note: "B3.02: a staff member's lone-worker check-in: where, when they expect to be out (UTC), the buddy who is told when it runs out, and State (Active, Out). " +
                      "SendToken names the queued email of Send later that tells the buddy; it is cancelled with the check-in. Staff only; off until the person turns the feature on. Only the owning account writes a row (OwnRowsWriteCheck); the buddy pulls it (BuddyUserID is emptied when the buddy's account is deleted)."),
            Root("OnCallRota", B, "ID# WeekStart UserID>?Users PersonName Phone Hours Notes", clientRows: "1 = 1", clientHidden: new() { ["UserID"] = null, ["Notes"] = null },
                note: "B3.03: the on-call physicist of one week (WeekStart, a Monday, yyyy-MM-dd): the name and phone the practice publishes and the hours they answer. Written by " +
                      "administrators (AdministratorTables); staff and client accounts read it (a client account sees the week's name, phone and hours, never the account or the notes)."),
            Root("UnitDowntime", B, "ID# UnitID>Units Kind ServiceCallID>?ServiceCalls IssueID>?TestIssues FromDate ToDate Reason", site: "UnitID>Units.SiteID",
                note: "B3.06: time a unit was out of service that its down marks do not show. Kind ServiceCall or FollowUp names the record that took the unit down (its own opened and closed days " +
                      "are the period); Kind Manual has FromDate and ToDate typed by hand. Staff only."),
            Root("SiteTestRules", B, "ID# SiteID>Sites Modality IntervalMonths RequiredTests Reason ModifiedDate",
                natural: new[] { "SiteID", "Modality" }, site: "SiteID", clientRows: "1 = 1",
                note: "A site's own test interval and required tests per modality (NULL Modality: every modality; SWS.07). One row per site and "+
                      "modality (natural key); a save updates rows in place, adds new ones and deletes removed ones. Client accounts read their "+
                      "sites' rules so their due dates match the practice's."),
            Root("SiteDocuments", B,
                "ID# SiteID>Sites Title DocumentType DocumentDate FilePath@SiteDocuments/{SiteID} Notes AddedBy AddedDate ExpiryDate", site: "SiteID",
                note: "Documents of a whole site (certificates, summaries, letters); a unit's own reports are UnitReports. Not for client accounts in version 1 (the Client Report Viewer does not show them)."),
            Root("SiteFloorMaps", B,
                "ID# SiteID>Sites Building Floor SortOrder FilePath@SiteFloorMaps/{SiteID} PixelWidth PixelHeight Adjustments MetresPerPixel " +
                "Paths DrawingData AddedBy AddedDate ModifiedDate", site: "SiteID", clientRows: "1 = 1",
                note: "Floor maps (D310): a drawing of one floor of a site (an imported picture or PDF page), with its Simplify settings " +
                      "(Adjustments), scale, walking-route points (Paths) and traced walls (DrawingData) as JSON in fractions of the drawing. " +
                      "Client accounts read their sites' floor maps; only staff change them."),
            Root("UnitMapMarkers", B, "ID# UnitID>Units FloorMapID>SiteFloorMaps X Y Outline ModifiedDate BoreAngle", site: "UnitID>Units.SiteID",
                clientRows: "1 = 1",
                note: "A unit's place on a floor map (one per unit; if two installations both place a unit before syncing, the one moved last " +
                      "counts): X and Y as fractions of the drawing, Outline the room's corners as JSON. Client accounts read them."),
            Root("FloorMapNotes", B,
                "ID# FloorMapID>SiteFloorMaps UnitID>?Units X Y Text PhotoPath@SiteFloorMaps/Notes/{FloorMapID} AddedBy AddedDate",
                site: "FloorMapID>SiteFloorMaps.SiteID",
                note: "Room notes on a floor map (visit mode): a note at a spot or about a unit's room, with an optional photo; physicists' working notes, so staff only (client accounts never pull them)."),
            Root("Units", B,
                "ID# SiteID>Sites Modality Make Model SerialNumber ModelNumber LocalID Department Photopath@Units/{SiteID}_{SerialNumber}[_{hex8}] " +
                "Room LastTested~ CurrentStatus~ Notes Owner ReferenceModelID>?ReferenceUnitModels TestIntervalMonths ManufactureDate " +
                "ServiceStatus InstallDate AcceptanceTestDate SoftwareVersion Location ServiceContact ServiceContract RetiredDate RetiredReason ReplacedByUnitID>?Units WarrantyEndDate ServiceContractEndDate Features DetectorSerial TubeSerial " +
                "MergedIntoID>?Units MergedDate MergedBy MergedValues",
                natural: new[] { "SerialNumber" }, site: "SiteID", clientRows: "1 = 1",
                clientHidden: new() { ["WarrantyEndDate"] = null, ["ServiceContractEndDate"] = null, ["Features"] = null, ["MergedBy"] = null, ["MergedValues"] = null },
                note: "LocalID is the unit's own label text and TestIssues.TestID is a protocol test code: neither is a link."),
            Root("UnitReports", B,
                "ID# UnitID>Units Title ReportType ReportDate FilePath@Reports/{UnitID} Notes AddedBy AddedDate", site: "UnitID>Units.SiteID",
                clientRows: "1 = 1"),
            Root("QcChecks", B, "ID# UnitID>Units Frequency Name LowLimit HighLimit Units CreatedDate Active WorkingDays Procedure ChecklistVersionID>?QcChecklistVersions",
                site: "UnitID>Units.SiteID", clientHidden: new() { ["ChecklistVersionID"] = null },
                clientRows: "1 = 1",
                note: "Client accounts pull their sites' checks, for site technologists' Daily QC (D305). WorkingDays (D128) is a daily check's seven-day mask, Monday 1 to Sunday 64; weekly checks store 127."),
            Root("QcClosedDays", B, "ID# UnitID>Units FromDate ToDate Kind Note CreatedBy CreatedDate", site: "UnitID>Units.SiteID", clientRows: "1 = 1",
                note: "Days a unit is down, on a service call or on holiday (QC.08): its daily checks are not missed then. Clients read their sites' rows for Daily QC."),
            Root("QcHolds", B, "ID# UnitID>Units SetDate SetBy Note ClearedDate ClearedBy ClearNote", site: "UnitID>Units.SiteID", clientRows: "1 = 1",
                note: "A QC hold on a unit after a serious fail (QC.14), set and cleared by staff with a note; clients see it read-only on Daily QC and the Client Dashboard."),
            Root("QcChecklists", B, "ID# Name Modality CreatedDate CreatedBy Active", natural: new[] { "Name", "Modality" },
                note: "The practice's QC checklist library (QC.06): a named checklist per modality; its checks are in QcChecklistVersions. Staff only."),
            Root("QcChecklistVersions", C,
                "ID# ChecklistID>QcChecklists VersionNumber State Items ContentHash ChangeNote PublishedDate PublishedBy ModifiedDate RetiredDate RetiredBy",
                lockPredicate: "State <> 'Draft'", lifecycle: ["State", "RetiredDate", "RetiredBy", "ModifiedDate"],
                natural: new[] { "ChecklistID", "VersionNumber" },
                note: "QC.06: the numbered versions of a library checklist (Items is the checks as JSON). A new version is published and the one before it " +
                      "retired (VersionedStore). A unit's QcChecks.ChecklistVersionID names the version its check came from. Staff only."),
            Root("ServiceCalls", B, "ID# UnitID>Units OpenedDate ClosedDate Vendor Description CreatedDate", site: "UnitID>Units.SiteID"),
            Root("VisitTravel", B,
                "ID# SiteID>Sites VisitDate StartOdometer EndOdometer Miles TravelMinutes Notes RecordedBy CreatedDate ModifiedDate", site: "SiteID",
                note: "The travel of a site visit (a site and a day; VisitDate is yyyy-MM-dd): odometer readings, miles driven, travel time in minutes " +
                      "and a note. One row per site and day; if two installations both add one before syncing, the one changed last counts and the " +
                      "next save removes the other. Goes with its site. Staff only: client accounts don't pull it."),
            Root("ClinicalProtocols", B,
                "ID# SiteID>Sites UnitID>?Units LibraryProtocolID>?ClinicalProtocols Kind Name BodyRegion PatientGroup Status AcrProtocol " +
                "ValuesJson SeriesJson Notes ReviewedDate ReviewedBy CreatedDate ModifiedDate", site: "SiteID",
                clientRows: "1 = 1",
                note: "CT and MR clinical protocols (the clinical-protocols decision): a site's library (UnitID null) and each unit's own protocols and copies " +
                      "of library protocols (LibraryProtocolID set; ValuesJson then holds only the unit's own values). Client accounts read their sites' rows."),
            Root("ReportDeliveries", B, "ID# SessionID>TestSessions SentDate AcknowledgedDate", site: "SessionID>TestSessions.UnitID>Units.SiteID",
                clientRows: "SessionID>TestSessions",
                note: "Kept apart from TestSessions: a signed session is locked, and sending its report is not an amendment."),
            Root("TestIssues", B,
                "ID# SessionID>?TestSessions TestID*verification:{ShieldingVerifications}:… TestName Severity NotifiedDate Responsible " +
                "OpenedDate ResolvedDate Resolution RetestSessionID>?TestSessions VerificationID>?ShieldingVerifications ServiceCallID>?ServiceCalls " +
                "ClientResponse ClientResponseDate ClientResponseNote ClientResponseBy>?Users QcRecordID>?QcRecords " +
                "DueDate WaitingOn WaitingNote RemindDate ClinicalImpact ClinicalImpactNote RootCauseID>?TestIssues UnitID>?Units FindingKey",
                site: "SessionID>TestSessions.UnitID>Units.SiteID | VerificationID>ShieldingVerifications.UnitID>Units.SiteID | QcRecordID>QcRecords.UnitID>Units.SiteID | UnitID>Units.SiteID",
                clientRows: "NotifiedDate IS NOT NULL AND SessionID>TestSessions",
                clientHidden: new()
                {
                    ["Responsible"] = null, ["Resolution"] = null, ["ServiceCallID"] = null, ["DueDate"] = null, ["WaitingOn"] = null, ["WaitingNote"] = null, ["RemindDate"] = null,
                    ["ClinicalImpact"] = null, ["ClinicalImpactNote"] = null, ["RootCauseID"] = null, ["UnitID"] = null, ["FindingKey"] = null
                },
                note: "SessionID is 0 for a verification follow-up and for a QC follow-up (QcRecordID, TestID qc:{QC record Uid}, QC-05), and for one raised on the unit itself (UnitID, TestID unit:{Uid}, Q21; never a client's row). ServiceCallID is the service call that fixes it (the corrective action loop); " +
                      "client accounts do not get the service log, so it is hidden from them. ClientResponse (Service booked or Fixed), its date, note and " +
                      "account are the site's answer (D305): the one thing a client account writes on a follow-up."),
            Root("ClientRequests", B,
                "ID# SiteID>Sites UnitID>?Units Kind PreferredFrom PreferredTo Note Status CreatedByUserID>?Users CreatedByName CreatedDate " +
                "DecisionNote DecidedBy DecidedDate TaskID>?CalendarTasks AcknowledgedBy AcknowledgedDate TestIssueID>?TestIssues " +
                "Modality Make Model SerialNumber Room EventDate",
                site: "SiteID", clientRows: "1 = 1", clientHidden: new() { ["TaskID"] = null },
                note: "Visit and retest requests from client accounts (D305), and the unit changes a site reports (Q29): Kind Unit added, Unit removed or " +
                      "Unit replaced, with the new unit's Modality, Make, Model, SerialNumber and Room and the day of the change (EventDate). A report changes no unit: staff " +
                      "add, retire or replace it and the status becomes Accepted. Apps before version 71 do not get these rows (UnitChangeReadCheck). " +
                      "Kind Visit or Retest (a retest names its unit, and may name the told " +
                      "follow-up it is for, D309), Status Open, Acknowledged (staff saw it: AcknowledgedBy, AcknowledgedDate, D309), Scheduled, " +
                      "Declined or Withdrawn. A client inserts its own and may only withdraw its own open or acknowledged request; staff acknowledge, " +
                      "schedule (TaskID, the calendar task made) or decline (DecisionNote). Client accounts pull their sites' requests; the task link is hidden from them. " +
                      "B3.08: Kind Fetal dose asks for a fetal dose estimate; it names no patient (Note, EventDate and the unit columns stay empty, PreferredTo is the answer-by day) " +
                      "and becomes Answered when staff put the letter in its FetalDoseRequests row. Apps before version 81 do not get these rows (UnitChangeReadCheck)."),
            Root(FetalDoseWrites.Table, B,
                "ID# RequestID>ClientRequests PatientMrn PatientName PatientBirthDate Reference ExamDate Exams GestationalWeeks Urgency Note CreatedByUserID>?Users CreatedByName " +
                "CreatedDate DoseReportID>?DoseReports LetterFileName Letter AnsweredBy AnsweredDate",
                natural: new[] { "RequestID" }, site: "RequestID>ClientRequests.SiteID", owner: "CreatedByUserID", clientHidden: new() { ["DoseReportID"] = null },
                note: "B3.08: the patient and exams of a fetal dose request (Kind Fetal dose), one per request. The client account that asked inserts it with its request " +
                      "(FetalDoseWrites; its own request only) and is the only client account that pulls it (owner, no client rows); staff read it, link the dose report " +
                      "they open from it (DoseReportID, hidden from the client) and put the letter in it (Letter, a PDF inside the row; AnsweredBy, AnsweredDate). " +
                      "PatientMrn, PatientName and PatientBirthDate arrive only while the practice setting FetalDosePatientDetails is on (D385; on by default, off only as 0); off, the service refuses them " +
                      "from every account and the site sends its own Reference instead. The service can't read the Letter PDF: the app sends a letter that names only the Reference while the setting is off (FetalDoseLetters.ForReference)."),
            Root("VisitRatings", B, "ID# SiteID>Sites SessionID>?TestSessions VisitDate Stars Comment RatedByUserID>?Users RatedByName RatedDate ModifiedDate",
                natural: new[] { "SiteID", "VisitDate", "RatedByUserID" }, site: "SiteID", owner: "RatedByUserID",
                note: "Q48: a contact's rating of a site visit (a site and a day), 1 to 5 with a line of text, after it acknowledged a report of that day (SessionID). One per visit and " +
                      "contact, changed by that contact for 7 days (RatedDate is the service's time). A client account pulls only its own; staff read them all and write none."),
            // ---- Messages (item 30, D309)
            Root("Conversations", B,
                "ID# SiteID>Sites Subject Kind RequestID>?ClientRequests TestIssueID>?TestIssues StartedByUserID>?Users StartedByName StartedDate " +
                "AssignedUserID>?Users TaskID>?CalendarTasks Modality",
                site: "SiteID", clientRows: "1 = 1", clientHidden: new() { ["AssignedUserID"] = null, ["TaskID"] = null },
                note: "A conversation between a site and the practice (D309): Kind Message (a subject), Request (about a client request) or FollowUp " +
                      "(about a follow-up the site was told about). A client inserts its own on its sites (ClientWrites); staff set AssignedUserID " +
                      "(the staff member who answers) and TaskID (the Boards task or visit it was turned into, MSG.03/MSG.05), both hidden from clients. " +
                      "Modality (Q77, staff set it) is the area a free conversation is about: a client account limited to some modalities sees a free conversation only " +
                      "when it started it or its modality is in its area."),
            Root("Messages", C,
                "ID# ConversationID>Conversations Side Body SentByUserID>?Users SentByName SentDate UnitID>?Units TestSessionID>?TestSessions " +
                "ReportDeliveryID>?ReportDeliveries TestIssueID>?TestIssues Notice Via",
                site: "ConversationID>Conversations.SiteID", clientRows: "1 = 1",
                note: "One message of a conversation (D309): Side Practice or Site, the text, who sent it and when; append-only (nobody edits or " +
                      "deletes a sent message). UnitID, TestSessionID, ReportDeliveryID and TestIssueID are a record card: a link to a record of the " +
                      "same site the client may see. A client inserts only Site messages in its own name, with a unit or report card at most. " +
                      "Notice (practice messages only, MSG.05) marks a visit's arrival notice (Arrival), which the client sees and answers with an ordinary message. " +
                      "Via (MSG.20) is Email on a Site message the sync service posted from an emailed reply of a site contact (no SentByUserID; SentByName is the contact)."),
            Root("TeamChannels", B, "ID# Name SiteID>?Sites Purpose CreatedByUserID>?Users CreatedByName CreatedDate IsClosed",
                note: "Staff-only team channels on the Messages page (MSG.07): physicist-to-physicist talk about a site (SiteID, cleared when the " +
                      "site is deleted) or a topic. Their posts are RecordComments on entity TeamChannel. Never sent to client accounts."),
            Root("MessageReads", C, "ID# MessageID>Messages UserID>?Users ReaderName ReadDate",
                site: "MessageID>Messages.ConversationID>Conversations.SiteID", clientRows: "1 = 1",
                note: "A read receipt (D309): the account that read a message and when. Each account inserts only its own."),
            Root("MessageAttachments", C, "ID# MessageID>Messages FileName Data AddedDate",
                site: "MessageID>Messages.ConversationID>Conversations.SiteID", clientRows: "1 = 1",
                note: "A file on a message (D309), inside the row (BLOB, at most 10 MB, D203) so a client never uploads a file by hash; " +
                      "FileName is a plain file name of any type. A client attaches files only to its own messages."),
            Root("RequestedDocuments", B,
                "ID# ConversationID>Conversations Label DueDate RequestedByName RequestedDate AttachmentID>?MessageAttachments " +
                "ProvidedByUserID>?Users ProvidedByName ProvidedDate",
                site: "ConversationID>Conversations.SiteID", clientRows: "1 = 1",
                note: "MSG.04: a document the practice asks a site for in a conversation (Label, optional DueDate). Staff add, ask again " +
                      "(clear the provided columns) or remove one; a client account sends each once (ClientWrites): AttachmentID names the " +
                      "file on its own message in the same conversation, and the service sets ProvidedByName."),
            Root("RecordAttachments", B, "ID# EntityTable EntityUid FileName Data AddedDate AddedBy",
                note: "Photos and files on any record (shared block 1; FUP.12 first): the record is its table and its own Uid (the same on every " +
                      "installation, so no link to translate); the file inside the row (BLOB, at most 10 MB) like message files. Staff only."),
            Root("PastResultImports", B, "ID# Kind FileName FileHash Company ImportedDate ImportedByUserID>?Users ImportedBy LastTestedBefore",
                note: "Q37, Q38: one import of past results (a spreadsheet, or the report of the company that tested the units before). Its tests are the TestSessions rows that name it; the source " +
                      "file is a RecordAttachments row on it, checked against FileHash when it is opened. LastTestedBefore keeps the typed last-tested date of units without a test, for Undo. Staff only; " +
                      "added in the account's own name, never changed, deleted by that account or an administrator (PastResultWriteCheck)."),
            Root("PhysicistCredentials", B, "ID# UserID>?Users Kind Title Issuer State Number IssuedDate ExpiryDate Notes", owner: "UserID", privateRows: "1 = 1", administratorsReadPrivate: true,
                note: "Q41: a physicist's board certification, state registration or licence with its expiry. Private rows: only the account it belongs to and administrators pull or write them " +
                      "(ComplianceWriteCheck); staff only, never a trainee or client account."),
            Root("ContinuingEducation", B, "ID# UserID>?Users CompletedDate Title Credits Category Provider Notes", owner: "UserID", privateRows: "1 = 1", administratorsReadPrivate: true,
                note: "Q41: a continuing education entry typed by the account (CBT completions are counted from CbtProgress, not stored here). Same private rows as PhysicistCredentials."),
            Root("LeadApronItems", B, "ID# SiteID>Sites Kind ItemCode Description Location InServiceDate RetiredDate RetiredReason Notes", site: "SiteID",
                note: "Q42: a lead apron, thyroid shield or pair of gloves of a site, with its own code. Staff only."),
            Root("LeadApronChecks", B, "ID# ItemID>LeadApronItems CheckDate Kind Result Findings CheckedBy", site: "ItemID>LeadApronItems.SiteID",
                note: "Q42: a yearly visual or fluoroscopic check of one item: Result Pass or Reject. Photos are RecordAttachments rows on the check. Staff only; the site's reject list leaves as a PDF."),
            Root("SafetyNotices", B, "ID# Reference Title Issuer NoticeDate Severity Make Model SoftwareText ActionRequired Details CreatedDate CreatedBy ClosedDate",
                note: "Q43: a manufacturer's recall or safety notice, entered by hand: the make, model and software text it names. Staff only."),
            Root("SafetyNoticeUnits", B, "ID# NoticeID>SafetyNotices UnitID>Units MatchState ActionState ActionDate ActionBy ActionNote", site: "UnitID>Units.SiteID",
                natural: new[] { "NoticeID", "UnitID" },
                note: "Q43: one unit that a notice may concern. MatchState (Matched, Confirmed, Excluded) and ActionState (Open, InProgress, Done, NotNeeded) with ActionDate and ActionBy are kept by the service " +
                      "when an edit is sent on an old version (StateKeptColumns). Staff only."),
            Root("BadgeReaders", B, "ID# SiteID>Sites UserID>Users GrantedDate GrantedBy", site: "SiteID", natural: new[] { "SiteID", "UserID" },
                note: "Q45: the physicists an administrator gave the right to read the badge doses of one site, by account Uid. Written by administrators only; a name or Sites.Owner gives no right, and a merge of sites gives nobody a new right (ComplianceReadCheck)."),
            Root("BadgeResults", B, "ID# SiteID>Sites PeriodStart PeriodEnd WearerName BadgeNumber WearerGroup DeepMsv ShallowMsv LensMsv ImportedDate ImportedBy SourceFile ReviewState ReviewedBy ReviewedDate ReviewNote",
                site: "SiteID",
                note: "Q45: a client's worker's badge dose for one period. Confidential personal data: pulled and written by administrators and the site's primary physicist only (ComplianceReadCheck, " +
                      "ComplianceWriteCheck); never a trainee or client account. ReviewState, ReviewedBy and ReviewedDate are kept by the service on an old version."),
            Root("TrainingRecords", B, "ID# SiteID>Sites PersonName UserID>?Users Checklist TrainedDate TrainerName ExpiresDate Notes", site: "SiteID",
                note: "Q46: a person at a site trained for a QC checklist. Staff only; UserID links the site technologist account when the person has one."),
            Root("StateFormMaps", B, "ID# Name State FormFile@StateForms/{file} FormHash FieldMap Notes CreatedDate ModifiedDate",
                note: "Q50: a state's AcroForm PDF with the map from its fields to Olympus values (FieldMap JSON: field name to value key). Administrator-only writes; staff read."),
            Root("StandardRevisions", B, "ID# ResourceID>Resources Revision Note MarkedDate MarkedBy",
                note: "Q95: a cited standard marked as revised. Marking changes no limit and no signed record; it adds review items. Staff only."),
            Root("StandardReviewItems", B, "ID# RevisionID>StandardRevisions OwnerKind OwnerKey OwnerLabel Page State ReviewedBy ReviewedDate ReviewNote",
                note: "Q95: one suite test, limit or other record that cites a revised standard, with its review state (Open, Reviewed, NoChange). State, ReviewedBy and ReviewedDate are kept by the service on an old version. Staff only."),
            Root("RegulatorInspections", B, "ID# SiteID>Sites InspectionDate Agency Inspector Scope Outcome Notes", site: "SiteID",
                note: "Q96: a regulator's inspection of a site. Staff only."),
            Root("InspectionCitations", B, "ID# InspectionID>RegulatorInspections Reference Description ResponseDue ResponseSentDate ProofNote Status ClosedDate", site: "InspectionID>RegulatorInspections.SiteID",
                note: "Q96: a citation of an inspection with the day the response is due and the proof sent (Status Open, Responded, Closed). Status, ResponseSentDate and ClosedDate are kept by the service on an old version. Staff only."),
            Root("RadiationIncidents", C, "ID# SiteID>Sites UnitID>?Units Reference Kind EventDate DiscoveredAt Summary Facts PeopleTold DoseEstimate DoseReportID>?DoseReports RuleKey CustomCitation " +
                "CustomNoticeHours CustomReportDays NotifiedDate ReportSentDate StepsDone RootCause Actions ClosedDate ClosedBy CreatedBy CreatedDate", site: "SiteID",
                lockPredicate: "ClosedDate IS NOT NULL", lifecycle: ["ClosedDate", "ClosedBy"], refuseLockedDelete: true,
                note: "B3.18: a radiation incident or medical event of a site with the reporting rule that sets its deadlines and the steps done. No patient details. Closed incidents are locked: only a reopen (administrator, ClosedDate and ClosedBy cleared) passes, and no delete. Staff only."),
            Root("NmSurveys", B, "ID# SiteID>Sites Kind SurveyDate Area Nuclide Instrument Background Efficiency ReadingUnit ActionLevel Points SurveyedBy Notes", site: "SiteID",
                note: "B3.16: a nuclear medicine wipe test or area survey (Kind Wipe or Area) with its points as JSON. Staff only."),
            Root("DecayStorageItems", C, "ID# SiteID>Sites Label Nuclide SealedDate HoldHalfLives SurveyDate Instrument Background SurfaceReading ReadingUnit SurveyedBy DisposedDate LabelsRemoved Notes", site: "SiteID",
                lockPredicate: "DisposedDate IS NOT NULL", refuseLockedDelete: true,
                note: "B3.16: a sealed container of radioactive waste held for decay-in-storage (10 CFR 35.92) with its release survey and disposal. A disposed container is the 35.2092 disposal record: locked, never deleted. Staff only."),
            Root("MrImplantChecks", B, "ID# SiteID>Sites Implant Manufacturer ModelNumber FieldStrengths MaxSfg WholeBodySar HeadSar B1Rms OperatingMode BoreType OtherConditions LabelSource CheckedDate CheckedBy Notes", site: "SiteID",
                note: "B3.17: an implant's MR Conditional label conditions as typed from its labeling, compared with the site's magnets. No patient details. Staff only."),
            Root("TechniqueCharts", B, "ID# UnitID>Units Title Receptor Outputs OutputDistanceCm BackscatterFactor Rows Notes ModifiedDate", site: "UnitID>Units.SiteID",
                note: "B3.19: a radiographic technique chart of a unit with the tube outputs (JSON) it estimates entrance air kerma from and its rows (JSON). Staff only."),
            Root("ScatterMaps", B, "ID# UnitID>Units Title Source RoomWidth RoomLength CentreX CentreY Distribution PatientsPerWeek ReadingUnit Points Staff Notes ModifiedDate", site: "UnitID>Units.SiteID",
                note: "B3.20: an in-room scatter map of a unit, measured points or the NCRP 147 model, with staff positions (JSON). Staff only."),
            Root("TeamSkills", B, "ID# UserID>Users Modality TestKey QualifiedDate SignedOffBy ReviewDate Notes", natural: new[] { "UserID", "Modality", "TestKey" },
                note: "Q97: an account qualified for a modality (TestKey empty) or for one test of it. Administrator-only writes; staff read."),
            Root("TimeEntries", B, "ID# EntityTable EntityUid Part StartedDate Seconds AddedBy",
                note: "Time spent on any record and its parts (shared block 20; TST.03 first, the test timer of a test session and its sections): " +
                      "the record is its table and its own Uid, as RecordAttachments; Part names the section or stage (NULL the whole record). Staff only."),
            Root("LogbookEntries", B, "ID# UserID>Users SessionUid UnitLabel SiteName Modality TestType TestDate DraftedDate SignedDate SignedBy Hours HoursSource", owner: "UserID", natural: new[] { "UserID", "SessionUid" },
                note: "Q98: one test of a trainee's residency logbook, written by staff from the trainee's own test session (ComplianceWriteCheck checks the test, its creator and its signature). The trainee account pulls its " +
                      "own rows and nothing else; Hours come only from recorded time (TimeEntries), never from a guess."),
            Root("QuickReplies", B, "ID# Name Body SortOrder CreatedDate",
                note: "The practice's quick replies for messages (D309): a name and a text with {site}, {unit} and {date} placeholders. Staff only."),
            Root("TestInstruments", B,
                "ID# Name Category Make Model SerialNumber CalibrationDate CalibrationDue CalibratedBy CertificateNumber Notes Retired " +
                "CreatedDate ModifiedDate Nuclide Activity ActivityUnit ActivityReferenceDate MaxReading ReadingUnit ActivityReferenceTime " +
                "CalibrationLeadDays LabSentDate LabReturnDue PairedInstrumentID>?TestInstruments CalibrationCoefficient CoefficientUnit ReferenceTemperature " +
                "ReferencePressure QualityFactors CalibratedKvpMin CalibratedKvpMax CalibratedRateMin CalibratedRateMax CalibratedRateUnit BeamQualities " +
                "ExemptActivity ConstancyReference ConstancyUnit ConstancyTolerance CalibrationUncertainty UncertaintyCoverage"),
            Root("InstrumentKits", B, "ID# Name Modality Notes CreatedDate ModifiedDate",
                note: "Equipment kits: a named list of instruments for a modality (Null = any). Staff only, like TestInstruments."),
            Child("InstrumentKitItems", "InstrumentKits", "KitID", "KitID>InstrumentKits InstrumentID>?TestInstruments", sortKey: "InstrumentID"),
            Root("InstrumentBookings", B, "ID# InstrumentID>?TestInstruments Kind StartDate EndDate UserID>?Users HolderName Note CreatedDate",
                note: "Instrument checkouts (Kind 'Checkout', EndDate null while out) and bookings (Kind 'Booking', a date range). Staff only."),
            Root("CheckSourceReadings", B,
                "ID# InstrumentID>?TestInstruments ReadingDate MeasuredActivity ActivityUnit MeterInstrumentID>?TestInstruments MeterName Notes RecordedBy CreatedDate",
                note: "Check-source constancy readings (measured activity on a day, compared with the decay-corrected certificate activity). Staff only."),
            Root("InstrumentCalibrations", B,
                "ID# InstrumentID>?TestInstruments CalibrationDate CalibrationDue CalibratedBy CertificateNumber FilePath@Instruments/Certificates/{InstrumentID} " +
                "Notes RecordedBy CreatedDate CalibrationFactor Cost TurnaroundDays CalibrationUncertainty UncertaintyCoverage",
                note: "The calibration history of a test instrument (Record Calibration): dates, laboratory, certificate number and file. The instrument keeps its latest calibration. Staff only."),
            Root("InstrumentLogEntries", B,
                "ID# InstrumentID>?TestInstruments Kind EntryDate Reading ReferenceReading Unit OtherInstrumentID>?TestInstruments OtherInstrumentName " +
                "TolerancePercent Passed NextDue Notes RecordedBy CreatedDate",
                note: "An instrument's log apart from calibration: maintenance (battery change, zero check, leak test, service) with a next-due date, " +
                      "cross-checks against a second instrument and constancy readings against its reference (TEQ.05, TEQ.06, TEQ.10). Staff only."),
            Root("SourceLicenceLimits", B, "ID# Nuclide MaxActivity ActivityUnit CreatedDate", natural: new[] { "Nuclide" },
                note: "The practice's licence limit per nuclide, compared with the decay-corrected total of its check sources (TEQ.13). Staff only."),
            Root("ReferenceUnitModels", B, "ID# Modality Make Model UnitType Data Notes CreatedDate ModifiedDate Sources",
                natural: new[] { "Make", "Model", "Modality" }, clientRows: "1 = 1", clientHidden: new() { ["Sources"] = null }),
            Root("ReferenceComponents", B, "ID# Kind Make Model Data Notes CreatedDate ModifiedDate",
                natural: new[] { "Kind", "Make", "Model" }, clientRows: "1 = 1",
                note: "Component catalogues (D117). Link fields in ReferenceUnitModels.Data name entries by Uid, never by ID."),
            Root("UnitComponents", B, "ID# UnitID>Units ComponentID>ReferenceComponents SerialNumber Label Notes SortOrder AddedDate",
                site: "UnitID>Units.SiteID"),
            Root("Resources", B,
                "ID# Modality SubType Title FilePath@Resources/{file} Url Publisher Year Description AddedDate ReviewDate SupersededByID>?Resources SharedWithClients", clientRows: "SharedWithClients = '1'",
                note: "No natural key: ReferenceDataManager enforces none (design Q-1b). Client accounts pull only documents shared with a client site (SharedWithClients, kept by DocumentShares; RES.14). A linked resource with an absolute path syncs as text only."),
            Root("DocumentBookmarks", B, "ID# ResourceID>Resources Page Label CreatedBy CreatedAt",
                note: "Named pages of a Resources document (shared block #23): what Pick bookmark offers. Staff only."),
            Root("DocumentCitations", B, "ID# ResourceID>Resources Page OwnerKind OwnerKey OwnerLabel CreatedAt",
                note: "A document page cited by a record (shared block #23): OwnerKind names the kind of record (SuiteTest, TestLimit, ReportBlock, " +
                      "QcProcedure, Cbt), OwnerKey its stable key. The document's Used by list reads it. Staff only."),
            Root("ResourcePins", B, "ID# UserID>Users ResourceID>Resources Kind At",
                note: "RES.01: an account's pinned (Kind Pin) and recently read (Kind Recent, last 5 kept) Resources documents. Staff only."),
            Root("ResourceCollections", B, "ID# Name CreatedBy ModifiedAt",
                note: "RES.03: named, ordered sets of Resources documents (a reading list). Staff only."),
            Child("ResourceCollectionItems", "ResourceCollections", "CollectionID", "CollectionID>ResourceCollections ResourceID>Resources SortOrder",
                sortKey: "SortOrder", clientHidden: true, note: "The documents of a collection in reading order; the row goes with the document."),
            Root("ResourceShares", B, "ID# ResourceID>Resources SiteID>Sites SharedBy SharedAt", site: "SiteID", clientRows: "1 = 1", clientHidden: new() { ["SharedBy"] = null },
                note: "RES.14: a Resources document shared with a client site. Client accounts read their sites' rows and the shared document " +
                      "in the Client Report Viewer; only staff share or stop sharing."),
            Root("ReferenceSoftwareVersions", B, "ID# ModelID>ReferenceUnitModels Version ReleaseDate Notes CreatedAt",
                note: "RES.13: the known software versions of a reference model, with release day and notes. Staff only."),
            Root("CbtNodes", B,
                "ID# Library ParentID>?CbtNodes Kind Title Body FilePath@Cbt/{file} Url SortOrder CreatedBy CreatedDate ModifiedDate Icon Color Format Chapters",
                note: "The CBT library (the CBT-library decision): each section and content block is its own record; ParentID is null at the top of " +
                      "a library. Staff pull it; a trainee pulls it read-only (D338); client accounts never see CBT."),
            Root("CbtProgress", B, "ID# UserID>Users NodeID>CbtNodes DoneAt",
                note: "CBT-09: one row per account and CBT item it marked Done (or watched to 90 %), so a trainee's progress follows them. " +
                      "Written by the account itself; staff only, like CbtNodes. Un-marking removes every row of the pair."),
            Root("CbtSaved", B, "ID# NodeID>CbtNodes UserID>Users SavedAt", natural: new[] { "UserID", "NodeID" }, owner: "UserID",
                note: "CBT.08: an account's saved CBT items (My Saved). Written by the account itself, staff or trainee (CbtWriteCheck, " +
                      "D338: a trainee pushes, pulls and deletes only its own rows; staff read them); deleted by its account, an " +
                      "administrator or with its CBT item (NodeID comes first, so the item is the row's parent)."),
            Root("CbtTextVersions", B, "ID# NodeID>CbtNodes Body Format SavedBy SavedAt",
                note: "CBT.10: the earlier versions of a CBT text (kept on each save that changes its words or format; Restore saves one again). " +
                      "Staff only. Added only, never changed, and deleted only with its text (CbtWriteCheck)."),
            Root("CbtRelatedLinks", B, "ID# NodeID>CbtNodes RelatedID>CbtNodes Kind", natural: new[] { "NodeID", "RelatedID" },
                note: "CBT.14: a related item pinned (Kind Pin) or hidden (Kind Hide) under a CBT item by staff. Staff write; a trainee pulls it read-only (D338)."),
            Root("CbtTestLinks", B, "ID# NodeID>CbtNodes TestKey TestName CreatedAt", natural: new[] { "NodeID", "TestKey" },
                note: "CBT.12: a CBT item to read before a test (TestKey: the test's id in the test suites; TestName matches the same test in another suite). Staff only."),
            Root("TestIntervals", B, "Modality# IntervalMonths", natural: new[] { "Modality" }, clientRows: "1 = 1"),
            Root("StandardFindings", B, "ID# Title Finding Recommendation Modality TestPattern Active CreatedDate ModifiedDate",
                note: "The practice's standard findings: finding and recommendation text the testing dialog offers for a failed test's notes. " +
                      "Written by physicists and administrators; client accounts do not pull it. The starter set's Uids are deterministic by seed key."),
            Root("Regulations", B, "ID# Jurisdiction Modality Citation Title Requirement Url EffectiveDate ReviewDate ReviewedDate ReviewedBy Notes BuiltInKey CreatedDate ModifiedDate",
                note: "D381: the practice's own federal and state regulations, and its notes and review dates on the ones built into Olympus (BuiltInKey; deterministic Uid by key, " +
                      "cleared and never deleted). Written by physicists and administrators; client accounts and trainees do not pull it."),
            Root("RegulatoryRequirements", B, "ID# Jurisdiction Modality Topic Requirement LimitText Frequency Citation Url Status BuiltInKey CreatedDate ModifiedDate",
                note: "D382: the practice's own regulatory requirements, and its changes to the ones built into Olympus (BuiltInKey; deterministic Uid by key; Status BuiltIn, Changed or " +
                      "Removed, never deleted). Written by administrators (AdministratorTables); client accounts and trainees do not pull it."),
            Root("DoseNotificationLevels", B, "ExamType# Levels", natural: new[] { "ExamType" },
                note: "Practice-wide dose notification levels, one row per exam type (the notification-levels decision); Levels holds \"; \"-joined invariant numbers. " +
                      "Set by administrators; client accounts do not pull it. Deterministic Uid by exam type."),
            Root("DoseReports", B,
                "ID# SiteID>Sites PatientMRN!= PatientName! ExamType ExamDate^year Physicist InputsJson ResultsJson Method Notes! " +
                "CreatedDate ModifiedDate PatientDOB! FollowUpPlan!", site: "SiteID", clientRows: "1 = 1",
                note: "Board decision D-1 (A): the patient columns, Notes and FollowUpPlan stay on the installation; ExamDate syncs as the year only."),
            Child("DoseReportUnits", "DoseReports", "ReportID", "ReportID>DoseReports UnitID>Units", sortKey: "UnitID"),
            Child("DoseReportNotifications", "DoseReports", "ReportID", "ID# ReportID>DoseReports Recipient NotifiedDate Method NotifiedBy",
                sortKey: "ID", clientHidden: true,
                note: "DOS.08: who was told about a report above a notification level, when and how. The recipient is a role, never a name. Staff only."),
            Root("DoseSiteNotificationLevels", B, "ID# SiteID>Sites ExamType Levels", site: "SiteID",
                note: "DOS.11: a site's own dose notification levels for one exam type, replacing the practice's (DoseNotificationLevels). " +
                      "Set by administrators; client accounts do not pull it."),
            Root("UnitDisplayFactors", B, "ID# UnitID>Units Quantity Factor MeasuredDate SessionID>?TestSessions Source SetBy SetDate",
                natural: new[] { "UnitID", "Quantity" }, site: "UnitID>Units.SiteID",
                note: "B3.07: a unit's display factor for KAP or Ka,r (measured ÷ displayed at its test, with the day and the test it came from); one per unit and quantity. " +
                      "Dose Monitoring applies it when asked and the dose report worksheet offers it; the displayed values are never changed. Staff only."),
            Root(DoseExplainerPages.Table, B, "ID# UnitID>Units Code Content PublishedBy PublishedDate RevokedDate", natural: new[] { "UnitID" }, site: "UnitID>Units.SiteID",
                note: "B3.09: a unit's patient dose page: typical doses of common exams with comparisons (Content, JSON of DoseExplainerContent), served read-only by the " +
                      "sync service at /dose/{Code} while RevokedDate is empty and the practice has expiring links on. No patient, no test values. Staff only."),
            Root("DoseExamPresets", B, "ID# Name ExamType Method InputsJson CreatedDate ModifiedDate",
                note: "DOS.07: the practice's exam presets of the dose report worksheet (worksheet values only, no patient details). Staff only."),
            Root("DoseMonitoringStudies", B,
                "ID# UnitID>Units StudyDate StudyUidHash AccessionHash! Kind Protocol TargetRegion CtdivolMgy DlpMgyCm SsdeMgy PhantomCm " +
                "KapGyCm2 AirKermaMgy AcquisitionCount ImportedDate ImportedBy PatientAgeYears! PatientWeightKg! OperatorName! ScanLengthCm ScanLengthDerived", site: "UnitID>Units.SiteID",
                note: "Dose monitoring: one study per row imported from a unit's dose reports (RDSR). No patient name or ID; the Study " +
                      "Instance UID only as a SHA-256 hash (the duplicate check), the accession number's hash stays on the installation. Staff only."),
            Root("DoseDrlSets", B, "ID# Name SavedDate Scope Level Parameters RowsJson SavedBy",
                note: "B5.15: a saved, dated practice DRL set (typical values and local DRLs by protocol and size band as they stood). Numbers and labels only, no patient data. Staff only."),
            Root("CtCenteringSeries", B,
                "ID# UnitID>Units SeriesDate SeriesKeyHash Protocol VerticalMm LateralMm ApMm TableHeightMm Kvp ImportedDate", site: "UnitID>Units.SiteID",
                note: "B5.21: the patient centering of one CT series received by the DICOM listener (vertical and lateral offset from the isocentre, front-to-back size). Numbers only: no pixels, " +
                      "patient name or ID; the series only as a SHA-256 hash. Staff only."),
            Root("CtCenteringUnits", B, "ID# UnitID>Units Enabled EnabledDate EnabledBy", natural: new[] { "UnitID" }, site: "UnitID>Units.SiteID",
                note: "B5.21: the units whose received CT series are audited for patient centering; none until a unit is switched on. Staff only."),
            Root("ContractSpecs", B, "ID# UnitID>Units Quantity TestID Promised Tolerance Unit Conditions FieldComparable Clause SortOrder", site: "UnitID>Units.SiteID",
                note: "B5.27: what a unit's purchase contract promises (quantity, value, tolerance, conditions, clause) for the acceptance test comparison and the vendor punch list. Staff only."),
            Root("MammoExams", B,
                "ID# UnitID>Units StudyDate StudyUidHash ExamKeyHash Source Laterality View IsTomo Kvp Target Filter ThicknessMm Mas SidCm ForceN " +
                "HeaderAgdMgy EsakMgy HvlMm ImportedDate ImportedBy", site: "UnitID>Units.SiteID",
                note: "B5.17: one mammography exposure per row read from a unit's dose report or image header, for the breast dose cross-check. " +
                      "No patient name or ID; the study and exposure only as SHA-256 hashes. Staff only."),
            Root("MrSeriesRecords", B,
                "ID# UnitID>Units StudyDate SeriesKeyHash Protocol FieldStrengthT WholeBodySarWkg HeadSarWkg B1rmsUt OperatingMode DbdtTPerS DbdtMode " +
                "ImportedDate ImportedBy", site: "UnitID>Units.SiteID",
                note: "B5.19: one MR series per row with the SAR, B1+rms, dB/dt and operating modes its header reported (the vendor's estimates). " +
                      "No patient name or ID; the series only as a SHA-256 hash. Staff only."),
            Root("ImageSeries", B,
                "ID# Uid UnitID>Units Kind ScanSetting Modality SeriesDescription AcquisitionDate TechniqueJson Manufacturer Model " +
                "DeviceSerial StationName ImageCount SizeBytes Folder@Images/{UnitID}/{Uid} Anonymised BlackedOut SourceUidHash IsBaseline " +
                "BaselineSince BaselineUntil TestSessionID>?TestSessions TestIssueID>?TestIssues QcRecordID>?QcRecords Description Notes " +
                "CreatedBy CreatedAt ModifiedAt SoftwareVersion DetectorSerial TubeSerial PartsChecked",
                site: "UnitID>Units.SiteID", localOnlyRows: "Kind = 'Artifact'",
                clientHidden: new() { ["SoftwareVersion"] = null, ["DetectorSerial"] = null, ["TubeSerial"] = null, ["PartsChecked"] = null },
                clientRows: "TestSessionID IS NULL OR TestSessionID>TestSessions",
                note: "Board decision D-7: an artifact record (Kind = 'Artifact') may come from a patient scan, so the row, its children, " +
                      "annotations and files are local only until hosting is chosen (design §4.2). Its study dates never leave."),
            Child("ImageSeriesFiles", "ImageSeries", "ImageSeriesID",
                "ID# Uid ImageSeriesID>ImageSeries FileIndex RelativePath@Images/{UnitID}/{Uid} Sha256 SizeBytes FrameCount", sortKey: "FileIndex"),
            Child("ImageSeriesTests", "ImageSeries", "ImageSeriesID",
                "ID# Uid ImageSeriesID>ImageSeries TestSessionID>TestSessions TestID", sortKey: "TestID"),
            Root("ImageAnnotations", B,
                "ID# Uid ImageSeriesID>ImageSeries SliceIndex Kind GeometryJson Label WindowCentre WindowWidth IsKeyImage ShowInReport Lut " +
                "CreatedBy CreatedAt", site: "ImageSeriesID>ImageSeries.UnitID>Units.SiteID", clientRows: "ImageSeriesID>ImageSeries", localOnlyRows: "ImageSeriesID IN (SELECT ID FROM ImageSeries WHERE Kind = 'Artifact')"),
            Root("CalendarTasks", B,
                "ID# Name Description StartAt EndAt Notes AssignedUserID>?Users CreatedByUserID>?Users CreatedAt IsCompleted CompletedAt " +
                "IsApproved ApprovedByUserID>?Users ApprovedAt BoardID>?TaskBoards ColumnID>?TaskBoardColumns CardOrder IsScheduled " +
                "UnitID>?Units SiteID>?Sites FollowUpID>?TestIssues AssignedUserName Kind " +
                "Checklist RepeatMonths BlockedReason BlockedNote EstimateHours ColumnSince WaitingOnTaskID>?CalendarTasks",
                site: "SiteID | UnitID>Units.SiteID", siteIsParent: false,
                clientRows: "IsScheduled = '1' AND IsCompleted = '0'",
                clientHidden: new()
                {
                    ["Name"] = "Planned visit", ["Description"] = null, ["Notes"] = null, ["AssignedUserID"] = SignedInUserPlaceholder, ["CreatedByUserID"] = "0",
                    ["CompletedAt"] = null, ["IsApproved"] = null, ["ApprovedByUserID"] = null, ["ApprovedAt"] = null, ["BoardID"] = null,
                    ["ColumnID"] = null, ["CardOrder"] = null, ["FollowUpID"] = null, ["AssignedUserName"] = null, ["Kind"] = null,
                    ["Checklist"] = null, ["RepeatMonths"] = null, ["BlockedReason"] = null, ["BlockedNote"] = null, ["EstimateHours"] = null,
                    ["ColumnSince"] = null, ["WaitingOnTaskID"] = null
                },
                note: "Boards: a task sits in one column of one board. AssignedUserName is set only for an archived task whose account " +
                      "was deleted (it then shows instead of the account's name). A finished task is never deleted; archived is derived from its dates. " +
                      "Client accounts get their sites' open scheduled tasks as planned visits: dates, site and unit only (the client-dashboard decision); " +
                      "the site is not the task's parent, because deleting a site or unit keeps its tasks."),
            Root("TaskBoards", B, "ID# Name SortOrder ArchiveAfterDays IsClosed IsDefault CreatedByUserID>?Users CreatedAt Labels",
                note: "Task boards (Boards page). The default board's Uid is deterministic by table."),
            Root("TaskBoardColumns", B, "ID# BoardID>TaskBoards Name ColumnType SortOrder TaskLimit SeedKey AgeLimitDays",
                note: "A record of its own, not a child, because CalendarTasks.ColumnID links to it. The default board's seeded columns " +
                      "(SeedKey set) have a deterministic Uid by seed key."),
            Child("CalendarTaskAttachments", "CalendarTasks", "TaskID",
                "ID# TaskID>CalendarTasks FileName ContentType Data AddedAt", sortKey: "ID", clientHidden: true,
                note: "BLOB column: Stage 4 sets the size limit."),
            Child("CalendarTaskUnits", "CalendarTasks", "TaskID", "TaskID>CalendarTasks UnitID>?Units", sortKey: "UnitID", clientHidden: true,
                note: "A visit's units (BRD-02). The unit link is optional so a visit never blocks deleting a unit; the row goes with the unit."),
            Root("VisitAnswers", C, "ID# TaskID>CalendarTasks VisitDate Answer PreferredFrom PreferredTo Note AnsweredByUserID>?Users AnsweredByName AnsweredDate",
                site: "TaskID>CalendarTasks.SiteID", clientRows: "TaskID>CalendarTasks",
                note: "BRD.17: a site's visit answer to a planned visit: Confirmed, or Asked to move with preferred days and a note. A client " +
                      "account inserts its own on a planned visit of its sites (ClientWrites); the newest answer is shown on the Boards card and " +
                      "in Messages. Clients pull the answers of the planned visits they see; the row goes with its task."),
            Root("RecordTags", B, "ID# Entity EntityID*EntityUid EntityUid Tag CreatedAt",
                note: "Tags on any record (shared block #3, D313), named like AuditLog: Entity and the record's Uid; EntityID is local text. " +
                      "Staff only. Boards task labels are the first user."),
            Root("RecordComments", B, "ID# Entity EntityID*EntityUid EntityUid Kind UserID>?Users CreatedAt Body", owner: "UserID",
                privateRows: "Kind = 'Private'",
                note: "Comments with @mentions on any record (shared block #2, D313), named like AuditLog. Kind: Comment, Pinned or Private " +
                      "(a private note is shown only to its author, and only its author pulls it). Staff write in their own name " +
                      "(RecordCommentWriteCheck); a trainee writes, pulls and deletes only its own questions (Comment) and private notes on " +
                      "a live CBT item (Entity CbtNode, D338), which staff read but never change. Boards task comments are the first user."),
            Root("TaskTemplates", B, "ID# Name Kind Description Checklist EstimateHours Labels CreatedByUserID>?Users ModifiedAt",
                note: "Task templates (Boards BRD.03, D313): a named start for a new task (kind, description, checklist, estimate, labels). Staff only."),
            Root("TaskBoardRules", B, "ID# BoardID>TaskBoards SortOrder TriggerKind ColumnID>?TaskBoardColumns ActionKind Text TargetColumnID>?TaskBoardColumns IsOn",
                note: "Board rules (Boards BRD.15, D313): when a card enters a column or is completed, add a task, add a label or clear Blocked. Replaced whole per board on save. Staff only."),
            Root("PracticeBrand", B, "Id# Name ContactLines LogoPath@Practice/logo-{n} UpdatedAt UpdatedBy", clientRows: "1 = 1",
                note: "Singleton (Id = 1), added by OLY-50 after the design. Its Uid is deterministic by table."),
            Root("PracticeNotices", B, "ID# Text EndsOn PostedBy PostedAt",
                note: "Q83: the practice notice bar. One line an administrator posts, with an optional last day (EndsOn, yyyy-mm-dd); the newest line that has not ended shows at the top of every staff window until the account presses Got it (the dismissal stays on that computer). Administrator-only writes (AdministratorTables); client accounts never pull it."),
            Root("VisitReminders", B, "ID# Scope SiteID>?Sites TaskID>?CalendarTasks Enabled PrepList VisitDate SentAt",
                note: "Q65: the visit reminder with a prep list (staff only). Scope Practice is the one row with the practice's switch (Enabled, off by default) and default PrepList; Site holds a site's own prep list; Visit holds a planned visit's own prep list and, once the reminder went out, VisitDate and SentAt, so the site is reminded once per visit date. The reminder itself is an arrival notice in the visit's conversation, answered with the site's Confirm (VisitAnswers, D325)."),
            Root("Reminders", B, "ID# UserID>Users RecordKind RecordUid Text DueAt DoneAt CreatedAt", owner: "UserID", privateRows: "1 = 1",
                note: "Q8: Remind me. An account's own reminders on a unit, site, test, follow-up, document or board task (RecordKind and the record's Uid). " +
                      "Only the owning staff account pushes, pulls or deletes a row (OwnRowsWriteCheck); no one else, administrators included, and no client account ever reads one."),
            Root("Watches", B, "ID# UserID>Users UnitID>?Units SiteID>?Sites CreatedAt", owner: "UserID", privateRows: "1 = 1",
                note: "Q22: Watch a unit or site. A watch of the owning staff account on one unit or one site; the notices are worked out on its computer from the audit trail. " +
                      "Own rows only, like Reminders (OwnRowsWriteCheck); never read by a client account."),
            Root("ScheduledSends", B, "ID# UserID>Users Kind SendAt ConversationID>?Conversations Subject Body Recipients State SentAt Problem CreatedAt AttachmentName AttachmentSize AttachmentSha256 AttachmentData", owner: "UserID", privateRows: "1 = 1",
                note: "Q34/Q80: Send later. A staff account's queued send: Kind Message (a practice message in ConversationID) or Email (typed Recipients, Subject, Body), SendAt in UTC, State Queued, Sent, Failed or Cancelled. " +
                      "The sync service sends it at SendAt even when the sender's computer is off, checks the sender's access again then, and marks the row; a computer without a service sends a Message at its next start after SendAt. " +
                      "An Email may carry one PDF or CSV inside the row (AttachmentName, AttachmentSize, AttachmentSha256, AttachmentData, at most 10 MB; the service checks the name, type, size and checksum, holds the row until the file is there, fails it after 24 hours without it, and empties AttachmentData once the row is Sent, Failed or Cancelled). " +
                      "Own rows only (OwnRowsWriteCheck); never read by a client account."),
            Root("AccountPreferences", B, "ID# UserID>Users Appearance WorkDefaults ModifiedAt", natural: new[] { "UserID" }, owner: "UserID",
                note: "One row per account (UserID unique; its Uid is deterministic by the account's Uid): Appearance is the JSON of the account's " +
                      "appearance and text size while it chose Follow my account (SET.17, null = kept per computer), WorkDefaults the JSON of its " +
                      "work defaults (SET.09: usual start time, mileage rate, favourite equipment kit). Staff only: not client-pushable, and a " +
                      "client account has no row."),
            Root("TimeOff", B, "ID# UserID>?Users FromDate ToDate CreatedDate", owner: "UserID",
                note: "Q14: days an account is away (first and last day, yyyy-mm-dd). Every staff account reads them, so boards and plans shade the days; an account writes " +
                      "only its own rows and an administrator anybody's (PlanningWriteCheck). Staff only. The user link is optional, so a row never holds back deleting the account."),
            Root("TimeOffNotes", B, "ID# TimeOffID>TimeOff UserID>?Users Body", natural: new[] { "TimeOffID" }, owner: "UserID", privateRows: "1 = 1", administratorsReadPrivate: true,
                note: "Q14: the optional note of a time off, in a table of its own because only its owner and administrators may read it: the service gives it to nobody else."),
            Root(ProblemReportRules.Table, B, "ID# UserID>?Users CreatedAt Page Details Body LogLines Picture DoneAt DoneBy", owner: "UserID", privateRows: "1 = 1", administratorsReadPrivate: true,
                note: "Q23: a problem a staff account reported to its administrators: its own text and, as far as the person left them in, the version line, the scrubbed log lines and a picture " +
                      "of the window (PNG). Only the sender and administrators pull it; only the sender adds it; nobody changes it but an administrator's done mark (ProblemReportWriteCheck)."),
            Root("PublicHolidays", B, "ID# Day Name Region Source IsOff", natural: new[] { "Region", "Day", "Name" },
                note: "Q14: the practice's public holidays: loaded from Nager.Date for a region (Source Nager; two computers that load a year make one row by the natural key, and the copy " +
                      "refused as a duplicate goes) or entered by an administrator (Source Manual). IsOff = 1 keeps a removed or edited loaded holiday out, so loading again does not bring it back. " +
                      "Administrator-only writes (AdministratorTables); staff read them."),
            Root("WorkCover", B, "ID# AwayUserID>?Users CoverUserID>?Users FromDate ToDate CreatedDate", owner: "AwayUserID",
                note: "Q16: one staff account covers for another from FromDate to ToDate. Read when lists are built; no record changes its owner and no access right comes with it. " +
                      "Written by the person who is away or an administrator (PlanningWriteCheck), never by the person who covers."),
            Root("WindowLevelPresets", B, "ID# UserID>Users Modality Name Centre Width CreatedAt", clientPush: true, owner: "UserID",
                note: "Custom window/level presets of the DICOM Viewer; each row belongs to one account (UserID) and is written by that account, client accounts included."),

            // ---- phantom simulation (D90)
            Root("Phantoms", B, "ID# Name Description BasedOnKey DefinitionJson CreatedBy CreatedAt ModifiedAt",
                note: "User-saved synthetic phantoms; BasedOnKey is the key@version of the built-in it was copied from (D89)."),
            Root("SimulatedUnits", B,
                "ID# Name Modality BasedOnKey SourceUnitID>?Units SourceLabel ParametersJson PhysicsJson CreatedBy ModifiedAt",
                note: "User-saved simulated units; SourceUnitID is the real unit it was based on (cleared when that unit is deleted, SourceLabel stays)."),
            Root("UserSimulationSettings", B, "ID# UserID>Users Layout AutoPreview LastTab LayoutHintSeen",
                note: "One row per account (UserID unique): the simulation workspace and screen preferences. Not client-pushable: " +
                      "client accounts don't use simulation. Its Uid is deterministic by the account's Uid."),
            Root("SimulatedStudies", B,
                "ID# Uid Name PhantomID>?Phantoms BuiltInPhantomKey PhantomSnapshotJson SimulatedUnitID>?SimulatedUnits BuiltInUnitKey " +
                "UnitSnapshotJson PlacementJson ParametersJson PhysicsJson Quality Seed FingerprintJson GroupUid GroupKind GroupRole Notes " +
                "State Error RawBytes IsDemo CreatedBy CreatedAt CompletedAt DurationSeconds",
                localOnlyRows: "1 = 1",
                note: "Local only in v1 (D90): the raw data lives in the installation's simulation cache. The study keeps snapshots " +
                      "of its phantom and simulated unit, so PhantomID and SimulatedUnitID are cleared when those are deleted."),
            Root("SimulationReconstructions", B,
                "ID# Uid StudyID>SimulatedStudies Name ParametersJson Path@Simulation/Studies/{Uid} IsDefault SizeBytes FileCount CreatedAt",
                localOnlyRows: "1 = 1",
                note: "Local only in v1 with its study (D90). A record of its own, not a child: a reconstruction has its own Uid and folder."),

            // ---- Sim Med (D152): scenarios, saved drugs and comorbidities, and sim runs. Client accounts push their own rows
            // (OwnerUserID); they pull every scenario and saved library entry (staff ones are read-only to them in the app) and
            // only their own runs.
            Root("SimMedScenarios", B, "ID# Name Brief DefinitionJson OwnerUserID>Users CreatedAt ModifiedAt",
                clientPush: true, owner: "OwnerUserID", clientRows: "1 = 1",
                note: "A saved Sim Med scenario: DefinitionJson is the whole scenario (patient, baseline, phases). Runs keep their own snapshot."),
            Root("SimMedDrugs", B, "ID# Key Name DefinitionJson OwnerUserID>Users CreatedAt ModifiedAt",
                natural: new[] { "Key" }, clientPush: true, owner: "OwnerUserID", clientRows: "1 = 1",
                note: "A saved drug beside the built-in library; Key (custom-...) is how scenarios and runs refer to it."),
            Root("SimMedComorbidities", B, "ID# Key Name DefinitionJson OwnerUserID>Users CreatedAt ModifiedAt",
                natural: new[] { "Key" }, clientPush: true, owner: "OwnerUserID", clientRows: "1 = 1",
                note: "A saved comorbidity (response modifiers only) beside the built-in library."),
            Root("SimMedRuns", B,
                "ID# ScenarioID>?SimMedScenarios ScenarioName ScenarioJson PatientJson EventsJson TrendJson TeamLabel Notes OwnerUserID>Users " +
                "StartedAt EndedAt DurationSeconds",
                clientPush: true, owner: "OwnerUserID",
                note: "A finished sim run: the scenario snapshot, the patient, the event log and the 1 s trend with the rhythm (tens of KB). " +
                      "No client row filter: a client account pulls only the runs it owns. ScenarioID is cleared when the scenario is deleted."),
            Child("SimMedRunTrainees", "SimMedRuns", "RunID", "ID# RunID>SimMedRuns UserID>?Users Name Role SortOrder", sortKey: "SortOrder",
                note: "The people on a run: an account when they have one, else a typed name; each with a role."),
            Child("SimMedRunReadings", "SimMedRuns", "RunID", "ID# RunID>SimMedRuns ActionKey NodeID>?CbtNodes SortOrder", sortKey: "SortOrder",
                clientHidden: true,
                note: "SMD-09: the CBT item to read before the next session for a missed or late expectation (ActionKey) of a saved run. " +
                      "Hidden from client accounts, which never see CBT; NodeID is cleared when the CBT item is deleted."),
            Root("SimRadScanScores", B,
                "ID# Uid UserID>?Users TraineeName PatientName StudyName Source Total MaxPoints PartsJson DlpMGyCm ScannedAt",
                localOnlyRows: "1 = 1",
                note: "Local only in v1 (D270), like the scanner scans it scores (the simulation cache): one row per scored console scan."),
            // ---- Sim Physics training bench (SPH.10, SPH.11, SPH.15): staff only, client accounts never open Sim Physics.
            Root("TrainingCases", B,
                "ID# Title Modality UnitLabel PhantomLabel ServiceLog QcNumbers Symptom Causes Answer Explanation Artifact Strength Part Hints CreatedBy CreatedAt ModifiedAt",
                note: "SPH.15: cases an instructor made with the Sim Physics case builder (case file, causes, model answer, image setting, hints), " +
                      "shared with other staff. Lists are stored one item per line."),
            Root("TrainingDrillResults", B, "ID# UserID>Users Competency Drill Score Passed TakenAt", owner: "UserID",
                note: "SPH.10: one row per finished Sim Physics drill and competency it counts toward, written for the account that took it. " +
                      "Added only, by that account (a trainee too), which pulls its own rows (TrainingWrites)."),
            Root("TrainingSignOffs", B, "ID# UserID>Users Competency SignedByUserID>?Users SignedBy SignedAt Note",
                note: "SPH.10: a physicist's or administrator's sign-off of an account's competency; SignedBy keeps the name when the signer's account is deleted. " +
                      "Added only, in the signer's own name (the service sets SignedBy), never for the signer itself; deleted by an administrator only (TrainingWrites)."),
            Root("TrainingFlashcards", B, "ID# UserID>Users CardKey Box DueAt AnsweredAt", owner: "UserID",
                note: "SPH.11: an account's Leitner box and due time per artifact flashcard, so spaced review follows the trainee between computers. " +
                      "Written by its own account (a trainee too), which pulls its own rows (TrainingWrites)."),

            // ---- group C
            Root("AuditLog", C,
                "ID# At UserName Entity EntityID*EntityUid Action Field OldValue NewValue EntityUid Hash!",
                note: "EntityID is local text; EntityUid is the wire form of the link (design §4.3). Hash is the local audit chain (B5.23): never synced."),
            Root("SignInHistory", B, "ID# At Username Computer Result", localOnlyRows: "1 = 1",
                note: "ADM.09: each computer's own sign-ins and failed attempts (time, username typed, computer, result). Local only: a synced history would need a client write permission."),
            Root("OpenTestTimes", B, "ID# SessionUid TestID StartedDate EndedDate AddedBy", localOnlyRows: "1 = 1",
                note: "Q19: when each test was open in this computer's testing dialog, to sort a visit's photos by the time taken. Local only: it is no time worked " +
                      "(an older app would add it to a visit's hours), and who worked on what at which minute stays on the person's own computer. 90 days."),
            Root("QcRecords", C, "ID# CheckID>QcChecks UnitID>Units PerformedDate PerformedBy ResultValue Status Notes ReviewState EnteredByUserID>?Users ImportedDate ImportedBy",
                site: "UnitID>Units.SiteID", clientRows: "1 = 1",
                note: "ReviewState is Awaiting review for a record a site technologist's client account added (D305), null for staff records; " +
                      "the review itself is a QcRecordReviews row, since a QC record is append-only. ImportedDate and ImportedBy mark a " +
                      "record added by Import QC history… (QC.10): when and by whom; both empty for a record entered in Olympus."),
            Root("QcRecordReviews", C, "ID# RecordID>QcRecords Decision Note ReviewedBy ReviewedDate",
                site: "RecordID>QcRecords.UnitID>Units.SiteID", clientRows: "1 = 1",
                note: "A physicist's review of a technologist's QC record (D305): Decision Reviewed or Rejected, with a note. The newest review of a record counts."),
            Root("UnitDownMarks", C, "ID# UnitID>Units Kind Note MarkedByUserID>?Users MarkedByName MarkedDate ReceivedDate",
                site: "UnitID>Units.SiteID", clientRows: "1 = 1",
                note: "Q76: what a site says about a unit, and what staff answer: Kind Down or Back (a client account, with its reason in Note), Confirmed, Not down or " +
                      "Returned (staff). Rows are only added; the newest one is the unit's state (ReceivedDate is the service's time). A mark changes nothing on the unit: staff set it " +
                      "out of service when they confirm, and only that pauses its due dates (UnitDownMarkCheck)."),
            Root("TestReviews", C,
                "ID# SessionID>TestSessions ContentHash State Comment RequestedByUserID>?Users RequestedToUserID>?Users RequestedDate DecidedDate Supervised " +
                "RequestID>?TestReviews",
                site: "SessionID>TestSessions.UnitID>Units.SiteID",
                note: "Peer review of a completed test session (D306): one row per request (State Requested) and per decision (Approved or Returned, with " +
                      "a comment, naming its request in RequestID); the newest row of a session counts. ContentHash is the session's content hash " +
                      "(ReviewContent) the row was made for, so a change of content clears an approval. Dates are UTC. Supervised marks a " +
                      "trainee's test. Hidden from clients; rows are only added (ReviewWrites), a trainee's only its own requests."),
            Root("ProtocolReviews", C, "ID# UnitID>Units Kind ReviewDate Reviewer ProtocolsJson Notes CreatedDate", site: "UnitID>Units.SiteID",
                note: "An annual protocol review of a CT or MR unit: the date, the reviewer, notes and a JSON snapshot of the unit's clinical protocols. " +
                      "Added, never changed; goes with its unit. Staff only: client accounts don't pull it."),
            Root("Releases", C,
                "ID# Name State Notes ReportTemplate CreatedDate CreatedBy PublishedDate PublishedBy RetiredDate RetiredBy",
                natural: new[] { "Name" }, lockPredicate: "State <> 'Draft'", clientRows: "State <> 'Draft'",
                lifecycle: ["State", "RetiredDate", "RetiredBy"]),
            Child("ReleaseItems", "Releases", "ReleaseID",
                "ReleaseID>Releases Modality SuiteVersionID>TestSuiteVersions TemplateVersionID>?ReportTemplateVersions", sortKey: "Modality"),
            Child("ReleaseItemTemplates", "Releases", "ReleaseID",
                "ReleaseID>Releases Modality Make TemplateVersionID>ReportTemplateVersions", sortKey: "Modality",
                note: "Make templates (D141): per release item, the template version for the units of one make (matched by brand). " +
                      "Written with the release while it is a draft; frozen with it once published."),
            Root("TestSuites", C, "ID# Modality Name Description CreatedDate CreatedBy", natural: new[] { "Modality" }, clientRows: "1 = 1"),
            Root("TestSuiteVersions", C,
                "ID# SuiteID>TestSuites VersionNumber State SchemaVersion Definition ContentHash BasedOnVersionID>?TestSuiteVersions " +
                "ChangeNote Source CreatedDate CreatedBy ModifiedDate PublishedDate PublishedBy RetiredDate RetiredBy " +
                "CreatedByUserID>?Users ApprovalRequestedBy ApprovalRequestedByUserID>?Users ApprovalRequestedDate ApprovedBy ApprovedByUserID>?Users ApprovedDate ApprovedHash",
                lockPredicate: "State <> 'Draft'", clientRows: "State <> 'Draft'", lifecycle: ["State", "RetiredDate", "RetiredBy", "ModifiedDate"],
                note: "Published versions are append-only (group C); a draft version follows group B. The Approval* and Approved* columns are " +
                      "Second-admin approval (SUI.13): who asked and who approved (their accounts by link, the names for display) and the definition hash approved; written on the draft only. CreatedByUserID is the draft's author; the service refuses a publish without a current approval while SuitePublishApproval is on (SuiteApprovalRules)."),
            Root("ReportTemplates", C, "ID# Name Scope Description CreatedDate CreatedBy", natural: new[] { "Name" }, clientRows: "1 = 1"),
            Root("ReportTemplateVersions", C,
                "ID# TemplateID>ReportTemplates VersionNumber State SchemaVersion Layout ContentHash BasedOnVersionID>?ReportTemplateVersions " +
                "ChangeNote Source CreatedDate CreatedBy ModifiedDate PublishedDate PublishedBy RetiredDate RetiredBy",
                lockPredicate: "State <> 'Draft'", clientRows: "State <> 'Draft'", lifecycle: ["State", "RetiredDate", "RetiredBy", "ModifiedDate"],
                note: "Published versions are append-only (group C); a draft version follows group B."),

            Root("ReportSnippets", B, "ID# Name Text ModifiedDate ModifiedBy", natural: new[] { "Name" }, clientRows: "1 = 1",
                note: "RPT.07: shared texts (a named paragraph with report tokens) that Shared Text blocks of report templates show. Administrator-only " +
                      "writes; clients read them because their copy of Olympus draws test reports from the templates. A published version keeps its own copy of the text."),

            Root("TestLibrary", B, "ID# Name Modality Definition ModifiedDate ModifiedBy",
                note: "Group B (editable records), not C like TestSuites: a library test is edited, renamed and deleted. Definition is the JSON of one suite test."),

            // ---- group D
            // Q20 (c): the password hash (its salt and work factor are inside the one Password value) never syncs, so a
            // stolen laptop or backup holds only the hashes of that installation's own accounts. A pulled account gets
            // PasswordHasher.Unusable as its local password: signing in on a new installation needs the server. The
            // "must choose a new password" flag stays local too: a pulled 0 must not clear a forced change an administrator
            // set on this installation.
            Root("Users", D,
                "ID# FirstName LastName Username$admin Password!=" + PasswordHasher.Unusable + " PasswordResetFlag!=0 AccessLevel$admin Title Role " +
                "Photopath@Users/{file} AddressLine1 AddressLine2 City State ZIP OfficeNumber Email Phone LastLoggedIn! CanEnterDailyQc$admin SupervisorID>?Users$admin SuspendedDate$admin ActiveUntil$admin SeniorReviewer$admin PermissionOverrides$admin ClientModalities$admin Language",
                natural: new[] { "Username" }, clientPush: true, owner: "Uid",
                note: "Password (hash, salt and work factor in one value) and PasswordResetFlag are local only (Q20): the sync service keeps its own account hashes and its own password-change flag. " +
                      "CanEnterDailyQc marks a client account as a site technologist (D305); only an administrator sets it. " +
                      "Language (B3.10) is the language of the account's client pages (en or es; null: English); the account sets its own, an administrator anyone's. " +
                      "ClientModalities (Q77) limits a client account to these modalities at its sites (a JSON list; null: every modality; ClientAreas); only an administrator sets it. " +
                      "SupervisorID is a trainee's supervisor (D306), the physicist who reviews and signs its tests; only an administrator sets it. " +
                      "SuspendedDate (ADM.03) and ActiveUntil (ADM.10, the last day it may sign in) keep an account from signing in on every installation that pulls them and on the sync service " +
                      "(a suspension also signs out its devices; the service allows one day past ActiveUntil for time zones); only an administrator sets them. " +
                      "SeniorReviewer (1 or 0) marks a senior reviewer, who alone reviews tests under the reviewer rule Senior reviewers (D326); only an administrator sets it. " +
                      "PermissionOverrides lists a physicist account's permissions changed from its access level (ADM.16: '+Key' allowed, '-Key' not allowed, see PermissionOverrides); " +
                      "only an administrator sets it, and the service refuses a signature, a test delete or a review decision the column takes away."),
            Child("ClientSites", "Users", "UserID", "UserID>Users SiteID>Sites", sortKey: "SiteID"),
            Child("UserReleasePins", "Users", "UserID", "UserID>Users ReleaseID>Releases PinnedDate PinnedBy", sortKey: "UserID"),
            Child("UserReleaseNotices", "Users", "UserID", "UserID>Users ReleaseID>Releases SeenDate", sortKey: "UserID"),

            // ---- group E
            Root("AppSettings", E, "Key# Value*DefaultReleaseID:{Releases}",
                syncedKeys:
                [
                    "DefaultReleaseID", "SuiteSeedCompleted", "PracticeDefaultsCompleted", "PracticeMakeTemplatesCompleted", "PracticeShotTableCompleted",
                    "PracticeReportLayoutCompleted", "PracticeReportLeftoversCompleted", "ReportTemplateSeedCompleted", "ReferenceModelSeedVersion", "ReferenceComponentSeedVersion",
                    "StandardFindingsSeedCompleted", "PeerReviewRequired", "PeerReviewReviewers", "MessageAnswerDays", "SuitePublishApproval", "RequirementDatasetVerified", "DevicePartTags",
                    "CalendarMicrosoftClientId", "CalendarMicrosoftTenant", "CalendarGoogleClientId", "CalendarGoogleClientSecret", "CalendarRedirectUri",
                    "PublicHolidaysEnabled", "PublicHolidayRegion", "VisitForecastEnabled", "SiteUnitTagPalette", "BadgeInvestigationLevels", "CeCreditsPerCbtItem", "NmWipeActionLevels", ExpiringLinks.SettingKey,
                    FetalDoseWrites.PatientDetailsSettingKey,
                    .. MoneyTables.SettingKeys
                ],
                clientRows: "1 = 1",
                note: "Only the listed keys sync: the default release and the seed markers, which say what the shared data already holds, so a " +
                      "joined database seeds nothing a second time (D166). Error texts and every other key stay local. Deterministic Uid by key."),
            .. SiteGroupTableDefs(), .. MoneyTableDefs(), .. LinkTableDefs()
        ];

        // A child follows its root's group. Every record table has a Uid column: ImageSeries and ImageAnnotations
        // had one before sync; Stage 1b adds it to the others (declared here so each column is classified).
        var roots = tables.Where(t => !t.IsChild).ToDictionary(t => t.Name);
        return tables.Select(t =>
        {
            if (t.Parent is { } parent) return t with { Group = roots[parent].Group };
            if (!t.IsRecord) return t;
            if (t.Column(UidColumn) is not null) return t with { UidBeforeSync = true };
            var columns = t.Columns.ToList();
            columns.Add(new ColumnDef(UidColumn, ColumnKind.Uid));
            return t with { Columns = columns };
        }).ToArray();
    }

    private static TableDef Root(string name, SyncGroup group, string columns, string[]? natural = null, string? site = null,
        string? lockPredicate = null, string? version = null, string? localOnlyRows = null, bool clientPush = false,
        string[]? syncedKeys = null, Dictionary<string, string[]>? jsonPaths = null, string? note = null, string? clientRows = null,
        bool refuseLockedDelete = false, string? owner = null, string[]? lifecycle = null, Dictionary<string, string?>? clientHidden = null,
        bool siteIsParent = true, string? privateRows = null, bool administratorsReadPrivate = false)
    {
        var cols = Parse(columns);
        if (privateRows is not null && owner is null) throw new InvalidOperationException($"{name} has private rows but no owner column.");
        foreach (var (column, placeholder) in clientHidden ?? [])
        {
            var i = cols.FindIndex(c => c.Name == column && c.Kind is ColumnKind.Synced or ColumnKind.Link);
            if (i < 0) throw new InvalidOperationException($"{name}.{column} is client-hidden but is not a synced or link column.");
            cols[i] = cols[i] with { ClientHidden = true, Placeholder = placeholder };
        }
        foreach (var (column, paths) in jsonPaths ?? [])
        {
            var i = cols.FindIndex(c => c.Name == column && c.Kind == ColumnKind.JsonPaths);
            if (i < 0) throw new InvalidOperationException($"{name}.{column} has JSON paths but is not declared with '&'.");
            cols[i] = cols[i] with { JsonPaths = paths };
        }
        if (cols.FirstOrDefault(c => c.Kind == ColumnKind.JsonPaths && c.JsonPaths is null) is { } bare)
            throw new InvalidOperationException($"{name}.{bare.Name} is declared with '&' but has no JSON paths.");
        return new TableDef(name, group, cols, NaturalKey: natural, SitePath: site, LockPredicate: lockPredicate,
            VersionColumn: version, LocalOnlyRows: localOnlyRows, ClientCanPush: clientPush, SyncedKeys: syncedKeys, Note: note,
            ClientRows: clientRows, RefuseLockedDelete: refuseLockedDelete, Owner: owner, LifecycleColumns: lifecycle, SiteIsParent: siteIsParent,
            PrivateRows: privateRows, AdministratorsReadPrivate: administratorsReadPrivate);
    }

    private static TableDef Child(string name, string parent, string parentColumn, string columns, string? sortKey = null, string? note = null,
        bool clientHidden = false) =>
        new(name, SyncGroup.EditableRecords, Parse(columns), Parent: parent, ParentColumn: parentColumn, SortKey: sortKey, HasUid: false, Note: note,
            HiddenFromClients: clientHidden);

    private static List<ColumnDef> Parse(string columns) =>
        columns.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ParseColumn).ToList();

    private static ColumnDef ParseColumn(string token)
    {
        var i = token.IndexOfAny(new[] { '#', '>', '*', '@', '&', '!', '~', '^', '$' });
        if (i < 0) return token == UidColumn ? new ColumnDef(token, ColumnKind.Uid) : new ColumnDef(token, ColumnKind.Synced);
        var name = token[..i];
        var rest = token[(i + 1)..];
        switch (token[i])
        {
            case '#': return new ColumnDef(name, ColumnKind.LocalKey);
            case '>':
                var optional = rest.StartsWith('?');
                var target = optional ? rest[1..] : rest;
                // "SupervisorID>?Users$admin": a link only an administrator pushes (D306).
                var adminOnly = target.EndsWith("$admin", StringComparison.Ordinal);
                if (adminOnly) target = target[..^"$admin".Length];
                return new ColumnDef(name, ColumnKind.Link, Target: target, Optional: optional,
                    Push: adminOnly ? PushLevel.AdministratorOnly : PushLevel.Everyone);
            case '*': return new ColumnDef(name, ColumnKind.EmbeddedLink, Rule: rest);
            case '@': return new ColumnDef(name, ColumnKind.Path, Rule: rest);
            case '&': return new ColumnDef(name, ColumnKind.JsonPaths, Rule: rest);
            case '!': return new ColumnDef(name, ColumnKind.LocalOnly, Placeholder: rest.StartsWith('=') ? rest[1..] : null);
            case '~': return new ColumnDef(name, ColumnKind.Derived);
            case '^': return new ColumnDef(name, ColumnKind.Synced, Transform: rest);
            default: return new ColumnDef(name, ColumnKind.Synced, Push: PushLevel.AdministratorOnly);
        }
    }
}
