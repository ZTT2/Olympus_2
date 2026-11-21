# Code review notes: Models and managers

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A04: `Models/Audit`, `Models/Boards`, `Models/Dosimetry`, `Models/Imaging`, `Models/Qc`, `Models/Shielding`

### A04-01 · BUG · P3 · SaveBoard leaves the caller's model pointing at rolled-back rows
- Where: `Models/Boards/TaskBoardManager.cs:209` (board.Id), `:252-258` (column.BoardId/SortOrder/Id)
- Evidence: `board.Id = (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");` and later `column.Id = (int)Db.ScalarLong(...)`
- Why it matters: SaveBoard assigns new ids onto the passed-in `TaskBoard`/`TaskBoardColumn` objects before `transaction.Commit()`. If SaveColumns throws afterwards (e.g. a DB error, or the "does not belong to the board" InvalidOperationException for a mixed set) the transaction rolls back but the object keeps the new ids. If the edit dialog stays open and the user presses Save again, `board.Id != 0` takes the UPDATE branch and fails with "That board no longer exists." (new board) or the new columns with a stale non-zero Id throw "does not belong".
- Direction: collect the assigned ids in locals and copy them onto the model only after `Commit()`.
- Confidence: medium (traced inside the file; did not check whether the calling view model re-clones the board per attempt).

### A04-02 · PERF · P3 · Every single-board read loads every column of every board
- Where: `Models/Boards/TaskBoardManager.cs:172`
- Evidence: `"SELECT ID, BoardID, Name, ColumnType, SortOrder, TaskLimit FROM TaskBoardColumns ORDER BY SortOrder, ID"` (no BoardID filter) used by `GetBoard`, `GetDefaultBoard` and `PlaceUnplacedTasks`
- Why it matters: reading one board by id pulls all columns of all boards (incl. closed boards) and discards the rest; small today but grows with boards.
- Direction: pass the board ids (or `BoardID IN (SELECT b.ID ... {where})`) to the column query.
- Confidence: high.

### A04-03 · PERF · P3 · DoseReports.ForSites runs one unit query per report
- Where: `Models/Dosimetry/DoseReports.cs:161-163`
- Evidence: `foreach (var report in reports) report.UnitIds = Db.Query(connection, "SELECT UnitID FROM DoseReportUnits WHERE ReportID = $r ORDER BY UnitID", ...)`
- Why it matters: N+1 queries; a dose-report list page with a few thousand reports issues thousands of statements on load.
- Direction: one `SELECT ReportID, UnitID FROM DoseReportUnits ORDER BY ReportID, UnitID` (or an `IN (...)` over the loaded ids), group into a dictionary, assign. `Get` can keep its single query.
- Confidence: high.

### A04-04 · BUG · P3 · DoseReports.Save does not check that an existing report or its units exist
- Where: `Models/Dosimetry/DoseReports.cs:97-100`, `:119-140`
- Evidence: the update branch does `UPDATE ... WHERE ID = $id` then unconditionally `INSERT INTO DoseReportUnits`; `before` is `default` when no row was read; the off-site check only counts existing `Units` rows with a different site.
- Why it matters: saving a report whose row was deleted on another installation (sync) updates 0 rows but re-inserts unit links (orphans) and writes an audit entry whose "before" values are null; unit ids that no longer exist pass the off-site check and are linked too.
- Direction: when `rows.Count == 0` throw "That report no longer exists" (as `TaskBoardManager.SaveBoard` does); compare `COUNT(*)` of matching units with `UnitIds.Distinct().Count()` on the report's site.
- Confidence: medium (traced in file; did not check whether sync prevents the delete/edit race).

### A04-05 · CONSISTENCY · P3 · Radiograph and fluoroscopy ESD are the same formula written twice
- Where: `Models/Dosimetry/DoseCalculator.cs:35-45` and `:52-62`
- Evidence: both are `rate * quantity * Math.Pow(reference / focusToSkin, 2) * backscatter` with the same five validations; `SkinDoseFromReferenceAirKermaMgy` (`:87-96`) repeats the same inverse-square + backscatter again.
- Why it matters: a future fix (e.g. a different validation rule) has to be made in three places.
- Direction: one private `InverseSquareDose(value, distanceRef, distanceSkin, bsf)` helper that does the checks and the product; keep the public named wrappers for readability.
- Confidence: high.

### A04-06 · BUG · P3 · SSDE conversion fit is applied outside the effective-diameter range it was derived for
- Where: `Models/Dosimetry/DoseCalculator.cs:111-122`
- Evidence: only `RequirePositive(effectiveDiameterCm)`; `a * Math.Exp(-b * effectiveDiameterCm) * ctdiVolMgy`
- Why it matters: the AAPM 204 exponential fit is tabulated for a limited range of effective diameters (roughly 8-38 cm for the 32 cm phantom); a typo such as 300 cm returns a tiny but plausible-looking SSDE instead of an error in a regulated report.
- Direction: reject (or flag) diameters outside the published range for each phantom.
- Confidence: low (range quoted from memory of the report, not verified here).

### A04-07 · BUG · P3 · Worksheet error messages lose the field name for most inputs
- Where: `Models/Dosimetry/DoseWorksheet.cs:218-221` (matching), `Models/Dosimetry/DoseCalculator.cs:35-62,87-96` (param names)
- Evidence: `fields.FirstOrDefault(f => e.ParamName is { } p && p.Contains(f.Key, StringComparison.OrdinalIgnoreCase))`
- Why it matters: the worksheet keys (`fsd`, `refDistance`, `kar`, `firp`, `esd`) are not substrings of the calculator parameter names (`focusToSkinCm`, `referenceDistanceCm`, `referenceAirKermaMgy`, `focusToReferencePointCm`, `entranceDoseMgy`). Entering 0 for the focus-to-skin distance therefore shows just "Enter a value greater than zero." with no hint which of five fields is wrong; only keys that happen to be substrings (`output`, `mas`, `rate`, `minutes`, `ctdi`, `length`, `ap`, `lat`, `fraction`, `table`) get a label.
- Direction: validate the worksheet's own fields before calling the calculator (positive, bsf >= 1, table 0-1) using `field.Label`, or give `DoseCalculator` guards an explicit label/key parameter and match on equality via a param-name-to-key dictionary.
- Confidence: high (traced by comparing the literal names; no test run).

### A04-08 · SPAGHETTI · P3 · DoseWorksheet.Calculate is a 115-line switch with string keys repeated from FieldsFor
- Where: `Models/Dosimetry/DoseWorksheet.cs:112-227` and `:50-110`
- Evidence: `values["output"]`, `values["refDistance"]`, ... in `Calculate` must match `new("output", ...)` literals in `FieldsFor`; only `ArgumentOutOfRangeException` is caught.
- Why it matters: renaming or removing a key in one place throws an uncaught `KeyNotFoundException` from the live editor, the PDF and the demo-data generator; the method also does parsing, validation, calculation, step-text and context in one body.
- Direction: make each method a small record/class (fields + `Compute(values)`), or at least constants for the keys shared by `FieldsFor` and `Calculate`, and split parsing from computing.
- Confidence: medium.

### A04-09 · BUG · P3 · CT worksheet silently skips SSDE when only one of AP/lateral is entered, and rounds the phantom size
- Where: `Models/Dosimetry/DoseWorksheet.cs:183-190`
- Evidence: `if (values.TryGetValue("ap", out var ap) && values.TryGetValue("lat", out var lat)) {... (int)Math.Round(ph) ...}`
- Why it matters: AP without lateral (or phantom without both) produces no SSDE and no message, so the report simply lacks the result; a phantom of "16.4" is accepted as 16 and echoed as "16" in the step text.
- Direction: treat ap/lat/phantom as an all-or-none group (return "Enter the lateral dimension for the SSDE" when partially filled) and require the phantom to be exactly 16 or 32.
- Confidence: high.

### A04-10 · BUG · P3 · Dose inputs are persisted as typed text and re-parsed with the current culture
- Where: `Models/Dosimetry/DoseWorksheet.cs:236-238`; stored via `Models/Dosimetry/DoseReports.cs:103` (`InputsJson`); re-parsed by `Services/DoseReportService.cs:26`
- Evidence: `double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, ...) || double.TryParse(text, ..., InvariantCulture, ...)`
- Why it matters: `Inputs` hold the raw strings the user typed. A report entered as "1,5" on a comma-decimal machine fails both parses on a dot-decimal machine (NumberStyles.Float has no thousands separator), so the PDF/recalculation of a synced report shows "'1,5' is not a number". The stored `Results` are invariant doubles and unaffected.
- Direction: normalise inputs to invariant text on save (parse with `TryNumber`, store `ToString("R", Invariant)`), or accept both separators in `TryNumber`.
- Confidence: low (did not check how the editor stores `Inputs` or whether sync crosses cultures).

### A04-11 · PERF · P2 · QC page load issues several connection opens and queries per check
- Where: `Models/Qc/QualityControl.cs:257-286` (`DueFor`), `:352-367` (`LastPerformed`, `RecordCount`); caller `ViewModels/QualityControlViewModels.cs:244-246`
- Evidence: per check: `LastPerformed(id)` + `RecordCount(...)` x2 (each `RecordCount` does `Db.Open()`), plus `ChecksFor` per unit and `OutOfLimit` per unit
- Why it matters: `ReadUnits` calls `DueFor` and `OutOfLimit` for every unit of the site, then `RecordsForSite` which already holds every record of the last four weeks. A site with 30 units x 5 checks = about 600 statements and 450 connection opens for one page load, although `Summary` (same file) shows the two-query approach.
- Direction: derive `QcDueItem` from one `ChecksFor` + one `RecordsForSite`-style read (group by check) in a single pure function shared with `Summary`; `LastPerformed` becomes a `MAX` per check in the same query.
- Confidence: high (traced; did not time it).

### A04-12 · CONSISTENCY · P2 · "Done / missed / out of limit" is computed three different ways
- Where: `Models/Qc/QualityControl.cs:257-286` (`DueFor`), `:292-325` (`Summary`), `:348-350` (`OutOfLimit`); `Models/Qc/QcDayGrid.cs:157-165` (`IsOutOfLimit`)
- Evidence: `Summary` -> `records.Count(r => r.Status == Fail && r.Date.Date >= weekStart)` over every record of every check (retired included); `IsOutOfLimit` -> only the latest record in the current period; `OutOfLimit(unit, since)` -> every Fail row since the day.
- Why it matters: a check that failed on Monday and passed on re-check Tuesday is "Done" in the grid but still adds to the dashboard "out of limit" count and the unit's failed count; failures of retired checks keep counting. The daily/weekly due and missed rules are also written out twice (DueFor and Summary) and a third time as period maths in QcDayGrid, so a rule change can leave the dashboard and QC page disagreeing.
- Direction: one pure `QcStanding.Evaluate(check, records, today)` returning done/missed/outOfLimit (latest-in-period), used by `DueFor`, `Summary` and the grid; restrict the failure count to active checks.
- Confidence: medium (which definition the product wants is a decision; the inconsistency itself is traced).

### A04-13 · BUG · P3 · UpdateCheck changes Units but does not audit it
- Where: `Models/Qc/QualityControl.cs:184-195`
- Evidence: `UPDATE QcChecks SET ... Units = $units` but `RecordChanges` lists only Name, Frequency, LowLimit, HighLimit
- Why it matters: the class comment promises every change is in the audit trail; a change of units (e.g. HU to %) leaves no trace.
- Direction: add `("Units", before.Units, newUnits)` to the field list.
- Confidence: high.

### A04-14 · BUG · P3 · QC writes do not check the row state they audit
- Where: `Models/Qc/QualityControl.cs:200-209` (`Retire`), `:228-248` (`Record`)
- Evidence: `Retire` runs `UPDATE QcChecks SET Active = 0 WHERE ID = $id` then always writes an audit "Active Yes -> No"; `Record` never looks at `check.Active` or `performed` (future dates accepted)
- Why it matters: retiring a missing or already-retired check logs a change that did not happen; a record can be added to a retired check or dated in the future, which then shows as a record in "Future" grid cells' week and defeats Missed/Done logic.
- Direction: check `UPDATE` row count (skip audit when 0), reject inactive checks and `performed.Date > today` in `Record`.
- Confidence: medium (UI may already prevent both).

### A04-15 · BUG · P3 · Trend axis labels collapse to identical text for small value ranges
- Where: `Models/Qc/QcTrend.cs:77-78`, `:13`
- Evidence: `var decimals = hi - lo < 3 ? 1 : 0;` and `Format` uses `"0." + new string('0', Decimals)`
- Why it matters: a check with values such as 0.012-0.018 (or 0.40-0.45) gets three tick labels that all read "0.0"/"0.4"; the axis carries no information.
- Direction: derive decimals from the range magnitude (e.g. `max(0, 2 - floor(log10(range)))`).
- Confidence: high.

### A04-16 · DEAD · P3 · QualityControl class comment says a missed check is shown as missed "until a record is made"
- Where: `Models/Qc/QualityControl.cs:49-53` vs `:278-281`
- Evidence: `missed = yesterday >= CreatedDate.Date && RecordCount(id, yesterday, day) == 0;` then `state = missed ? Missed : done ? Done : Due`
- Why it matters: a daily check done today but not yesterday stays "Missed" (and counted as missed, not done) all day; a weekly one stays "Missed last week" for the whole current week even after being done. The comment suggests otherwise.
- Direction: fix the comment (or the rule, per the decision in -12).
- Confidence: medium.

### A04-17 · BUG · P2 · Amending a signed verification overwrites the readings, and the audit trail records only counts and a few header fields
- Where: `Models/Shielding/ShieldingVerificationManager.cs:404` (`DeleteRows` then re-insert), `:498-525` (audited fields)
- Evidence: audited fields are Date, SurveyTime, Surveyor, Method, Status, Result, SourceNuclide, SourceActivity, SourceReferenceTime, MeterName, ReadingUnit, Background, XrayKvp, counts of Points/Voids/Photos, FailedInspectionItems, `BarrierSummary` (label=result) and Notes; plus Version and Reason for a signed record
- Why it matters: every save deletes and re-inserts barriers, points, voids and inspection items, so the signed version's measurements are gone from the database. Changing a point's shielded or open reading, a distance, `PassFraction`, `ReferenceTolerancePercent`, `DetectionMode`, `SourceActivityUnit`, `SourceReferenceDate`, `MeterMaxReading` or the calibration due dates leaves no audit line when the point count and barrier results stay the same. `PassFraction` in particular moves the pass/fail threshold. For a signed regulated survey the amendment history cannot show what changed.
- Direction: for signed records either snapshot the previous version (e.g. a `ShieldingVerificationVersions` table with a JSON dump written before the replace) or audit every persisted field and a per-point diff (key, reading, distances) in the same `RecordChanges` call.
- Confidence: medium (traced in this file; did not check whether another component stores prior versions).
- **Verification:** CONFIRMED, severity P2. `Models/Shielding/ShieldingVerificationManager.cs` `Save` (~:323-525): for a signed record it only requires `AmendmentReason` and bumps `Version` (~:333-342); the UPDATE overwrites every header column, then `DeleteRows(transaction, "VerificationID = $id", ...)` (~:404) and re-inserts barriers, points, inspection items, voids and photos. The `RecordChanges` list (~:497-517) audits only Date, SurveyTime, Surveyor, Method, Status, Result, SourceNuclide, SourceActivity, SourceReferenceTime, MeterName, ReadingUnit, Background, XrayKvp, counts of Points/Voids/Photos, FailedInspectionItems, BarrierResults summary and Notes, plus Version/Reason when signed (~:518-523). Not audited: PassFraction, ReferenceTolerancePercent, DetectionMode, SourceActivityUnit, SourceReferenceDate, SourceCalibrationDue, MeterCalibrationDue, MeterMaxReading, MeterSerialNumber, XrayMas, XrayFiltration, ResultReason and every per-point reading/distance. No version/snapshot table exists (grep for Versions/Snapshot in Models/Shielding and Services finds nothing relevant). By contrast `Models/Testing/TestManager.cs:389-395` audits each test result's value, status and limits. **Correction:** partly documented: `architecture.md:554` (D27) states the audit for verifications is "counts and a per-barrier result summary", so the narrow field list is a recorded choice; but the same entry's rationale says "An amendment must never destroy what an earlier signed version showed", which the delete-and-reinsert of points contradicts. Result-flipping changes are still caught via Result/BarrierResults; the silent gap is changes that keep results the same (or move PassFraction/tolerance without flipping). Fix direction as proposed; a JSON snapshot of the stored record before an amendment is the smallest complete fix.

### A04-18 · BUG · P3 · Follow-up issues are opened in a separate transaction after the verification commits
- Where: `Models/Shielding/ShieldingVerificationManager.cs:528-536`; `Models/Testing/TestIssues.cs:130-153`
- Evidence: `transaction.Commit(); ... if (v.IsComplete) TestIssues.OpenForVerification(v, now);` (which opens its own connection and transaction)
- Why it matters: if the second step throws (locked database, IO) or the app dies between them, `Save` reports failure although the verification, including a failed barrier, is saved; no follow-up exists until the next save of a completed verification. The class comment promises the audited write is atomic, but the "every failed barrier is followed up" rule is not.
- Direction: give `OpenForVerification` an overload taking the open `SqliteTransaction` and call it before `Commit()` (photo moves stay after the commit).
- Confidence: medium.

### A04-19 · BUG · P3 · Save and Sign read the stored row outside their transaction
- Where: `Models/Shielding/ShieldingVerificationManager.cs:334` (`Get(existingId)`), `:645-649` (`Sign`)
- Evidence: `var stored = v.Id is { } existingId ? Get(existingId) : null;` before `Db.Open()/BeginTransaction()`; `Sign` runs `UPDATE ... WHERE ID = $id` with no `AND SignedDate IS NULL`.
- Why it matters: the signed/unsigned decision, `Version = stored.Version + 1` and the audit "before" values come from a read that another save may have outdated; two overlapping amendments can both write the same version number and a second `Sign` overwrites the first signer. `signedDate` is also not validated against the survey date.
- Direction: open the connection and transaction first and read `stored` through it; add `AND SignedDate IS NULL` and check the row count in `Sign`.
- Confidence: low (needs two concurrent writers; sync apply may serialise them).

### A04-20 · PERF · P3 · GetForDesigns issues one query per design; LatestForDesign loads every verification
- Where: `Models/Shielding/ShieldingVerificationManager.cs:268-278`, `:281`; caller `ViewModels/ShieldingViewModel.cs:408`
- Evidence: `foreach (var designId in designIds) { try { result[id] = GetForDesign(id); } ...}`; `GetForDesign(designId).FirstOrDefault()`
- Why it matters: the shielding list page does N queries for N designs; `LatestForDesign` reads and maps all rows to use the first. (`LatestForDesign` has no non-test caller, see -21.)
- Direction: one `WHERE DesignID IN (...)` query grouped in memory (keep the per-design try/catch only as a fallback); `LIMIT 1` for the latest.
- Confidence: high.

### A04-21 · DEAD · P3 · Members used only by tests, and an unreachable branch, in the shielding verification code
- Where: `Models/Shielding/ShieldingVerificationManager.cs:281` (`LatestForDesign`), `:456` (`: 99`); `Models/Shielding/ShieldingVerification.cs:266` (`IsLocked`)
- Evidence: `grep -rn "LatestForDesign" /home/claude/oly/src --include=*.cs` matches only its declaration and `Tests/.../ShieldingVerificationTests.cs:114`; `grep -rn "\.IsLocked"` (verification context) matches only `Tests/.../ShieldingVerificationTests.cs:137` and `IsLocked => IsSigned` is a pure alias; `item.SortOrder = InspectionItems.All.Select(i => i.Code).ToList().IndexOf(item.ItemCode) is var index and >= 0 ? index : 99;`
- Why it matters: `Validate` (line 614) already throws for any item code not in `InspectionItems`, so the 99 fallback cannot happen; the code list is also rebuilt for every item.
- Direction: delete `LatestForDesign` if the Tests-only use is not wanted; compute the code-to-index map once (or store `Index` on `InspectionItems.Item`) and drop the fallback.
- Confidence: high for the greps; whether to delete members that tests exercise is the owner's call.

