# DICOM Viewer (DCM): 20 picked ideas

Page summary: Imports DICOM images, measures, runs phantom analyses, and saves anonymised series to units.
Tabs: Home, Layout, Image, Analysis, Series, Measurements, Header, Profile, QA

## DCM.01 Measure real MTF from wire or edge [L, High impact, Addition]
Select a wire or edge ROI on a CT or X-ray phantom image and get the MTF curve with 50 % and 10 % frequencies. Today MTF exists only on simulated scans.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>MTF · CT 2 · Revolution EVO</span><span class='mk-btn on'>Edge ROI</span><span class='mk-btn '>Wire</span><span class='mk-btn '>Export</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:90px'></div><div class='mk-card mk-grow'><div class='mk-small mk-muted'>MTF vs lp/cm</div><div class='mk-barc' style='width:90%'></div><div class='mk-barc' style='width:62%'></div><div class='mk-barc' style='width:35%'></div><div class='mk-barc' style='width:12%'></div></div></div><div class='mk-row'><span class='mk-chip on'>50 % 4.1 lp/cm</span><span class='mk-chip'>10 % 7.3 lp/cm</span><span class='mk-pill warn'>-0.4 vs baseline</span></div></div>

## DCM.02 Noise power spectrum from real series [L, Med impact, Addition]
Compute NPS from a water or uniform phantom series (or two repeat scans) and compare grain with the baseline. Helps judge kernel or iterative-recon changes after service.

## DCM.03 Difference map against baseline [M, High impact, Addition]
Compare with baseline shows two panes; add a third pane with a colour difference map (matched by slice position) so small CT number or uniformity shifts stand out.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Compare with baseline</span><span class='mk-btn '>Side by side</span><span class='mk-btn on'>Difference</span><span class='mk-btn '>Blink</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:80px'>Baseline 2025</div><div class='mk-canvas mk-grow' style='height:80px'>Now</div><div class='mk-canvas mk-grow mk-hl' style='height:80px'>Δ ±5 HU</div></div><div class='mk-row'><span class='mk-small mk-muted'>Mean Δ</span><span class='mk-pill ok'>+0.8 HU</span><span class='mk-small mk-muted'>Max Δ in ROI</span><span class='mk-pill warn'>6.2 HU</span></div></div>

## DCM.04 Histogram under every ROI [S, Med impact, Addition]
Show a small histogram with mean, SD and skew beneath the Measurements row of an ellipse, rectangle or freehand ROI. Quickly exposes streaks, bubbles or bimodal uniformity regions.

## DCM.05 Stamp a standard ROI set [M, High impact, Addition]
One click places a named ROI set on the shown slice: centre plus four peripheral ROIs at a chosen size. Saves repeating uniformity ROIs on non-ACR phantoms and water scans.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Stamp ROI set</span><span class='mk-btn pri'>Apply</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:90px'>ROIs: C, 3, 6, 9, 12</div><div class='mk-col'><span class='mk-chip on'>Uniformity 5 ROI</span><span class='mk-chip'>Noise 1 ROI</span><span class='mk-chip'>CT number 4 inserts</span><span class='mk-input'>ROI size 200 mm²</span><span class='mk-chip on'>All slices in range</span></div></div></div>

## DCM.06 Z-profile of ROI mean and SD [M, Med impact, Addition]
Plot an ROI's mean and SD for every slice of the series. Shows z-uniformity, cone-beam drift and slice-to-slice noise on a water or uniform phantom run at a glance.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Profile · ROI along z</span><span class='mk-btn on'>Mean</span><span class='mk-btn '>SD</span><span class='mk-btn '>Copy to reading</span></div><div class='mk-row'><div class='mk-col mk-grow'><div class='mk-barc' style='width:48%'></div><div class='mk-barc' style='width:50%'></div><div class='mk-barc' style='width:49%'></div><div class='mk-barc mk-hl' style='width:71%'></div><div class='mk-barc' style='width:50%'></div></div><div class='mk-card mk-small'>Slice 44<br>Mean +3.1 HU<br><span class='mk-pill warn'>outlier</span></div></div></div>

## DCM.07 Show result history on analysis tiles [M, High impact, Change]
Each phantom analysis tile shows a sparkline of the same readings from the unit's past signed tests, so you see drift before reading the numbers.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Analysis · ACR CT</span><span class='mk-btn pri'>Run analysis</span></div><div class='mk-row'><div class='mk-tile ok mk-grow'>Water CT no.<br><b>+0.9 HU</b><div class='mk-small mk-muted'>2023 · 2024 · 2025 · now</div><div class='mk-barc' style='width:30%'></div><div class='mk-barc' style='width:45%'></div><div class='mk-barc' style='width:60%'></div></div><div class='mk-tile warn mk-grow'>Noise SD<br><b>6.4 HU</b><div class='mk-small mk-muted'>+18 % vs baseline</div></div></div></div>

