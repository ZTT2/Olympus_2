# Handoff: build the 348 picked improvement ideas

Keep this file current. Any agent that continues this work reads it first, then updates it after every
merge or status change (commit it to `master`, docs-only, no build needed).

## 1. What this is

- On 2026-12-11 Zack picked 348 of the 477 ideas in the "Olympus improvement ideas" artifact
  (https://claude.ai/artifact/MyT9az3LPX2keoy9CzhxkD). The ids are in `picked-ids.txt`.
- The task is to build all of them. Each page area has a file `<CODE>.md` in this folder with the
  picked ideas, their descriptions and their HTML mock-ups (yellow dashed = the new part).
- **Shared building blocks** and their owners: `SHARED.md` (Zack asked for no duplicate code). Fill its "Built as" column at every merge.
- Workers follow `BRIEF-BUILD.md` (this folder). Paths in it are relative to the repo root.
- Project thread in Claude: "Build the picked improvement ideas" (Olympus project).

## 2. How the lead works

1. Start at most 4 workers at a time, one per page area, each in its own worktree
   (Claude Code: `Agent` with `isolation: "worktree"`, prompt = read `docs/ideas-build/BRIEF-BUILD.md`
   + the area file + the blocked ids for that area + the branch name `claude/ideas-<area>`).
2. When a worker reports, the lead reads its report, checks the diff (`git diff --stat`, targeted reads),
   then merges (Zack's standing rule: merge green work to master and push without asking):
   - `git fetch origin`, merge `origin/master` into the worker branch.
   - Renumber: `SyncSchema.Version` (next free number, keep the comment entries in order),
     `D-NEW-<AREA>` decision rows to the next free D number, version `<Version>` in
     `Olympus_2.csproj` + both strings in `Packaging/macOS/Info.plist`.
     **Version rule for this work:** each wave raises the minor once (first merge of a wave = x.(y+1).0,
     later merges of the same wave = patch +1).
   - Run `sync-security-reviewer` if the branch touched sync contracts, `SyncStore` or client sync code.
   - Final check (AGENTS.md §0a), merge into master (`--no-ff`), push, update §4 below.
3. Workers do not bump versions or D numbers, do not merge, do not edit `docs/backlog.md`.

## 3. Zack's answers (2026-12-11)

| # | Question | Answer |
|---|---|---|
| 1 | Email (MSG.20 bridge, SET.03 email channel) | **Lead decided (Zack: "most flexible and performant"): A, the sync service sends by SMTP and reads replies from one IMAP mailbox (settings in Administration), with "open a draft in the mail app" (mailto) as the fallback when no mail server is set** |
| 2 | Calendar sync (BRD.19) | **C: both Outlook / Microsoft 365 and Google.** Zack has no app registrations and the practice is not online yet: build the provider code behind config fields (client id, tenant), off until set, plus a one-way calendar feed that works with no registration. Walk Zack through registering when the sync server is online |
| 3 | AI (SHL.20, RES.06) | **B: Claude API with a key in Administration, with A (rule-based, no AI) as the fallback** when no key is set or the call fails |
| 4 | DICOM listener (DCM.19) | **In the desktop app, off by default** (AE title and port in Settings) |
| 5 | Roles (ADM.16) | **A: editable capabilities, the four access levels kept as presets** (approved access-rule change) |
| 6 | Client writes (BRD.17, MSG.04, RES.14) | **A: add them to the client-writes allow-list (D305)** |
| 7 | QR labels (QC.18) | **A: Olympus prints labels; USB scanner or Phone companion camera reads them** |
| 8 | Session recording (SMD.17) | **A: LibVLC records the monitor window and microphone** |

All questions are answered; nothing is blocked on Zack.
Wave 6 holds the items that needed these answers: BRD.17, BRD.19, QC.18, MSG.04, MSG.20, RES.06, RES.14,
SHL.20, DCM.19, ADM.16, SMD.17, RPT.19, SET.03 email part.

## 4. Status

| Wave | Area | Code | Branch | Status | Merged as |
|---|---|---|---|---|---|
| 1 | Boards | BRD | claude/ideas-boards | 15 built; BRD.14, BRD.18 not done; BRD.17, 19 wave 6 | 2.79.3 (a3f1adf3; fix 2.79.4 52ecf2ac), D313, SyncSchema 40 |
| 1 | Equipment Manager | EQM | claude/ideas-equipment | all 17 built | 2.79.1 (d4695287), SyncSchema 38 |
| 1 | Quality Control | QC | claude/ideas-qc | 14 built; QC.06, 13, 15 not done; QC.10 deferred; QC.18 wave 6 | 2.79.2 (348d527a), D312, SyncSchema 39 |
| 1 | Follow-ups | FUP | claude/ideas-followups | built; FUP.10 not done | 2.79.0 (7f10a4ce), D311, SyncSchema 37 |
| 2 | Test Equipment | TEQ | claude/ideas-test-equipment | 14 built; TEQ.07 deferred (reuse VisitPackingList) | 2.80.0, SyncSchema 41 |
| 2 | Testing dialog and Focus mode | TST | claude/ideas-testing | 13 built + TST.15 review mode; TST.07 deferred; TST.12, TST.17 not done; TST.15 inline comments not done | 2.81.0, D315, SyncSchema 43 |
| 2 | Shielding | SHD | claude/ideas-shielding | 11 built; SHD.03, 05, 12, 15, 17, 18, 19 not done | 2.80.1 (2937ea4f) |
| 2 | Dosimetry | DOS | claude/ideas-dosimetry | 14 built; DOS.12, 17 deferred (block 21 now on master) | 2.80.2, D314, SyncSchema 42 |
| 3 | DICOM Viewer | DCM | claude/ideas-dicom | DCM.01-06, 10-16, 18-20 built; DCM.07, 08, 09, 17 not done | 2.81.3, no schema change |
| 3 | Resources | RES | claude/ideas-resources | RES.01, 02, 04, 06, 09, 10, 14, 15, 16, 18 built; RES.05 partial; RES.03, 07, 08, 11, 12, 13 not done; RES.17 deferred | 2.81.2, D316, SyncSchema 44 |
| 3 | Test Suites | SUI | claude/ideas-test-suites | SUI.01-03, 05-12, 14-17 built; SUI.04, 13, 19 not done | 2.82.5, no schema change |
| 3 | Report Templates | RPT | claude/ideas-report-templates | RPT.01-08, 12-14, 16, 17 built (07 partial); RPT.09, 11, 15, 18 not done; RPT.19 in wave 6 | 2.81.4, D317, SyncSchema 45 |
| 4 | Site Workspace | SWS | claude/ideas-site-workspace | SWS.01-04, 06-10, 12-14, 16, 18, 20 built; SWS.17 not done (for DSH, RouteOrder ready) | 2.82.3, D320, SyncSchema 49 |
| 4 | Messages | MSG | claude/ideas-messages | MSG.01 (unit context part), 02, 03, 05-09, 11-13, 15-17 built; MSG.04, MSG.20 wave 6 | 2.82.1, D319, SyncSchema 47 |
| 4 | Sim Physics + SRD.18 | SPH, SRD | claude/ideas-sim-physics | SPH.01, 03-09, 11, 13, 15-17, 19 built; SPH.02, 10, 16 partial; SRD.18 to wave 6 (block 25 now on master) | 2.82.0, D318, SyncSchema 46 |
| 4 | Sim Med | SMD | claude/ideas-sim-med | SMD.01-14, 18, 19 built; SMD.15 partial; SMD.16 blocked; SMD.17 wave 6 | 2.82.6, no schema change |
| 4 | CBT | CBT | claude/ideas-cbt | CBT.05-08, 10-15, 17 built; CBT.18 deferred (block 24 now on master) | 2.82.4, D321, SyncSchema 50 |
| 5 | Settings | SET | claude/ideas-settings | SET.01-04, 06, 07, 10, 11, 14-16, 18, 20 built; SET.09 not built; SET.05 blocked (synced sign-in table and server sign-out); SET.17 + SET.03 email wave 6 | 2.83.1, no schema change |
| 5 | Shell, sidebar and sign-in | SHL | claude/ideas-shell | SHL.01, 05-09, 12, 13, 15, 16 built; SHL.02 blocked (live presence needs a new sync channel); SHL.01 follow-up kind needs a schema change; SHL.20 wave 6 | 2.83.0, no schema change |
| 5 | Administration | ADM | claude/ideas-administration | ADM.01-10, 12-15 built (ADM.08: MQSA + ACR only, state values need Zack); ADM.11, 19 not done; ADM.16 wave 6; sync review fixed (service enforces suspension and ActiveUntil, per-account import passwords, local-only push refused) | 2.83.3, D322, SyncSchema 53 |
| 5 | Dashboard | DSH | claude/ideas-dashboard | DSH.01-06, 08, 12-16, 20 built, plus Zack's calendar add path and right-click menu; SWS.17 route planning not done; MQSA interval 14 months needs Zack's check | 2.84.0, no schema change |
| 6 | Items that waited on answers | see §3 | | waiting | |

## 5. Per-area notes (blocked, skipped, follow-ups)

Add a line per area when its worker reports: ids built, ids that existed, ids blocked or left, and why.

- **FUP:** FUP.10 review meeting mode not done (time) → give to a later worker. Partial: FUP.01 severity defaults only (no per-site setting); FUP.08 impact not on unit pages; FUP.11 move by menu, no drag. Later (sync review, LOW): validate staff pushes to RecordAttachments in ClientWrites/PushService; tie attachments to the record lock before testing/QC reuse them on signed records; test that client pulls never get RecordAttachments or the hidden TestIssues columns.
- **EQM:** all built. EQM.10/11 extended existing import/replacement. Block #17 (import) NOT made generic: EquipmentImport stays the base; QC.10/SHD.13/ADM.12 must generalise it. EQM.02 heat cell uses own HeatCell styles. Insights panels shown are not saved with the view. Needs a visual check (no screenshots taken).
- **QC:** not done (time): QC.06 checklist library with versions (use VersionedStore), QC.13 procedure cards (use RecordAttachments for the photo), QC.15 QC trend beside annual results. QC.10 waits on a generic import (block 17). QC.03 notice goes to all staff (no physicist per unit in the model). QC.07 repeat is inferred (same check, same day, after a fail). QC.12 digest = PDF + weekly bell, email later. Later: sync tests that a client push to QcHolds is refused and a client pulls only its own sites' holds; screenshot review of the new flyouts, heat-map tab, Daily QC hold callout.
- **BRD:** not done (time): BRD.14 timeline view by physician, BRD.18 visit-to-report pipeline. BRD.16 is a Flow… dialog in the ⋯ menu, not a tab. BRD.15 rules: fixed triggers (card enters column, task completed) and actions (add task, add label, clear Blocked), run in the move transaction, never chain. BlockedReasons now reads WaitingReasons (lead). Route distances are great-circle × 1.3 (no map service). Needs a screenshot review.
- **Sync review of BRD + EQM (2026-12-11):** no client read/write of new data. Fixed in 2.79.4: TaskBoardRules is administrator-only on the service; invalid pulled rules are skipped. **Open (MEDIUM):** RecordComments has no author rule on the service (a physicist push can write in another name, edit or delete others' comments): add a StaffMessageCheck-style rule + RecordCommentWritesTests. Open (LOW): private comments sync in clear (choose localOnlyRows or label as hidden-not-confidential); TaskTemplates delete is not admin-only on the service; pin the new clientHidden columns in SyncSchemaTests.
- **TEQ:** TEQ.13 per-site totals not built (instruments have no site). TEQ.07 now possible: show VisitPackingList on Test Equipment. Also built a generic attachments tab ViewModels/RecordAttachmentListViewModel.cs + Views/RecordAttachmentList.axaml (use it for block 1 UIs). No screenshots.
- **Sync review of TEQ:** fixed in 2.80.0: SourceLicenceLimits natural key Nuclide + update in place; InstrumentLogEntry in AuditEntities; licence-limit audit names the nuclide in the field; pairing audit records the partner label, not a local ID. Open (LOW): pairing symmetry after concurrent pulls; InstrumentLogEntries updates should be refused on the service (insert/delete only); add sync tests that clients cannot pull/push InstrumentLogEntries or SourceLicenceLimits.
- **SHD:** not done (time): SHD.03 wall assembly library, SHD.05 assumptions vs actual use, SHD.12 scan lane (use RecordAttachments), SHD.15 state filing pack, SHD.17 rooms from Floor maps, SHD.18 dose heat map, SHD.19 3D preview. **Debt:** SHD.02 revision compare was built as its own ShieldingRevisionCompare instead of CompareTable (#5): fold it into CompareTable. No schema change; Floorplan.ScaleSet in FloorplanData JSON only when true.
- **SMD:** SMD.15 observer view is a read-only panel in the patient monitor window; the phone version needs a network listener. SMD.16 blocked: scenarios have no link to CBT readings or Sim Rad studies (schema change; its import would write CBT rows). New run data lives in the run event-log JSON, new scenario fields in the scenario JSON (nullable). Audio playback moved to Services/WavPlayer.cs. Rotation time entries for staff only.
- **SUI:** SUI.04 coverage matrix and SUI.19 starter packs built on claude/sui-coverage-packs (D-NEW-SUICOV, SyncSchema 63): requirement dataset 2026.12-1 is a draft until a physicist verifies it (TG-151 lines, TG-198 DOI and field-strength choices to check). Whichever of this branch and the SyncSchema 62 branch merges second takes the next number above master's. SUI.13 done (D331). New optional suite-test JSON keys minutes, testCases, library (written only when set; an older app's strict import may refuse an exported file with them). SUI.03 cites at test level only (not per limit).
- **CBT:** CBT.18 offline: register a provider with OfflinePacks (block 24). Trainee saved items, notes and questions stay local (the service accepts trainee pushes only for trainee tables, as CbtProgress): needs an access-rule decision (ask Zack in wave 6). RecordComments: trainees may comment and keep private notes on CbtNode only.
- **SWS:** Block 24 offline pack: Services/OfflinePack/OfflinePacks.cs (IOfflinePackProvider, OfflinePacks.Register/PrepareAsync/Last), default providers in SiteOfflinePackProviders.cs; result per computer in AppSettings key OfflinePack.Site.<id> (local). RES.17, CBT.18, SET.18, SHL.16 now unblocked: each registers a provider. Change feed for DSH: Models/Audit/ChangeFeed.cs (Read(records|null, from, until, limit)); MSG.01 feed part can use it. SWS.17 site map with route planning not done (DSH area; RouteOrder ready). Later LOW: SiteAccess/SiteTestRules saves delete+insert (new Uids; duplicates after two offline saves): update in place or natural key.
- **MSG:** MSG.01 change-feed part waits for block 26 (DSH). New generic parts: Services/Dictation.cs (testing dialog voice could move onto it), Services/ImageMarkup.cs + Controls/MarkupCanvas.cs, Models/Messages/MessageTriage.cs, ConversationLinks.cs. Local-only marks (drafts, flags, unread, mute) in messages.json. Later: Boards task sheet has no Open conversation button (ConversationLinks.KeyForTask ready); no test for the MSG.16 receipt flow. Sync review: no HIGH. Open LOW: no service tests for Notice/TaskID/TeamChannels boundaries; TeamChannels creator not forced by StaffMessageCheck; SendArrivalNotice TaskID link not audited; Confirm Receipt and CreateTask not one transaction; DeleteTask leaves Conversations.TaskID and ClientRequests.TaskID set.
- **Flaky tests under parallel load:** BackupAndLogTests.Reading_the_database_after_the_last_backup_makes_no_exit_backup, WalkthroughEditorTests caption test, UiStyleServiceTests.No_style_moves_a_control_on_any_page. All pass alone; rerun.
- **SPH:** Partial: SPH.02 QC bench is its own tab, not inside the real testing dialog; SPH.10 competency sign-off works but is not shown beside supervised trainee testing; SPH.16 machine part is a drawn schematic (no component pictures). SRD.18 deferred: use ImageCompareViewModel (block 25). "Drill" is in Overloaded words. Sync review fix (2.82.2, SyncSchema 48): Olympus.Sync.Contracts/TrainingWrites.cs + Olympus.SyncService/Sync/TrainingWriteCheck.cs. Sign-offs: physician/admin only, signer = pushing account, SignedBy set by the service, not self, append-only, delete admin-only. Drill results: own rows only, insert only. Trainees push/pull own drill results and flashcards (owner UserID). Sign-off and case audits mapped. TrainingCases still writable by any staff. Re-review open: MEDIUM any physicist can delete another account's drill results and flashcards (AccessRules.cs:79; give them the sign-off delete rule). LOW: service should set SignedAt and refuse a second live sign-off per UserID+Competency; drill results are trainee-reported (record in D318); add the training tables to PushService SkipOnDeletedParent.
- **RPT:** RPT.07 shared texts: block, picker, freeze on publish and thaw on new draft are done; no screen to edit shared texts yet (ReportSnippets.Save/Delete unused by UI). RPT.01 Contents block: bookmarks via QuestPDF semantic headings, no test that the PDF has an outline. Not done: RPT.09 sample scenarios side by side (use CompareTable #5), RPT.11 reference PDF under the canvas, RPT.15 batch check of recent sessions, RPT.18 dose report and annual summary under templates. RPT.19 interactive client report is wave 6. Later: no database test for ReportSnippets save/publish/freeze. Sync review fixes (2.81.5): publish refuses a Shared Text block whose shared text is missing (R621); the verification code also covers credentials, overall result and notes, and no longer shifts with the time zone. Open LOW: ReportSnippets reach clients (all rows; could be staff only now that published versions freeze text); snippet audit lacks old/new text; report link kind is case-sensitive; no RecordLinks.Resolve tests for Report links.
- **DCM:** Not done: DCM.07 tile sparklines (no per-tile reading history yet), DCM.08, DCM.09, DCM.17. DCM.15 compares with DRLs only, not the unit's CT protocol values. DCM.20 ACR worksheet field lists (Accreditation/acr-*-worksheet.json) were written by the agent: Zack should check them against the current ACR forms. Listener (DCM.19) off by default, settings in Settings › This computer (local file dicom-listener.json). Later: Stop waits up to 5 s for fo-dicom to free the port; worksheet has no CTDIvol field; NPS baseline is session-only.
- **RES sync fix (87928de1):** Resources.SharedWithClients is now the client row filter (clients pull only shared documents and their files). Residual MEDIUM: a client of site A also pulls a document shared only with site B (row filter has no reverse link term). Open LOW: ResourcePins has no owner and syncs Recent rows; no natural keys on ResourceShares/ResourcePins/ReferenceSoftwareVersions (RowDerivation.NaturalKey reads link columns as empty); no service behaviour tests for ResourceShares pull/push.
- **TST sync fix (89622376):** RoomConditions counts in the peer-review hash when set. Open LOW: TimeEntries.DeleteFor quotes the table name; clamp pulled Seconds to MaxSeconds in TypicalMinutes.
- **RES:** RES.05 field sources: storage and stamping done, no Field Sources dialog or pills yet. Not done: RES.03 collections (tables ResourceCollections/Items exist, no UI), RES.07 bulk edit (use UndoJournal/BulkEdit #4), RES.08 merge, RES.11 private notes, RES.12 suggestions, RES.13 software versions (table ReferenceSoftwareVersions exists, no UI). RES.17 waits for block #24. Claude API key lives in DatabaseEncryption.Device secrets (Admin › Security › Claude API); RES.06 falls back to rules. ResourceShares: clients read their own sites' rows (Client Report Viewer › Documents tab).
- **TST:** TST.07 deferred (use InstrumentCorrections, block 21, now on master). TST.12 shared bench over the Phone companion not done (L). TST.17 trainee guidance overlay not done: needs guidance fields in Test Suites and a supervisor sign-off (access-rule change; ask Zack). TST.15 inline comments pinned to a test not done: use RecordComments (block 2, on master). Complete, Ctrl+Enter and Focus mode last step now run FinishCommand (marginal-result question + follow-up preview). Review flags and attempts are reserved InputData keys (:reviewFlag, :attempts). Test photos are RecordAttachments on TestSessions named testId~file.
- **Version trap:** after a version sed, check it with grep -o "<Version>[^<]*" Olympus_2.csproj. From 2.81.1 to 2.82.3 the bumps did not land (strings stayed 2.81.0) until c5c0cf0c set 2.82.4.
- **SWS review:** fixed in 2.82.7 (SyncSchema 51): natural keys SiteTestRules (SiteID, Modality) and SiteAccess (SiteID), in-place saves, RowDerivation.NaturalKey now compares link columns by Uid. Later: a server Duplicate on these tables shows a "rename" conflict with nothing to rename; the client needs a take-over-server-row path.
- **CBT review:** fixed in 2.82.8 (SyncSchema 52): private RecordComments pulled only by the author (PrivateRows), RecordCommentWriteCheck, CbtWriteCheck (text versions insert-only, CbtSaved own rows), natural keys, trainee rows kept local, audit names. Later: back-fill OwnerUid/ParentUid/NaturalKey for rows stored before v51; forged SavedBy possible in CbtTextVersions; trainee CbtProgress refused and trainee CBT questions never reach staff (needs Zack's access-rule choice).
- **Later (test):** FollowUpEscalationTests "Open 41 days" mixes DateTime.UtcNow with DateTime.Today and fails near local midnight.
- **Drive D: failure (2026-12-12):** work moved to C:\Olympus\Olympus_2. Check every branch for NUL bytes before merging. Lost: SET.06 PIN unlock, ADM.08 interval presets (redo both).
- **Lead trap:** the RPT worker was started without its own worktree and wrote into the lead worktree; the lead now merges in .claude/worktrees/lead-merge (branch claude/lead-merge, pushed to master with HEAD:master).
- **DOS:** DOS.12, DOS.17 deferred (use InstrumentCorrections). Partial: DOS.11 per exam type only (no body-region override); DOS.15 compares CTDIvol/DLP with EU RP 185 paediatric DRLs, shows SSDE, no abdomen band; DOS.03 is a labelled estimate. **Debt:** DOS.04 has its own monthly medians: switch to TrendStatistics (#6); DOS.10 PDF only, not an analytics panel. DoseMonitoringStudies.PatientAgeYears/PatientWeightKg are local only (birth-date privacy). Later (sync LOW): natural keys for DoseSiteNotificationLevels (SiteID, ExamType) and DoseExamPresets (Name).
- **Worker base trap:** a worktree worker starts from **origin/master**, not the lead's local HEAD. Push the merge before starting a worker that needs it.

## 6. Traps

- Parallel worktree test runs can flake (shared temp files, sync timing): rerun the failing test alone.
- `.claude/hooks/build-data-guard.sh` blocks builds while any `Olympus*` process runs.
- Master was 2.78.1 (9589b3b2) when this started; SyncSchema.Version was 36; last decision D310.

## 7. Wave 6 progress (2026-12-12)

| Item | State | Merge |
|---|---|---|
| Bug: Approve/Return for tests and shielding designs | merged | 2.84.1 |
| Bug: Follow-ups Frequency layout loop; PageTabsSmokeTests (every page and tab) | merged | 2.84.2 |
| SHL.20 Ask Olympus, RES.06 on the shared Claude client (block 34) | merged | 2.85.0, D323 |
| QC.18 unit label scan (scanner only; phone camera not built), SMD.17 session recording (block 35); DCM.19 was already built (2.81.3) | merged | 2.85.1, D324 |
| BRD.17 visit answers, MSG.04 requested documents (client writes, sync review fixed); RES.14 already built in D316 | merged | 2.85.2, D325, SyncSchema 54 |
| Review modes "Who reviews": Self-approval / Peer review / Senior reviewers (Zack 2026-12-12, approved access-rule change) | merged with two sync passes | 2.85.3-2.85.4, D326, SyncSchema 55 |
| MSG.20 + SET.03 email (SMTP/IMAP on the service, verified replies only, mailto fallback) | merged | 2.85.8, D330, SyncSchema 58 |
| BRD.19 calendars (ICS feed + Graph/Google behind config; docs/calendar-registration.md) | merged | 2.85.6, D328, SyncSchema 56 |
| RPT.19 interactive report | merged | 2.85.5, D327 |
| ADM.16 permissions (per physicist account; levels are presets) | merged | 2.85.7, D329, SyncSchema 57 |
| Leftovers 1: SET.17, SET.09, ADM.11, SUI.13 (sync review fixed); skipped SUI.04, SUI.19 (need Zack's ACR/AAPM requirement content), ADM.19 (needs restore conflict rules) | merged | 2.85.9, D331, SyncSchema 59 |
| Leftovers 3: RES.03, 05, 07, 08, 11, 12, 13, 17; DCM.07, 08, 09, 17; SRD.18; RPT.09, 11, 15, 18; SPH.02, 10, 16; MSG.01 feed; CBT.18 (partial: RES.11 highlight text only, RES.03 tag filter overview only) | merged | 2.86.0, D332 |
| Leftovers 2: TST.07, TST.15, DOS.12, DOS.17, QC.06, QC.10, QC.13, QC.15, TEQ.07, FUP.10, BRD.14, BRD.18, SWS.17 (straight line x 1.3), SHD.03, 05, 12, 15 (one generic PDF), 17, 18; not done: TST.12 (needs live channel), TST.17 sign-off (needs Zack), SHD.15 state forms (need Zack), SHD.19 3D preview | merged | 2.86.1, SyncSchema 60 |
| CBT trainee pushes | asked Zack 2026-12-12 (recommended: own rows only) | |

Trap: ViewModels/HomeViewModel.cs sits at 797 of 800 lines (DebtRatchet No_long_files). Put new Home code in a partial.

### Open after wave 6 (2026-12-12)

- Zack decisions: CBT trainee pushes (asked; recommended own rows only); TST.17 supervisor sign-off rule; SUI.04 / SUI.19 requirement content; SHD.15 state forms; ADM.19 restore conflict rules.
- Not built: SHD.19 3D preview; TST.12; QC.18 phone camera; SMD.15 phone, SMD.16, SHL.02, SET.05 (blocked).
- Screenshot / UI review: none done for wave 6 screens (Permissions tab, Who reviews, Mail server card, held email, Calendar settings, Interactive report, Timeline, Visit Deliverables, packing list, scan lane, invite wizard).
- Sync LOW leftovers: FloorplanWall.Assembly dropped by older apps on draft push; imported QC records have no marker; no service tests for QcChecklists; Users admin-column last-write-wins vs owner edit (MEDIUM, pre-existing); raise MinimumAppVersion when the pilot starts (D331).
- Flakes seen: BackupAndLogTests exit backup (twice), SimMedRigTests, MrNoiseAndSwiTests, LoadTests, FollowUpEscalation midnight.
