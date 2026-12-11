# Test Equipment (TEQ): 15 picked ideas

Page summary: Instrument inventory with calibration, check sources, kits, bookings and checkouts.
Tabs: Instruments, Kits, Bookings, Calibration, Constancy, Used in

## TEQ.01 Per-instrument calibration lead time [S, High impact, Addition]
Set each instrument's lab turnaround in days. Olympus then shows a Send out by date and warns before it, not only before the due date.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Farmer chamber · FC65</span></div><div class="mk-row"><div class="mk-input mk-grow">Lab turnaround 21 days</div></div><div class="mk-tile warn"><span class="mk-small">Due 2027-01-20. Send out by 2026-12-30.</span></div></div>

## TEQ.02 At-the-lab status [M, High impact, Addition]
Mark instruments shipped for calibration with an expected return date. They drop out of kits and bookings, with a clear status, until Return.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Survey meter · RadEye</span><span class="mk-pill info">At lab</span></div><div class="mk-list"><div class="mk-li">Sent 2026-12-01, back 2026-12-15</div><div class="mk-li">Removed from CT kit while away</div></div><span class="mk-btn pri">Mark returned</span></div>

## TEQ.03 Correction factors as fields [L, High impact, Rework]
Store Ncal, temperature and pressure factors and beam-quality factors per instrument, instead of notes, so tests and dose worksheets apply them.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Correction factors</span></div><div class="mk-row"><div class="mk-input mk-grow">Ncal 4.83e7 Gy/C</div><div class="mk-input mk-grow">kQ 0.994</div></div><div class="mk-row"><span class="mk-pill ok">Applied in Tube output</span><span class="mk-pill info">Applied in Dosimetry</span></div></div>

## TEQ.04 Calibration factor history chart [M, Med impact, Addition]
Chart each instrument's calibration factor over its calibrations. Flag a change above 2 percent as possible chamber damage.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Calibration factor</span><span class="mk-pill warn">+2.4 %</span></div><div class="mk-canvas" style="height:70px"></div><div class="mk-small mk-muted">2023 1.000 · 2024 1.004 · 2025 1.028</div></div>

## TEQ.05 Two-meter cross-check record [M, Med impact, Addition]
Record a side-by-side check of two instruments with the percent difference and pass or fail. Catches a failing meter between calibrations.

## TEQ.06 Constancy for chambers and meters [M, Med impact, Change]
Extend the Constancy tab beyond check sources: reference readings with a stable source or LED for chambers and survey meters, with limits.

## TEQ.07 Pre-visit packing checklist [M, High impact, Addition]
From a planned visit, list the kit's instruments plus cables and batteries, tick them off at loading, and flag any not in calibration.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Pack for North Clinic, Thu</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> Ion chamber + electrometer</div><div class="mk-li"><span class="mk-dot ok"></span> CT head phantom</div><div class="mk-li"><span class="mk-dot warn"></span> Light meter, due in 6 days</div><div class="mk-li"><span class="mk-dot info"></span> Spare batteries, cables</div></div></div>

## TEQ.08 Paired chamber and electrometer [M, High impact, Addition]
Link a chamber and electrometer as one system calibrated together. Warn when a test uses them in a different pairing from the certificate.

## TEQ.09 Calibrated range and beam quality [L, High impact, Addition]
Record the energies and ranges a calibration covers. Warn in a test when kVp or dose rate is outside what the instrument was calibrated for.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Calibrated for</span></div><div class="mk-list"><div class="mk-li">RQR 5 to 9 · 70 to 120 kVp</div><div class="mk-li">0.1 mGy/min to 5 Gy/min</div></div><div class="mk-tile warn"><span class="mk-small">CT test at 140 kVp is outside range.</span></div></div>

## TEQ.10 Maintenance and leak-test log [S, Med impact, Addition]
Log battery changes, zero checks and sealed-source leak tests as dated entries with a next-due date, apart from calibration.

## TEQ.11 Calibration cost and vendor tracking [S, Low impact, Addition]
Record lab, cost and turnaround for each calibration. Export a yearly cost list for budgeting and for choosing a lab.

## TEQ.12 Availability finder for a date [M, High impact, Addition]
Pick a date and modality to see which kits are ready, booked or out of calibration that day, before you promise a visit.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Who is free</span><div class="mk-input">2026-12-17 · CT</div></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> CT kit A <span class="mk-pill ok">Ready</span></div><div class="mk-li"><span class="mk-dot bad"></span> CT kit B <span class="mk-pill bad">Booked by Lee</span></div><div class="mk-li"><span class="mk-dot warn"></span> MR kit <span class="mk-pill warn">Due in 4 d</span></div></div></div>

## TEQ.13 Source inventory and decay-to-exempt [M, Med impact, Addition]
Total activity per nuclide and site against the licence limit, with the date each check source decays below exempt level for disposal.

## TEQ.15 Batch calibration shipment list [M, Med impact, Addition]
Select several instruments due soon and make one shipping list or RMA sheet for the lab, with serials and certificate numbers of the last calibration.

## TEQ.17 Photo and label capture [S, Low impact, QoL]
Attach a photo of the instrument and its serial plate and a photo of the certificate. Helps when a serial is misread.