### A04-22 · BUG · P3 · Reference-reading conversion treats µSv as µGy
- Where: `Models/Shielding/ShieldingVerification.cs:115-121` (`FromMicroGray`), `:124-130` (`ToMicroGray`); used by `Services/ShieldingVerificationCalculator.cs:156,161` and `Services/SurveyPlanner.cs:188`
- Evidence: `MicroSievertPerHour or MicroGrayPerHour or MicroSievert or MicroGray => microGray,`
- Why it matters: the expected open reading (gamma constant x A / d^2, an air-kerma rate) is shown to a meter reading in µSv/h as if 1 µGy = 1 µSv. The ambient dose equivalent per air kerma, H*(10)/Ka, is about 1.2 for Cs-137 and F-18 and higher at Tc-99m energies, so a correct µSv/h meter deviates 20% or more from the reference and can trip the 20% `ReferenceTolerancePercent` flag. Transmission itself is a ratio and is unaffected.
- Direction: apply a nuclide-specific H*(10)/Ka factor for Sv units (or state that Sv units are compared uncorrected and widen the tolerance for them).
- Confidence: low (did not read the calculator's flag logic; the conversion factors are quoted from memory).

### A04-23 · BUG · P2 · SaveAnnotations lets a signed test's key images be edited without an amendment reason
- Where: `Models/Imaging/ImageSeriesManager.cs:534-538` (guard), `:541-551` (delete and re-insert), `:552-554` (audit)
- Evidence: `var hadKey = ... COUNT(*) ... IsKeyImage = 1 ... > 0; var hasKey = annotations.Any(a => a.IsKeyImage); if (hadKey != hasKey && IsLinkedToSignedSession(c, seriesId)) throw ...SignedKeyImageMessage;`
- Why it matters: the guard compares only "has any key image on this slice" before and after. On a series linked to a signed test, a slice that already has a key image can have that key image's `ShowInReport` flag, window centre/width, LUT, label or geometry changed (the insert writes `a.ShowInReport`, `a.WindowCentre`, `a.Lut` as given), a second key image added or one of two removed, or one key image swapped for another, all without a reason and without any audit line (the audit only fires when `hadKey != hasKey`). Key images print in the test report, and `SetShowInReport` demands an amendment reason for exactly this flag, so the two paths disagree.
- Direction: for a signed series compare the key-image set before and after (Uid, ShowInReport, window, LUT, geometry) and refuse or require/record an amendment reason on any difference; audit every key-image change, not just presence on a slice.
- Confidence: medium-high (traced in this file; did not check whether the viewer UI disables editing for signed series).
- **Verification:** CONFIRMED, severity P2. `Models/Imaging/ImageSeriesManager.cs:529-555` `SaveAnnotations` guards a signed series only on `hadKey != hasKey` (:534-538), then deletes and re-inserts all rows of the slice writing `ShowInReport`, window, LUT and geometry as given (:541-551), and audits only presence changes (:552-554). `SetShowInReport` (:561-580) demands an amendment reason on a signed series. So the model check is as weak as claimed. In the UI, the viewer keeps one key image per slice in `_keyImages` loaded at open (`ViewModels/ViewerPaneViewModel.Saved.cs:46-66`) and `SaveSlice` re-sends that snapshot with every measurement save (`ViewModels/DicomViewerViewModel.Saved.cs:263-288`); `MarkAsKeyImage` refuses on signed series (:309-313). **Correction:** the "second key image added / one of two removed / swapped" variants are model-only (the UI holds at most one per slice; if the DB ever had two on a slice, a save would silently drop one). The more concrete production bug is the stale snapshot revert above. Better fix: in `SaveAnnotations`, never take key-image rows from the caller on a signed series (keep the stored key rows untouched, or compare the full key set incl. ShowInReport/window/LUT and refuse), and have the viewer reload the key row before saving.

### A04-24 · BUG · P2 · A series with an empty or escaping Folder deletes the assets root recursively
- Where: `Models/Imaging/ImageSeriesManager.cs:181-182` (`FullFolder`), `:454` and `:465-472` (`Delete`/`DeleteFolder`)
- Evidence: `Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(s.Folder.Split('/', RemoveEmptyEntries)).ToArray())` then `Directory.Delete(folder, true)`
- Why it matters: `ReadRow` maps a null Folder to `string.Empty`, and `FullFolder` does no containment check. For `Folder = ""` (or `"/"`) the path is `assetsRoot` itself; for `".."` it is its parent. `Delete(id)` (a physicist deleting the series) then removes everything under that directory (all unit images, shielding photos, floorplans). The sync schema recomputes `Folder` from `Images/{UnitID}/{Uid}`, which limits remote injection, but a hand-edited or damaged row is enough locally.
- Direction: make `FullFolder` validate that the folder is non-empty, has no `..` segments and resolves under `GlobalConfig.assetPath_Images`; refuse to delete (log) otherwise. Same check in `FullPath(ImageSeriesFile)`.
- Confidence: medium on the code path; low on how a bad Folder could arise (did not grep every writer; `SeriesSaver` writes `Images/{unit}/{uid}`).
- **Verification:** REFUTED, severity P3. the mechanics are as described (`Models/Imaging/ImageSeriesManager.cs:181-182` `FullFolder` joins `assetsRoot` with the split `Folder` with no containment check; `Delete` :443-455 then `DeleteFolder` :465-472 does `Directory.Delete(folder, true)`), but no production path can produce a bad `Folder`. The column is `Folder TEXT NOT NULL` (:52), so the `?? string.Empty` at :142 never fires for a real row; the only writer is `Register` (:274-294), called with `Folder = $"Images/{UnitId}/{uid}"` where `uid = Guid.NewGuid().ToString("N")` (`Services/Imaging/SeriesSaver.cs:63-81`). The client has no sync pull/apply that writes ImageSeries rows (the `@Images/{UnitID}/{Uid}` rule in `Olympus.Sync.Contracts/SyncSchema.cs:256` is only parsed, `:389`, and checked in tests); `Data/SyncStore.cs` only installs change-capture triggers. **Correction:** reachability is the decisive gap: the claim's "sync schema recomputes Folder" is not implemented client-side yet, so it is not a mitigation either; worth adding the containment check (resolve under `assetPath_Images`, refuse otherwise, same in `FullPath`) as defence in depth before sync apply lands, given the recursive delete. P3 hardening.

### A04-25 · PERF · P3 · Every series read stats the file system, and access checks load a whole series just to test visibility
- Where: `Models/Imaging/ImageSeriesManager.cs:163-170` (`Read`), `:215`, `:224`, `:230` (`Files`, `LinkedTests`, `Annotations`), `:242` (`SizeForUnit`), `:267` (`Existing`)
- Evidence: `.Select(r => r.Series with { FilesMissing = !Directory.Exists(FullFolder(r.Series)) })`; `if (Get(seriesId) is null) return new List<ImageSeriesFile>();`
- Why it matters: `Get` runs a three-table join, parses the technique JSON and does a `Directory.Exists` (possibly a network share) per row; `Files`, `LinkedTests` and `Annotations` call it only to see whether the signed-in client may see the series, then run their own query. `Existing()` does the same for every write, and `SizeForUnit` stats every series folder to sum one column. These can run on the UI thread when the viewer opens a series.
- Direction: a cheap `IsVisible(seriesId)` query (site id and session status only) for the access checks; compute `FilesMissing` lazily or only for list views; `SizeForUnit` as `SELECT SUM(SizeBytes) ... WHERE UnitID = $u` when the caller is not a client.
- Confidence: high (traced); impact not measured.

### A04-26 · BUG · P3 · Register can create an Artifact record that is a baseline
- Where: `Models/Imaging/ImageSeriesManager.cs:274-278`, `:312` vs `:408`
- Evidence: `if (s.IsBaseline) MarkBaseline(tx, s with { Id = id }, now);` while `SetBaseline` refuses anything but `SeriesKinds.Test` with `OnlyTestSeriesBaseline`.
- Why it matters: the "only test series can be baselines" rule is enforced on one entry point only; an artifact registered with `IsBaseline = true` closes the real baseline of that unit and scan setting. (`SeriesSaver` currently guards with `r.MarkBaseline && r.Kind == Test` at its call site of `SetBaseline`, `Services/Imaging/SeriesSaver.cs:102`, but `Register` itself is the storage rule.)
- Direction: put the Kind check inside `MarkBaseline` (or in `Register`) so both paths share it.
- Confidence: medium.

### A04-27 · CONSISTENCY · P3 · Three places hand-roll a transaction reader instead of `Db.Query(tx, ...)`
- Where: `Models/Imaging/ImageSeriesManager.cs:425-430` (`CloseOtherBaselines`), `:512-516` (`UnlinkSession`); `Models/Shielding/ShieldingVerificationManager.cs:708-713` (`DeleteWhere`)
- Evidence: `using var cmd = Db.Command(tx.Connection!, ...); cmd.Transaction = tx; using var r = cmd.ExecuteReader(); while (r.Read()) ids.Add(r.GetInt32(0));`
- Why it matters: `Db.Query<T>(SqliteTransaction, sql, map, params)` exists (`Data/Db.cs:96`) and is used elsewhere in the same files; the copies are extra code and a place to forget `cmd.Transaction`.
- Direction: replace each with `Db.Query(tx, sql, r => r.GetInt32(0), params)`.
- Confidence: high.

### A04-28 · BUG · P3 · WindowPresetManager.Save reports every constraint failure as "name already exists"
- Where: `Models/Imaging/WindowPresetManager.cs:98-102`
- Evidence: `catch (SqliteException e) when (e.SqliteErrorCode == 19) { Reload(); return DuplicateMessage; }`
- Why it matters: SQLITE_CONSTRAINT (19) also covers NOT NULL and the `UserID REFERENCES Users(ID)` foreign key. A NaN centre (stored as NULL, `Centre REAL NOT NULL`) or an account row that was removed by sync gives "A preset with this name already exists." although no such preset exists, and the user cannot fix it by renaming.
- Direction: test the extended code for the unique index (`SqliteExtendedErrorCode == 2067`, SQLITE_CONSTRAINT_UNIQUE) and let other errors surface; reject non-finite centre/width before the insert.
- Confidence: medium (extended-code behaviour of the Microsoft.Data.Sqlite version in use not checked).

### A04-29 · DEAD · P3 · Unreachable guard in WindowLevel.Map
- Where: `Models/Imaging/WindowLevel.cs:29`
- Evidence: `if (value <= c - halfRange) return 0; if (value > c + halfRange) return 255; if (Width <= 1) return 255;`
- Why it matters: when `Width == 1`, `halfRange` is 0, so every value is caught by one of the first two returns; the third line can never run (it only guards a division by `Width - 1` that therefore never happens).
- Direction: delete the line (and note in a comment that the first two returns cover width 1).
- Confidence: high.

### A04-30 · BUG · P3 · ColourLuts swallows standard-palette load errors silently and retries (re-reading four files) on every access while they fail
- Where: `Models/Imaging/ColourLut.cs:62-75` (`All`), `:87-93` (`ByName`), `:113-129` (`TryLoadStandardPalettes`); provider `Services/Imaging/LutFiles.cs:46-53`
- Evidence: `catch (Exception) { return null; }`; the cache is only set `if (standard is not null)`; `ByName` iterates `All`.
- Why it matters: if a packaged `.lut` file is missing or malformed, no log line says so and the viewer quietly shows the formula Hot Iron instead of the DICOM palette (clinically different colours). Each `ByName` call (e.g. per key image in a report, `Services/Imaging/ReportImages.cs:123`) then re-opens and re-parses all four palette files.
- Direction: log the exception once (`LogService.Warn`) and either cache the fallback list with a "degraded" flag or retry at most once per run.
- Confidence: medium (failure path traced; not exercised).

### A04-31 · PERF · P3 · Image text layout allocates its own measurement cache on every render
- Where: `Models/Imaging/ImageTextLayout.cs:116-126`; caller `Controls/DicomImageCanvas.cs:262-271,307`
- Evidence: `var cache = new Dictionary<(string, double, bool), (double, double)>();` inside the `Pass` constructor, while the canvas's `Measure` callback already caches by the same key across renders (`_measureCache`).
- Why it matters: `Arrange` runs on every render of every pane (pan, zoom, drawing an ROI); the per-pass dictionary is a second, throw-away cache in front of an existing persistent one and allocates tuple keys on each lookup.
- Direction: drop the per-pass cache (the `Trim` binary search is the only heavy caller and is served by the caller's cache), or make the cache the caller's responsibility documented on `MeasureText`.
- Confidence: low (impact not measured; `ImageRenderer.Measure` for exports not checked for its own cache).

#### Files with no findings
- `Models/Audit/AuditTrail.cs`
- `Models/Boards/BoardRules.cs`
- `Models/Boards/TaskBoard.cs`
- `Models/Boards/UnitPipeline.cs`
- `Models/Imaging/Annotation.cs`
- `Models/Imaging/DecodedFrames.cs`
- `Models/Imaging/FrameCache.cs` (read in full; concurrency and dispose paths traced, nothing reportable)
- `Models/Imaging/ImageFrame.cs`
- `Models/Imaging/ImageGeometry.cs`
- `Models/Imaging/ImageSeries.cs`
- `Models/Imaging/ImageText.cs`
- `Models/Imaging/LineProfile.cs`
- `Models/Imaging/RoiStatistics.cs`
- `Models/Imaging/SavedAnnotationMapper.cs`
- `Models/Imaging/SidePanelMode.cs`
- `Models/Shielding/ShieldingVerificationSections.cs`

#### Not covered
(none; all 30 files in the slice were read in full)

## A05: `Models`

All 34 files of the slice were read in full. "Grepped" means `grep -rn` over `/home/claude/oly/src` (*.cs and *.axaml); note that Tests/ was included in some greps and excluded (path prefix `Tests/`) in others, as stated per finding.

### A05-01 · BUG · P2 · `CalendarTaskRepository.Approve` has no actor and no administrator check
- Where: `Models/CalendarTaskRepository.cs:486-507` (`Approve(int taskId, int adminUserId)`); callers `ViewModels/DashboardViewModel.cs:650-655`, `ViewModels/Boards/BoardsViewModel.cs:367-369`
- Evidence: `public static bool Approve(int taskId, int adminUserId)` runs `UPDATE CalendarTasks SET IsApproved = 1, ApprovedByUserID = $adminId ... WHERE ID = $id AND IsCompleted = 1 AND IsApproved = 0` with no `User` parameter and no `IsAdministrator` test.
- Why it matters: every other task write in this class (`SaveTask`, `DeleteTask`, `MoveTask`, `SetSchedule`) takes a `User actor` and refuses in the repository; sign-off is the one regulated-looking action left to the UI. The two current callers gate on `CanApproveSelectedTask` / `IsAdmin`, so a physicist cannot approve through the screens today, but any new caller (or a bug in the gating), can record an approval "by" any user id, including a client or non-existent id.
- Direction: change the signature to `Approve(int taskId, User actor)`, throw `UnauthorizedAccessException` unless `actor.IsAdministrator`, and write `actor.UserId` as the approver; `MarkComplete` could take the same `User` for symmetry.
- Confidence: high that the check is missing in the model; medium on reachability (I traced only the two callers listed; `Try` wrappers not inspected).
- **Verification:** CONFIRMED, severity P3. `Models/CalendarTaskRepository.cs:486-507` `Approve(int taskId, int adminUserId)` has no `User` parameter, no `ClientAccess` check and no `IsAdministrator` test; it writes whatever id it is given as `ApprovedByUserID` (only filtered by `IsCompleted = 1 AND IsApproved = 0`). Sibling writes do check in the model (`:239-240` `ClientAccess.CanEdit(actor)` / `actor.IsAdministrator`, `:270`, `DeleteTask` `:383-385`). The only production callers gate on admin: `ViewModels/DashboardViewModel.cs:651` (`CanApproveSelectedTask` = `IsAdmin && completed && !approved`, :422) and `ViewModels/Boards/BoardsViewModel.cs:367` (`!IsAdmin` return), both passing `CurrentUser.UserId ?? -1`. **Correction:** none on facts; severity is P3 (consistency/hardening), not P2, since no current path fails. Fix as proposed (`Approve(int taskId, User actor)` with client and admin checks, and the same for `MarkComplete`).

### A05-02 · BUG · P2 · Shielding design audit trail omits the inputs that decide required thickness
- Where: `Models/ShieldingManager.cs:268-280` (`UpdateDesign`), barrier rewrite at `:259-267`
- Evidence: the audited fields are Name, Revision, Unit, DesignType, Status, CalculationMethod, Designer, Notes and `("Barriers", before.Barriers.Count, design.Barriers.Count)`.
- Why it matters: PatientsPerWeek, WorkloadPerPatient, WorkloadDistribution, BeamKvp, TubeOutput, CT DLP/kVp/contrast, NM hourly check, outside-designer fields, floorplan data and every per-barrier value (distance, T, U, P, material, thickness, preshielding, required thickness) can change without any audit row unless the barrier count changes. Editing a barrier's thickness or occupancy changes the stated required shielding silently. All barriers are also deleted and re-inserted with new IDs on every save (`:262`), so no per-row history can be built later.
- Direction: audit the scalar design fields through the same `RecordChanges` list and diff barriers by `WallId`/name (one row per changed barrier value), or update barriers in place instead of delete+insert.
- Confidence: medium-high; I did not check whether `AuditTrail` offers a snapshot facility used elsewhere, nor whether the design editor writes separate audit rows.
- **Verification:** CONFIRMED, severity P2. `Models/ShieldingManager.cs:230-282` `UpdateDesign` writes every column (PatientsPerWeek, WorkloadPerPatient, WorkloadDistribution, BeamKvp, TubeOutput, Head/Body DLP, CtKvp, contrast, NmHourlyCheck, Outside*, FloorplanData) in the UPDATE at :241-253. But the `RecordChanges` list at :269-280 covers only Name, Revision, Unit, DesignType, Status, CalculationMethod, Designer, Notes and the barrier count. Barriers are deleted (:259-264) and re-inserted by `WriteBarriers` (:266). No other production code writes audit rows for entity `ShieldingDesign` or for barriers: grep finds only :223, :269 and :351, and the single production caller is `ShieldingDesignEditorViewModel.Exports.cs:195`. The only test (`OrphansAndAuditTests.cs:423-445`) checks Status and Revision, nothing else. **Correction:** the delete-and-reinsert of barrier rows is documented as intended in architecture.md D24 (verifications key barriers by floorplan wall id or name because row IDs are not stable). So the fix should diff barriers by WallId or name in the audit and leave the storage scheme alone. The rest of the claim is accurate.

### A05-03 · BUG · P3 · Reference-model rename rewrites `Units.Make/Model` with no unit audit rows
- Where: `Models/ReferenceDataManager.cs:153-160` (`UpdateReferenceModel`)
- Evidence: `UPDATE Units SET Make = $make, Model = $model WHERE ReferenceModelID = $id` inside the model's transaction; the audit list at `:164-175` records only the reference model.
- Why it matters: `EquipmentManager.EditUnit` audits Make and Model (`EquipmentManager.cs:215-216`), but a rename through the Resources page changes every linked unit's make/model with no entry on those units' history. The statement also runs when make and model are unchanged.
- Direction: only run it when make or model changed, select the affected unit ids first and write an `AuditTrail.RecordChanges` row per unit (entity "Unit").
- Confidence: high on the code; I did not verify whether the Resources page warns the user.

### A05-04 · BUG · P3 · Number parsing and list splitting depend on culture and treat a decimal comma as a list separator
- Where: `Models/ReferenceData.cs:209` (`SplitList`), `:224-226` (`TryParseNumber`); `Models/ReferenceModelRetiredKeys.cs:122-123`; consumer `Models/CtProtocols.cs:103`
- Evidence: `var separators = numeric ? new[] { ';', '\n', '\r', ',' } : ...` and `double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, ...) || ...InvariantCulture`.
- Why it matters: values are stored as the text the user typed. On a machine whose culture uses a decimal comma, a numeric list entry "0,5; 1,0" is split into 0, 5, 1, 0 by `NumbersOf`/`Validate` (all items parse, so nothing warns) and `Upgrade` rewrites "0,5" to "0; 5". A value stored as "1,5" parses on that machine but fails (`Validate` says "must be a number" and `NumbersOf` drops it) on an en-US machine reading the same synced database. `CtProtocols.Evaluate` has the same dependence for CTDIvol.
- Direction: parse persisted numbers with `CultureInfo.InvariantCulture` only (normalising "," to "." at entry time), and make "," a separator only in the one-off legacy `Upgrade` path.
- Confidence: medium-low (depends on non-en-US machines being used; I did not check how the editors normalise input before storing).

### A05-05 · BUG · P3 · `RemoveFitted` audit text records the component's row id, not its name
- Where: `Models/ReferenceComponents.cs:331-333`
- Evidence: `$"Unit {AuditTrail.UnitLabel(...)}, component {before[0].ComponentId}"` whereas `Fit` writes `component.DisplayName` (`:300`).
- Why it matters: the house rule (see `AuditFields` in `CalendarTaskRepository.cs:415`: "never by row ID") is that audit text is human readable; after a catalogue entry is later deleted the number is meaningless in the trail.
- Direction: look up `GetComponent(before[0].ComponentId)?.DisplayName` (or select it in the same query) and use it.
- Confidence: high.

### A05-06 · BUG · P3 · "Open work" lookups swallow every `SqliteException` and report "none"
- Where: `Models/ServiceCalls.cs:58-68` (`OpenUnitIds`); `Models/CalendarTaskRepository.Boards.cs:179-189` (`OpenTaskUnitIds`)
- Evidence: `catch (SqliteException) { return new HashSet<int>(); }` with the comment "no service log table ... yet".
- Why it matters: a "database is locked/busy" or I/O error during a refresh returns an empty set, so units silently lose their "Awaiting service" / open-task state on screen until the next reload, with nothing logged. The intent was only to tolerate a missing table.
- Direction: catch only `DatabaseSchema.IsMissingTable(e)` (already used in `ReferenceComponents`), let other errors reach `Loading.Run`, or check `Db.TableExists` first.
- Confidence: medium (callers' own error handling not checked).

### A05-07 · BUG · P3 · Deleting an account silently re-attributes "created by" and "approved by" on archived tasks
- Where: `Models/CalendarTaskRepository.Boards.cs:250-251` (`ForgetUser`); audit loop `:240-241`
- Evidence: `UPDATE CalendarTasks SET CreatedByUserID = $heir ...` and `SET ApprovedByUserID = $heir ...`; only an "AssignedTo (account deleted)" audit row is written.
- Why it matters: after the delete an archived task claims it was approved by the administrator who deleted the account, with no trail of the change. Only `AssignedUserID` has a foreign key (`CalendarTaskRepository.cs:37`); `CreatedByUserID`/`ApprovedByUserID` have none, so the re-assignment is not needed for integrity. (Neither column is shown anywhere in the UI: see finding 28.)
- Direction: leave the two columns as they are (or null them) and audit whatever is changed.
- Confidence: medium (I did not check sync or reports reading these columns).

### A05-08 · BUG · P3 · Edit paths skip the uniqueness rule that the add paths enforce
- Where: `Models/EquipmentManager.cs:57-61` vs `:80-86` (sites) and `:179-183` vs `:202-209` (units)
- Evidence: `AddSite`/`AddUnit` use `INSERT ... WHERE NOT EXISTS (same SiteName / same SerialNumber)`; `EditSite`/`EditUnit` plain `UPDATE`.
- Why it matters: renaming a site, or changing a unit's serial number, to one already in use is accepted, creating the duplicate the Add path refuses (the `UnitEditorViewModel` comment at `:315` even anticipates "a unit sharing another unit's serial number"). Also a global serial-number rule rejects two different makes that reuse a serial.
- Direction: one `EnsureUnique(connection, unit)` (like `ReferenceDataManager.EnsureUniqueModel`) called from both paths, decide whether serial uniqueness is per make/model.
- Confidence: medium (UI-level pre-checks in the editors not verified).

### A05-09 · BUG · P3 · "Is inside the Reports folder" test is a plain string prefix
- Where: `Models/ClientAccess.cs:344-345` (`IsInReportsFolder`), used before deleting at `:325` and `:340`
- Evidence: `Path.GetFullPath(file).StartsWith(Path.GetFullPath(GlobalConfig.assetPath_Reports), OrdinalIgnoreCase)` with no trailing separator.
- Why it matters: a stored path resolving to a sibling such as `Assets/ReportsOld/x.pdf` passes the check and the file is deleted with the row.
- Direction: compare against the folder path plus `Path.DirectorySeparatorChar`.
- Confidence: low (needs a path that resolves outside "Reports/<unit>"; `ResolveAssetPath` not read).

### A05-10 · BUG · P3 · `MoveTask` into a Done column treats a negative index as "top", contrary to its documentation
- Where: `Models/CalendarTaskRepository.Boards.cs:21` (summary: "a negative index means the end") vs `:62` (`target.Type == Done && index <= 0`)
- Evidence: `index <= 0` takes the "newest on top" branch, so -1 lands the card at the top of a Done column but at the end of any other column.
- Why it matters: a caller using the documented "-1 = append" gets different placement by column type. I found no production caller passing a negative value (tests use 0), so this is latent.
- Direction: use `index == 0` for the top case, or fix the comment.
- Confidence: medium (only grepped for callers via the first 10 hits; BoardsViewModel drag-and-drop index source not read).

### A05-11 · BUG · P3 · `FloorplanChangeTracker` leaks element subscriptions on a collection Reset
- Where: `Models/Floorplan.cs:356-365`
- Evidence: `OnCollectionChanged` unsubscribes only `e.OldItems`; `ObservableCollection.Clear()` raises `Reset` with `OldItems == null`.
- Why it matters: after `Walls.Clear()` (or replacing the collection property) removed walls/zones/items/sources keep raising `Changed` and stay rooted by the tracker. Grepped `\(Walls|Zones|Items|Sources\)\.Clear()`: no production caller today (only `FloorplanModelTests.cs:47`), so latent.
- Direction: on `NotifyCollectionChangedAction.Reset` re-subscribe by re-walking the collection (unsubscribe all, subscribe all).
- Confidence: medium.

### A05-12 · BUG · P3 · `AccessLevels.FromName` turns an unknown or blank name into Physicist
- Where: `Models/User.cs:102-105`; used at `ViewModels/UserEditorViewModel.cs:211`
- Evidence: `... is { Value: not null } m ? m.Key : Default` with `Default = Physicist`.
- Why it matters: the class doc says unknown levels get the least access (`CanUsePhysicistApplications`), but an empty combo selection when saving an account grants physicist rights (write access to sites, units, designs) instead of failing validation (`ValidateProfile` sees a valid level because it runs after the mapping).
- Direction: return `int?` (null for an unknown name) and let `ValidateProfile` report "Choose an access level."
- Confidence: low (did not check whether the editor can ever hold a blank/unknown name).

### A05-13 · CONSISTENCY · P3 · Five managers re-implement the null/date/string helpers that `Db` already provides
- Where: `Models/ReferenceDataManager.cs:430-438` (`Db(string?)`, `Str`, `Date`), `Models/ShieldingManager.cs:462-488` (`Db(object?)`, `GetString/GetInt/GetDouble/GetDate` by column name), `Models/UserManager.cs:416-417` (`Str`, `Db`), `Models/ClientAccess.cs:359` (`UnitReportManager.Date`), `Models/CalendarTaskRepository.cs:187-225` (raw readers); versus `Data/Db.cs:136` (`r.Date`) and the `r.Str/r.Int/r.Bool` extensions plus `Db.Query/Execute` used by `EquipmentManager`, `ReferenceComponents`, `ServiceCalls`, `SiteContacts`.
- Evidence: a private method named `Db` forces every call in those files to spell `Olympus_2.Data.Db.Open()` in full.
- Why it matters: three copies of the tolerant ISO-date parse and three of "blank to DBNull" with slightly different trimming (`ReferenceDataManager.Db` trims, `ShieldingManager.Db` does not); `UserManager.Str` stringifies any value while others call `GetString`. A change to date storage must be made in several places.
- Direction: move these managers to `Db.Query(..., r => ...)` with the shared extensions and a single `Db.Param(string?)`/`DbNull.IfBlank` helper; delete the private copies.
- Confidence: high.

### A05-14 · CONSISTENCY · P3 · Five different ways to tolerate a missing table or column
- Where: `Models/CalendarTaskRepository.Boards.cs:185` and `Models/ServiceCalls.cs:64` (bare `catch (SqliteException)`); `Models/ReferenceComponents.cs:180,279,344` (`DatabaseSchema.IsMissingTable(e)`); `Models/ClientAccess.cs:155` and `Models/UserManager.cs:286` (`e.Message.Contains("no such table")`); `Models/DashboardCharts.cs:445` (`Db.TableExists`); `Models/CalendarTaskRepository.Boards.cs:191-193` (`HasBoardColumns` re-queries table/column existence on every call).
- Why it matters: behaviour differs by file (see finding 06 for the worst case) and message-text matching is locale/driver fragile.
- Direction: one helper (e.g. `Db.TryRead(..., fallback)` built on `IsMissingTable`) used everywhere.
- Confidence: high.

### A05-15 · CONSISTENCY · P3 · `ReferenceModel` and `ReferenceComponent` (and their managers) are near-copies
- Where: `Models/ReferenceData.cs:269-350` vs `Models/ReferenceComponents.cs:24-71` (Values map, indexer with trim/remove, `DisplayName`, `Completeness`, `ModifiedDisplay`, `Clone`, JSON helpers); `Models/ReferenceDataManager.cs:103-178` vs `Models/ReferenceComponents.cs:192-238` (add/update with `EnsureUnique`, the `Value {key}` audit loop duplicated at `ReferenceDataManager.cs:172-173` and `ReferenceComponents.cs:234-235`).
- Why it matters: a fix to the value indexer, audit diff or uniqueness rule must be repeated; they already differ (the model update also rewrites `Units`; the component `GetComponents` tolerates a missing table, `GetReferenceModels` does not).
- Direction: shared base `ReferenceRecord` (Values, indexer, Completeness) and one `AuditValueDiff(before, after)` helper.
- Confidence: high.

### A05-16 · CONSISTENCY · P3 · `CalendarTaskRepository` repeats the calendar-overlap query and keeps two copies of the archive rule
- Where: `Models/CalendarTaskRepository.cs:110-138` (`GetTasksForDay`) and `:151-185` (`GetTaskCountsByDay`) hand-build commands with the same `StartAt < end AND EndAt > start AND OnCalendarSql AND viewer AND board` predicate that `CalendarTaskRepository.Boards.cs:158-163` (`GetTasksInRange`) writes again via `QueryTasks`; archive rule in SQL (`CalendarTaskRepository.cs:518-520`, literal `14`) and in C# (`CalendarTask.cs:92`, `BoardRules.ArchivesOn`; default `TaskBoard.DefaultArchiveAfterDays = 14`).
- Why it matters: `GetTasksInRange` lacks the `boardId` filter that its two siblings have; the SQL and C# archive definitions must be edited together, and the literal 14 is a third copy of the default.
- Direction: one `GetTasksInRange(first, last, viewer, boardId)` with `GetTasksForDay(day, ...) => GetTasksInRange(day, day, ...)`; build `ArchivedSql` from `TaskBoard.DefaultArchiveAfterDays`.
- Confidence: high.

### A05-17 · CONSISTENCY · P3 · Assignable-user list duplicates `UserManager.GetUsers` and disagrees on null access levels
- Where: `Models/CalendarTaskRepository.cs:80-104` (`WHERE AccessLevel IS NULL OR AccessLevel < 2`) vs `Models/UserManager.cs:26-35` and `Models/User.cs:108` (`CanUsePhysicistApplications(null) == false`); display-name building done three ways: `CalendarTaskRepository.cs:556` (`u.FirstName || ' ' || u.LastName`, becomes NULL if either is NULL, then falls back to username), `CalendarTaskRepository.Boards.cs:245` (`TRIM(COALESCE...)`), `CalendarTaskRepository.cs:423` (username only for audit).
- Why it matters: an account with a NULL access level can be assigned tasks although everywhere else it has no rights; a user with only a first name shows as their username on cards but as the full name in `ForgetUser`; the literal `2` is `AccessLevels.Client`.
- Direction: `UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications)`; use `User.DisplayName` semantics in one SQL fragment.
- Confidence: high.

### A05-18 · CONSISTENCY · P3 · `ShieldingManager.EnsureColumn` bypasses the `Db.HasColumn` migration convention
- Where: `Models/ShieldingManager.cs:89-103` (and 23 calls at `:61-83`), convention at `Models/CalendarTaskRepository.cs:72`
- Evidence: private `PRAGMA table_info` loop then `ALTER TABLE`, instead of `Db.HasColumn` + `Db.Execute(... ALTER TABLE ...)`.
- Direction: replace with the shared pattern (a table-driven loop like `CalendarTaskRepository.EnsureTables`).
- Confidence: high.

### A05-19 · CONSISTENCY · P3 · Small near-duplicate functions that could be one
- Where: `Models/User.cs:52-64` (`Initials`) and `Models/CalendarTask.cs:135-147` (`AssigneeInitials`) are the same switch; `Models/DashboardCharts.cs:172-194` (`WorkStates`, `DueStates`) and `:332-343` (`CalibrationStates`) all "group by an enum, emit slices in a fixed order, skip absent ones".
- Direction: `User.InitialsOf(string name)` shared helper; one `ByOrder<T>(IEnumerable<T>, IEnumerable<(T, string)>)` chart builder.
- Confidence: high.

### A05-20 · SPAGHETTI · P3 · Unrelated responsibilities share files and layers
- Where: `Models/ClientAccess.cs:163-365` (`UnitReport`, `UnitReportTypes`, `UnitReportManager` live in the client-access file); `Models/EquipmentManager.cs:18-19,307` (default admin credentials and `createTables` pass-through inside the site/unit manager); `Models/CalendarTask.cs:3,161` (Avalonia `Bitmap`), `Models/FloorplanItems.cs:82` (Avalonia `FormattedText` layout in a model setter chain), `Models/GlobalSearch.cs:61` (`ExportService.UnitLabel`), `Models/ShieldingDesign.cs:210` (`Services.ThicknessParser`).
- Why it matters: finding a class means knowing its host file; models cannot be unit-tested or reused without UI/service assemblies.
- Direction: move the three report types to `UnitReports.cs`; move credentials to `DatabaseSchema`; keep `Bitmap`/text measurement in view models/controls.
- Confidence: medium (the layering part is a judgement call).

### A05-21 · PERF · P3 · Get-by-id helpers load and parse the whole table
- Where: `Models/ReferenceDataManager.cs:95-100,137,204,316` (`GetReferenceModel`, `GetReferenceModelByUid`, `GetResources().FirstOrDefault`); `Models/ReferenceComponents.cs:186-189,219,252,289`; callers `Models/Testing/Suites/UnitAttributeReader.cs:61` and `Models/Testing/Suites/ForEachExpander.cs:107-109` (grepped, `Tests/` excluded)
- Evidence: `GetReferenceModels().FirstOrDefault(m => m.Id == id)` deserialises every model's JSON values for one row; `ReferenceComponents.GetFitted` does the same for the whole catalogue per unit.
- Why it matters: cost grows with the catalogue (the seeder adds hundreds of built-in models); test-suite expansion calls it per unit/for-each instance.
- Direction: `WHERE ID = $id` / `WHERE Uid = $uid` queries sharing the row mapper, or a cache invalidated on write.
- Confidence: medium (call counts per expansion not measured).

### A05-22 · PERF · P3 · Site visit planning scans all units and issues one query per unit
- Where: `Models/SiteVisit.cs:21` (`GetUnits().Where(SiteID == siteId)`), `:46-52` (`CompletedOn`: `GetSessions(id)` per unit, `GetSession` per completed session)
- Why it matters: N+1 queries and a full unit-table read each time the visit panel loads (`SiteViewModels.cs:210,257` call `CompletedOn` more than once).
- Direction: `EquipmentManager.GetUnitsForSite(siteId)` and one session query with `UnitID IN (...) AND TestDate = $day AND Status = 'Complete'`.
- Confidence: medium (`TestManager` not read).

### A05-23 · PERF · P3 · Design list query pulls the floorplan JSON of every design
- Where: `Models/ShieldingManager.cs:113-117` (`SELECT * FROM ShieldingDesigns WHERE UnitID = $unit`), mapped by `ReadDesign` at `:430-460` (summary says "without barriers")
- Why it matters: `FloorplanData` can be large per design and is read although a list shows only name/revision/status; every field also costs a `GetOrdinal` name lookup.
- Direction: select the list columns explicitly (leave `FloorplanData` to `GetDesign`).
- Confidence: medium (not checked whether the list view needs the floorplan).

### A05-24 · PERF · P3 · "Thumbnail" is a full-size decode of the attachment
- Where: `Models/CalendarTask.cs:163-174`, called for every attachment in `Models/CalendarTaskRepository.cs:221`; shown at 128x92 in `Views/TaskEditorView.axaml:150`
- Evidence: `Thumbnail = new Bitmap(stream)`.
- Why it matters: every attachment photo is decoded at camera resolution and kept in memory for the dialog's lifetime.
- Direction: `Bitmap.DecodeToWidth(stream, 256)`.
- Confidence: medium (Avalonia 12 API name to be checked).

### A05-25 · PERF · P3 · `ShieldingBarrier` conclusions re-run the thickness parser per property read
- Where: `Models/ShieldingDesign.cs:208-225` (`Additional` is a computed property used by `AdditionalText`, `NeedsMoreShielding`, `IsShieldingEnough`, `SummaryLine`)
- Why it matters: each binding pass over a barrier grid calls `ThicknessParser.AdditionalNeeded` up to four times per row.
- Direction: compute once when `Thickness`/`RequiredThickness`/`Material` change, or cache in a private field.
- Confidence: low (cost of the parser not read).

### A05-26 · DEAD · P3 · Six empty "report" placeholder classes
- Where: `Models/CTReport.cs`, `Models/FluoroscopyReport.cs`, `Models/MRIReport.cs`, `Models/MammographyReport.cs`, `Models/NuclearMedicineReport.cs`, `Models/XRayReport.cs`
- Evidence: bodies are empty nested classes (`class CT { }`, `class RFRoom{}` ...) plus `XRayReport.Portable` with public fields. Grepped `\b(CTReport|FluoroscopyReport|MRIReport|MammographyReport|NuclearMedicineReport|XRayReport)\b` and `XRayReport|\.Portable\b` over all .cs/.axaml: no reference outside their own files.
- Direction: delete the six files.
- Confidence: high.

### A05-27 · DEAD · P3 · `Units.FacilityName` and `Units.SubfacilityName` are never populated
- Where: `Models/Units.cs:18-19`; `Models/ShieldingReportService`-side read at `Services/ShieldingReportService.cs:270`
- Evidence: `ReadUnit` (`EquipmentManager.cs:149-156`) sets neither; grepped `FacilityName\s*=` (only site assignments) and `SubfacilityName` (only the declaration).
- Why it matters: `s.FacilityName ?? u.FacilityName` can never use its fallback and the properties look like stored data.
- Direction: remove both properties and the fallback.
- Confidence: high.

### A05-28 · DEAD · P3 · Members only tests reach, an unreachable branch, a stale comment
- Where: `CalendarTaskRepository.cs:144` (`GetTaskDays`, only `Tests/.../CalendarTests.cs`), `DashboardCharts.cs:396` (`CompletedTestMonths`, no caller anywhere), `ClientAccess.cs:254` (`UnitReportManager.CountReportsByUnit`, only `ClientReportViewerTests.cs:270`), `UserManager.cs:307` (`CountAdministrators`, tests only), `UserAuthentication.cs:90` (`TryLogin`, tests only, its `type` parameter is unused), `CalendarTask.cs:27,33` (`CreatedByUserId`, `ApprovedByUserId`: read at `CalendarTaskRepository.cs:582,586`, grepped *.cs/*.axaml: never displayed or used outside one test assertion); `Floorplan.cs:121-128` (`ContributionsFor`'s one-source branch is unreachable from production because its only non-test caller `CombinedSourcesFor` returns null for fewer than two sources at `:152`); `ReferenceComponents.cs:129` (summary says "Plural label ... 'X-ray detectors'", code returns the singular).
- Method: greps with `Tests/` excluded by path prefix (`grep -v '^Tests/'`).
- Direction: delete or make them test helpers; remove the unreachable branch; fix the comment.
- Confidence: high for the grep results, medium for "dead" of the two `CalendarTask` properties (sync/report use not checked).

#### Files with no findings
Models/CalendarTask.cs (only items in 24 and 28), Models/CtProtocols.cs (ACR limits agree with the 12/12/2019 values; only the culture note in 04), Models/FloorplanItems.cs, Models/GlobalSearch.cs, Models/PerformanceAverages.cs, Models/PracticeBrand.cs, Models/ReferenceModelFields.cs, Models/ReferenceModelSeeder.cs, Models/SitePointsOfContact.cs, Models/Sites.cs, Models/UserAuthentication.cs (only item 28)

#### Not covered
Nothing: all 34 files were read in full. Not verified: `BoardRules`, `AuditTrail`, `Db`, `TestManager`, `ThicknessParser`, `ReleaseManager` and `PasswordHasher` internals; no build or run was possible.

## A06: `Models/Reporting`, `Models/Simulation`

Read in full: all 28 files of the slice (Models/Reporting 14 files, Models/Simulation 14 files). Callers outside the slice were grepped where a claim depends on them.

### A06-01 · PERF · P2 · Phantom solids are rebuilt on every `StudySettings.Defaults`/`Settings(study)` call, which the study list and the set-up screen make several times per study
- Where: `Models/Simulation/StudySettings.cs:122-137` (`ModuleCentresZMm`), `:108-116` (`WithModuleSlices`), `:85-99` (`Defaults`); cost is triggered from `Services/Simulation/SimulationRequestMapper.cs:61-62`, `ViewModels/Simulation/StudyStates.cs:96-121,134-141`, `ViewModels/Simulation/StudyRow.cs:105,111`, `ViewModels/Simulation/StudyScreenViewModel.Setup.cs:103`
- Evidence: `foreach (var module in phantom.Modules) { var bounds = module.Regions.Select(r => r.Solid.Build().Bounds).Aggregate(Box3.Empty, ...)`; `Settings(study)` does `Phantom(study)` (parse snapshot JSON) -> `Defaults(Unit(study), unitPhysics, phantom)` -> `WithModuleSlices` -> `Read(...)`.
- Why it matters: `StudyStates.RecipeOf` calls `TechniqueOf(study)` and then `LimitedKernelOf(study)` which calls `TechniqueOf(study)` again, so one `RecipeOf` = 2 full `Settings()` calls. `StudyRow.RecipeText` and `StudyRow.SubtitleText` each call `RecipeOf`, so a list row costs 4 phantom parses + 4 rebuilds of every region solid. `OnSetupChanged` runs `RecipeOf` on every set-up edit. The module slices only matter for fields the stored JSON lacks (a brand new Draft that stores "{}"), so for nearly every call the result of the solid builds is thrown away by `Read`.
- Direction: make the slice defaults lazy (compute `WithModuleSlices` in `Settings()` only when `ParametersJson` lacks `sliceCount`/`sliceSpacingMm`/`sliceCentreZMm`), and/or cache module centres per (phantom snapshot, placement); in `RecipeOf` call `TechniqueOf` once and pass it to the kernel helper.
- Confidence: medium (call chain traced by reading; the cost of `Solid.Build()` and whether the Studies list binds both text properties was not measured/verified in the axaml).

### A06-02 · BUG · P3 · `DraftAutosave.Save` clears the pending value before saving, so a failed autosave is silently dropped and `FlushSetup` then reports success
- Where: `Models/Simulation/DraftAutosave.cs:57-63`; consumers `ViewModels/Simulation/StudyScreenViewModel.Setup.cs:121-129,143-147`, `StudyScreenViewModel.Actions.cs:154-155`
- Evidence: `var value = _pending!; _pending = null; _save(value);` and in the consumer `SaveSetupNow` wraps the write in `Try(...)` (exception swallowed, toast shown), `FlushSetup` starts with `if (_setupAutosave is not { HasPending: true } autosave) return true;`
- Why it matters: a timer tick whose `SimulationManager.SaveDraft` fails (database busy, disk error) leaves `HasPending == false` and nothing retries; the user sees one toast. Later `FlushSetup()` (leaving the screen, Duplicate) sees "nothing waited" and returns true, so Duplicate copies the stale stored row and leaving the screen loses the last edits. The doc comment says the clearing is deliberate (avoid repeat per tick), but the consequence for flush is not handled.
- Direction: keep the value as `_pending` (or a separate `_failed` slot) when `_save` throws or reports failure, back off instead of retrying each tick, and let `Flush` retry once; make the owner's `Try` result flow back (e.g. `Action<T>` -> `Func<T,bool>`).
- Confidence: medium (traced DraftAutosave and the Setup/Actions callers; Acquire itself uses the in-memory `stored` so it is not affected; not run).

### A06-03 · CONSISTENCY · P2 · Three parallel per-`PropertyKind` validators and two parallel placement rule sets already disagree
- Where: `Models/Reporting/LayoutEditor.cs:453-505` (`CheckValue`) and `:348-420` (`Place`, `CheckSubtree`, `ColumnLevels`); `Models/Reporting/LayoutJson.cs:377-414` (`Reader.CheckKind`); `Models/Reporting/TemplateValidator.cs:186-244` (`CheckProp`), `:132-167` (`CheckPlacement`, `CheckChildren`)
- Evidence: each file has its own `switch (p.Kind)` over Text/Choice/Integer/Number/Boolean/OrderedChoices/Widths/InfoRows/TestId/Section. Examples of divergence: Widths is "2 or 3 positive numbers" in `LayoutEditor` and `TemplateValidator` but "any list of numbers" in `LayoutJson.Reader` (`w.Any(n => !IsNumber(n))`); Choice membership and Min/Max are enforced by editor and validator but not by the reader; the validator never checks that a Text/ImagePath value is a string (the reader does); the editor refuses a placement the validator would flag with different wording ("A {name} block can't be placed in..." vs "An {name} can't be placed in...", the validator message drops the word "block").
- Why it matters: every new `PropertyKind` or rule (a new block type, a new range) must be added in three switches; a miss makes the designer accept something import/publish rejects, or the reverse (an imported file is read with a Choice outside the list and only fails at publish).
- Direction: put the check on `PropertyDescription` (`string? Check(JsonNode value)`, with Range/Choices already on the record) and call it from all three; do the same for placement (`BlockCatalogue.CanPlace(type, region, columnDepth)` and `ColumnLevels`) so editor and validator share one function and one message.
- Confidence: high for the duplication and the listed divergences (read side by side); low for how often it bites in practice.

### A06-04 · CONSISTENCY · P3 · Page/style limits and id/colour regexes are literals in two files
- Where: `Models/Reporting/TemplateValidator.cs:30,32,77-84` vs `Models/Reporting/LayoutEditor.cs:52-71`
- Evidence: `LayoutEditor` declares `PageSizes`, `PageOrientations`, `MinMargins=18`, `MaxMargins=72`, `MinBaseSize=8`, `MaxBaseSize=12`, `IdPattern`, `AccentPattern`; the validator repeats `Size is not ("Letter" or "A4")`, `page.Margins is < 18 or > 72`, `page.BaseSize is < 8 or > 12` and an identical `AccentPattern`/similar `IdPattern`; the messages hard-code "18 to 72" / "8 to 12".
- Why it matters: changing a limit in one place makes the designer and publish disagree (a margin the editor accepts fails publish).
- Direction: have the validator use the `LayoutEditor` constants (or move them to `PageSettings`/`StyleSettings` as static members).
- Confidence: high.

### A06-05 · CONSISTENCY · P3 · The block tree is walked and indexed five different ways
- Where: `Models/Reporting/BlockTargets.cs:54-78` (`RegionList`, `Find`), `Models/Reporting/LayoutEditor.cs:292-333` (`RegionList`, `Locate`, `Find`, `Subtree`, `AllBlocks`), `Models/Reporting/TemplateExchange.cs:96-104` (`Enumerate`), `Models/Reporting/TemplateDiff.cs:131-152` (`Flatten`/`Walk`), `Models/Reporting/TemplateValidator.cs:90-130` (`Walk`)
- Evidence: `RegionList` is a byte-for-byte duplicate `switch` on `BlockTarget.Header/Body/Footer` in `BlockTargets` and `LayoutEditor`; `BlockTargets.Locate` and `LayoutEditor.Locate` both do "find block by id through columns" with different result shapes (`BlockLocation` vs private `Location`).
- Why it matters: any change to the block model (a third container kind, a different column representation) needs five edits; `BlockTargets.Step` positions must also stay in step with `LayoutEditor.Move` semantics by comment only.
- Direction: add `ReportLayout.Region(string)` and `ReportLayout.AllBlocks()` (block + path/container) and one `Locate` returning region/parent/column/index; build `BlockTargets`, `LayoutEditor`, `TemplateDiff.Flatten` and `TemplateExchange.Slots` on them.
- Confidence: high.

### A06-06 · CONSISTENCY · P3 · JSON scalar helpers are re-implemented in six places with different semantics
- Where: `Models/Reporting/LayoutEditor.cs:424-450` (`AsString/AsBool/AsNumber/AllStrings`), `Models/Reporting/LayoutJson.cs:188-190,416` (`IsNumber/IsString/IsBool/AllStrings`), `Models/Reporting/TemplateValidator.cs:285-304` (`Text/Texts/Number`), `Models/Reporting/ReportLayout.cs:98-108` (`ReportBlock.Number`), `Models/Reporting/TemplateExchange.cs:331-352`, plus the catalogue/preset builders `BlockCatalogue.Entries.cs:15-23` (`Str/Num/Int/Bool/Strings/Numbers`) and `BlockPresets.cs:109-117` (`S/B/Strings/Numbers`)
- Evidence: `ReportBlock.Number` accepts numeric strings (`double.TryParse` on a string value) while `AsNumber`/validator `Number` reject them; `AsNumber` goes through `double.Parse(v.ToJsonString())` while the validator tries `TryGetValue<double/int/long/decimal>`; `Strings(...)`/`Numbers(...)` literal builders are identical in `BlockCatalogue.Entries.cs` and `BlockPresets.cs`.
- Why it matters: a value such as `"12"` is read as 12 by the renderer (`ReportBlock.Num`), but reported as a wrong type by the reader and unchecked by the validator.
- Direction: one internal `JsonValues` class (`Text`, `Texts`, `Number`, `Bool`, plus `Arr(params string[])`/`Arr(params double[])` builders) used by all of them.
- Confidence: high for duplication; medium that the string-number difference is reachable (the reader rejects it at load, so only in-memory edits could hit it).

### A06-07 · CONSISTENCY · P3 · `BlockSummaries` repeats catalogue defaults that `ReportBlock` already applies
- Where: `Models/Reporting/BlockSummaries.cs:96-97,154,162,178`
- Evidence: `block.Num("height") ?? 12`, `block.Num("thickness") ?? 0.75`, `block.Num("sessions") ?? 10`, `block.Num("perRow") ?? 2`, `block.Flag("showSigned", true)`; `ReportBlock.Raw` (`ReportLayout.cs:81-85`) already falls back to the catalogue default (`Num(12)`, `Num(0.75)`, `Int(10)`, `Int(2)`, `Bool(true)`) in `BlockCatalogue.Entries.cs`.
- Why it matters: the second copy can only be reached for a block type whose property has no default; today it is dead, and if a catalogue default changes the summary text silently disagrees with the rendered block.
- Direction: drop the `??` literals (use `block.Num(...) is { } v ? ... : ...` only where the catalogue default is null).
- Confidence: high.

### A06-08 · CONSISTENCY · P3 · `BlockPresets.PreferredRegion` is a separate switch keyed by preset key
- Where: `Models/Reporting/BlockPresets.cs:34-39` vs the table at `:74-100`
- Evidence: `"pageHeader" => BlockTarget.Header, "pageFooter" => BlockTarget.Footer`; the `BlockPreset` record (`:13`) has no region field.
- Why it matters: a new preset that belongs in the header/footer needs a second edit in a different method, otherwise it lands in the body and `LayoutEditor` refuses or misplaces it.
- Direction: add `string? Region` to `BlockPreset` and set it where the preset is declared; delete the switch.
- Confidence: high.

### A06-09 · PERF · P3 · Every `ReportBlock` property read does a linear catalogue scan
- Where: `Models/Reporting/ReportLayout.cs:81-85` (`Raw`), `Models/Reporting/BlockCatalogue.cs:103-104` (`Find`)
- Evidence: `Props.TryGetPropertyValue(...)` then `BlockCatalogue.Find(Type)?.Properties.FirstOrDefault(p => p.Name == name)?.Default`; `Find` is `All.FirstOrDefault(...)` over a 20-entry list; the same `Find` is called per block by `LayoutEditor.CheckSubtree`, `TemplateValidator.CheckBlock`, `LayoutJson.ReadBlock`, `BlockSummaries.Summarize`.
- Why it matters: the renderer reads 5-12 properties per block per page and the designer canvas calls `Summarize` for each block on every redraw; each read is two LINQ scans and a delegate allocation. Small per call, but it is in the repeated path.
- Direction: `BlockCatalogue` keeps a `Dictionary<string, BlockDescription>` (ordinal) and each `BlockDescription` a `Dictionary<string, PropertyDescription>`.
- Confidence: medium (not measured; only matters for large templates).

### A06-10 · BUG · P3 · `ReportTemplateManager.CreateDraft` checks "no draft yet" outside the transaction that inserts
- Where: `Models/Reporting/ReportTemplateManager.cs:256-281` (`GetTemplate`, `GetDraft` on their own connections, then `Db.Open()`/`BeginTransaction`/`InsertVersion`)
- Evidence: `if (GetDraft(templateId) is not null) throw ...` precedes `using var connection = Db.Open(); using var transaction = ...; draft.Id = InsertVersion(...)`; the guard is only backed by the unique index `UX_ReportTemplateVersions_OneDraft`.
- Why it matters: two administrators (multi-user sync) pressing New draft together: the loser gets a raw `SqliteException` (constraint failed) instead of `TemplateLifecycleException("This test report template already has a draft.")`. `ImportDraft` already does the check inside its transaction.
- Direction: move the template/draft/base-version reads into the transaction (use `Db.Query(transaction, ...)` as `ImportDraft` does), or catch the constraint error and rethrow as `TemplateLifecycleException`.
- Confidence: medium (race reasoning only; not run).

### A06-11 · BUG · P3 · `SimulatedUnitPhysics.FromJson` turns members a stored JSON lacks into `false` instead of the defaults
- Where: `Models/Simulation/SimulatedUnitPhysics.cs:22,39-50`
- Evidence: `FromJson` returns `Default` only for empty / `{}` / unreadable; otherwise `JsonSerializer.Deserialize<SimulatedUnitPhysics>(json, Options)` into a positional record, where a missing `scatterCorrection`/`boneCorrection`/`noise` becomes `false` (and a missing `scatter` becomes `Off`) while `Default` has them on.
- Why it matters: any `PhysicsJson` written by a build with fewer toggles (or a hand-edited/synced row) silently starts new studies with physics off. `StudySettings.Read` in the same folder solves this with nullable DTOs and per-member fallbacks; this type does it differently.
- Direction: reuse the DTO-with-fallback pattern (`Scatter ?? Default.Scatter` etc.).
- Confidence: medium (today `ToJson` always writes all four, so only a future toggle or a foreign row triggers it; unit-physics rows read elsewhere not checked).

### A06-12 · DEAD · P3 · Unused overloads and placeholders in `SimulationManager`
- Where: `Models/Simulation/SimulationManager.cs:62-63` (`InGroup`), `:169` (`Acquire(int)`), `:194-195,199-206` (both `Complete`), `:209` (`Fail(int,string)`), `Models/Simulation/SimulationManager.Reconstructions.cs:35` (`AddReconstruction(SimulationReconstruction)`), `Models/Simulation/SimulationManager.Actions.cs:114-118` (`SharedRefusal`)
- Evidence: grep over `/home/claude/oly/src` (`--include=*.cs`): production code only calls `Acquire(id, by)` (`SimulationJobs.cs:120`), `CompleteAcquisition` (`SimulationJobs.Acquisition.cs:108`), `Fail(id, msg, job.By)` (`:122`), `AddReconstruction(reconstruction, job.By)` (`SimulationJobs.Reconstruction.cs:102`); `Complete(...)`, `Acquire(int)`, `Fail(int,string)`, `AddReconstruction(rec)` and `InGroup` appear only in `Tests/`; `SharedRefusal` is declared and read only inside `SimulationManager.Actions.cs` and is never assigned.
- Why it matters: `Complete` is a second, weaker way to finish an acquisition (no reconstruction row) next to `CompleteAcquisition`; the single-argument overloads read `GlobalConfig.currentUser`, which the job design deliberately avoids; `SharedRefusal` is a Phase-13 hook that does nothing.
- Direction: delete the unused overloads (move test-only helpers into the tests), keep `Complete`'s body only as `CompleteIn`; remove `SharedRefusal` until sharing exists.
- Confidence: high that no production caller exists (whole-repo grep, `SimulationManager.<name>(` and unqualified use inside the partial class checked); the dev may intend `InGroup` for the group feature.

### A06-13 · BUG · P3 · `Duplicate` refuses a study whose saved phantom/unit was deleted, and the guard's rationale is stale
- Where: `Models/Simulation/SimulationManager.Actions.cs:41-45`, `Models/Simulation/SimulationManager.cs:24-26,282-286` (`CheckSources`)
- Evidence: `if (copy.PhantomId is null && string.IsNullOrWhiteSpace(copy.BuiltInPhantomKey)) throw new InvalidOperationException(PhantomSourceMessage);` and the class summary says CreateStudy "needs exactly one of each to take the snapshots", but `CreateStudy` does not take snapshots from the link: it stores `study.PhantomSnapshotJson`/`UnitSnapshotJson` as given (`SetupParameters`).
- Why it matters: a Complete/Draft study whose saved phantom was deleted (allowed and designed: "keep their snapshot, lose the link") can still be acquired, but Duplicate fails with the wrong message ("Choose one synthetic phantom...") the user cannot act on.
- Direction: let `CreateStudy` accept zero links when both snapshots are non-empty (`HasSnapshot`), as `SaveDraft`/`Acquire` already do; keep the exactly-one rule only for a fresh study with empty snapshots.
- Confidence: medium (read the code paths; tests in `SimulationSourceRuleTests` may pin the current behaviour - not read).

### A06-14 · BUG · P3 · `UndoReconstruction` skips a default reconstruction, so the manager can strand a row naming a missing folder
- Where: `Models/Simulation/SimulationManager.Jobs.cs:63`, `Models/Simulation/SimulationManager.Reconstructions.cs:62-64,115-140`
- Evidence: `DELETE FROM SimulationReconstructions WHERE ID = $r AND IsDefault = 0`; `InsertReconstruction` makes a reconstruction the default when the study has none (`COUNT(*) == 0`); `DeleteReconstruction` has no "keep the last one" rule (that rule exists only in the view model: `CanDeleteReconstruction() => ... Reconstructions.Count > 1`, `StudyScreenViewModel.Recon.cs:297`).
- Why it matters: if a study has no reconstruction (all removed through the manager API, or a race with two windows) and a reconstruction job's files then fail to move, the new row becomes the default, `UndoReconstruction` leaves it in place, and the study lists a reconstruction whose folder does not exist. Via the normal UI it is not reachable.
- Direction: drop `AND IsDefault = 0` (promote the newest remaining row afterwards as `DeleteReconstruction` does) and enforce "not the last one" in the manager if it is a rule.
- Confidence: low (API-level reasoning; UI guard makes it unreachable in normal use).

#### Files with no findings
Models/Reporting/BlockCatalogue.Entries.cs (only the helper duplication noted in -06), Models/Reporting/BodySheets.cs, Models/Reporting/ReportTokenNames.cs, Models/Reporting/TemplateDiff.cs, Models/Reporting/TemplateExchange.cs, Models/Reporting/LayoutJson.cs, Models/Simulation/IterativeMethods.cs, Models/Simulation/PhantomManager.cs, Models/Simulation/ReconstructionSettings.cs, Models/Simulation/SimulatedUnitManager.cs, Models/Simulation/SimulationLayout.cs, Models/Simulation/SimulationRecords.cs, Models/Simulation/SimulationSchema.cs, Models/Simulation/UserSimulationSettingsManager.cs (no standalone findings; see -03/-06 for shared patterns).

#### Not covered
(none) - every file in the bundle was read in full. Not verified: view/axaml bindings that consume these models; the behaviour of `Olympus.Simulation` library types (`Solid.Build`, `PhantomPlacement`), `ExportEnvelope`, `Modalities`, `AuditTrail` internals.

## A07: `Models/Testing`, `Models/Testing/Suites`, `Models/Testing/Suites/Formulas`

Slice: Models/Testing (InstrumentManager, ReportDeliveries, SessionMode), Models/Testing/Suites (ExportEnvelope, FleetAverages, ForEachExpander, LegacyProtocolMapper, LibraryCopy, OverrideOpBuilder) and Models/Testing/Suites/Formulas (the formula language: lexer, parser, validator, evaluator, typesetter, page evaluator, dependency graph, SuiteTestEvaluator). All 34 files read in full.

### A07-01 · PERF · P2 · No parse cache: every evaluation re-lexes and re-parses the same formula text several times
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:271,276-281,330,340,351`; `FormulaEvaluator.cs:49`; `PageEvaluator.cs:42,47,59,79`; `PageReadAnalysis.cs:45,49`; `SuiteDependencyGraph.cs:70,105`; caller `ViewModels/TestSessionEditorViewModel.cs:268-283`
- Evidence: `var formula = FormulaParser.Parse(test.Formula);` (SuiteTestEvaluator.cs:271), then `var parsed = FormulaParser.Parse(limit);` (:279) for the read-tests scan, then `FormulaEvaluator.Evaluate(test.Limits!.Pass, scope)` (:330) which parses the same limit text again (FormulaEvaluator.cs:49).
- Why it matters: `ReevaluateFrom` runs `EvaluateSuiteEntry` for the changed test and every transitive dependant on every reading edit. Each of those calls parses the formula once, each limit twice (read-tests scan, then evaluation), and the applies text once or twice (`Evaluate` plus `FormulaParser.Parse(test.Applies)` in the failure path). Nothing memoises `FormulaParser.Parse`, although `ParseResult`/`Expr` are immutable. Cost grows with suite size on every keystroke; there is already a perf test with a 5 s budget (`Tests/Perf/PageEvaluatorPerfTests.cs`).
- Direction: add a small bounded cache inside `FormulaParser.Parse(text, sessionVariables, rowVariables)` keyed by the triple (or cache the parsed `Expr` on `SuiteTest`/page nodes), and make `SuiteTestEvaluator.Numeric` parse each limit once and pass the `Expr` to `FormulaEvaluator.Evaluate(Expr, scope)` (the overload already exists).
- Confidence: high on the repeated parsing (traced); medium on real-world cost (not profiled).

### A07-02 · PERF · P2 · PageEvaluator.Evaluate rebuilds the whole test + page dependency graph and read analysis on every call
- Where: `Models/Testing/Suites/Formulas/PageEvaluator.cs:16`; `SuiteDependencyGraph.cs:91-118`; `SuiteTestEvaluator.cs:158-159`; caller `ViewModels/TestSessionEditorViewModel.Pages.cs:184`
- Evidence: `var graph = SuiteDependencyGraph.Build(tests,definitions).PageGraph!;` (PageEvaluator.cs:16). That `Build` calls `Build(tests)` (:93: parses every test formula, runs Tarjan and Kahn), builds the page graph, then runs `PageReadAnalysis.Analyze(pages,tests)` (:114) and fills `_pagesRead` for every test, none of which PageEvaluator uses (it only reads `PageGraph.Order/Unordered`).
- Why it matters: each page edit in the testing dialog calls `PageEvaluator.Evaluate(_pageSlots, _suite.TestList, ...)`; `EvaluateSuite` then builds `SuiteDependencyGraph.Build(tests)` a second time (SuiteTestEvaluator.cs:159). So one recalculation parses all test formulas about three times, plus the page formulas two more times in PageEvaluator itself. `_suite.TestList` also allocates a new list each access (ResolvedSuite.TestList).
- Direction: build the page-only graph through a separate `SuiteDependencyGraph.BuildPages(pages)` (no test graph, no read analysis) and cache it per resolved suite/session; reuse one test graph for `EvaluateSuite`.
- Confidence: medium (traced the calls; not measured).

### A07-03 · BUG · P3 · SuiteTestEvaluator.Evaluate defaults to re-evaluating the pages for this one test only, blanking cells other tests need
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:83,85`; `PageEvaluator.cs:19-35,40-42`
- Evidence: `bool evaluatePages = true)` ... `if (pages is not null && !notPerformed && evaluatePages) PageEvaluator.Evaluate(pages,new[] { test },constants,unit);`
- Why it matters: `PageEvaluator.Evaluate` first clears `Value`/`Error` of every calculated page cell (:26,:32) and then recomputes only the nodes `required` by the tests passed in plus yes/no nodes. Called with a single test, every calculated cell that only other tests read is left empty (E314/E317 for those tests if they are evaluated afterwards without re-running pages). Both production callers (`TestSessionEditorViewModel.cs:283`, `.Pages.cs:71`) pass `evaluatePages: false`, so today it is a trap in the default, not a live failure.
- Direction: make the default `false` (or remove the parameter and require callers to call `PageEvaluator.Evaluate(pages, allTests, ...)` first); keep tests that rely on the default by calling the page step explicitly.
- Confidence: high on the code path; low that it affects users today (greppped `SuiteTestEvaluator.Evaluate(` across the repo: only tests rely on the default).

### A07-04 · BUG · P3 · Page dependency graph counts row-only `count({data...})` references as value dependencies, PageEvaluator and PageReadAnalysis do not
- Where: `Models/Testing/Suites/Formulas/SuiteDependencyGraph.cs:106`; `PageEvaluator.cs:38,49`; `PageReadAnalysis.cs:36,38`; `FormulaWalker.cs:80,102-109`
- Evidence: graph: `var deps = FormulaWalker.DataReferences(root).Select(r => r.NodeId).ToList();` vs evaluator: `.Where(r => !r.RowReference)` (PageEvaluator.cs:38 and :49).
- Why it matters: `DataReferences` marks the argument of `count(...)` as `RowReference` (the evaluator then only needs row positions, `PageVariable(..., rowOnly: true)`). The graph still adds an edge, so a calculated column such as `count({data.p.t.b})` whose column `b` reads back `{a}` is reported as a circular reference (F209, `FormulaValidator.ValidatePages`) and ordered into `Unordered`, although evaluation would not read any value cycle. The three consumers of the same references disagree.
- Direction: filter `!r.RowReference` in `SuiteDependencyGraph.Build(tests, pages)` (or expose one `ValueReferences(root)` helper in FormulaWalker used by all three).
- Confidence: low-medium (inferred from the three code paths; did not run a case or check the intended behaviour in `PageDependencyTests`).

### A07-05 · BUG · P3 · Comparison operators use three different tolerances, so `<`/`>` and `<=`/`>=`/`=` can all be true together
- Where: `Models/Testing/Suites/Formulas/FormulaEvaluator.cs:533-538,559-560`
- Evidence: `case "<": return FormulaValue.Of(l < r);` ... `case "<=": return FormulaValue.Of(l <= r + Tolerance);` ... `AlmostEqual` = `Math.Abs(a - b) <= Tolerance * Math.Max(1, ...)`.
- Why it matters: strict `<`/`>` have no tolerance, `<=`/`>=` add an absolute 1e-9, `=` is relative to magnitude. For `l = r + 5e-10`: `l > r` and `l <= r` are both true; for `l = 1e6 + 1e-4` and `r = 1e6`: `l = r` is true and `l > r` is true. A `pass` formula written as `{x} <= 5 and {x} > 5` or a guard `not ({x} >= 5)` versus `{x} < 5` gives different answers inside the band. The comment says the tolerance is "as for limits", but `TestFormat.WithinLimits` (not in this slice) is the real limit check.
- Direction: define strict comparisons as the exact complement of the tolerant ones (`l < r - Tolerance`, `l > r + Tolerance`) and use one relative-or-absolute rule for all six operators.
- Confidence: medium (arithmetic traced; band is 1e-9 so rarely visible; did not check the spec section 4.1 wording).

### A07-06 · BUG · P3 · `and`/`or` evaluate both sides, so a guard on the left cannot protect the right side
- Where: `Models/Testing/Suites/Formulas/FormulaEvaluator.cs:506-517`
- Evidence: `var left = AsBoolean(leftValue, b.Left); var right = Boolean(b.Right); return FormulaValue.Of(left && right);`
- Why it matters: `{d} != 0 and 1/{d} > 2` fails with E302 when `d` is 0, and `{x} > 0 and ln({x}) < 1` fails with E305 for `x <= 0`. `cases(...)` evaluates lazily, so the language is inconsistent. `docs/formula-language.md` does not say either way (grep for short-circuit/both sides found nothing).
- Direction: short-circuit (`left && Boolean(right)`) or document that both sides always evaluate; the validator/typesetter need no change.
- Confidence: low-medium (behaviour is certain; whether it is intended is not stated anywhere I could find).

### A07-07 · CONSISTENCY · P3 · Evaluator has private `Min`/`Max` that duplicate `FormulaMath.Min`/`Max`, and drop their empty-list guard
- Where: `Models/Testing/Suites/Formulas/FormulaEvaluator.cs:769-781,314,221-223,731-732`; `FormulaMath.cs:90,93`
- Evidence: `var best = values[0]; foreach (var v in values) if (v < best) best = v;` (evaluator) vs `x.Count < 1 ? TooFew("min", 1) : Ok(x.Min())` (FormulaMath).
- Why it matters: `FormulaMath.Min/Max` are only referenced by tests (grep: no non-test callers), while the evaluator uses its own unguarded copies. `PageStatistic("min"/"max"/"range", values)` is reachable with an empty `values` array when a page table has no reading column and no `StatColumns` (`RowVariable` / `{data..r1.min}`), which would throw `IndexOutOfRangeException` out of a method documented as "never an exception" (only `EvalAbort` and `InsufficientExecutionStackException` are caught, :68-75). `SuiteValidator` requires a reading column (SuiteValidator.cs:466), so only unvalidated draft definitions in the live preview can reach it.
- Direction: call `Result(FormulaMath.Min(list), at)` / `Max` from the evaluator and delete the private copies.
- Confidence: medium on duplication; low on the crash (did not run it).

### A07-08 · CONSISTENCY · P3 · The same language tables are copied in several places (input properties, row statistics, Greek letters, built-in constants, colour hue)
- Where: input properties: `FormulaValidator.cs:143-146`, `FormulaEditorModel.cs:31-34`, `FormulaEvaluator.cs:207-242`; row statistics: `FormulaValidator.cs:676`, `FormulaEditorModel.cs:245`, `FormulaEvaluator.cs:309-318`; Greek letters: `FormulaParser.cs:43-47`, `FormulaTypesetter.cs:48-56`, `FormulaEditorModel.cs:45-51`; built-in constants: `FormulaValidator.cs:149`, `FormulaEditorModel.cs:54`, `FormulaEvaluator.cs:345-348`; hue of a variable kind: `FormulaEditorModel.cs:145-150` vs `FormulaTypesetter.cs:89-96`
- Evidence: `{ "average", "mean", "target", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last", "worst" }` appears verbatim in the validator and the editor model.
- Why it matters: adding a property (or statistic) means editing the evaluator switch, the validator array and the editor list; missing one gives a property that completes but fails validation, or validates but is not evaluated. The two hue mappings already differ: the editor colours `{fleet.x.mean}` as Input (falls to the `else`), the typesetter gives Fleet the Test hue.
- Direction: one `FormulaLanguage` static class (properties, row statistics, Greek table with letters, built-in constants, `HueOf(kind)`) used by lexer/parser/validator/evaluator/typesetter/editor model.
- Confidence: high (compared the literals).

### A07-09 · CONSISTENCY · P3 · The evaluation scope is assembled in three places with different duplicate-handling
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:100-103,217-218,246-248`; `PageEvaluator.cs:53-56`
- Evidence: applies: `scope.Constants[c.Id] = c.Value;`; numeric: `scope.Constants.TryAdd(c.Id, c.Value);`; page evaluator: `scope.Constants[c.Id] = c.Value;`
- Why it matters: with two constants of the same id (the validator reports only built-in ids, `FormulaValidator.cs:667`) the applies/page scopes see the last value while the numeric scope sees the first, so one test's applies and formula can disagree. Same for `scope.Inputs.TryAdd`.
- Direction: a `FormulaScope.ForSuite(constants, unit, pages, componentKey)` factory used by all three; decide first-wins or last-wins once (and make the validator reject duplicate constant ids).
- Confidence: medium (duplicate constant ids may already be rejected by `SuiteValidator`, not checked).

### A07-10 · CONSISTENCY · P3 · Redundant `FormulaParser.Parse` overloads and ad hoc regexes
- Where: `Models/Testing/Suites/Formulas/FormulaParser.cs:49,56,58,40-41,529,531`; `FormulaWalker.cs:102`; `FormulaEditorModel.cs:263`
- Evidence: `Parse(string?)`, `Parse(string?, bool)` and `Parse(string?, bool = false, bool = false)` all exist; `Regex.IsMatch(parts[i],"^[A-Za-z][A-Za-z0-9_]*$")` is inline while `Name` is a compiled static regex three lines above.
- Why it matters: three entry points for one function (the first two just forward to the third) and per-call regex construction through the static `Regex` cache in the parse and typeset paths; harder to see which flags a call uses.
- Direction: keep the single optional-parameter overload; hoist the inline patterns to `static readonly Regex` fields (`DataPart`, `RowToken`).
- Confidence: high.

### A07-11 · DEAD · P3 · Members only the tests use, or nothing uses, or unreachable branches
- Where: `FormulaGuide.cs:42,46,32-33,80-112` (`DescriptionFor`, `FunctionNames`, `FunctionRows`: only `FormulaGuideTests`/`PortedEvaluatorTests`); `ForEachKinds.cs:20,23` (`All`, `VariablePrefixes`: no references anywhere outside the declaring file); `FormulaError.cs:111` (`IsEvaluation`: test only); `SuiteDependencyGraph.cs:125` (`DirectDependants`: test only); `ReportDeliveries.cs:94-96` (`DeleteForSession`: no references; `EquipmentManager.cs:269` repeats the DELETE inline); `ExportEnvelope.cs:58,64` (`baseName` parameter assigned to `_` and ignored; callers `TemplateExchange.cs:205`, `SuiteJson.Images.cs:139` still pass it); `FormulaParser.cs:392`, `FormulaValidator.cs:335`, `FormulaEvaluator.cs:151` (`... is "pi" or "e"`: a `SymbolExpr` is only created for `GreekLetters`, which has no "e", so the "e" arm never runs)
- Evidence: `_ = baseName;` (ExportEnvelope.cs:64); `throw t.Text is "pi" or "e" ? Fail(...)` (FormulaParser.cs:392).
- Why it matters: each is extra surface to keep consistent; `DeleteForSession` also documents that a session deletion calls it when it does not.
- Direction: delete (or move test-only helpers into the test project); drop the `baseName` parameter; have `EquipmentManager` call `ReportDeliveries.DeleteForSession` or delete it.
- Confidence: high for the greps I ran (`grep -rl` over *.cs and *.axaml excluding Tests); not checked: reflection or XAML string bindings.

### A07-12 · BUG · P3 · ReportDeliveries swallows every SqliteException and reports "nothing sent"
- Where: `Models/Testing/ReportDeliveries.cs:44-57`
- Evidence: `catch (SqliteException) { return new Dictionary<int, ReportDelivery>(); }   // no delivery table in this database yet`
- Why it matters: `DatabaseSchema.cs:138` always creates the table, so the intended case cannot happen. A locked or busy database (SQLITE_BUSY during sync) or any SQL error returns an empty map, and `UnitWork.cs:127` / `UnitTestingViewModel.cs:204` then show signed tests as "report not sent" instead of failing through `Loading.Run`.
- Direction: remove the try/catch (the table exists), or catch only the "no such table" error code.
- Confidence: medium (did not read how `UnitWork` uses the empty map beyond line 127).

### A07-13 · BUG · P3 · MarkSent can move the sent date after an existing acknowledgement date
- Where: `Models/Testing/ReportDeliveries.cs:60-75` versus `:85-86`
- Evidence: `MarkAcknowledged` throws "The acknowledged date can't be before the sent date." but `MarkSent` (documented "A second call changes the date") runs `ON CONFLICT (SessionID) DO UPDATE SET SentDate = excluded.SentDate` without reading `AcknowledgedDate`.
- Why it matters: re-marking a report as sent on a later date leaves `AcknowledgedDate < SentDate`; the audit trail records both changes with no hint of the contradiction.
- Direction: in `MarkSent` load the existing `AcknowledgedDate` and reject (or clear) it when `date.Date > AcknowledgedDate`.
- Confidence: high (traced).

### A07-14 · BUG · P3 · InstrumentManager.Save silently does nothing for an id that no longer exists; Delete checks usage outside its transaction
- Where: `Models/Testing/InstrumentManager.cs:110,143-150,151,203-216`
- Evidence: `var before = instrument.Id is { } existingId ? GetInstrument(existingId) : null;` ... `UPDATE TestInstruments SET ... WHERE ID = $id` ... `if (before is not null) AuditTrail.RecordChanges(...)`.
- Why it matters: if the row was deleted on another client (multi-user sync) the UPDATE touches 0 rows, no audit row is written and `Save` returns success, so the user's edit is lost with no message. In `Delete`, `UsageCount(connection, id)` runs before `BeginTransaction`; a session saved in between can reference an instrument that is then deleted (the session keeps a name copy, so only the link is orphaned).
- Direction: after the UPDATE check the affected row count (or `before is null` for a non-null id) and throw; run `UsageCount` and the DELETE inside the same transaction.
- Confidence: medium (not checked what `Db.Execute` returns or how sync handles deletes).

### A07-15 · SPAGHETTI · P3 · Long order-dependent methods and dense one-line page code
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:213-364` (`Numeric`, 150 lines: scope building, missing-reading detection, outcome mapping, propagation, evaluation, rounding, worst detail, limits); `FormulaEditorModel.cs:202-333` (`Completions`, 130 lines, nested by `before == '{'`, `'.'`, else); `FormulaValidator.cs:457-548` (`CheckVariable`, ordered guards for row/page/applies/session/block-when); `PageContext.cs:13-27`, `PageEvaluator.cs:9-76`, `PageSlots.cs:30-58`, `FormulaValidator.cs:676-778`, `FormulaEvaluator.cs:158,246-306` (several statements and a 200-300 character expression per line)
- Evidence: e.g. `PageContext.From` is one expression nest with `GroupBy(...).ToDictionary(...)` three levels deep on single 200+ character lines.
- Why it matters: the order of the guards in `CheckVariable` is the specification (a reordering changes which error code appears) and cannot be seen at a glance; the page files break the formatting of the rest of the engine, so reviews and diffs are hard.
- Direction: split `Numeric` into `BuildScope`, `ReadTestsOutcome`, `EvaluateLimits` (see -16); split `Completions` by context kind (`VariableStart`, `AfterDot`, `Bare`); table-drive `CheckVariable`'s guards; reformat the page files with the same layout as the rest.
- Confidence: high (structure), low on a bug.

### A07-16 · CONSISTENCY · P3 · Near-duplicate blocks: min/max limit evaluation, OverrideOpBuilder diff loops, JSON clone
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:338-358`; `OverrideOpBuilder.cs:45-58` vs `:96-112`, `:173-174` vs `SuiteResolver.cs:148-149`
- Evidence: the `min` and `max` branches are identical except for the text and the target variable; `Derive`'s property loop is `Diff(a, b)` with `id`/`kind`/`inputs` skipped; `Copy` is `JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(test, Json), Json)`, the same as `SuiteResolver.Clone`.
- Why it matters: a fix to one copy (for example how a non-finite limit is reported) has to be repeated; the two clone helpers can drift in options.
- Direction: `EvaluateLimit(string text, string name)` returning `(double?, SuiteTestResult?)`; `Derive` calls `Diff(a, b)` then removes the three keys; `OverrideOpBuilder.Copy` calls `SuiteResolver.Clone`.
- Confidence: high.

### A07-17 · BUG · P3 · Id patterns end in `$`, which accepts a trailing newline
- Where: `Models/Testing/Suites/LegacyProtocolMapper.cs:23`; `Formulas/FormulaParser.cs:40`
- Evidence: `new Regex("^[a-z][A-Za-z0-9]*$", RegexOptions.Compiled)` (no `RegexOptions.Multiline`, no `\z`).
- Why it matters: in .NET `$` also matches before a final `\n`, so a legacy test or input id such as `"kv80\n"` passes `IdProblem` and becomes a suite id containing a newline. Only reachable from a hand-edited protocol JSON file.
- Direction: use `\z` (or `RegexOptions.ExplicitCapture` with `\z`) in both patterns.
- Confidence: medium (standard .NET regex semantics; not exercised).

### A07-18 · PERF · P3 · Numeric test evaluation builds an outcome for every other test, every time
- Where: `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:249-262`
- Evidence: `foreach (var (id, other) in others) { ... scope.Tests[id] = new TestOutcome(...); }`
- Why it matters: for a suite of n tests, one re-evaluation allocates n outcomes and `EvaluateSuite`/`ReevaluateFrom` calls it for up to n tests, so n squared allocations per pass, though the formula reads only the ids found by `FormulaWalker.TestIds` (already computed at :274-281).
- Direction: compute the read-test ids first and build outcomes only for those.
- Confidence: high on the code, low on impact (n is typically tens).

### A07-19 · CONSISTENCY · P3 · ForEachExpander.Expand rebuilds ResolvedSuite property by property
- Where: `Models/Testing/Suites/ForEachExpander.cs:231-236`
- Evidence: `return new ResolvedSuite { Scope = resolved.Scope, Make = ..., Model = ..., Equipment = ..., GeneralNotes = ..., Constants = ..., Pages = ..., Tests = tests, Problems = ..., Notices = ..., LeftOutIds = ... };`
- Why it matters: all ten init properties of `ResolvedSuite` are copied by hand; a property added to `ResolvedSuite` later is silently dropped by Expand (the for-each suites would lose it).
- Direction: add `ResolvedSuite.WithTests(IReadOnlyList<ResolvedTest>)` next to the class (or make it a record with `with`).
- Confidence: high (compared with ResolvedSuite.cs:21-45).

#### Files with no findings
- `Models/Testing/SessionMode.cs`
- `Models/Testing/Suites/Formulas/FormulaAst.cs`
- `Models/Testing/Suites/Formulas/FormulaFunctions.cs`
- `Models/Testing/Suites/Formulas/FormulaGuideSections.cs` (only the duplicated `CellSplit`/line-split helpers shared with `FormulaGuide.cs`, too small to report)
- `Models/Testing/Suites/Formulas/FormulaLexer.cs`
- `Models/Testing/Suites/Formulas/FormulaValue.cs`
- `Models/Testing/Suites/Formulas/MathLayout.cs`
- `Models/Testing/Suites/Formulas/PageEntries.cs`
- `Models/Testing/Suites/LibraryCopy.cs`
- `Models/Testing/Suites/FleetAverages.cs`
- `Models/Testing/Suites/ExportEnvelope.cs` (apart from the dead parameter in -11)

#### Not covered
(none: all 34 files read in full)

## A08: `Models/Testing`, `Models/Testing/Suites`

Slice: 31 files under Models/Testing/Suites (PageClipboard .. UnitAttributeReader) plus Models/Testing/TestEvaluator.cs and TestInstrument.cs. All files were read in full. Repo-wide greps are named in each entry.

### A08-01 · BUG · P2 · Library "Add to suite" gives the copied test an id with an underscore, which the id rule rejects
- Where: `Models/Testing/Suites/TestPageCopier.cs:12-18` (`Unique`), `:22` (`copy.Id = Unique(...)`); consumer `ViewModels/Designer/LibraryViewModel.cs:379-398` (`AddToSuite`)
- Evidence: `for (var n = 2; ids.Contains(candidate); n++) candidate = id + "_" + n;` while the test id rule is `^[a-z][A-Za-z0-9]*$` (`SuiteValidator.cs:135`, `SuiteJson.cs:390`) and S408 text says "use only letters and digits".
- Why it matters: add a library test whose id (say `kvp`) already exists in the draft: the copy is inserted as `kvp_2`. `AddToSuite` uses `copy.Id` unchanged and tells the user "Added ... as kvp_2". Publish then fails with S408 on a test the app itself created, and exporting/re-importing the draft is refused by the strict reader (same pattern). Ids near 40 chars also overflow the 40-char limit. Page ids may contain `_`, so the same helper is right for pages but wrong for tests. (`OutlineViewModel.DuplicateSelected` overrides the id with its own `FreeCopyId`, so duplicate-in-place is not affected.)
- Direction: give tests their own suffix scheme (`kvp2`, or the `FreeCopyId` rule the outline already uses) and cut to 40 chars; keep `Unique` with `_` only for page ids. Better: one `FreeTestId(base, existing)` shared by outline, library and pattern wizard (`NewTestPatternViewModel.MakeUnique` is a third copy).
- Confidence: high (both patterns and the call chain read; not run).
- **Verification:** CONFIRMED, severity P2. `Models/Testing/Suites/TestPageCopier.cs:12-18` `Unique` appends `"_" + n`. `Copy` (:22) applies it to the test id, and the path `TestLibrary.CopyIntoWithPages` (TestLibrary.cs:175-180) → `LibraryViewModel.AddToSuite` keeps `copy.Id` as it is and reports it in the Notice. `SuiteValidator.cs:135,140-146` requires `^[a-z][A-Za-z0-9]*$` and at most 40 characters, and `Validate` runs that check on every base test (:63-66). `SuiteManager.cs:265-268` refuses to publish on any error. `Unique` also never trims to 40 characters. **Correction:** the tests lock in the bad suffix (`TestLibraryTests.cs:129,142` expect "cc_2", `LibraryTabTests.cs:103` expects "libcc_2"), as does the AddToSuite doc comment, so they need updating with the fix. The page-id case (`LibraryPagesTests.cs:85` "pg1_2") is fine. The recovery is a rename prompted by a clear message, so this sits at the low end of P2.

### A08-02 · BUG · P3 · Page conflict chooser can never show where a version came from
- Where: `Models/Testing/Suites/PageRevisions.cs:8` (`PageVersion(Keys, Time, Computer)`), `:69` (`new PageVersion(content)`); reader `ViewModels/TestSessionEditorViewModel.Pages.cs:310`
- Evidence: `versions.Add(new PageVersion(content));` is the only construction (grep `new PageVersion` over the repo); the VM builds `Source` from `version.Time` and `version.Computer`.
- Why it matters: when two computers saved different content at the same revision the user must pick one, and the "Source" line of each card is always empty, so the choice is blind.
- Direction: fill Time/Computer from the `TestResult` rows (modified date/computer if stored) in `Load`, or delete the two members and the VM line.
- Confidence: medium (I did not check whether `TestResult` carries a computer/time that could be used).

### A08-03 · DEAD · P3 · ReleaseBundle.Export never fills `notices`; its doc says the opposite of what the code does
- Where: `Models/Testing/Suites/ReleaseBundle.cs:124-131, 136, 204`
- Evidence: `var notes = new List<string>(); ... notices = notes;` - nothing ever adds to `notes`; a missing picture throws (`:151-152`, `:174-175`) although the summary says it "is left out of its file and reported in notices".
- Why it matters: misleading contract. `ReleasesViewModel.cs:458` declares and receives `notices` and (per its later code) shows them, but they are always empty.
- Direction: remove the `out notices` parameter and the dead plumbing in the VM, or implement what the doc says. Fix the doc.
- Confidence: high (grep `ReleaseBundle.Export(`: VM and tests only).

### A08-04 · CONSISTENCY · P3 · Open-table defaults (Start 3, MaxRows 50) and the row-count rule are hard-coded in a dozen places
- Where: `PageCopier.cs:46`, `PageDemoData.cs:15`, `PageClipboard.cs:126,165`, `SuiteValidator.cs:464,466`, `Formulas/PageSlots.cs:40`, `Formulas/PageContext.cs:23`, `ViewModels/InputPageViewModel.cs:56,125`, `ViewModels/Designer/PageTableEditorViewModel.cs:58,71`, `Services/MeterImport.Apply.cs:16`; also `ReadingKeys.MaxOpenReadings = 50`
- Evidence: `table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : table.Rows.MaxRows ?? 50` repeated (grep `MaxRows ?? 50|Start ?? 3`).
- Why it matters: change one default (or the meaning of "row count") and paste, copy-forward, validation, demo data, formulas and the entry grid disagree; a stored row 51 could be accepted by one and dropped by another.
- Direction: add `PageRows.EffectiveStart`, `EffectiveMax`, and `PageTable.RowCount` (fixed labels count or max) next to `PageRows`, and use them everywhere.
- Confidence: high.

### A08-05 · DEAD · P3 · `PagePasteResult.DisplayedRows` is computed but never read, and disagrees with `PageRowRule`
- Where: `Models/Testing/Suites/PageClipboard.cs:31, 165`; rule `PageRowRule.cs:10-11`
- Evidence: `result.DisplayedRows = ... Math.Min(max,Math.Max(table.Rows.Start ?? 3,highest))` (no `+1`) versus `PageRowRule.DisplayedRows` = `Math.Min(maxRows, Math.Max(start, highestStoredPosition + 1))`. grep `\.DisplayedRows` outside Tests: only the assignment.
- Why it matters: a second, subtly different implementation of the E§5.4 display rule that nothing uses; if someone starts using it, pasted tables would not show the trailing blank row.
- Direction: delete `DisplayedRows` from `PagePasteResult` (the VM refreshes through `PageRowRule`), or have it call `PageRowRule.DisplayedRows`.
- Confidence: high (grep over src; tests excluded).

### A08-06 · CONSISTENCY · P3 · The same helpers and settings are re-declared in many classes
- Where: JSON options (camelCase, case-insensitive, WhenWritingNull): `SuiteDefinition.cs:19`, `SuiteResolver.cs:15`, `SuiteValidator.cs:21`, `TestLibrary.cs:47` (comment: "the same JSON settings as SuiteDefinition"), `TestPageCopier.cs:10` (slightly different). Whitespace-collapse/lowercase normaliser: `SuiteResolver.Norm :22`, `SuiteValidator.Norm :28`, `PageClipboard.Normalize :37`, `SuiteDiff.NormItem :494`. Id rules: `SuiteJson.cs:390` + `MaxId=40`, `SuiteValidator.cs:135` (+ literal 40, `:142`), page ids `PageKeys.cs:9` vs `SuiteValidator.cs:425`. `SameId` in resolver and validator. JSON deep-clone: `SuiteResolver.Clone` (`:148`, plus inline page clone `:117, :384`), `TestPageCopier.Clone<T>`.
- Evidence: e.g. `Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant()` appears twice verbatim.
- Why it matters: a rule changed in one copy (the id pattern, the choice-item normaliser used for page choice matching and import) silently diverges; the validator, strict reader and designer must agree on ids.
- Direction: one internal `SuiteJsonOptions.Stored`, one `SuiteText.Normalize`, one `SuiteIds` (TestIdPattern, MaxId, PageIdPattern, `IsValidTestId`) and use `TestPageCopier.Clone<T>` (or a `SuiteClone` class) from the resolver.
- Confidence: high.

### A08-07 · CONSISTENCY · P3 · Two walkers for "the step images of a definition" that treat case and slashes differently
- Where: `SuiteJson.Images.cs:31-71` (`ImageSlots`, `ImagesOf`) versus `SuiteManager.cs:388-422` (`AddDefinitionImages`, `AddPatchImages`, `AddImage`)
- Evidence: `ImageSlots` reads `op.Set?["walkthrough"]` / `["steps"]` / `["image"]` with exact keys and keeps raw paths; `AddPatchImages` finds the same keys case-insensitively and normalises `\` to `/` and trims.
- Why it matters: the sweep is deliberately conservative, but export and import use the strict version. A patch written with other key casing (the resolver's patch merge is case-insensitive: `Merge` uses `Find(...OrdinalIgnoreCase)`) carries a picture that the sweep keeps but export does not embed and import does not store, so the exported file or bundle silently lacks it.
- Direction: let `ReferencedImages` use `SuiteJson.ImagesOf(definition)` plus the library test walk and one normalisation; make `ImageSlots` case-insensitive like the merge.
- Confidence: medium (the case-insensitive patch path is inferred from `Merge`/`Find`; not tried with a real file).

### A08-08 · DEAD · P3 · `SuiteDefinition.Hash` duplicates `SuiteJson.ComputeHash` and is used only by a test fixture
- Where: `Models/Testing/Suites/SuiteDefinition.cs:40-42`
- Evidence: grep `SuiteDefinition.Hash(` over the repo: only `Tests/.../ReportFixtureSessions.cs:221`. Production uses `SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(...))` (`SuiteManager.cs:297`, `SuiteSeeder.cs:295`).
- Why it matters: a second hash entry point that hashes the raw stored text (not the canonical form) invites a hash that does not verify.
- Direction: delete it and let the fixture call `SuiteManager`/`SuiteJson`. Also the `FromJson` doc "(the strict reader for imported files comes with import, Step 4)" is stale.
- Confidence: high.

### A08-09 · CONSISTENCY · P3 · `UnitAttributeReader.FromSnapshot` re-implements `FromNode`
- Where: `Models/Testing/Suites/UnitAttributeReader.cs:120-130` and `:185-204`
- Evidence: the `switch` over Number/True/False/String/Array in `FromSnapshot` is the same as the private `FromNode(JsonElement)` expression.
- Why it matters: two copies of how a snapshot value becomes a `FormulaValue`; a new kind added in one is missed in the other (snapshots are what retests and reports re-read).
- Direction: `values[property.Name] = new UnitAttributeValue(label, FromNode(property.Value));`
- Confidence: high.

### A08-10 · PERF · P2 · `ReleaseManager.ResolveFor` does about a dozen connection opens, parses and clones the whole suite, and is called synchronously when a unit is selected
- Where: `Models/Testing/Suites/ReleaseManager.cs:129-195` (also `SuiteResolver.cs:113-143`, `UnitAttributeReader.cs:224-239`); caller `ViewModels/UnitTestingViewModel.cs:87` -> `UnitTestingViewModel.Suites.cs:19`
- Evidence: `ResolveFor` runs `SuiteTablesExist()`, `AppSettings.Get` (x3 counting `DefaultRelease`), `GetPin`, `GetRelease` (x2), `GetItems` (x2), `GetVersion`, `GetSuiteByModality`, each on its own `Db.Open()`; then `ParseDefinition()`, `UnitAttributeReader.ValuesFor` (reference model, fleet averages, hybrid), `ResolveLayers` (JSON round-trip clone of every test and page, even with no override), `UsedKeys` (parses every formula of the suite), and `ForEachExpander` (which does the same for hybrid/component keys). `UnitTestingViewModel.Load` calls it directly, not through `Loading.Run`.
- Why it matters: selecting a unit on the Equipment page pays this on the UI thread each time (and again on New Test / Start from last / View Suite via `ResolveNow`). With a 100-test suite that is hundreds of serialise/deserialise round-trips and dozens of formula parses.
- Direction: for the Testing tab only the disabled-reason is needed at load: compute "is testable + text" with one query (default/pinned release item for the modality) and defer the full resolve to the click, or run the load through `Loading.Run`. Inside the resolver skip cloning when no layer applies, and cache the parsed definition/used keys per `SuiteVersion.Id` (published versions are immutable).
- Confidence: medium (I did not confirm which thread `UnitTestingViewModel.Load` runs on; the cost list is from reading the code, not profiling).

### A08-11 · BUG · P3 · Practice default can be set to a release that was retired a moment earlier
- Where: `Models/Testing/Suites/ReleaseManager.cs:460-478`
- Evidence: `GetRelease(releaseId)`, the `Published` check and `CoverageGaps` run before `Db.Open()/BeginTransaction()`; the transaction then writes `DefaultReleaseId` without re-checking the state. `RetireRelease` checks the default only inside its own transaction.
- Why it matters: with two admins (the app has multi-user sync) "Retire" committing between the check and the write leaves the practice default pointing at a retired release; `Resolve` then falls through to "No test suite is released" for every unit.
- Direction: do the state check (and the retire-vs-default check) inside the transaction, as `RetireRelease` does.
- Confidence: low-medium (race window is short; traced, not reproduced).

### A08-12 · PERF · P3 · `ReleaseBundle.Status` queries per template and re-hashes drafts on every call
- Where: `Models/Testing/Suites/ReleaseBundle.cs:530-541, 550-591`
- Evidence: `FindPublishedTemplate` does `GetTemplates()` then `GetVersions(template.Id)` per template; when nothing is found, `draftExists` again loops `GetTemplates()` x `GetVersions` and runs `TemplateDraftHash` (JSON read + canonical + SHA-256 of the layout) per draft; the suite side re-hashes every draft with `SuiteDraftHash`. `CreateRelease` calls `Status` once more after the UI has already called it.
- Why it matters: N+1 query pattern and repeated hashing for something shown after every import step.
- Direction: load all template versions once (one join) per `Status` call and hash each draft once; or add `ReportTemplateManager.FindVersionByHash(hash)`.
- Confidence: medium.

### A08-13 · BUG · P3 · Condition-read warning W507 looks at fewer formulas than S427 and W513 do
- Where: `Models/Testing/Suites/SuiteValidator.cs:166` versus `:568, :579`
- Evidence: W507 loops `{ test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass }`; `TestsRead` and `ReadsComponent` loop the same list plus `test.Applies`.
- Why it matters: a test whose `applies` formula reads a conditional test gets no "will be Not performed where it is left out" warning, although S427 already treats `applies` as a read of that test.
- Direction: one `FormulasOf(test)` iterator (Formula, Applies, Min, Max, Pass) used by the three loops; then decide deliberately whether W507 includes `applies`.
- Confidence: low (I did not check the evaluator to see whether an `applies` read of a left-out test behaves like a normal read).

### A08-14 · SPAGHETTI · P3 · Page validation is one 100-line method with unreadable compound conditions; error codes are string-encoded
- Where: `SuiteValidator.cs:428-525` (`AddPageChecks`), `:184-272` (`AddSuiteChecks`, ~90 lines, three jobs); `SuiteResolver.cs:395` and `:411-487`; `SuiteValidator.cs:199-213`
- Evidence: single `if` expressions mixing `is not null`, `is < 1 or > 20`, `??` and `&&/||` over four lines (`:456`, `:466`, `:481`, `:486`); `MergePageObject` returns errors as `"S420: ..."` strings and `ApplyPages` slices `error[..4]` / `error[5..]`; the F218 hint is added by regex-matching `{data.x}` in another class's message text.
- Why it matters: every new page rule (there are already S414-S424, W509-W512) means editing this method; precedence mistakes are easy (`type is "column" or "cell" && key == "kind"` only works because `is` binds first). A message that does not start with a 4-char code throws `ArgumentOutOfRangeException`, which the surrounding `catch` does not list.
- Direction: split into `CheckPageCell`, `CheckPageTable`, `CheckPageColumn`; return `(code, message)` tuples (or a small `PatchError` record) instead of coded strings; have `FormulaValidator` expose the page path of F218 so the validator need not parse text.
- Confidence: high that it is hard to maintain; the exception case is theoretical today (all messages are coded).

### A08-15 · CONSISTENCY · P3 · Repeated group-by-id dictionaries, copy-pasted diff methods and parallel switches
- Where: `SuiteDiff.cs:242-243, 359-360, 383-385, 408-409, 481-482`, `ReleaseDiff.cs:19-20, 35-36`; `TestPatterns.cs:8-75, 129-216`
- Evidence: `x.GroupBy(i => i.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)` eight times; `ReleaseDiff.Compare` and `CompareTemplates` differ only in the selected field; adding a `TestPattern` needs the enum, `AllPatterns`, `DisplayName`, `Description` and `Create` (five parallel lists).
- Why it matters: small, but each is where a forgotten edit becomes a missing or duplicate row.
- Direction: `ById<T>(items, key)` helper; `ReleaseDiff.CompareBy(a, b, selector)`; a pattern table `(TestPattern, Name, Description, Func<PatternOptions, SuiteTest>)`.
- Confidence: high.

### A08-16 · DEAD · P3 · Comments that no longer match the code
- Where: `SuiteValidator.cs:12-18` ("S401 to S413 ... W502 to W505, I506"; the file also emits S414-S427, W507-W513), `SuiteProblem.cs:14` ("S401 to S408, W502 to W505, I506"); `TestPatterns.cs:83` (id "derived ... as a lower_snake_case id") and `:227` ("letters, digits and underscores") while `DeriveId` writes lowerCamelCase with no underscores; `SuiteManager.cs:16-19` ("Step 2 holds the tables ... lifecycle comes with Step 4"); `SuiteEntities.cs:65` ("Stage A" single template reference)
- Why it matters: the code list in `SuiteProblem` is what the problem UI and `IsPageCode` ranges are written from.
- Direction: update the lists or point to a single table of codes.
- Confidence: high.

### A08-17 · BUG · P3 · One unreadable library row makes the whole Test Library list/Get fail
- Where: `Models/Testing/Suites/TestLibrary.cs:69-77, 81-85, 182-195`
- Evidence: `ReadEntry` calls `ParseDefinition` (which throws `JsonException`) inside the reader callback of `List`/`Get`.
- Why it matters: `ReferencedImages` wants this strictness (documented), but the Test Library tab and "Add to suite" use the same path; one hand-edited or merged bad row hides every library test.
- Direction: let `List` catch per row and return a placeholder entry (name only, `Test` unreadable flag), keep the strict path for the image sweep.
- Confidence: medium (I did not check how the tab handles the exception).

### A08-18 · BUG · P3 · Library modality is trimmed but not normalised, and matched case-sensitively
- Where: `TestLibrary.cs:233-234` (`CleanModality`), `:69-76` (`WHERE Modality IS NULL OR Modality = $m`)
- Evidence: all other suite code uses `Modalities.Normalize`; here `"ct"` is stored and queried as `"ct"`.
- Why it matters: an entry saved with a different spelling never appears when the suite editor lists for `CT`.
- Direction: normalise in `CleanModality` (keep null for "any"); reject unknown modalities as `SuiteManager.CreateSuite` does.
- Confidence: low-medium (callers probably pass canonical names; not checked).

### A08-19 · PERF · P3 · `PageRowRule.HighestStoredPosition` parses every key twice and is run per table on every refresh
- Where: `PageRowRule.cs:13-16`; callers `ViewModels/InputPageViewModel.cs:125`, `Views/InputPageEntryView.axaml.cs:147`
- Evidence: `PageKeys.TryParse` (a regex match) in the `Where` and again in the `Select`; `Refresh()` calls it once per table, each scanning all stored keys of the page, after every cell change.
- Why it matters: tables x keys x 2 regex matches per keystroke (a page with several 50-row tables is thousands of matches).
- Direction: parse once (`Select` the parsed key first), or compute the per-table highest row in one pass over `_values` and cache it until a key changes.
- Confidence: medium.

### A08-20 · BUG · P3 · The canonical writer keeps strings that the strict reader trims, so a hash may not survive export and re-import
- Where: `SuiteJson.cs:125-134` (`Put`/`PutList` keep blank and untrimmed text), reader `:434-470` (`Str`/`StrList` trim and drop blanks); consumers `ReleaseBundle.cs:445-449`, `SuiteJson.cs:335-338`
- Evidence: `Put` omits only `IsNullOrEmpty`; `Str` returns null for whitespace-only and returns trimmed text. `ImportSuite` refuses a file whose `ComputeHash(Canonical(read.Definition))` differs from `release.json`.
- Why it matters: a published definition holding e.g. a name or criteria with a trailing space, or a whitespace-only value, gets a different hash after reading its own export: plain import warns "may have been edited", bundle import refuses. The designer's `Lines()` helper (`SuiteDraftViewModel.cs:376`) cleans equipment/notes, which hides it for those fields only.
- Direction: canonicalise through the same normalisation as the reader (trim, blank to absent) in `Put`/`StepNode`/`PutList`, or normalise the definition once at `SaveDraft`/`Publish`.
- Confidence: low (not tried with real data; designer-side trimming of names/criteria not checked).

### A08-21 · CONSISTENCY · P3 · Duplicated `Read<T>` wrapper and whole-table scans to find one suite
- Where: `SuiteManager.cs:424-434` and `ReleaseManager.cs:588-598` (identical private `Read<T>` with the missing-table catch); `SuiteManager.cs:340, 351` and `ReleaseManager.cs:213` (`GetSuites().FirstOrDefault(s => s.Id == ...)`)
- Why it matters: there is no `GetSuite(int id)`, so each export/assignment loads every suite; the wrapper belongs next to `DatabaseSchema.IsMissingTable`.
- Direction: `Db.QueryOrEmpty<T>` and `SuiteManager.GetSuite(int)`.
- Confidence: high.

### A08-22 · BUG · P3 · Id regexes use `$`, so an id ending in a newline passes validation and then throws in `PageKeys`
- Where: `SuiteValidator.cs:135, 425` (`^...$`), `SuiteValidator.cs:140-142`; throw site `PageKeys.cs:11-17`
- Evidence: .NET `$` matches before a final `\n`. `PageKeys.CheckedId` guards against this with a length check; the validator does not.
- Why it matters: a page id `"p1\n"` (reachable only if some editor stores untrimmed text; the file reader trims) is accepted by S415 and publishes, then `PageKeys.Cell(...)` throws `ArgumentException` while a session opens.
- Direction: use `\z` (or `RegexOptions` + explicit length check) in the three validator patterns, or call `PageKeys` validation from one shared id check.
- Confidence: low (needs an editor path that stores a trailing newline; none found).

### A08-23 · SPAGHETTI · P3 · `ReleaseManager` mixes storage, release lifecycle, pins, notices, coverage and the whole suite-assignment resolution
- Where: `Models/Testing/Suites/ReleaseManager.cs` (599 lines): tables/reads `:20-80`, pins `:89-111, 480-493, 526-553`, assignment `:118-225`, lifecycle `:229-432`, coverage/default `:434-478`, notices `:495-520`
- Why it matters: `ResolveFor`/`AssignmentFor` need `SuiteResolver`, `ForEachExpander`, `UnitAttributeReader` and `SuiteManager`, which makes the "manager" the hub of the suite namespace; changes to assignment rules and to release publishing collide in one file.
- Direction: move `ResolveFor/Resolve/AssignmentFor/WithNotices` to a `SuiteAssignmentService` next to `SuiteAssignment.cs`, pins/notices to `ReleasePins`.
- Confidence: medium (design opinion; behaviour unaffected).

### A08-24 · PERF · P3 · Import stores pictures through a synchronous wait on an async method, and the seed does per-row updates and a full re-evaluation at start-up
- Where: `SuiteManager.cs:363` (`StepImages.AddStoredAsync(bytes, ...).GetAwaiter().GetResult()` per picture; `ContentImageStore.AddStoredAsync` is just `Task.Run(decode + write)`); callers `SuiteListViewModel.cs:430`, `ReleaseBundle.cs:459`, `ReleasesViewModel.cs:508`; `SuiteSeeder.cs:342-351` (one `UPDATE` per unlinked session), `:366-402` (`RunSelfCheck` loads and evaluates every Complete session after the seed commit)
- Why it matters: if the import commands run on the UI thread the window freezes while pictures decode; first start after the upgrade on a large database spends time in a self-check that only logs. No deadlock risk (`Task.Run` does not capture a context).
- Direction: add a synchronous `ContentImageStore.AddStored(byte[])` for the sync callers (or make the import async); group the back-fill by distinct unit type (`UPDATE ... WHERE UnitType IN (...)`); run the self-check off the start-up path.
- Confidence: low-medium (thread of the callers not verified; self-check size is data dependent).

### A08-25 · BUG · P3 · Paste report counters can be wrong
- Where: `Models/Testing/Suites/PageClipboard.cs:136, 158-160, 131-163`
- Evidence: `if (r+row > max || c >= columns.Count) { result.Dropped++; continue; }` runs before the blank-cell test, so blank cells past the limit count as "dropped"; `Truncated++` happens before the 100,000-character check that can then refuse the same cell (`TextLimitRefusals++`), so one cell is reported as both cut and refused; `highest` is advanced for cells that are then rejected as invalid numbers/choices (also set twice, `:139` and `:163`).
- Why it matters: the paste note under the page ("N cells cut / refused / dropped") overstates what happened, and a rejected paste can still grow the displayed row count.
- Direction: test `string.IsNullOrWhiteSpace(raw)` first; count truncation only when the cell is stored; update `highest` only on store.
- Confidence: medium (traced; whether growing rows on invalid input is intended was not checked).

#### Files with no findings
- Models/Testing/Suites/PageGuard.cs
- Models/Testing/Suites/PageKeys.cs
- Models/Testing/Suites/PageRevert.cs
- Models/Testing/Suites/ReadingKeys.cs
- Models/Testing/Suites/ResolvedSuite.cs
- Models/Testing/Suites/SuiteAssignment.cs
- Models/Testing/Suites/SuiteJson.Pages.cs
- Models/Testing/Suites/SuitePages.cs
- Models/Testing/Suites/SuiteProblem.cs (only the stale doc in -16)
- Models/Testing/TestEvaluator.cs
- Models/Testing/TestInstrument.cs

#### Not covered
- None. Every file in the slice was read in full. Not verified anywhere: runtime behaviour (no dotnet), the thread a few view-model callers run on, and the contents of `Formulas/*`, `ForEachExpander`, `ReportTemplateManager`, `SyncStore` (only grepped).

## A09: `Models/Testing`, `Olympus.Sync.Contracts`, `Olympus.SyncService`, `Olympus.SyncService/Accounts`, `Olympus.SyncService/Data`, `Olympus.SyncService/Endpoints`, `Olympus.SyncService/Files`, `tools/FormFactorGen`, `tools/IrStrengthCal`, `tools/XsecGen`

All 38 files of the slice were read in full. Paths are relative to /home/claude/oly/src.

### A09-01 · BUG · P2 · "Start from last" copies from a partial retest session, so most tests start blank
- Where: `Models/Testing/TestManager.cs:159-164` (GetLatestCompleted), `Models/Testing/TestSessionFactory.cs:107-128` (StartFromLast), caller `ViewModels/UnitTestingViewModel.Suites.cs:128`
- Evidence: `SELECT ID FROM TestSessions WHERE UnitID = $u AND Status = 'Complete' ORDER BY TestDate DESC, ID DESC LIMIT 1` (no `RetestOfSessionID IS NULL` filter); StartFromLast then builds `lastResults = ById(last.Results)` from that one session.
- Why it matters: `CreateRetest` makes a session that holds only the failed tests plus their dependants. Once it is completed it is the unit's newest completed session. The next "Start from last" then pre-fills only those few tests; every other test starts empty with no `PreviousValue`, so readings are not copied and the drift (sharp change) hint is lost. `BuildNotice` also compares against the retest's suite stamp. Same retest session also drives `UpdateUnitStatus` (LastTested/CurrentStatus) at `TestManager.cs:457-466`, so a retest of two items moves the unit's due date and status as if a full survey had been done (this part may be intended; I did not check the spec).
- Direction: in StartFromLast, walk back with `NewestStored`-style logic (or pick the newest completed session with `RetestOfSessionID IS NULL` and overlay newer retest results by test id). Decide explicitly whether a retest counts for LastTested.
- Confidence: medium (traced the query and factory; did not run it; whether retests should reset LastTested is a product decision I did not verify).
- **Verification:** CONFIRMED, severity P2. `Models/Testing/TestManager.cs:159-164` picks the newest `Status='Complete'` session and has no `RetestOfSessionID` filter. `TestSessionFactory.StartFromLast` (:107-129) builds `lastResults` from that one session only, then copies readings and `PreviousValue` from it, and `BuildNotice`/`CopyPages` use it too. `CreateRetest` (:139 onward) makes a session that holds only the failed tests and their dependants, and `NewestStored` (:210-224) shows the code already knows retest chains must be walked. That logic is used for CarriedResults but not here. The editor's Complete action makes a retest a `Complete` session like any other. **Correction:** `UpdateUnitStatus` (:457-466) sets CurrentStatus from the retest's OverallResult. That looks intended (a passing retest clears the failure; `UnitWork.cs:119` treats retests specially), so I would not count it as part of this bug. `GetPreviousCompleted` probably has the same weakness, but I did not trace it.

### A09-02 · BUG · P2 · Sync service sign-in and password endpoints have no throttling or lockout
- Where: `Olympus.SyncService/Endpoints/SyncEndpoints.cs:38-61` (`/auth/login`, `/auth/password`), `Olympus.SyncService/Accounts/TokenService.cs:45-50`, `Olympus.SyncService/Program.cs:35-36`
- Evidence: Program registers only `AccessLogMiddleware` then `MapSyncEndpoints()`; no rate limiter, no failed-attempt counter anywhere (grep for RateLimit/lockout/AddRateLimiter in `Olympus.SyncService` finds nothing).
- Why it matters: `/auth/login` and the token-less `/auth/password` (which accepts a username plus current password and then sets a new one and revokes every device) can be guessed at without limit. Each attempt also costs a 600,000-iteration PBKDF2 (`PasswordHasher.DefaultIterations`), also run for unknown users via the dummy hash, so unauthenticated callers can pin the CPU.
- Direction: add `AddRateLimiter` partitioned by IP and by username key for the unauthenticated auth endpoints, plus a per-account failed-attempt counter with back-off in `AccountStore`/`TokenService`.
- Confidence: medium (did not verify a reverse proxy or deployment in front of the service that may throttle).
- **Verification:** CONFIRMED, severity P2. `Olympus.SyncService/Program.cs` registers only `AccessLogMiddleware` and `MapSyncEndpoints()`. A grep for ratelimit, lockout, throttl and failedattempt across the service finds nothing. `/auth/login` (SyncEndpoints.cs:38-48 → `TokenService.SignIn` :44-49) and the token-less `/auth/password` (:51-61) accept unlimited attempts, and each one runs a PBKDF2 verify at `PasswordIterations`, including against `_dummyHash` for unknown users. A successful `/auth/password` resets the password and revokes the other devices. **Correction:** none on the facts. Whether a deployed proxy throttles is outside the repo. Severity is P2 (missing hardening, not a bypass); it would become P1 if the service is internet-facing without a VPN.

### A09-03 · BUG · P2 · BackupJob can stop the whole service on a file-permission error
- Where: `Olympus.SyncService/BackupJob.cs:47-54` and `:34-35`
- Evidence: `catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException)` around `RunOnce()`, whose `File.Delete(path)` throws `UnauthorizedAccessException` (not an IOException) for a read-only or locked old backup.
- Why it matters: an exception that escapes `ExecuteAsync` of a `BackgroundService` stops the host by default (.NET 6+ `BackgroundServiceExceptionBehavior.StopHost`), so one undeletable old backup takes the sync service down. A single failed delete also aborts the rest of the pruning loop.
- Direction: catch `UnauthorizedAccessException` too (or just `Exception` excluding cancellation), and delete each old file in its own try so one failure does not stop the others.
- Confidence: medium (default host behaviour not verified in this repo's config; no `HostOptions` override found in Program.cs).
- **Verification:** CONFIRMED, severity P2. `Olympus.SyncService/BackupJob.cs:34-35` calls `Directory.GetFiles` and then `File.Delete` in a plain loop. The catch at :49 filters only `IOException` and `SqliteException`, and the outer catch (:56) takes only `OperationCanceledException`. A `File.Delete` that is refused with `UnauthorizedAccessException` (a read-only attribute on Windows, or a non-writable directory on Unix; `Directory.CreateDirectory` at :31 can throw it too) therefore escapes `ExecuteAsync`. No `HostOptions`/`BackgroundServiceExceptionBehavior` override exists in the service (Program.cs; no appsettings in the snapshot), so the documented .NET 6+ default `StopHost` applies (the service targets net10.0). One failed delete also ends the pruning loop. **Correction:** a locked file (a sharing violation) raises `IOException`, which is caught, so only permission failures trigger this. The rest is as claimed.

### A09-04 · BUG · P3 · Backup file name has only millisecond resolution; two runs in the same millisecond collide
- Where: `Olympus.SyncService/BackupJob.cs:31`, `Olympus.SyncService/Data/SqliteRowStore.cs:57-64`
- Evidence: `rows-{_time.GetUtcNow():yyyyMMdd-HHmmssfff}.db` then `VACUUM INTO $file`.
- Why it matters: `VACUUM INTO` fails when the target exists, so two `RunOnce()` calls within one millisecond (a test with a fake `TimeProvider`, or a future manual "back up now" endpoint racing the timer) throw `SqliteException`. `RunOnce` is also public and not guarded against concurrent runs.
- Direction: add a short random suffix or a lock, and delete a stale target before VACUUM.
- Confidence: low (only a future scenario; no caller other than the timer found by grep of `RunOnce`).

### A09-05 · BUG · P3 · TokenService.Refresh reads then writes in a deferred transaction, so a concurrent write turns into a 500
- Where: `Olympus.SyncService/Accounts/TokenService.cs:84-122`
- Evidence: `connection.BeginTransaction()` (deferred), `SELECT ... FROM Devices WHERE RefreshHash = $hash`, later `UPDATE Devices ...` in the same transaction.
- Why it matters: in WAL mode a read transaction that must upgrade to a write after another connection has committed gets `SQLITE_BUSY_SNAPSHOT` immediately (busy_timeout does not retry it). Every request writes an `AccessLog` row, so a concurrent request or a second refresh with the same token can hit the window and the endpoint throws `SqliteException` instead of returning 401/200. `SignIn` is fine because it writes first.
- Direction: start the transaction as immediate (`BeginTransaction(deferred: false)`), or catch SqliteException code 5 and treat it as `invalid_token`.
- Confidence: low-medium (reasoned from SQLite WAL rules; not reproduced).

### A09-06 · BUG · P3 · PasswordHasher.Hash accepts an iteration count that Verify later rejects as corrupt
- Where: `Olympus.Sync.Contracts/PasswordHasher.cs:37-44` vs `:27-28,72-73`; `Olympus.SyncService/SyncOptions.cs:13`
- Evidence: `Hash(string password, int iterations)` has no range check; `TryParse` returns false for `iterations is < MinIterations or > MaxIterations`.
- Why it matters: `Sync:PasswordIterations` below 1,000 (a typo such as 100) makes the bootstrap administrator and every changed password unverifiable: sign-in returns `invalid_credentials` forever and `NeedsRehash` is always true. The public static `Iterations` setter has the same hazard for the app.
- Direction: validate (clamp or throw) in `Hash`, and validate `SyncOptions` at start-up (`ValidateOnStart`) including `AccessTokenMinutes`, `RefreshTokenDays`, `BackupsToKeep`.
- Confidence: high for the mismatch; low for real-world impact (needs a bad config).

### A09-07 · BUG · P3 · Access-log write in `finally` can mask the real response and blocks the request thread
- Where: `Olympus.SyncService/Endpoints/AccessLogMiddleware.cs:30-41`, `Olympus.SyncService/Data/AccessLogStore.cs:21-39`
- Evidence: `finally { ... log.Add(new AccessLogEntry(...)) }` where `Add` is a synchronous SQLite insert with a 5 s busy timeout.
- Why it matters: if the insert throws (database locked, disk full) inside `finally`, the exception replaces the completed response or the original exception, so a successful sync request is reported as a failure. Every request (including `/files/{sha256}` downloads) does a synchronous write on the request thread. `AccessLog` is never pruned (grep: no DELETE on `AccessLog`), and `Tables`, `RowCount`, `PatientFieldsSent` are always null/0/false.
- Direction: wrap the log write in try/catch and log failures; queue entries to a background writer; add retention.
- Confidence: medium.

### A09-08 · BUG · P3 · A protocol file with a JSON null list crashes `Validate()` with an uncaught NullReferenceException
- Where: `Models/Testing/TestProtocol.cs:36-54`, `Models/Testing/TestProtocolService.cs:130-131,149`
- Evidence: `Tests.Count == 0`, `t.Inputs.Count == 0` on lists that `System.Text.Json` sets to null for `"tests": null` / `"inputs": null`; `Load` catches only `JsonException or IOException or UnauthorizedAccessException or NotSupportedException`.
- Why it matters: the protocol files are meant to be edited by physicians. A null list throws NRE out of `For()`; `Cache` is not set, so every later `For()` rethrows (UnitTestingViewModel, TestReportService, SuiteSeeder call it), and `EnsureFiles` stops at the first bad file so later modalities are never written. Start-up only logs it (`App.axaml.cs:166-175`).
- Direction: treat null lists as problems in `Validate` (or use `?? new()` setters), and catch `Exception` in `Load` so the built-in default is used.
- Confidence: medium (not run; STJ null-to-property behaviour is standard).

### A09-09 · BUG · P3 · Test date is written to the audit trail with the current culture
- Where: `Models/Testing/TestSession.cs:118`, used at `Models/Testing/TestManager.cs:338,344,448`
- Evidence: `TestDate.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)`
- Why it matters: persisted audit text (and the diff `before.TestDateDisplay` vs `session.TestDateDisplay`) changes with the user's culture or calendar (for example Thai Buddhist year 2569, Arabic digits), so the same date reads differently for different users and can produce a false "TestDate changed" entry. Every other persisted date in this slice uses `CultureInfo.InvariantCulture`.
- Direction: format with `CultureInfo.InvariantCulture` (keep a separate display property for UI if wanted). Same pattern in `DeliveryDisplay` (`{a:yyyy-MM-dd}`) but that one is display-only.
- Confidence: medium (works as soon as a non-Gregorian culture is current).

### A09-10 · PERF · P3 · Every session read or save re-probes the schema with several `PRAGMA table_info` calls
- Where: `Models/Testing/TestManager.cs:98-111` (SessionColumns, HasStampColumns, HasUnitAttributesColumn, HasTemplateVersionColumn), `:188-197`, `:236-250`
- Evidence: `HasTemplateVersionColumn` calls `HasUnitAttributesColumn` and then `Db.HasColumn`; `SessionColumns` calls `HasStampColumns`, `HasTemplateVersionColumn`, and often `HasUnitAttributesColumn` again; `Db.HasColumn` runs a PRAGMA each time (`Data/Db.cs:176-185`).
- Why it matters: `GetSessions`, `GetSession`, `GetLatestCompleted`, `GetPreviousCompleted` and `SaveSession` each do 3 to 5 PRAGMA scans per call, and `GetSession` is called in loops by `NewestStored`. The columns are only added by migrations at start-up, so the answer never changes within a run.
- Direction: compute one `SessionSchema` record (stamped, hasAttributes, hasTemplate, column list, parameter list, assignments) once after the migrations and reuse it; reset it from the seeder.
- Confidence: high on the repeated calls; low on measurable impact.

### A09-11 · SPAGHETTI · P3 · SaveSession is a 125-line method with three hand-synchronised column lists
- Where: `Models/Testing/TestManager.cs:205-329`, `:76-137`
- Evidence: `stampColumns`/`stampParameters`/`stampAssignments` strings plus the `p` parameter list are built in four near-identical `if` blocks; `ReadSession` reads the same columns by magic index (`BaseSessionColumnCount + 6`).
- Why it matters: adding a column needs edits in `SessionColumns`, `ReadSession`, the INSERT, the UPDATE and the parameter list; a mismatch only shows up on old databases. The method also mixes the calibration check, lock/amendment rules, SQL assembly, result replacement, unit status and audit.
- Direction: one ordered table of optional column descriptors (name, parameter, getter, setter) driving SELECT, INSERT, UPDATE and read; split out `ApplyLockRules(session, stored)` and `ReplaceResults`.
- Confidence: high.

### A09-12 · BUG · P3 · SaveSession with a stale session id inserts orphan results; stored row is read outside the transaction
- Where: `Models/Testing/TestManager.cs:217,283-305`
- Evidence: `var stored = session.Id is { } existingId ? GetSession(connection, existingId) : null;` before `BeginTransaction()`; when `stored` is null but `session.Id` is set, the UPDATE branch runs (0 rows) and results are still inserted with `SessionID = session.Id`.
- Why it matters: if the session was deleted since the editor opened (another window, or a future sync pull), the save silently succeeds with `TestResults` rows that point at no session and the audit says "Changed". Also the locked/signed check is done on a read taken before the write, so a signature added in between is overwritten (`SignedBy = NULL` for an unlocked-looking row).
- Direction: read `stored` inside the transaction (immediate), and throw `InvalidOperationException("That test no longer exists.")` when `session.Id` is set but no row is found.
- Confidence: low-medium (single-user desktop today; sync push/pull are still 501 stubs).

### A09-13 · BUG · P3 · Deleting a session erases its issues without audit entries, and LinkRetest bypasses the access check and audit
- Where: `Models/Testing/TestManager.cs:440`, `Models/Testing/TestIssues.cs:219-226`, `Models/Testing/TestIssues.cs:203-216`
- Evidence: `DELETE FROM TestIssues WHERE SessionID = $id` (no audit); `LinkRetest` has no `ClientAccess.EnsureCanEdit()` and no `AuditTrail` call, and its doc says "open issues" but the SQL is `WHERE SessionID = $s AND RetestSessionID IS NULL` (resolved issues too); `Resolve` audits only the date, not the resolution text.
- Why it matters: every other change to a TestIssue is audited, so the trail loses the fix description, the retest link, and the deletion of follow-ups (including resolved ones with their Resolution). A client-level account could call `LinkRetest` directly.
- Direction: audit `Deleted` rows for the issues removed in DeleteSession, audit RetestSessionID and Resolution, add the access check, and add `AND ResolvedDate IS NULL` if the doc is right.
- Confidence: medium (did not check where the editor calls LinkRetest beyond `TestSessionEditorViewModel.cs:900`; that call is a second, non-atomic step after `SaveSession`).

### A09-14 · CONSISTENCY · P3 · Two copies of "open calendar task" lookup, one name-based and one unit-id based
- Where: `Models/Testing/TestSchedule.cs:239-251` (HasOpenTask), `Models/Testing/UnitWork.cs:148-159` (OpenTaskNames), `UnitWork.cs:105,112`, `Models/Testing/TestSchedule.cs:60-64`
- Evidence: both run `SELECT ... FROM CalendarTasks WHERE ... IsCompleted = 0` and both `catch (SqliteException)` returning empty/false. `UnitWork.For` also uses `CalendarTaskRepository.OpenTaskUnitIds()`, but `HasOpenTask(item.TaskName)` (Dashboard, Boards) matches by name only (`"Test due: " + label + S/N`).
- Why it matters: renaming a unit or changing its serial number leaves the old task unmatched, so "Schedule" is offered again while the work state still shows Scheduled via the unit-id link; any `SqliteException` (a locked database, not just a missing table) is reported as "no task" and can create a duplicate. The doc says "the name is the only link" but a unit link now exists.
- Direction: one `CalendarTaskRepository.HasOpenTestTask(unit)` using the unit id (name as fallback), and catch only "no such table".
- Confidence: medium.

### A09-15 · DEAD · P3 · Unused members in Models/Testing
- Where: `Models/Testing/TestSchedule.cs:161` (`StandardFor`), `Models/Testing/TestSessionFactory.cs:30-54` and `:60-83` (the 3-argument `StartFromLast` and `CreateRetest`), `Models/Testing/TestProtocol.cs:84` (`TestMethods.IsNumeric`)
- Evidence: grep of `/home/claude/oly/src` (cs and axaml, excluding Tests): `StandardFor(` only its definition; `StartFromLast(` non-test callers use the 4-argument overload only (`UnitTestingViewModel.Suites.cs:128`); the 3-argument `CreateRetest(` has no non-test caller; `TestMethods.IsNumeric` has no caller (the `.IsNumeric` hits are `TestAverage.IsNumeric`). The 3-argument overloads and `StandardFor` are used only by tests (`RoadmapFeatureTests.cs`, `RecordedDisplayTests.cs`, `ScheduleAndEquipmentTests.cs`).
- Why it matters: the legacy overloads copy protocol-based results and keep a second code path alive and tested beside the suite path, which is the one the app uses.
- Direction: delete them and move the tests to the suite overloads; `GetIntervals()` is what callers actually use.
- Confidence: high (grep run).

### A09-16 · DEAD · P3 · Sync service scaffolding with no production caller
- Where: `Olympus.SyncService/Accounts/AccessLevel.cs:10` (`IsValid`), `Olympus.SyncService/Accounts/AccountStore.cs:28,81` (`Create`, `SetDisabled`), `Olympus.SyncService/Data/AccessLogStore.cs:42` (`Recent`), `Olympus.SyncService/Data/IRowStore.cs:11` (`AllocateSeq`), `Olympus.SyncService/Data/SqliteDatabase.cs:100-104` and `Files/BlobStore.cs:84-96` (`Blobs` table), `tools/IrStrengthCal/StrengthTableGenerator.cs:32` (`SafireTargets`)
- Evidence: grep over all non-test code finds no caller of these (tests call `Create`, `SetDisabled`, `Recent`, `AllocateSeq`); `Blobs` is inserted but never selected (existence uses `File.Exists`); `AccessLevel.IsValid` and `SafireTargets` have no caller anywhere including tests.
- Why it matters: `Create`/`AccessLevel.IsValid` are where an invalid access level would be rejected, but nothing validates the level before it is stored. `Record()` can also fail after the file was moved, leaving a blob with no `Blobs` row.
- Direction: keep only what Stage 2b will use, label the rest, or delete; validate `accessLevel` in `Insert`.
- Confidence: high that there are no callers; low that they are unwanted (Stage 2b is planned).

### A09-17 · BUG · P3 · IrStrengthCal's CLI does not catch InvalidOperationException, which the generator throws by design
- Where: `tools/IrStrengthCal/Program.cs:26`, thrown at `tools/IrStrengthCal/StrengthTableGenerator.Fit.cs:67,92`
- Evidence: `catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or FormatException or KeyNotFoundException)`; the generator throws `InvalidOperationException($"Group {g.Group}: no grid point can be fitted.")` and `AllGroups.Single(...)` (also InvalidOperationException). `int.Parse` overflow (`--threads 99999999999`) is an OverflowException, also not caught; exceptions inside `Parallel.ForEach` arrive as AggregateException.
- Why it matters: the documented failure paths print a stack trace and a non-friendly exit instead of "IrStrengthCal: ..." plus usage and exit code 1.
- Direction: add `InvalidOperationException`, `OverflowException` and unwrap `AggregateException`.
- Confidence: high (read the catch and the throws).

### A09-18 · CONSISTENCY · P3 · The three generator tools each carry a copy of the argument parser and the write-file-and-hash step
- Where: `tools/FormFactorGen/Program.cs:22-29`, `tools/IrStrengthCal/Program.cs:36-42`, `tools/XsecGen/Program.cs:31-37`; `tools/FormFactorGen/Program.cs:64-71`, `tools/XsecGen/TableGenerator.cs:55-62`
- Evidence: identical `for (int i = 0; i < args.Length; i += 2) { ... map[args[i][2..]] = args[i + 1]; }` blocks; identical `File.WriteAllBytes` + `.sha256` writer; `Cli.Run` catch lists differ per tool.
- Why it matters: a fix (for example repeated flags, `--help`) must be made three times and already drifted (see -17).
- Direction: one shared `Olympus.Tools.Common` (ArgMap.Parse, `WriteWithHash`).
- Confidence: high.

### A09-19 · BUG · P3 · FormFactorGen tags every output with a fixed source/commit string and silently accepts mismatched element counts
- Where: `tools/FormFactorGen/Program.cs:16,55-60`
- Evidence: `SourceTag = "... (commit 17c3e72), retrieved 2026-11-15"` is a constant while `--data` can point at any xraylib checkout; `int n = Math.Min(MaxZ, Math.Min(ff.Count, sf.Count));` with no check that `ff.Count == sf.Count`.
- Why it matters: regenerating from a different xraylib revision writes provenance for the old one, and a truncated FF.dat or SF.dat silently produces a table with fewer than 100 elements (only the log shows it). `ParseBlocks` also does not re-check `count >= 2` after dropping non-ascending nodes.
- Direction: take the commit and retrieval date as arguments (like `--date`), require equal counts, and validate node counts after de-duplication.
- Confidence: medium.

### A09-20 · BUG · P3 · IrStrengthCal numeric edge cases: Round with tiny values, RatioOnCurve with equal kappas
- Where: `tools/IrStrengthCal/StrengthTableGenerator.cs:170`, `tools/IrStrengthCal/StrengthTableGenerator.Fit.cs:212-221`
- Evidence: `Math.Round(v, Math.Max(0, 5 - (int)Math.Floor(Math.Log10(Math.Abs(v)))))`; `r0 + (kappa - k0) / (k1 - k0) * (r1 - r0)`.
- Why it matters: `Math.Round` accepts at most 15 digits, so a non-zero value below about 1e-10 (a kappa that collapsed) throws ArgumentOutOfRange; two consecutive curve points with the same kappa give a division by zero (NaN into the leave-one-out error, which then compares false and is silently dropped from `worst`).
- Direction: clamp digits to 15, and guard `k1 == k0`.
- Confidence: low (needs degenerate calibration data).

### A09-21 · PERF · P3 · Device lookups and revocation do more work than needed; auth tables lack indexes
- Where: `Olympus.SyncService/Accounts/TokenService.cs:162-166,187-188,195-200,154-156`, `Olympus.SyncService/Data/SqliteDatabase.cs:83-87`
- Evidence: `OwnerOf` = `ListDevices(null).FirstOrDefault(...)` (loads every device); `RevokeOtherDevices` lists then opens one transaction per device; `DELETE FROM AccessTokens WHERE ExpiresAt <= $now` on every sign-in/refresh and `DELETE ... WHERE DeviceUid = $device` with no index on either column.
- Why it matters: cost grows with the number of devices and tokens; refresh tokens that expire are never purged, so `Devices` grows with each sign-in (no per-account cap).
- Direction: `SELECT AccountUid FROM Devices WHERE DeviceUid = $d`; revoke in one `UPDATE ... WHERE AccountUid = $a AND DeviceUid <> $keep`; add `IX_AccessTokens_ExpiresAt` and `IX_AccessTokens_DeviceUid`; prune expired/revoked devices in the backup job.
- Confidence: high on the code; low on impact at current scale.

#### Files with no findings
- `Models/Testing/TestStatistics.cs`
- `Models/Testing/UnitWork.cs`
- `Olympus.Sync.Contracts/SyncSchema.cs`
- `Olympus.Sync.Contracts/SyncUid.cs`
- `Olympus.SyncService/Accounts/Account.cs`
- `Olympus.SyncService/DataPaths.cs`
- `Olympus.SyncService/Endpoints/RequestContext.cs`
- `Olympus.SyncService/Files/IBlobAccess.cs`
- `Olympus.SyncService/Program.cs` (see -02 for the missing rate limiter)
- `tools/XsecGen/MuEnTable.cs`
- `tools/XsecGen/XcomElementFile.cs`
- `tools/XsecGen/XcomEvaluator.cs`
- `tools/XsecGen/Program.cs` (only the shared parser in -18)
- `tools/XsecGen/TableGenerator.cs` (only the shared writer in -18)

#### Not covered
(none)

