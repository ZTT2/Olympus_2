# QoL rounds two and three: 85 picked items (ADD-019)

Zack picked these on 2026-12-15 (project chat: "Build these Olympus QoL ideas"). Mock-ups of every item:
https://claude.ai/artifact/HdGBPCVnaT81sFtN5K7kLd (the number in the artifact is the Q number).
Workers follow [BRIEF.md](BRIEF.md). The lead keeps this file current after every merge.

**Status values:** todo · building (branch) · merged (version, hash) · partial (what is left) · skipped (why).
The **Today** part says what the app had on 2.88.2; check the code again before you build.

## Groups and status

| Group | Branch | Items | Status |
|---|---|---|---|
| A1 Readings and dates | claude/qol-a1-readings | Q1 Q2 Q6 Q7 Q49 Q56 Q57 | merged 2.90.0 (c6f13a43), D348 |
| A2 Lists and grids | claude/qol-a2-lists | Q3 Q4 Q51 Q52 Q53 Q54 | merged 2.90.1 (33b1bad9), D349 |
| A3 Text, photos and files | claude/qol-a3-text-files | Q5 Q17 Q18 Q20 Q25 Q36 Q60 Q61 Q89 | merged 2.90.2 (84ff65a2), D350 and D351 |
| B1 Notices and sending | claude/qol-b1-notices | Q8 Q9 Q22 Q34 Q65 Q80 Q83 Q84 | merged 2.91.0 (59ef8520), D352 and D353 |
| B2 Planning | claude/qol-b2-planning | Q14 Q15 Q16 Q35 Q63 Q66 Q67 Q69 | merged 2.92.0 (36a645c3), D354 to D356 |
| C1 Testing | claude/qol-c1-testing | Q11 Q12 Q13 Q19 Q21 Q40 | merged 2.93.0 (3cb676c3), D357 and D358 |
| C2 History in and out | claude/qol-c2-history | Q37 Q38 Q99 | merged 2.94.0 (04266f94), D359 and D360 |
| D1 Sites and units | claude/qol-d1-sites | Q24 Q26 Q27 Q31 Q70 Q72 Q73 Q75 | merged 2.95.0 (ed326f41), D361 and D362 |
| D2 Clients and vendors | claude/qol-d2-clients | Q29 Q48 Q76 Q77 Q78 Q90 | merged 2.97.0 (c3d02bac), D365 and D366 |
| D3 Agreements and money | claude/qol-d3-money | Q30 Q47 Q92 Q93 Q94 | merged 2.98.0 (900d19de), D367 and D368 |
| D4 Compliance and people | claude/qol-d4-compliance | Q41 Q42 Q43 Q45 Q46 Q50 Q95 Q96 Q97 Q98 | merged 2.99.0 (4f37432a), D369, D370 |
| E1 Shell and sign-in | claude/qol-e1-shell | Q23 Q32 Q33 Q85 Q86 | live 2.102.0 (ee531430), D371 to D373 and D375 to D377 |
| E2 Signed PDFs, links | claude/qol-e2-portal | Q87 Q88 Q91 | live 2.102.0 (ee531430), SyncSchema 75 and 76 |

## Items

