# Report Templates (RPT): 18 picked ideas

Page summary: Administrators design the test report templates with a WYSIWYG canvas, preview, versions and publish.
Tabs: Design, Preview

## RPT.01 Table of contents and PDF bookmarks [M, High impact, Addition]
A Contents block lists headings with page numbers, and the PDF gets clickable bookmarks. Long CT or mammography reports become navigable by client staff and inspectors.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Properties · Contents</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>Contents</b><br>1 Summary ........ 2<br>2 Image quality ... 4<br>3 Dose ............ 7<br>4 Follow-ups ...... 9</div><div class='mk-col mk-hl'><span class='mk-chip on'>PDF bookmarks</span><span class='mk-chip on'>Heading levels 1-2</span><span class='mk-chip'>Page numbers</span></div></div></div>

## RPT.02 Prior-year column in tables [M, High impact, Addition]
Add a 'Previous visit' column to summary and readings tables, with change since then. Clients see drift without flipping to last year's PDF.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Summary table · CT 2</span></div><div class='mk-list'><div class='mk-li'><b>Test</b> · Now · <span class='mk-hl'>2025</span> · <span class='mk-hl'>Δ</span></div><div class='mk-li'>CT number water · 0.9 · 0.5 · +0.4 HU</div><div class='mk-li'>Noise SD · 6.4 · 5.4 · <span class='mk-pill warn'>+1.0</span></div><div class='mk-li'>Uniformity · 3.1 · 3.0 · +0.1</div></div></div>

## RPT.03 Draft and confidential watermark [S, Med impact, Addition]
Choose a diagonal watermark per copy: DRAFT for unsigned sessions, 'Internal' on the internal copy. Prevents an unsigned PDF being mistaken for a final report.

## RPT.04 QR code to verify the report [S, Med impact, Addition]
A QR block links to the signed report in the Client Report Viewer or shows the signature hash. A printed copy can be checked by the inspector.

## RPT.05 Findings narrative block [M, High impact, Addition]
A block writes plain sentences from results, for example '3 of 41 tests need attention; the largest change is noise (+18 %).' Conditions pick wording, so summaries match the findings.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Properties · Findings narrative</span></div><div class='mk-card'>3 of 41 tests need attention. Largest change: <span class='mk-hl'>{worst.name} ({worst.delta})</span>. All dose values are below notification levels.</div><div class='mk-row'><span class='mk-chip on'>Show when any fail</span><span class='mk-chip'>Client copy only</span></div></div>

## RPT.06 Repeat a block per failed test [M, High impact, Addition]
A repeater block prints a mini section for each failed or marginal test with its finding, recommendation and standard finding text. Failures stop living in one generic table.

## RPT.07 Shared text snippets [M, Med impact, Addition]
Store reusable paragraphs (scope statement, equipment disclaimer, regulator reference) once and place them in many templates. Edit the snippet and every draft picks it up.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Snippets</span><span class='mk-btn '>New snippet</span></div><div class='mk-row'><div class='mk-list mk-grow'><div class='mk-li'>Scope statement · used in 4 templates</div><div class='mk-li'>Limitations · used in 6</div><div class='mk-li'>Client sign-off line · used in 3</div></div><div class='mk-card mk-grow mk-hl'>This report covers tests performed on the date shown…</div></div></div>

## RPT.08 Mixed page orientation [M, Med impact, Addition]
Let a page break change orientation so a wide multi-column table runs landscape while text stays portrait. Today orientation is a single page setting.

## RPT.09 Compare layout over sample cases [S, Med impact, QoL]
One screen shows the first pages of the template for Typical, All pass, Nothing recorded and Long text side by side, so layout breaks show up without switching the Sample select.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Sample cases</span><span class='mk-btn ghost'>Refresh</span></div><div class='mk-row'><div class='mk-col mk-grow'><div class='mk-ph' style='height:70px'></div><span class='mk-small'>Typical</span></div><div class='mk-col mk-grow'><div class='mk-ph' style='height:70px'></div><span class='mk-small'>All pass</span></div><div class='mk-col mk-grow'><div class='mk-ph' style='height:70px'></div><span class='mk-small'>Nothing recorded</span></div><div class='mk-col mk-grow mk-hl'><div class='mk-ph' style='height:70px'></div><span class='mk-small'>Long text · 12 p</span></div></div></div>

## RPT.11 Reference PDF underlay [M, Med impact, Addition]
Load a company report page as a faint layer under the canvas to align blocks, margins and fonts against it. Aids matching an existing house style.

## RPT.12 Marginal band on results [M, High impact, Addition]
Add a rule such as 'near limit' when a result is within 10 % of its limit, printed as an amber badge. Warns the client of coming failures while still passing.

## RPT.13 Since-last-visit block [M, High impact, Addition]
Summarises changes: new fails, tests that recovered, follow-ups closed or opened, units added. A client reads one page and knows what changed.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Since last visit · 2025-11-18</span></div><div class='mk-row'><div class='mk-tile bad mk-grow'>New fails<br><b>2</b></div><div class='mk-tile ok mk-grow'>Recovered<br><b>3</b></div><div class='mk-tile info mk-grow'>Follow-ups closed<br><b>4</b></div></div></div>

## RPT.14 Chart presets by modality [S, Med impact, QoL]
Add presets for data charts: CT number linearity, kVp accuracy, MR SNR over coils, HVL trend. They arrive with axes, limits and reference lines set.

## RPT.15 Check template on many sessions [L, High impact, Addition]
Render the draft over the last 20 completed sessions of its modality and list any with overflow, empty blocks, unknown tokens or page-count jumps. Run before publishing.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Batch check · 20 sessions</span><span class='mk-btn pri'>Run</span></div><div class='mk-list'><div class='mk-li'>North Clinic CT 2 <span class='mk-pill ok'>ok</span></div><div class='mk-li'>East Imaging MR 1 <span class='mk-pill warn'>Table overflow p. 6</span></div><div class='mk-li'>Lakeside Mammo <span class='mk-pill bad'>Unknown token {unit.room}</span></div><div class='mk-li'>17 more <span class='mk-pill ok'>ok</span></div></div></div>

## RPT.16 Co-branded cover from site [M, Med impact, Change]
Use the site's logo and client contact on the cover page automatically, with fallbacks if missing, so each client sees its own branding without separate templates.

## RPT.17 Archive-ready PDF output [M, Med impact, Addition]
Choose PDF/A with embedded fonts and document properties (title, author, test session) so reports pass long-term archive and regulator upload rules.

## RPT.18 Use the designer for dose and annual reports [L, High impact, Rework]
Bring the dose report and the annual summary under the same designer, release and version system, so every client document is controlled the same way.

## RPT.19 Interactive client report [XL, High impact, Rework]
Render the same template as a responsive web report in the Client Report Viewer: collapsible sections, tappable charts, filter by failed tests, with the PDF still available.