## DCM.08 Suggest scan setting and linked test [M, High impact, QoL]
On Save series, recognise the phantom and protocol from the header and pre-fill Scan setting and the matching open test session, with one-click confirm. Fewer typos and missed links.

## DCM.09 Analyse all imported series at once [M, Med impact, QoL]
After an import, queue phantom analysis for every series that looks like a phantom and mark each row in the Series tab with a result chip, so a whole ACR visit is triaged in one pass.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Series · 5 imported</span><span class='mk-btn pri'>Analyse all</span></div><div class='mk-list'><div class='mk-li'>Localizer <span class='mk-pill '>skipped</span></div><div class='mk-li'>ACR 464 · Head <span class='mk-pill ok'>Passed</span></div><div class='mk-li'>ACR 464 · Body <span class='mk-pill warn'>1 near limit</span></div><div class='mk-li'>Water 120 kV <span class='mk-pill info'>Running…</span></div><div class='mk-li'>Patient chest <span class='mk-pill '>Not a phantom</span></div></div></div>

## DCM.10 Loupe magnifier [S, Low impact, QoL]
Hold a key to show a 4x circular magnifier under the cursor without changing zoom. Handy for reading small low-contrast objects and mammography specks without losing context.

## DCM.11 Blink and swipe compare [S, Med impact, QoL]
In 1 × 2 layouts add Blink (toggle the two panes in place) and Swipe (sliding divider). Spots subtle baseline changes faster than eyeballing two panes.

## DCM.12 Slice strip with key-image marks [S, Med impact, QoL]
A thin strip beside the pane lists every slice position with ticks for key images, measurements and found phantom stations. Click to jump. Replaces blind wheel scrolling in 300-slice series.

## DCM.13 Measurements table export [S, Med impact, QoL]
Copy or save the measurements of a series as CSV or a paste-ready table: name, slice, mean, SD, area. Today values reach tests one at a time through Send to reading.

## DCM.14 Exposure index on DR images [S, Med impact, Addition]
For DX and mammography images show EI, target EI and DI (read from the header) in the corner text and Header summary, flagging images whose DI is outside ±1.

## DCM.15 Dose versus reference in Header summary [M, Med impact, Change]
In the Dose section, flag CTDIvol and DLP against the DRL or the unit's CT protocol values, so a mis-set technique is obvious while reviewing phantom or patient-like scans.

## DCM.16 Saved pane layouts [S, Med impact, QoL]
Save and recall named layouts (panes, links, window presets, colour table), for example 'ACR 4-up' or 'Year on year', per modality. Removes re-setting the viewer each visit.

## DCM.17 Arrow and callout markup for artifacts [M, Med impact, Addition]
Add arrow, circle and caption tools aimed at Artifact records. Marks carry into the report key image, so the artifact is explained rather than just pictured.

## DCM.18 Contact sheet and PDF export [M, Med impact, Addition]
Export selected slices or all key images as a labelled montage (one page, with window values and measurements) for client emails or the ACR packet.

## DCM.19 Receive images straight from the scanner [XL, High impact, Addition]
Run a small DICOM listener so a scanner or PACS can send a phantom series directly to Olympus. Skips USB sticks and ZIPs, and arrives already grouped by series.

## DCM.20 Accreditation worksheet generator [XL, High impact, Rework]
After analyses are accepted, build the ACR CT or MR data sheet with measured values, slice images and pass/fail filled in, ready to copy into the accreditation upload.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Accreditation pack · CT 2</span><span class='mk-btn pri'>Create PDF</span></div><div class='mk-list'><div class='mk-li'><span class='mk-pill ok'>ok</span> Module 1 · CT number, slice thickness</div><div class='mk-li'><span class='mk-pill ok'>ok</span> Module 2 · Low contrast, 4 spokes</div><div class='mk-li'><span class='mk-pill warn'>confirm</span> Module 3 · Uniformity</div><div class='mk-li'><span class='mk-pill ok'>ok</span> Module 4 · High contrast 6 lp/cm</div><div class='mk-li'><span class='mk-pill info'>info</span> Dose · CTDIvol 12.9 mGy</div></div><div class='mk-card mk-hl mk-small'>Images and values sit in ACR's order, one page per module.</div></div>

