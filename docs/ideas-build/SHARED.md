# Shared building blocks across the 348 picked ideas

Zack (2026-12-11): "Several intended features seem to overlap and we want to avoid code duplication and
rewriting the same thing as much as possible."

Rules for every worker:
1. Before you build an idea, find its row below. If another area **owns** the block, reuse that block
   (it is on master once merged). If it is not merged yet, build only your page's part on top of a thin
   interface and say so in your report; do not write a second version.
2. If **you own** a block, build it generic (no page-specific names or types in it), in the shared place
   that architecture.md §13 gives (`Models/`, `Services/`, `Controls/`), with tests, and name its
   class and file in your report. The lead records it in the "Built as" column.
3. **Existing code first.** Many blocks already exist; the "Existing" column lists what to extend.
4. If you find a new overlap, add a row here in your branch.

| # | Block | Ideas that use it | Owner (wave) | Existing code to extend | Built as |
|---|---|---|---|---|---|
| 1 | Record attachments (photos, files on any record) | FUP.12, TST.02, TEQ.17, QC.13, MSG.15 (preview), SHD.12 | FUP (1) | `CalendarTaskAttachments`, `MessageAttachments`, `AttachableFileTypes`, `PhotoLoader`, `ImageService` | Models/RecordAttachments.cs (FUP); UI tab ViewModels/RecordAttachmentListViewModel.cs + Views/RecordAttachmentList.axaml (TEQ) |
| 2 | Comment thread with mentions on any record (kinds: comment, pinned note, private note) | BRD.12, CBT.11, TST.15, SWS.03, CBT.07, RES.11 notes, MSG.02 | BRD (1) | `ViewModels/Notifications/NotificationBuilder` for mention notices | Models/Records/RecordComments.cs (RecordComments, RecordComment, CommentKind); NotificationBuilder.Mentions (BRD) |
| 3 | Tags / labels on any record | BRD.10, RES.03, CBT.15 | BRD (1) | | Models/Records/RecordTags.cs (RecordTags, TagPalette, TagDefinition, RecordUid) (BRD) |
| 4 | Bulk selection, bulk edit and one-step undo journal | EQM.03, EQM.04, BRD.11, FUP.18, SUI.09, RES.07, SHL.12 | EQM (1) | `Services/UndoOffers`, `Services/PendingDeletes`, `EquipmentManager.Bulk` | Services/UndoJournal.cs (UndoJournal, BulkEdit<TKey>), ViewModels/GroupedRows.SelectAll (EQM) |
| 5 | Side-by-side compare table (items as columns, changed fields highlighted) | EQM.16, QC.04, SWS.06, DOS.13, RES.02, SMD.05, SHD.02, SUI.15, RPT.09 | EQM (1) | `ProtocolReviewComparison` | Models/Comparison/CompareTable.cs, CompareTableViewModel, Views/Shared/CompareTableView (EQM) |
| 6 | Trend statistics: drift / out-of-trend detection + sparkline | QC.01, QC.09, TST.08, TST.09, TST.16, SWS.10, DCM.07, TEQ.04, TEQ.06, DOS.04, SPH.05 | QC (1) | `Controls/Sparkline`, `QcTrendChart`, `DashboardTrend`, `TestStatistics` | Models/TrendStatistics.cs (QC) |
| 7 | Heat-map grid control (rows × columns of coloured cells) | QC.17, EQM.02 colour, FUP.14, SUI.05 | QC (1) | `ColourCoding`, `ColourCodingService` | Controls/HeatMapGrid.cs, Models/HeatMap.cs (HeatMapData, HeatMapScale) (QC) |
| 8 | Notices: every new notice goes through the existing notification builder with a kind key. No new notification mechanism. SET.03 adds channels, SET.02 quiet hours, MSG.13 mute later | QC.03, BRD.12, SWS.13, SWS.14, QC.12, ADM.15, CBT.11, MSG.* | existing; SET (5) adds routing | `ViewModels/Notifications/*`, `Services/Notifications/*`, `UserNotices` | |
| 9 | Client letters and notices: token-filled text → editable draft → PDF / copy / mail-app draft (email sending added in wave 6) | FUP.02, SWS.12, DOS.01, SHD.11, TST.10, MSG.16, RPT.07 snippets | FUP (1) | report designer tokens (`Services/Reporting`), `StandardFindings`, `EmailDraftFile`, `ReportLetterhead` | Services/LetterDrafts.cs (LetterDrafts, LetterDraft) + ReportTokens.ExpandWith (FUP) |
| 10 | Unit context summary (last QC trend, open follow-ups, service calls, earlier failures, next visit, last report) | FUP.16, MSG.01, SWS.01, DSH.02, TST.14 | FUP (1) | `UnitTimeline`, `UnitServiceStatus`, `ServiceCalls` | Models/UnitContext.cs (UnitContext.Read, UnitContextSummary) (FUP) |
| 11 | "Waiting on" reason (Client, Service engineer, Parts, Internal, Other + note) | FUP.03, BRD.07, BRD.13, DSH.16 | FUP (1) defines; BRD uses the same values | | Models/WaitingReasons.cs (FUP) |
| 12 | Due forecast (units due per month, per physicist, per site) | EQM.07, SWS.08, DSH.04, DSH.14 | EQM (1) | `Models/Testing/TestSchedule` | Models/Testing/DueForecast.cs (EQM) |
| 13 | Hours / load estimate per task and person | BRD.05, DSH.04, DSH.15, SUI.16 refines minutes | BRD (1) | | Models/Planning/WorkLoad.cs (WorkLoad, LoadItem, PersonLoad) (BRD) |
| 14 | Visit packing list from units (instruments, phantoms, kits) | BRD.04 = TEQ.07, DSH.01, SWS.01, SWS.16, RES.17 | BRD (1); TEQ.07 reuses | `InstrumentKits`, `InstrumentBookings` | Models/Planning/VisitPackingList.cs (VisitPackingList, PackingLine) (BRD) |
| 15 | Route order and distance between sites | BRD.06, SWS.17, DSH.01 | BRD (1) | `Models/SiteMap`, `SiteLocation`, `VisitTravel`, `Services/Maps` | Models/Planning/RouteOrder.cs (RouteOrder, RoutePlan; great-circle × 1.3) (BRD) |
| 16 | Versions with history, compare and restore | QC.06, CBT.10, SHD.02, SUI.15, SET.20, RPT.18 | existing | `Data/VersionedStore`, `ShieldingManager.Revisions` | |
| 17 | CSV / spreadsheet import with column mapping and preview | EQM.10, QC.10, SHD.13, ADM.12, TEQ | EQM (1) | `EquipmentImport`, `TableImportTypes`, `CsvReader`, `MeterImport` | Models/Import/CsvMapping.cs (ICsvField, CsvMapping.Guess/ChosenTwiceProblem/Cell/Sample, ChangeList), ViewModels/CsvColumnRow.cs + Views/Shared/CsvColumnsStep.axaml (ADM.12 generalised; EquipmentImport and AccountImport use it) |
| 18 | Analytics workspace with pluggable panels | EQM.18, FUP.14, QC.17, SUI.05, SUI.06, RES.12, BRD.16, DOS.10 | EQM (1) | `DashboardCharts`, `DataChartView` | Models/Analytics/AnalyticsPanels.cs (IAnalyticsPanel, AnalyticsPanel, AnalyticsCard), AnalyticsWorkspaceViewModel, Views/Shared/AnalyticsWorkspaceView (EQM) |
| 19 | Map / floor view of sites and units | EQM.17, SWS.17, SHD.17, SHD.18, SPH.19 | existing | `SiteMap`, `FloorMaps`, `FloorMapCanvas`, `RoomFloorPlan` | |
| 20 | Time entries (timer per test / section / visit) | TST.03, SHL.13, SUI.16, DSH.13, SMD.13 | TST (2) | `VisitTravel` | Models/TimeEntries.cs (TimeEntries, TimeTracker; synced TimeEntries; owner calls DeleteFor) |
| 21 | Instrument correction factors and calibrated range | TEQ.03, TEQ.09, TST.07, DOS.12, DOS.17 | TEQ (2); TST after TEQ | `TestInstrument`, `InstrumentCalibrations` | Models/Testing/InstrumentCorrections.cs (InstrumentCorrections.Apply, RangeProblems; CalibratedRange.Check/Covers) (TEQ) |
| 22 | Formula / pass-fail evaluation trace | TST.09, SUI.07, SUI.01 | TST (2) | formula engine `Models/Testing/Suites/Formulas` | Models/Testing/Suites/Formulas/FormulaTrace.cs (FormulaTrace.Explain; SuiteTestEvaluator.ScopeFor) |
| 23 | Document page reference (document + page) and citations | RES.10, RES.18, SUI.03, SUI.04, QC.13, TST.17, CBT.12 | RES (3); **SUI starts after RES merges** | `DocumentIndex`, `DocumentReaders`, `ReferenceUsage` | Models/Documents/DocumentReference.cs (token doc:{uid}#p{n}), DocumentCitations.cs (Cite/UsedBy; CitationOwnerKinds), DocumentBookmarks.cs; ViewModels/DocumentOpener.OpenAsync |
| 24 | Offline pack (cache a site's data and files before travel) | SWS.20, RES.17, CBT.18, SET.18 prefetch, SHL.16 | SWS (4); RES.17 and CBT.18 add providers after SWS.20 merges | sync attachment cache, `AssetBackupService` | Services/OfflinePack/OfflinePacks.cs (IOfflinePackProvider, Register, PrepareAsync); SiteOfflinePackProviders.cs |
| 25 | Image difference and blink compare | DCM.03, DCM.11, SRD.18 | DCM (3) | `DicomImageCanvas` | Models/Imaging/ImageDifference.cs (ImageDifference, ImageCompareMode, DifferenceStats), ViewModels/ImageCompareViewModel.cs (two ViewerPaneViewModels), Controls/DicomImageCanvas.Compare.cs |
| 26 | Change feed since a time (what changed since X) | DSH.03, RPT.13, SWS.06, MSG.01 | DSH (5) builds the feed; RPT.13 uses report data only | `AuditLog` | Models/Audit/ChangeFeed.cs (Read(records, from, until, limit)) by SWS; DSH builds the UI on it |
| 27 | QR labels and record links | QC.18, RPT.04, TEQ.17 | existing | `RecordLinks`, `QrCodes`, `LabelSheetService` (USB scanner types into Ctrl+K search) | |
| 28 | Peer review / approval steps | TST.15, SUI.13, BRD.18 | existing | `TestReviews` (D306) | |
| 29 | Global search providers | MSG.09, SHL.08, SHL.09, CBT.13, SHL.20 | existing | `Models/GlobalSearch`, `SearchActions` | SHL.20: Models/AskOlympus.cs (AskOlympus, AskFilter, AskUnit; SearchIndex.Units, SearchHit.Ask) |
| 30 | Dictation | MSG.17, TST.11 | existing voice entry of the testing dialog | | |
| 31 | Calendar export / feed | BRD.19 one-way feed | existing | `IcsWriter`, `CalendarExport` | |
| 32 | PDF output (packs, sheets, books) | FUP.09, SWS.01, SWS.18, RES.16, SUI.17, CBT.17, SMD.19, DCM.18, SHD.14, SHD.15 | existing | QuestPDF services, `AnnualSiteSummaryService`, `RegulatoryPack` | |
| 33 | Client-visible items and client writes (D305 allow-list; Zack approved) | QC.14, BRD.17, MSG.04, RES.14 | per area | `ClientAccess`, `SyncSchema` client filters | |
| 34 | Claude assistant (Claude API client, key per computer, privacy scrub, rule fallback) | RES.06, SHL.20 (any later AI idea) | W6 AI (6) | `ClaudeSpecReader` (RES.06 first release), `IDeviceSecrets` | Services/Assistant/ClaudeClient.cs (ClaudeClient.AskAsync/Save/HasKey, ClaudeApiException; Store and Handler for tests), Services/Assistant/AssistantPrivacy.cs (Scrub), Services/Assistant/AskOlympusReader.cs (W6 AI) |
| 35 | Screen recording to a local video (LibVLC) | SMD.17 | W6 devices | `VideoEngine` | Services/Recording/ScreenRecording.cs (IScreenRecorder, ScreenRecordingPlan, ScreenRegion), LibVlcScreenRecorder.cs |
| 40 | List tools: copy a list as a table, sort levels, column filters from the header, print a list, statistics bar, fill down and series (QOL Q3, Q51-Q54, Q4) | Q3, Q4, Q51, Q52, Q53, Q54; every list that is a `TreeDataGrid` gets them from the global style | QOL A2 | `CsvWriter` (cell guard), `FilterBarState`, `ExportService.SaveAsync`, `ReportLetterhead` | `Controls/ListTools*.cs` (attached behaviour, on for every grid by the `TreeDataGrid` style), `ListGridAdapter`, `ListHeader`, `ListStatsBar`; `Models/Lists/` (`ListSnapshot`, `ListClipboardText`, `ListStatistics`, `MultiSort`, `ColumnFilters`, `FillSeries`, `IListSnapshotSource`, `ListSource<T>`); `Services/ListPdfService.cs`. A list that is not a grid gives its columns with `ListTools.Source`. |
| 36 | Reading entry: sums, typed units and the wrong-unit question on any reading box | QoL Q1, Q7 (Data Entry, QC, testing dialog) | QoL A1 | `MeasurementUnits`, `TestFormat.TryParse`, `NumberText` | Services/ReadingEntry.cs (Read, Suspect), ReadingExpression.cs, IReadingEntrySource.cs; Controls/ReadingEntryBox.cs (style on TextBox.Reading/PageCell/QcValue) |
| 37 | Dates in plain words in every date field | QoL Q2 | QoL A1 | `Controls/DateField` | Services/DateWords.cs; DateField.ParseAny/Understood |
| 38 | App-wide wait timers with a shell chip, notice and chime | QoL Q56 (SMD, TST may start timers) | QoL A1 | `UserNotices`, `SimMedAlarmSound`, `WavPlayer` | Services/WaitTimers.cs (WaitTimers.Current, WaitDuration, WaitTimerChime) |
| 39 | Read text aloud with the room voice (never downloads it) | QoL Q49 | QoL A1 | `KokoroScannerVoice`, `ScannerVoiceModel` | Services/ReadAloud.cs (ReadAloud.Current) |
| 49 | Snooze on any bell item (until tomorrow, Monday, or until it changes) | QoL Q9 (any later notice kind gets it free) | QoL B1 | `NotificationCentreViewModel`, `NotificationReads` | ViewModels/Notifications/NotificationSnooze.cs; `SnoozeMark` in NotificationUserState |
| 50 | Own-account synced rows (owner UserID, private, staff only) with a service write check | QoL Q8, Q22, Q34 | QoL B1 | `CbtSaved`, `AccountPreferences` | Olympus.SyncService/Sync/OwnRowsWriteCheck.cs (Covers, Allows, MayDelete); SyncSchema `owner:` + `privateRows:` |
| 51 | Remind Me… dialog for any record | QoL Q8 (units, sites, tests, follow-ups, documents, Boards tasks, Equipment Register) | QoL B1 | `RecordLinks`, `DashboardDestination.Hub`, `DateWords` | ViewModels/RemindMeViewModel.cs (Open), Views/RemindMeView.axaml, Models/Reminders.cs (UidOf, Resolve) |
| 52 | Send later queue (message or email at a UTC time, service sends it, one PDF or CSV file in the row) | QoL Q34, Q80 | QoL B1 | the D330 email bridge, `MailJob` | Models/ScheduledSends.cs (AddMessage, AddEmail, RunDue); Olympus.SyncService/Mail/ScheduledSendService.cs; MailBridgeService.SendScheduledAsync; Contracts/ScheduledAttachments.cs; ViewModels/ScheduleExportViewModel.cs (the Schedule dialog) |
| 53 | One-line practice notice bar with per-account Got it | QoL Q83 | QoL B1 | `SuiteSeedBanner` | Models/PracticeNotices.cs, ViewModels/PracticeNoticeBannerViewModel.cs, Views/PracticeNoticeBanner.axaml |
| 54 | Read a few columns of many rows in SQL (no payload loaded) | Send later pass, queued-bytes cap (QoL Q34, Q80) | QoL B1 | `IRowStore.LiveRows`, `IRowWriter.Children` | Olympus.SyncService/Data/IRowStore.cs (RowStub, LiveStubs, ChildStubs), SqliteRowStore.cs (Stubs) |
| 41 | Export filing: folder and file name patterns, no Save dialog, Saved toast | QoL Q17 (every export) | QoL A3 | `ExportService`, `PageViewHelpers.SaveFileAsync` | Services/ExportNaming.cs (ExportContext, Build), ExportFiling.cs (ExportOptions, Plan), UserNotices.FileSaved |
| 42 | Drag a file out of Olympus | QoL Q18 (attachment lists) | QoL A3 | none | Controls/FileDragOut.cs (Source), Services/DragOutFiles.cs (IDragFileSource) |
| 43 | Password-protect a PDF (AES-256) | QoL Q89 (email; save later) | QoL A3 | QuestPDF `DocumentOperation` | Services/PdfPassword.cs (Protect, IsLocked) |
| 44 | Paste a screenshot as an attachment | QoL Q5 | QoL A3 | none | Controls/PasteImage.cs (Command), Services/PastedImages.cs |
| 45 | Mark up a photo attachment into a new attachment | QoL Q20 | QoL A3 | `KeyImageMarkupViewModel` | ViewModels/AttachmentMarkup.cs (Open, CanMark) |
| 46 | Text shortcuts in multi-line boxes (;word) | QoL Q61 | QoL A3 | `ReportSnippets` | Services/TextShortcuts.cs, Controls/TextShortcutsBehavior.cs (global style on TextBox[AcceptsReturn=True]) |
| 47 | Physics term hints on read-only text | QoL Q60 | QoL A3 | `CbtNavigator` | Glossary/PhysicsTerms.json, Services/PhysicsTerms.cs, Controls/TermHints.cs (IsEnabled) |
| 48 | Spell check with a physics dictionary | QoL Q25 | QoL A3 | none | Services/SpellChecking.cs (SpellCheck, ISpellEngine), Controls/SpellCheckBehavior.cs, Glossary/SpellWords.txt |
| 55 | Booking warnings: holidays, time off, site hours and closed days before a visit is booked; shaded days | QoL Q14, Q35 (every dialog that books a visit) | QoL B2 | `SiteAccess`, `QcClosedDays` | Models/Planning/BookingWarnings.cs (Booking, BookingWarnings, PlanningDays), SiteHours.cs; ViewModels/Planning/BookingGuard.cs (Run, BookingCheck) |
| 56 | Cover for a colleague, resolved when a list is read | QoL Q16 (every "my" list) | QoL B2 | none | Models/Planning/WorkCover.cs (WorkCoverStore.For, CoverSet.MarkFor); CalendarTaskRepository.CoveredTasks |
| 57 | Reschedule a person's day with preview, one undo and site drafts | QoL Q15, Q67 | QoL B2 | `UndoOffers` | Models/Planning/DayReschedule.cs; ViewModels/Planning/RescheduleDayViewModel.cs (Show) |
| 58 | Directions to a site in a map app or on the phone | QoL Q66 | QoL B2 | phone link | Models/Planning/DirectionLinks.cs; ViewModels/Planning/DirectionsViewModel.cs (Show) |
| 59 | Weather on a day at a place (rounded, quiet offline) | QoL Q67 | QoL B2 | — | Services/Planning/ForecastService.cs (ForApp, ForDayAsync; US National Weather Service), WeatherGov.cs, Models/Planning/DayForecast.cs |
| 60 | When a photo was taken (EXIF of JPEG, PNG, WebP, HEIC), read before its metadata is removed | QoL Q19 | QoL C1 | `ImageMetadata` clean-up on attach | Services/Imaging/PhotoTime.cs |
| 61 | Drop photos or a folder of photos on a view | QoL Q19 (survey, past visit, Sort Photos) | QoL C1 | none | Views/PhotoDrop.cs |
| 62 | Physics calculators as pure functions with typed fields | QoL Q12 (any reading box or training page) | QoL C1 | `MeasurementUnits` | Services/PhysicsCalculator.cs, ViewModels/PhysicsCalculators.cs, Views/Shared/CalculatorsDrawer.axaml |
| 63 | Software, detector and tube serial of a DICOM file, with a field per make | QoL Q13 | QoL C1 | fo-dicom | Services/Dicom/DevicePartTags.cs, Models/Imaging/PartChanges.cs |
| 64 | Uncertainty of any suite result (move the readings, work out again, combine) | QoL Q40 (reports, trends later) | QoL C1 | `SuiteTestEvaluator`, `SuiteDependencyGraph` | Models/Testing/Suites/Formulas/MeasurementUncertainty.cs, Models/Testing/ResultUncertainty.cs, Models/Testing/CalibrationUncertainty.cs |
| 65 | Read an .xlsx sheet into a table (no package; limits on size, rows, unpacked bytes) | QoL Q37 (any spreadsheet import) | QoL C2 | `CsvReader`, `CsvMapping` | Services/XlsxReader.cs, Models/Testing/PastResults/PastResultFile.cs |
| 66 | Store results of tests not done in Olympus, marked everywhere, with undo | QoL Q37, Q38 | QoL C2 | `UnitTrends`, `ReportContextBuilder` | Models/Testing/PastResults/ (PastResultPlanner, PastResultImports), ViewModels/PastResults/PastResultPreviewViewModel.cs, Services/Reporting/Blocks/ImportedMarks.cs |
| 67 | Text of each page of a PDF with a page limit; a scan is said in plain words | QoL Q38 | QoL C2 | `PdfText` (RES.06) | Services/PdfText.cs (PageTexts with maxPages), Services/ProviderReportFile.cs |
| 70 | Tag filter chip for any list of sites or units | QoL Q70 (register, QC, Shielding, Dosimetry, Boards, Follow-ups; any later list) | QoL D1 | `RecordTags`, `FilterBar` | ViewModels/TagFilter.cs, Models/Records/SiteUnitTags.cs |
| 71 | Label stock: sheets and rolls with their real sizes | QoL Q26 (any later printed label) | QoL D1 | `LabelSheetService` | Services/LabelStock.cs, Services/LabelStockStore.cs |
| 72 | Records in use: one SQL condition that leaves out archived sites and merged records | QoL Q72, Q75 (every list of sites, units or their records) | QoL D1 | `SyncSchema` | Data/MergedLinks.cs, LiveRecords |
| 73 | What's New entries | QoL Q24 (each release) | QoL D1 | `SearchActions.Pages` | WhatsNew/whats-new.json, Models/Help/WhatsNew.cs |
| 74 | Site group filter: a group stands for every site in it and below it | Q31 (every list with sites) | QoL site groups | `FilterBarState` | ViewModels/SiteGroupFilter.cs (chip), ViewModels/SiteGroupChoice.cs with Views/Shared/SiteGroupBox (no filter bar), Models/HealthSystemTree.cs |
| 75 | Hold a client account to a modality limit (service filter from the catalogue, app filter) | QoL Q77 (any new client-visible table) | QoL D2 | `ClientScopes`, `ClientAccess` | Olympus.SyncService/Sync/ClientAreaFilter.cs, Olympus.Sync.Contracts/ClientAreas.cs, Models/ClientAccess.Area.cs |
| 76 | Keep named columns when a push was made on an old row | QoL Q76, Q77 (any state an offline edit must not undo) | QoL D2 | `PushService` | Olympus.SyncService/Sync/KeptColumns.cs |
| 77 | Draft an email with photos (JPEG without camera notes, patient-data check, photo PDF for Send later) | QoL Q90 | QoL D2 | `LetterDrafts`, `ScheduledSends` (52) | Services/ServiceDeskEmail.cs, ViewModels/ServiceDeskEmailing.cs |
| 78 | Receipt or document photo: turned upright, smaller, no metadata, and one check that the app and the sync service share | QoL Q47 (any later photo of a paper) | QoL D3 | `ImageMetadata` | Services/Imaging/ReceiptPhoto.cs (From), Olympus.Sync.Contracts/ReceiptRules.cs (Problem) |
| 79 | Money: decimal amounts, rounding per line, currency and tax of the practice, and who sees prices | QoL Q30, Q92, Q93 (any later price) | QoL D3 | none | Olympus.Sync.Contracts/MoneyMath.cs, Models/Money/MoneySettings.cs (MoneyText, PriceAccess) |
| 80 | Badge right: a per-site read right for confidential rows, given by an administrator | QoL Q45 (later: any private staff row that a physicist reads by site) | QoL D4 | `OwnRowsWriteCheck` (own rows) | Models/Compliance/BadgeReaders.cs, Olympus.SyncService/Sync/ComplianceReadCheck.cs |
| 81 | State and done columns that only move forward (service and Use This Version share one rule) | QoL Q43, Q45, Q95, Q96 | QoL D4 | `KeptColumns`, `MoneyWriteCheck.KeepMarks` | Olympus.Sync.Contracts/ComplianceStateRules.cs |
| 82 | Ask Yes or No before a delete in a compliance list | QoL Q45 | QoL D4 | none | ViewModels/Compliance/ComplianceTabViewModel.cs (Ask, DeleteQuestion) |
| 83 | Fill a PDF form (AcroForm) from named values; never sent | QoL Q50 | QoL D4 | none | Services/StateFormFiller.cs (PDFsharp), Models/Compliance/StateFormData.cs |
| 84 | Strip camera data (EXIF) from a JPEG when attached to a record | QoL Q42 | QoL D4 | none | Models/ImageMetadata.cs |

## Order changes made for reuse

- QC.10 (QC history import) waits for block 17 from EQM; the lead hands it to QC wave follow-up.
- SUI starts after RES merges (block 23).
- RES.17, CBT.18, SET.18 prefetch and SHL.16 come after SWS.20 (block 24).
- TEQ.07 is BRD.04's packing list shown on the Test Equipment page.
- TST runs after TEQ (blocks 21, 22).