| Id | Size | Item | What to build | Today (2.88.2) and mock-up notes | Status |
|---|---|---|---|---|---|
| Q1 | S | Maths inside number fields | Type `=12.4*1.013` or `(12.4+12.6+12.5)/3` in any reading; the field keeps the answer, with the sum shown beneath | Numeric fields accept only a number. Mock-up: the typed sum stays in the tooltip | merged (2.90.0, c6f13a43) |
| Q2 | S | Type dates in plain words | Every date field takes `tue`, `next fri`, `+2w`, `eom`, `3/1` and shows the date it understood before you leave the field | Typing needs the full date. Also today, tomorrow, yesterday, eoy, -3d, +1m, +1y | merged (2.90.0, c6f13a43) |
| Q3 | S | Copy any list as a table | Select rows in any list, Ctrl+C: pastes into Excel as cells and into Outlook as a formatted table, with column headers | Lists export CSV only. Put HTML and tab-separated text on the clipboard; say "Copied 3 rows with headers" | merged (2.90.1, 33b1bad9) |
| Q4 | S | Selection statistics bar | Click or drag over numbers in any grid (Data Entry, QC, Performance): a bar shows count, mean, SD, CV, min, max; click a figure to copy it | Nothing like it. Mock-up also shows Range | merged (2.90.1, 33b1bad9) |
| Q5 | S | Paste a screenshot straight in | Ctrl+V an image into test notes, follow-ups, messages and documents; attached and shown in place | Photos come from a file or the phone; the clipboard path is missing | merged (2.90.2, 84ff65a2) |
| Q6 | S | Find a field in the testing dialog | Ctrl+F, type `hvl` or `focal`, jump to that reading in whichever section it lives | Jump to next failed or empty exists. Mock-up: match count, results as "Section › Field", Enter jumps | merged (2.90.0, c6f13a43) |
| Q7 | S-M | Readings that know their units | Type `850 mR` into a mGy field, `300 µGy`, `14 in`, `2 R/min`: converts, keeps what was typed in a tooltip, and asks when a value looks like the wrong unit (about 8.7 or 1000 times last year) | Fields have one fixed unit; the 10 % change flag does not offer the fix | merged (2.90.0, c6f13a43) |
| Q8 | S | Remind me on any record | Right-click any unit, test, follow-up or document: Remind me… Tomorrow, Next week or a date, with a line of text; it comes back in the bell and opens the record | Only a waiting follow-up has a remind date | merged (2.91.0, 59ef8520) |
| Q9 | S | Snooze a notice | Every bell item gets Snooze: until tomorrow, until Monday 08:00, or until it changes; it leaves the count and returns on time | Notices can be read or cleared; quiet hours exist | merged (2.91.0, 59ef8520) |
| Q11 | M | Unit features hide tests that don't apply | Tick what a unit has (AEC, tomosynthesis, dual focal spot, DAP meter); tests for missing features are Not applicable with the reason, no note needed | Overrides exist per make and model, not per unit. Mock-up: "N/A · no dual focal spot" | merged (2.93.0, 3cb676c3) |
| Q12 | M | Physics calculators drawer | Inverse square, decay, HVL from attenuation readings, R to mGy, CTDIw and DLP, magnification, SNR; the answer drops into the focused reading | No general calculator. Button: "Put in focused reading" | merged (2.93.0, 3cb676c3) |
| Q13 | S-M | Spot a software or part change from the images | When a linked series shows a new software version, detector or tube serial, say so on the unit, update the field, ask if a post-service test is due | Software version is a typed field. Buttons: Update unit, Plan post-service test | merged (2.93.0, 3cb676c3) |
| Q14 | M | Time off and public holidays in planning | Physicists mark leave; public holidays load for the region; Boards, the 12-week horizon and Plan Visit shade those days and warn before you book | Closed days exist for a unit's QC only | merged (2.92.0, 36a645c3) |
| Q15 | S-M | Reschedule a whole day | Pick the day, a new date or a colleague; every visit and task moves together; one drafted message per affected site | Cards move one at a time | merged (2.92.0, 36a645c3) |
| Q16 | M | Cover for a colleague | While Sam is away, Pat gets Sam's sites, due units, follow-ups and notices for those dates; work is credited correctly; hands back on the return date | Tasks can be reassigned one by one | merged (2.92.0, 36a645c3) |
| Q17 | S | Export file names and folders by rule | One pattern such as `{Site}_{Unit}_{Test}_{Date}.pdf` and a folder per site; every PDF and export lands named and filed, with no Save As dialog | Exports ask each time. Settings › Exports with an example line; off until a folder is set | merged (2.90.2, 84ff65a2) |
| Q18 | S | Drag files out of Olympus | Drag a report, attachment or photo onto an Outlook message, Teams chat or the desktop | Files can be dropped in, not dragged out | merged (2.90.2, 84ff65a2) |
| Q19 | S-M | Sort a visit's photos by when they were taken | Drop the day's photos on the visit; read each time taken before EXIF is stripped; file under the test open then; check and confirm | Photos attach one test at a time. Mock-up: groups by time span and test, "No test open" group to place | merged (2.93.0, 3cb676c3) |
| Q20 | S-M | Mark up photos | Draw arrows, circles and short labels on a test or follow-up photo; the original is kept | Services/ImageMarkup.cs and Controls/MarkupCanvas.cs exist for messages: reuse | merged (2.90.2, 84ff65a2) |
| Q21 | S | One finding for several units | Raise the same follow-up for every unit it touches in one step, each linked and tracked on its own | Follow-ups are made one at a time. Button: "Create 3 follow-ups" | merged (2.93.0, 3cb676c3) |
| Q22 | S-M | Watch a unit or site | Watch on a unit or site: a notice when anyone signs a test, opens a follow-up, changes its status or uploads a document there | The bell covers your own work only | merged (2.91.0, 59ef8520) |
| Q23 | S-M | Report a problem from inside the app | Help › Report a problem: page screenshot, version, recent log lines; a line in the backlog Inbox (through sync or email) | Recent errors viewer is admin-only. Show what is sent; scrub personal data from log lines | live 2.102.0 (ee531430) |
| Q24 | S | What's new after an update | After an update, one card lists what changed in plain words, each with a Show me link to the page | Updates install quietly (D340) | merged (2.95.0, ed326f41) |
| Q25 | S-M | Spell check with a physics dictionary | Notes, findings and report text are checked; the dictionary knows CTDIvol, mAs, HVL, kerma, collimator and every model name in Resources | No text box checks spelling. Menu: suggestions, Add to dictionary | merged (2.90.2, 84ff65a2) |
| Q26 | S | Compliance sticker for the room | Small label per unit: tested on, result, next due, physicist, QR code; a whole visit prints in one go | QR labels exist (LabelSheetService): extend | merged (2.95.0, ed326f41) |
| Q27 | S-M | Room inventory walk-through | Visit checklist of the site's units: here, moved, gone, new one found; the register updates when you finish | No on-site check | merged (2.95.0, ed326f41) |
| Q29 | M | Clients report unit changes | Client portal: We added, replaced or removed a unit; the physicist sees a request and adds it in one click, with acceptance testing suggested | ClientRequests exist: extend | merged (2.97.0, c3d02bac) |
| Q30 | M | Service agreements per client | What each client pays for: tests, frequency, price, renewal date; warn before renewal; flag work outside the agreement | Units have warranty and service contract dates; agreements with clients are not recorded | merged (2.98.0, 900d19de) |
| Q31 | M | Health systems over several sites | Group sites under one parent organisation; one page for the system's compliance; annual reports and exports roll up | Each site stands alone | merged (2.95.0, ed326f41) |
| Q32 | M | Open records as tabs | Units, sites and tests open as tabs along the top; Ctrl+Tab flips; tabs come back after a restart | Back and forward history and pop-out windows exist | live 2.102.0 (ee531430) |
| Q33 | M | Windows Hello to unlock and sign | Fingerprint or face to unlock after idle and to confirm Sign and Lock; "Use password" always there | Unlock and signing take the password (check whether a PIN unlock is on master) | live 2.102.0 (ee531430) |
| Q34 | S | Send later | Write a message, report email or client notice now; send it at a set time | Messages and the email bridge send at once | merged (2.91.0, 59ef8520) |
| Q35 | S | Warn when a visit misses site hours | A visit outside a site's best hours, on a closed day or on a unit's closed days warns when it is booked | SiteAccess hours are stored, nothing checks them | merged (2.92.0, 36a645c3) |
| Q36 | S | Catch a duplicate site | Adding a site with a name or address like an existing one shows the match first | Only unit serials are checked. Buttons: Open it, Add anyway | merged (2.90.2, 84ff65a2) |
| Q37 | M | Import past test results from a spreadsheet | Map columns to tests; past results land as signed historic sessions, so trends and previous values work from day one | Reuse CsvMapping (block 17) and the QC history import | merged (2.94.0, 04266f94) |
| Q38 | L | Seed baselines from the last provider's report | Drop the previous company's PDF report; pull units, dates and key results into a draft history to review | The PDF text reader exists (RES.06). Mock-up: each line Matched or Check | merged (2.94.0, 04266f94) |
| Q40 | M | Show measurement uncertainty | Combine the instrument's calibration uncertainty with the spread of repeats; show the result with its ±; a fail inside its uncertainty is marginal | Mock-up: "± 1.2 kV (k=2)", Marginal. Never change the stored pass or fail silently | merged (2.93.0, 3cb676c3) |
| Q41 | M | Physicist credentials and CE | Board certification, state registrations and licences with expiry, CE credits counting CBT completions; warns 90 days ahead; admins see the team | Nothing tracks the people | merged (2.99.0, 4f37432a) |
| Q42 | M | Lead apron inventory and checks | A site's aprons, thyroid shields and gloves with IDs, yearly visual and fluoro checks, photos, pass or reject; the site gets a reject list | Only PPE text in site access notes | merged (2.99.0, 4f37432a) |
| Q43 | M | Manufacturer safety notices on units | Enter a recall or notice by make, model and software; list affected units on all sites; track the action to close each | Software versions are stored, not linked to notices | merged (2.99.0, 4f37432a) |
| Q45 | M | Staff dosimetry badge results | Import a site's badge vendor report each quarter through a column mapper; check against investigation levels; flag anyone over for the RSO | Staff badge doses are not covered. Confidential: staff only, never to clients | merged (2.99.0, 4f37432a) |
| Q46 | S-M | Site staff training log | Who at a site is trained for daily QC, which checklist, when it lapses; only trained techs are offered for QC sign-off | Techs record QC; training is not recorded | merged (2.99.0, 4f37432a) |
| Q47 | S-M | Visit expenses with receipt photos | Parking, hotel and meal costs on a visit with a receipt photo, included in the mileage export | VisitTravel holds mileage only | merged (2.98.0, 900d19de) |
| Q48 | S | Visit feedback from the site | When the report is acknowledged, the contact can rate the visit 1 to 5 and leave a line; site Overview; sums per physicist | Clients acknowledge reports | merged (2.97.0, c3d02bac) |
| Q49 | S | Read readings back aloud | Press a key: Olympus reads the section's entered values back | Voice entry types readings. Mock-up: Ctrl+R in Data Entry. Sim Med has text to speech: reuse | merged (2.90.0, c6f13a43) |
| Q50 | M-L | Fill the state's survey form | Map a state's PDF form fields to Olympus results once; each visit then fills the form | State filing pack is generic. Zack supplies the PDF: build the mapper for any AcroForm PDF | merged (2.99.0, 4f37432a) |
| Q51 | S | Fill down and fill series | Data Entry and QC grids: Ctrl+D copies the cell above down the selection; dragging the corner continues a series | Grids paste blocks and have undo | merged (2.90.1, 33b1bad9) |
| Q52 | S | Sort by several columns | Shift+click a second header to sort within the first | One column at a time. Mock-up: 1 and 2 on the headers | merged (2.90.1, 33b1bad9) |
| Q53 | S-M | Filter from the column header | Click a header for its values with tick boxes and counts | Filter bar has search and chips | merged (2.90.1, 33b1bad9) |
| Q54 | S | Print any list as you see it | Ctrl+P prints or saves a PDF of the list with its filters, sort and columns, and a title | Lists export CSV. Subtitle: rows, sort | merged (2.90.1, 33b1bad9) |
| Q56 | S | Wait timers with alerts | Named countdown from a test; keeps going across pages; chimes when done | The test timer records time spent | merged (2.90.0, c6f13a43) |
| Q57 | S | Ask for another exposure when repeats scatter | When repeats spread more than the test allows, say so at once and offer a spare reading row | Pass or fail shows afterwards | merged (2.90.0, c6f13a43) |
| Q60 | S | Hover a term to see what it means | Hover AGD, CTDIw, kerma or any glossary term in a test, report or guide: short definition and a link to its CBT section | No definitions on hover | merged (2.90.2, 84ff65a2) |
| Q61 | S | Text shortcuts in every box | `;nsf` becomes "No significant findings; all tests within limits."; personal and practice-shared | Messages have slash shortcuts (QuickReplies); reports have snippets | merged (2.90.2, 84ff65a2) |
| Q63 | S | End-of-day wrap-up | One card at the end of a visit day: unsigned tests, photos not filed, follow-ups not told to the site, instruments still booked, mileage not entered | My day plans the morning only | merged (2.92.0, 36a645c3) |
| Q65 | S | Visit reminder with a prep list | Two days before a visit the site gets a reminder with what to have ready; confirm in one click | Arrival notice and VisitAnswers (D325) exist: extend | merged (2.91.0, 59ef8520) |
| Q66 | S | Open directions to the site | Directions on the visit and site: Google Maps, Apple Maps, Waze, or the paired phone | Site Map plans routes only | merged (2.92.0, 36a645c3) |
| Q67 | S | Weather warning on visit days | Visits in the next three days show the site's forecast; warning for snow, ice or storms with a link to Reschedule | Open-Meteo, behind a setting, quiet offline | merged (2.92.0, 36a645c3) |
| Q69 | S | Hand a draft test to a colleague | Hand a draft over with a note; it moves to their open drafts | A draft stays with whoever started it | merged (2.92.0, 36a645c3) |
| Q70 | S | Tags on units and sites | Free coloured tags, searchable in Ctrl+K, usable as a filter chip anywhere | RecordTags (block 3) exists: reuse | merged (2.95.0, ed326f41) |
| Q72 | M | Merge duplicate sites or units | Pick two records; show what each holds; keep both histories under one; fix every link | Reference models can be merged (RES.08) | merged (2.95.0, ed326f41) |
| Q73 | S | Replace a contact everywhere | Name the replacement once; every site, notice rule, report recipient and open thread moves | Contacts are edited site by site | merged (2.95.0, ed326f41) |
| Q75 | S-M | Archive a client who has left | Set a whole site aside: leaves every list, count and due date, keeps its history, searchable and restorable | Units retire one by one | merged (2.95.0, ed326f41) |
| Q76 | S-M | Clients flag a unit as down | The site marks a unit down or back with a reason; the physicist sees it, due dates pause, a retest is suggested on return | Staff set Out of service | merged (2.97.0, c3d02bac) |
| Q77 | S-M | Client contacts see only their area | Limit a client account to certain modalities at the same site | A client sees every unit at its sites. The service must enforce it | merged (2.97.0, c3d02bac) |
| Q78 | S | Clients download a year's reports | Every signed report for a year, or one unit, as one ZIP | One report at a time | merged (2.97.0, c3d02bac) |
| Q80 | S-M | Schedule any export by email | Any list or report export runs on a schedule and emails itself | Only digests are scheduled | merged (2.91.0, 59ef8520) |
| Q83 | S | Practice-wide notice banner | An admin posts one line every staff member sees at the top until dismissed | Team channels only. Button: Got it | merged (2.91.0, 59ef8520) |
| Q84 | S-M | Wall display mode | Due this week, overdue, today's visits, team whereabouts; refreshes itself; no one signed in at the keyboard | The Dashboard locks when idle. Leaving it needs a sign-in | merged (2.91.0, 59ef8520) |
| Q85 | S-M | Taskbar jump list and a global capture key | Recent units and New follow-up on the taskbar right-click; Win+Alt+O opens Quick capture | Quick capture works inside the app only. Quiet on macOS | live 2.102.0 (ee531430) |
| Q86 | M | Switch between practices | Two practices on one computer, switch from the account menu, data kept apart | One install, one data folder | live 2.102.0 (ee531430) |
| Q87 | M | Share a report by expiring link | A link to one report that opens in a browser for 14 days, no account | Client accounts or attachments only. Service code; needs a redeploy | live 2.102.0 (ee531430) |
| Q88 | M | Digitally signed PDFs | Signed reports carry a certificate signature from a user-supplied certificate | Drawn signature and QR verify. Settings field for a PFX file | live 2.102.0 (ee531430) |
| Q89 | S | Password-protect PDFs | Optionally lock a PDF with a password before it goes by email | PDFs are sent open | merged (2.90.2, 84ff65a2) |
| Q90 | S | Email the vendor's service desk | From a failed test or follow-up, draft an email with unit, serial, finding, readings and photos; log it as a service call | Follow-ups link to Service Log calls | merged (2.97.0, c3d02bac) |
| Q91 | M | Service engineers record their fix | A one-time link or limited account for one follow-up: what they did, parts, service report; the physicist sees it and plans the retest | Engineers cannot answer in Olympus | live 2.102.0 (ee531430) |
| Q92 | M | Quotes from agreement prices | Quote PDF from the agreement price list; becomes planned work when accepted | Billing exports past work only | merged (2.98.0, 900d19de) |
| Q93 | M | Draft invoices and track payment | Billable visits become numbered draft invoices per client; mark sent and paid; see what is outstanding | Unbilled visits tile and billing CSV exist | merged (2.98.0, 900d19de) |
| Q94 | M | Capital planning report for clients | Per site: each unit's age, end-of-support date, failure trend, replace-by year, as a PDF | Install dates and fleet analytics exist | merged (2.98.0, 900d19de) |
| Q95 | M | Standard revision alerts | Mark a cited standard as revised; every suite and limit citing it is flagged for review | DocumentCitations (block 23) and SupersededByID exist | merged (2.99.0, 4f37432a) |
| Q96 | M | Regulator inspection log | Each inspection: date, inspector, citations, response due, proof sent; open citations show in Needs attention | Regulatory clock tracks deadlines only | merged (2.99.0, 4f37432a) |
| Q97 | M | Team skills matrix | Who is qualified for which modality and test; planning suggests only qualified people; gaps show | Permissions only | merged (2.99.0, 4f37432a) |
| Q98 | M | Residency logbook | For trainees, every test drafted and signed off counts by modality and type, with hours | Trainees draft and get signed off; nothing totals them | merged (2.99.0, 4f37432a) |
| Q99 | S-M | Hand over a unit's full history | Tests, reports, follow-ups, service and an images list for one unit as one ZIP | Fleet export and site packs exist | merged (2.94.0, 04266f94) |
| Q100 | L | Client portal on the web | Clients see units, reports, follow-ups and QC in a browser through the sync server | D341 has a browser client at /app with /client/* endpoints: extend | covered by the browser client project |

## Choices made while building

One line per choice: `Q<n>: choice (why)`.

- Q1: a sum without "=" needs an operator and must not look like a date, a range or a plain number. Up to 10 significant digits.
- Q7: 1 R = 8.76 mGy of air kerma. Units of different quantities are refused; a typed unit skips the wrong-unit question. The question compares with the earlier value (1000, 8.76, 2.54 or 10 times, within 5 %) and never changes a value itself. The Data Entry grid has no earlier value, so it never asks.
- Q2: "fri" is the coming Friday (today counts); "next fri" is after today. Day and month order follow the computer.
- Q6: searches test readings, not the cells of Data Entry pages.
- Q57: only tests with a CV, SD or range limit; a spare row only where the test takes any number of readings.
- Q56: timers do not survive a restart of the app. Up to 8 at once.
- Q49: uses the Sim Rad room voice, which the user downloads once in Sim Rad; no voice, no read back (the footer says how to get it). Reads test readings only.
- Q3, Q54: what you see is what you get: visible rows only; rows inside a collapsed group are left out. No selection copies every row shown.
- Q52: sort levels are not saved with a view (views never saved the sort).
- Q53: the filter acts at once; ticking every value removes it.
- Q4, Q51: in Data Entry tables a block is picked by click, Shift+click or drag. The bar is also on Performance, the QC units list, Units and Test Equipment. Not on the QC day grid (marks only, no numbers) and the Performance tiles.
- Q17: filing by pattern is off until a base folder is set in Settings, Exports. Shift opens Save As. If the folder cannot be reached, Olympus asks for a place.
- Q20: the marked photo is a new file and the original is kept; on a test, draft tests only.
- Q25: spell check uses the Windows English dictionary plus physics terms, sites, units and Resources names. On a Mac it is off and Settings says so.
- Q60: no term hints in the report preview, because that preview is a picture.
- Q89: the password option is in the email window and in the Saved message after a PDF export; the locked copy is a second file.
- Q34, Q80: scheduled email goes only to staff addresses confirmed by code, site contacts that an administrator saved, and addresses or domains on the administrator list (empty at first). 20 an hour per account; an email that cannot go waits 7 days, then Failed.
- Q65: visit reminders are off by default and go out from the app, so one staff computer must be open in the two days before the visit.
- Q80: runs on the computer that made the schedule, when Olympus is open; a missed run goes once at the next start. Lists: Sites, Units, Equipment Register, test equipment, follow-ups, tests due, QC status, Billing, Mileage. Reports: site summary, dose year summary, weekly QC digest. Lists with patient data are refused.
- Q84: opening the wall display locks the main window; leaving it needs a sign-in.
- Later (security review, low): a refused push of an email with a file keeps a copy in the service table Batches; a queued send that is named in the same delete as its account stays Queued in the deleted row.
- Open: the sync container has no route to the internet (docker-compose.yml), so the service cannot send any email until Zack allows that.
- Q15: a physicist can give their own day to a colleague; the colleague gets a notice. Olympus writes the site messages as drafts and sends nothing.
- Q67: weather from the US National Weather Service, not Open-Meteo (its free service is for non-commercial use). US sites only; off until an administrator turns it on; the location goes out rounded to about 1 km.
- Q14: public holidays from Nager.Date, off until an administrator turns it on.
- Q69: everybody who held a draft is refused as its reviewer. A draft that a trainee started cannot be handed over.
- Clients and trainees pull only the settings on a short list (D356).
- Rollback caution: a server build older than 2.92.0 does not know that leave notes are private. Before a rollback, stop pulls until the TimeOffNotes rows are handled.
- Q11: a test that is N/A because of a unit feature needs no note, unless it has readings. Tests without a suite are not covered.
- Q13: only series saved from 2.93.0 on carry the part values. A tube change needs the field of the make in Administration, Practice; only private fields and group 0018 are accepted.
- Q19: photos sort by time on the computer where the test was done (open times stay on that computer, 90 days); elsewhere they are placed by hand. Signed tests take no photos.
- Q40: uncertainty shows when a ticked instrument has a calibration uncertainty. Marginal is a label only: a Fail stays Fail.
- Older apps: MinimumAppVersion is not raised, because the Mac app is released by hand. The service refuses only a change that would remove stored uncertainty or feature reasons.
- Shared computer: the first staff run after a client or trainee pulls everything once, before it sends (D357). Accepted: a hidden row that staff removed in that state can come back.
- Q37, Q38: past results are not signed sessions, as the row says, but locked tests with the status Imported: they feed trends and previous values and never look like a test signed in Olympus.
- Q37: a signed report keeps the imported tests that it was compared with at signing; a later import does not change it. Undo of an import is all or nothing, by the importer or an administrator, until something depends on it.
- Q38: rules only, no AI and no network. Tried only on invented reports.
- Q99: attached report files and the text on how each follow-up was closed stay out until ticked. Image list: test series only.
- Older apps: the service keeps imported tests back from a pull below catalogue 68.
- Rollback caution: after the first import, a server build older than 2.94.0 would give imported tests to older apps, which can sign them. Restore the backup from before the update, or set Sync:MinimumAppVersion to 2.94.0 first.
- Q31: one level in 2.95.0 (a health system holds sites). Groups inside groups follow in 2.96.0, with the page renamed to Site Groups.
- Q72: a merge with a client account on one of the two sites is administrator-only. Units at different sites cannot be merged. A report compares only with earlier tests of the same record, so no signed report changes.
- Q72: after a kept unit moves to another site, Undo leaves the duplicate at the new site.
- Q72, accepted: if one person undoes a site merge offline while another merges units over those two sites, the duplicate can stay at the kept site until somebody moves it.
- Q24: shown once per account and computer; a new account gets no card.
- Q26: not printed on real label stock yet.
- Q31 (2.96.0, asked for by Zack on 2026-12-15): a group holds sites and groups, up to 5 levels; on screen Site Groups, in the code HealthSystems. Deleting a group moves its sites and groups up.
- Q31: a group filter works where many sites are listed; Test Equipment, My Day and team capacity stay for the whole practice. Scheduled lists refuse a group filter; the site summary and the weekly QC digest can be of a group.
- Q31: saved schedules of Units, Follow-ups and Open follow-ups from before 2.96.0 stop until their owner opens and saves them once, because the old file does not show if a filter was lost.
- Q29: staff accept all of a reported unit change or nothing; nothing in the register changes before that. A missing serial number gets TBC-.
- Q48: one rating for each contact, site and test day, changeable for 7 days; sums only for administrators and the physicist concerned.
- Q76: the mark of a site never pauses a due date; only the staff answer does.
- Q77: the limit goes through the unit. When one account of a site has a limit, contacts without an account get no email about conversations of the whole site or of other modalities. Each computer of the contact needs 2.97.0 first.
- Q78: the ZIP holds signed client copies only; a report that fails is named in the index.
- Q90: drafts only; the address comes only from units of the same site; photos are never preselected.
- Q30: the mark for work outside the agreement opens from the menu of the site and from the survey; it never blocks work.
- Q47: the owner of an expense can change it at any time. A scheduled mileage export sends expenses only when a person ticks it.
- Q92, Q93: the service gives the numbers; an issued number is kept or refused, never replaced. Only administrators see prices until the practice setting says otherwise. An accepted quote becomes ordinary planned visits, with the usual visit reminder.
- Q94: Not known where there is no data; the failure trend prints its counts.
- Q45: badge doses are open only to administrators, and to physicists that an administrator named for that site. The import never picks a site, shows site, period, unit and highest dose first, and drops its preview on any change. Ring and wrist doses are recognised but not stored.
- Q42: a photo is saved again without camera data; a rejected item stays on the reject list until a later check passes or it is retired.
- Q50: an administrator maps a state PDF form once; XFA and JavaScript are taken out of the filled copy; a form from an unsigned test asks first and is named DRAFT-not-signed. No real state form was tested yet.
- Q96 and all evidence tables: only an administrator deletes. A deliberate step back in a state wins over an old copy.
- Q98: the logbook takes hours only from recorded time. An account with logbook lines cannot be deleted, only suspended.
- Q41 to Q98: the site in an add form stays empty unless only one site is possible.
- **Wishes of 2026-12-16 (not in the 85), merged 2.99.2 (9e7a27fa):** Site Workspace can show only site groups first (a click on a group shows its sites); the Dashboard's Site Map opens in its own large window, the wheel zooms about the pointer and nothing around the map scrolls; a site without a location gets one by a click on the map. No server change.

- **Wish of 2026-12-16 (not in the 85), merged 2.101.0 (1cbf50c9), D378, SyncSchema 74:** a picture for each site group (Edit Site Group › Set Picture…; a file, a drop or a paste; PNG kept at 256 px or less; SVG is refused), shown in the Site Workspace, the Site Groups page and the group filters. Staff only. With it: a delete and a new version of one record in one batch no longer stop the sync, a refused delete never overwrites a record here that still waits, and a test from another computer sets "Last tested" of its unit. Full run 15,858 passed, 1 failed (a test that ran browser code on several threads; 3 reruns green).

- **2.102.0, the last 8 ideas:** full run of 766175cb: 16,202 passed, 1 failed, 31 skipped. The failed one, `SimMedRigTests.The_console_connects_the_blood_rig_and_the_engine_drives_it`, is older code this update does not touch; 8 reruns green. Cause to look at later: on Disconnect the app waits 0.5 s to send STOP to the rig, which can be too short on a very busy computer (the board also stops when the pings end). After that run only one label got shorter (7c1d2c01); its 70 tests are green.

## Sync server redeploy

Zack, 2026-12-15 ("Shouldn't you be the one to redeploy the server?"): the lead redeploys the live sync server.
Steps: `deploy/aws.md` › Updating the service, through Systems Manager, on the existing VM and bucket only.
Before: tag the running image for rollback and check that the Litestream backup is current. After: `/health`, `/app/`,
and a sync from a test copy. On failure: go back to the tagged image and report it. Batch the redeploys; one at the end at the latest.

| Date | Version | SyncSchema | Result |
|---|---|---|---|
| 2026-12-15 14:50 UTC | 2.91.0 (ca919a43, before: 62ad10f6) | 65 | Done: `/health` and `/app/` good, no errors in the log, backup current. Old image kept as `olympus-sync:rollback-20261215`. Not checked: a sync from a real computer (needs a sign-in). |
| 2026-12-15 17:13 UTC | 2.92.0 (441019cc, before: ca919a43) | 66 | Done: `/health` and `/app/` good, no errors in the log, backup current. Old image kept as `olympus-sync:rollback-2.91.0` (read the rollback caution in the choices first). Not checked: a sync from a real computer. |
| 2026-12-15 19:30 UTC | 2.93.0 (1077dd3e, before: 441019cc) | 67 | Done: `/health` and `/app/` good, no errors in the log, backup current. Old image kept as `olympus-sync:rollback-2.92.0`. Not checked: a sync from a real computer. |
| 2026-12-15 20:05 UTC | 2.94.0 (527f787a, before: 1077dd3e) | 68 | Done: `/health` and `/app/` good, no errors in the log, backup current. Old image kept as `olympus-sync:rollback-2.93.0` (read the rollback caution in the choices first). Not checked: a sync from a real computer. |
| 2026-12-15 22:40 UTC | 2.95.0 (556c0d1b, before: 527f787a) | 69 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites and 580 units before and after. Old image kept as `olympus-sync:rollback-2.94.0`. A real computer synced with 2.94.0 on 2026-12-15 without errors. |
| 2026-12-16 00:30 UTC | 2.96.0 (879feeed, before: c8b5ca32) | 70 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites and 580 units before and after. Old image kept as `olympus-sync:rollback-before-2.96.0` (it has the browser client of batch 1). Not checked: two real computers that sync groups. |
| 2026-12-16 02:05 UTC | 2.96.1 (aa9312fd, before: 879feeed) | 70 | Done: Microsoft.Data.Sqlite.Core 10.0.16 (efcore issue 39008: one pooled connection for two threads; 0 in 266,112 opens, before 19 and 11 in about 270,000). `/health` and `/app/` good, no errors in the log, 144 sites and 580 units before and after. Old image kept as `olympus-sync:rollback-before-2.96.1`. |
| 2026-12-16 03:05 UTC | 2.97.0 (0476bff2, before: aa9312fd) | 71 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites and 580 units before and after. Old image kept as `olympus-sync:rollback-before-2.97.0`. Not checked: a real client computer with a modality limit. |
| 2026-12-16 04:10 UTC | 2.98.0 (5150f1b5, before: 0476bff2) | 72 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites and 580 units before and after. Old image kept as `olympus-sync:rollback-before-2.98.0`. Caution: after the first agreement, quote or invoice, a server older than 2.98.0 does not know these tables. |
| 2026-12-16 06:52 UTC | 2.99.0 (65c02c4f, before: 5150f1b5) | 73 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites, 580 units, 3 tests and 4 accounts before and after. Old image kept as `olympus-sync:rollback-before-2.99.0`. Caution: after the first compliance record, a server older than 2.99.0 does not know these tables. |
| 2026-12-16 11:40 UTC | 2.101.0 (eacbddff, before: 65c02c4f) | 74 | Done: `/health` and `/app/` good, no errors in the log, backup current, 144 sites, 580 units, 3 site groups, 3 tests and 4 accounts before and after. Old image kept as `olympus-sync:rollback-before-2.101.0`. Caution: after the first site group picture, an older server does not know that table. |
| 2026-12-16 12:45 UTC | 2.102.0 (a2f70160, before: ccad97ed) | 76 | Done: `/health`, `/app/` and `/link` good, no errors in the log, backup current, 144 sites, 580 units, 3 site groups, 3 tests and 4 accounts before and after. Old image kept as `olympus-sync:rollback-before-2.102.0`. Caution: after the first problem report or expiring link, an older server does not know these tables. Not checked: a real link opened by a person outside, a sync from a real computer. |

## Leftovers

- Mac release: run `Packaging/release.sh` on Zack's Mac.
