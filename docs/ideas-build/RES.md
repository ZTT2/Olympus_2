# Resources (RES): 18 picked ideas

Page summary: Library of reference models (make and model specs) and documents, with search, performance averages and linked units.
Tabs: Library, Simple, Specifications, Performance averages, Protocols, Linked units

## RES.01 Pin and recent shelf for documents [S, Med impact, QoL]
Pin the ACR manual or AAPM report you open weekly, and show the last five read documents above the list. Cuts search time on site and between visits.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Resources</span><span class='mk-btn pri'>Add</span></div><div class='mk-row'><span class='mk-chip on'>Pinned</span><span class='mk-chip'>Recent</span></div><div class='mk-list mk-hl'><div class='mk-li'>ACR CT Accreditation Manual · p. 14</div><div class='mk-li'>AAPM Report 233</div><div class='mk-li'>GE Revolution EVO service manual</div></div></div>

## RES.02 Compare two reference models [M, Med impact, Addition]
Pick two models and see their specifications side by side with differences highlighted. Useful when choosing which model a new unit resembles, or spotting a wrong entry.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Compare · 2 models</span><span class='mk-btn on'>Differences only</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>GE Revolution EVO</b><br>Detector rows 64<br>Tube power 72 kW<br>Gantry 70 cm</div><div class='mk-card mk-grow'><b>GE Optima CT660</b><br>Detector rows 64<br><span class='mk-hl'>Tube power 100 kW</span><br>Gantry 70 cm</div></div></div>

## RES.03 Tag and collect documents [M, Med impact, Addition]
Add free tags and named collections such as 'Annual ACR packet' or 'Mammography inspection'. A collection opens all its documents in order, ready for a client visit.

## RES.04 Review and expiry dates on documents [M, Med impact, Addition]
Give a document a review date or a superseded-by link, and list the stale ones in the page header. Keeps old manuals, state rules and forms from being used by mistake.

## RES.05 Source and confirmation per spec field [M, High impact, Addition]
Record where each specification came from (document and page, or a unit's DICOM) and who confirmed it. Hover shows the source; unconfirmed values show a small mark.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Edit · Revolution EVO</span><span class='mk-btn pri'>Save</span></div><div class='mk-list'><div class='mk-li'>Tube power <b>72 kW</b> <span class='mk-pill ok'>Spec sheet p. 4</span></div><div class='mk-li'>Max kV <b>140</b> <span class='mk-pill info'>From DICOM</span></div><div class='mk-li'>Rotation time <b>0.35 s</b> <span class='mk-pill warn'>Unconfirmed</span></div><div class='mk-li'>Slice widths <b>0.625–5 mm</b> <span class='mk-pill info'>Typed</span></div></div></div>

## RES.06 Draft specs from a spec-sheet PDF [XL, High impact, Addition]
Drop a manufacturer PDF and get proposed values for empty core fields, each with the page it was read from. You accept or reject; nothing is saved automatically.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Fill from document</span><span class='mk-btn pri'>Accept 6</span><span class='mk-btn ghost'>Skip</span></div><div class='mk-row'><div class='mk-ph mk-grow' style='height:96px'>PDF p. 4</div><div class='mk-list mk-grow'><div class='mk-li'><span class='mk-hl'>Tube power</span> 72 kW</div><div class='mk-li'>Focal spots 0.7 × 0.6</div><div class='mk-li'>Pitch range 0.5–1.75</div><div class='mk-li'>Gantry bore 70 cm</div></div></div></div>

## RES.07 Bulk edit across selected models [M, Med impact, Change]
Multi-select models and set or clear one field at once, such as 'Detector type' for every Carestream room. Replaces opening each side sheet in turn.

## RES.08 Merge duplicate models [M, Med impact, Change]
Find models that differ only by spelling or make alias and merge them, moving units, notes and averages to the kept entry. Keeps fleet statistics from splitting.

## RES.09 Find inside the document viewer [S, Med impact, QoL]
Add Ctrl+F in the reader with a list of hits and page jumps. Global search finds the document; this finds the passage.

## RES.10 Bookmark a page and link it from tests [L, High impact, Addition]
Save a document page as a bookmark, then attach it to a test walkthrough step or a report block as 'Reference: ACR Manual p. 14' that opens in the viewer.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Edit step · CT number accuracy</span></div><div class='mk-card'><span class='mk-input'>Place a 20 mm ROI at the centre of each insert…</span></div><div class='mk-row mk-hl'><span class='mk-pill info'>Reference</span><span class='mk-small'>ACR CT Manual · Module 1 · p. 14</span><span class='mk-btn ghost'>Pick bookmark</span></div></div>

## RES.11 Highlights and notes in documents [M, Low impact, Addition]
Highlight text and add private or shared notes on PDF pages in the viewer, saved per account. Turns a long manual into your own working summary.

## RES.12 Suggest specs from our own results [M, Med impact, Addition]
For an empty field such as measured kVp range or typical CTDIvol, propose a value from the signed tests of units of that model, shown with count and range. You confirm.

## RES.13 Software and firmware matrix [M, Med impact, Addition]
Per model, keep known software versions with release notes, date and which versions we have seen on units. Answers 'did the update change the reconstruction?'

## RES.14 Share a document with client sites [M, Med impact, Addition]
Mark a document 'Share with clients' and pick sites; it appears in their Client Report Viewer next to reports. Good for ACR checklists, QC instructions and policies.

## RES.15 Library health overview [S, Med impact, QoL]
A strip above the list: completeness by modality, models without units, documents without files, stale documents. One click filters to the problem set.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Library health</span></div><div class='mk-row'><div class='mk-tile warn mk-grow'>Needs specs<br><b>312</b></div><div class='mk-tile mk-grow'>No units<br><b>468</b></div><div class='mk-tile bad mk-grow'>Missing files<br><b>3</b></div><div class='mk-tile info mk-grow'>Review due<br><b>9</b></div></div></div>

## RES.16 One-page model card PDF [S, Low impact, Addition]
Print or save a model's key specs, typical limits and linked documents as a one-page card for the visit folder or a client request.

## RES.17 Field pack for site visits [L, Med impact, Addition]
Choose units for tomorrow's visit and export their reference models and documents to a tablet folder, so manuals and specs are readable without network at the site.

## RES.18 Cite documents from test limits [XL, High impact, Rework]
Show which suite tests and limits cite a document, and list 'Used by 12 tests' on the document. A standard revision then points straight at what to review.

