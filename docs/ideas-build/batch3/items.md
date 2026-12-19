# Ideas batch 3: Zack's 35 picks (2026-12-18)

Zack picked these from the artifact "Olympus ideas, batch 3" (16 new ideas plus the 20 open batch-2 ideas).
Every item was vetted against master 2.104.1. Mock-ups for the batch-2 items: `/mnt/project-files/designs/ideas-batch-2/index.html`
(sidebar number in brackets). "Exists" notes say what is already built and must be reused, not rebuilt.

Status column: open · building (branch) · merged (version, hash) · partial (what is left).

## G1 Sites and field work
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.01 | S | Site keys and badges custody | Per site: keys, badges, fobs, codes held by the practice; who has each, signed out/back dates, due back, lost. Overdue shows in Needs action. (b2 #20) | Site access card (SWS.02) | merged (2.109.0) |
| B3.02 | S | Lone-worker check-in | Start a check-in on a visit/unit with expected minutes and a named buddy; I'm out / +30 min; at zero the buddy gets a notice (sync) and an email if the D330 bridge is set. Off by default. (b2 #10) | Notices, Messages, email bridge | merged (2.109.0) |
| B3.03 | S | On-call physicist rota for clients | Admin keeps a weekly on-call rota (who, phone, hours); staff see it on Dashboard; clients see this week's on-call physicist on the client dashboard and web client. (b2 #5) | Client dashboard, cover (Q16) | merged (2.109.0) |
| B3.04 | S | Display patterns for monitor QC | From a monitor test or Tools: show TG18-QC, TG18-CT, TG18-LN/UN, TG270-sQC style patterns full screen on the chosen monitor, generated in code, with the visual question and Pass/Fail/Not sure that fills the reading. (b2 #17) | Monitors suite | merged (2.109.0) |
| B3.05 | S | Physicist qualification letter pack | Per site and year: a PDF letter with each physicist's certification, state registrations/licences and CE totals, from the credentials tracker (Q41); for accreditation and MQSA files. | Credentials and CE (Q41), PDF services | merged (2.109.0) |
| B3.06 | S-M | Unit downtime record | Days out of service per unit/site/year from down marks (Q76), service calls and follow-ups that took a unit down; on the unit and site, and in the site annual summary. | EQM.18 MTBF, Q94 failure trend, UnitDownMarks | merged (2.109.0) |

## G2 Dose, clients and reports
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.07 | S | KAP and air-kerma correction per unit | The annual test's measured KAP / Ka,r display accuracy becomes a stored per-unit factor (with date and source test); dose reports and Dose Monitoring apply it and cite it; raw value kept. | kapMeter reference fields, dose reports | merged (2.109.0) |
| B3.08 | S-M | Clients request a fetal dose estimate | New client request kind: exam(s), date, gestational age, urgency; turnaround clock; physicist opens it into a Fetal dose report and sends the letter (DOS.01) back. Patient details staff-and-requester only. | ClientRequests (Visit, Retest, unit change), FetalDoseLetters | merged (2.109.0) |
| B3.09 | M | Patient dose explainer | Per unit: a plain-language page with typical doses for common exams (from clinical protocols / dose data) and comparisons; a printable QR poster linking to it (expiring-link style public page on the sync service, read-only). (b2 #6) | Q87 expiring links, QR codes, CT protocols | merged (2.109.0) |
| B3.10 | M | Client pages in Spanish | Spanish for client-facing screens: web client (Olympus.Browser) and Daily QC; language per person; resource-file based so more languages can follow. (b2 #4) | none (no localisation) | merged (2.109.0) |
| B3.11 | S-M | Bulk reissue of signed reports | Select many signed reports, reissue with the current template/letterhead, each gets an amendment note and new version; originals kept. (b2 #25) | Amendments (AmendmentDiffView), signed reports | merged (2.109.0) |

## G3 Releases
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.12 | S | Pilot channel for app updates | Velopack channel "pilot": release.ps1/.sh -Channel pilot; Settings › Updates lets a PC join the pilot; promote pilot to stable. (b2 #29) | updater, suite pilot group | merged (2.109.0) |
| B3.13 | M | Roll back an app update | Keep the previous package and a database snapshot taken before update; Settings › Updates › Roll back restores both after confirm. (b2 #27) | BackupService, Velopack (never downgrades) | merged (2.109.0) |
| B3.14 | M | Release smoke test of the packed app | release.ps1/.sh launch the packed app headless in a smoke mode that opens every page against a demo database and fails the release on errors or bad scale. (b2 #28) | PageTabsSmokeTests (headless) | merged (2.109.0) |

## G4 Radiation and MR safety
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.15 | S | MRI 5-gauss line and zones on floor maps | Magnet model gets fringe-field extents (5 G and 3 mT/other lines, along x/z); floor maps draw the 5 G contour around a placed MR unit and let users paint MR zones I-IV; print. | FloorMaps, FloorplanZone (shielding), fieldStrength/maxSfg | merged (2.109.0) |
| B3.16 | M | NM wipe tests, area surveys and decay-in-storage | Client-site NM: wipe test and area survey records with locations, readings, action levels, pass/fail; waste decay-in-storage log (nuclide, date in, 10 half-lives, release survey vs background). | TEQ.10/13 own sources, NM suites | merged (2.109.0) |
| B3.17 | M | MR Conditional implant check | Enter an implant's MR conditions (B0, max spatial field gradient, SAR / B1+rms, mode); compare with each magnet at the site; note for the MR safety officer (PDF). | maxSfg model field | merged (2.109.0) |
| B3.18 | M | Radiation incident log with reporting deadline | Incidents and near misses per site: facts, dose estimate (link RDSR/dose report), state reporting clock from Regulations, steps checklist, letter draft, RSO close. (b2 #7) | Regulations, dose reports | merged (2.109.0) |
| B3.19 | M | Technique chart builder | DR/dental/portable: build a technique chart (body part, size, kV, mAs, SID, grid) from measured output; check the posted chart vs measurement; print for the room. | ESE at chart techniques in suites | merged (2.109.0) |
| B3.20 | L | In-room scatter map poster | Fluoro/C-arm/portable rooms: scatter isodose map around the table from measured points (interpolated) or the Sim scatter engine; staff positions; printable poster. | SHD.18, Sim scatter internals | merged (2.109.0) |

## G5 Testing analytics and instruments
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.21 | M | Predicted date a trend crosses its limit | Add an estimated crossing date with a confidence band to the existing drift warning (QC and test results). | TrendStatistics.Drift, QcInsights (QC.01) | merged (2.109.0) |
| B3.22 | M | Physicist consistency check | Same test on similar units, results split by physicist; flags a physicist whose results sit apart (admin/lead only). (b2 #21) | Performance averages, fleet values | merged (2.109.0) |
| B3.23 | M | Repeat and reject analysis | Import DR reject logs (CSV mapper); reject rate by reason, tech, body part, room; targets; report. (b2 #14) | CSV import block (SHARED 17), TG-151 checklist line | merged (2.109.0) |
| B3.24 | M | Read the calibration certificate | Drop a lab certificate PDF; extract cal date, due date, factors per quality, uncertainty into the instrument (review before save); rules first, Claude assistant optional. (b2 #15) | Fill from Document (Claude), instrument calibrations | merged (2.109.0) |
| B3.25 | M-L | Light field check from a DR image | Analyse a DR image of a field-alignment test tool: find X-ray field edges (and markers of the light field) and report misalignment per edge vs limit. (b2 #19) | Fluoro field-edge finder, PhantomQa Xray | partial (2.109.0: analyser finds the edges but does not fill readings yet) |
| B3.26 | L | kV waveform viewer | Import meter waveform export (CSV) for kV and dose rate vs time; show with ripple, rise time and exposure time marked; attach to the test. (b2 #13) | meter file import | merged (2.109.0) |
| B3.27 | L | Live meter link over USB or Bluetooth | Serial/USB (and BLE where possible) reader for meters that stream readings; readings flow into the focused reading row; driver per meter family; simulator for tests. (b2 #12) | meter file/paste import | partial (2.109.0: simulator and generic serial driver; vendor drivers are stubs) |

## G6 Records, integration and AI
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.28 | M | Record retention schedule with legal hold | Rules per record type (and state): keep N years, then archive or delete with admin review; legal hold per site/unit/record blocks it. (b2 #22) | archive site (Q75), audit | merged (2.111.0) |
| B3.29 | L | Patient-detail scan on attachments | Before an attachment syncs: OCR images/PDF text for names, MRNs, dates of birth; warn and offer blur/redact (original kept local only until confirmed). (b2 #23) | attachments, OCR if any | partial (2.111.0: no OCR, pictures only via Claude when enabled; test, task and visit photo paths not scanned yet) |
| B3.30 | M-L | Read-only practice API and webhooks | Sync service: admin-issued API tokens (scoped, revocable) for read-only compliance endpoints (sites, units, due, last result); webhooks on test signed / follow-up opened with HMAC signatures. | sync service, client endpoints | merged (2.111.0) |
| B3.31 | M | Claude second reader before signing | At Sign: optional Claude review of the session vs unit history and limits; returns questions; SignCheck rules remain the no-AI fallback; privacy scrub. | SignCheck, ClaudeClient (SHARED 34) | merged (2.111.0) |
| B3.32 | M-L | Read the nameplate photo | Photo of a nameplate → OCR → make, model, serial, manufacture date into unit fields (review first). (b2 #18) | Fill from Document | partial (2.111.0: photos read only with a Claude key; PDFs by rules) |

## G7 Experimental
| ID | Size | Item | What to build | Exists already | Status |
|---|---|---|---|---|---|
| B3.33 | L | Auto-trace walls from an evacuation plan | From a floor-map underlay image: detect walls/doors (line detection) and propose barriers/walls to accept. | FloorMapFiles, PdfDrawingImporter underlays | merged (2.111.0) |
| B3.34 | L | Benchmark commons across practices | Opt-in: anonymised by-model results (Fleet export shape) sent to a commons endpoint on the sync service; percentile of a unit vs same model elsewhere. Off by default; nothing identifying leaves. | Fleet export | merged (2.111.0, needs an operator to enrol practices) |
| B3.35 | XL | Phone AR room view | Phone companion/web client view: camera + floor-map anchors show required/verified lead per wall and the 5 G line. Prototype in the browser client (WebXR where available), clearly labelled experimental. | phone companion, web client | partial (2.111.0: 2D compass room view; no AR anchoring) |
