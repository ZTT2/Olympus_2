# Sim Physics (SPH): 16 picked ideas

Page summary: A placeholder page, planned for simulated machine faults; here treated as a training bench for physics tasks.
Tabs: 

## SPH.01 Recreate a failed test as a look-alike [L, High impact, Addition]
On a Site Workspace test that failed (for example CT uniformity), a button opens Sim Physics with a simulated case showing the likely cause. Turns real findings into teaching cases.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Site Workspace › Tests</span></div><div class='mk-list'><div class='mk-li'>CT Uniformity · CT 2 · Revolution EVO <span class='mk-pill bad'>Fail</span></div></div><div class='mk-card mk-hl'><div class='mk-small'>Edge - centre 9 HU, limit 5 HU</div><div class='mk-btn pri'>Show a look-alike in Sim Physics</div></div></div>

## SPH.02 Virtual QC bench [XL, High impact, Addition]
Run a full daily or annual CT test on a simulated unit using the real testing dialog and Test Suites. Readings are scored against the simulation's known truth.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Practice test · CT uniformity</span><span class='mk-pill info'>SIMULATED</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:90px'></div><div class='mk-card' style='width:38%'><div class='mk-small'>Centre HU</div><div class='mk-input'>0.7</div><div class='mk-small'>Edge HU</div><div class='mk-input'>3.9</div><div class='mk-btn pri mk-hl'>Score me</div></div></div></div>

## SPH.03 Case file before the image [M, High impact, Change]
Open each case with the service log, QC numbers and a symptom description. The trainee names the likely cause, then sees the images and the answer.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Case 14 · Mobile X-ray</span></div><div class='mk-card'><div class='mk-small mk-muted'>Service log</div>Grid changed 3 weeks ago. Exposure index up 20 %.</div><div class='mk-row'><span class='mk-chip'>Tube</span><span class='mk-chip on'>Grid</span><span class='mk-chip'>Detector</span><span class='mk-btn pri'>Reveal images</span></div></div>

## SPH.04 ROI placement drill [M, Med impact, Addition]
Practise placing ROIs for the real test procedures (uniformity, CT number, MTF edge). The drill shows the allowed ROI area and marks how far the placement was from it.

## SPH.05 What drift looks like [M, High impact, Addition]
Per QC criterion (say kVp ±5 %), show the image or reading at 50 %, 100 % and 150 % of the limit, so tolerances make sense.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Tolerance · Uniformity</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:70px'>50 %</div><div class='mk-canvas mk-grow' style='height:70px'>100 %</div><div class='mk-canvas mk-grow mk-hl' style='height:70px'>150 %</div></div><div class='mk-row'><span class='mk-pill ok'>Pass</span><span class='mk-pill warn'>At limit</span><span class='mk-pill bad'>Fail</span></div></div>

## SPH.06 Dose calculation drills [M, Med impact, Addition]
Generated numbers for CTDIvol, DLP, SSDE, entrance dose and effective dose. Trainee types the answer, units are checked, and the working is shown with the formula used by Dosimetry.

## SPH.07 Shielding barrier drill [M, Med impact, Addition]
Give a room, workload and occupancy; the trainee picks the barrier thickness. Olympus checks it with the Shielding page's engine and shows the weakest wall.

## SPH.08 Test-equipment mistake gallery [M, Med impact, Addition]
Cases of common meter errors: wrong chamber correction, missing temperature and pressure factor, wrong kVp filter, wrong dose-area product orientation. Trainee spots the error in the entered data.

## SPH.09 Report-writing drill [M, Med impact, Addition]
Give a set of test results; trainee drafts findings and recommendations. Olympus lists missing items next to the report template's expected sections and limits.

## SPH.10 Competency sign-off list [L, High impact, Addition]
A list of tasks (CT uniformity, kVp check, survey) per trainee. A supervisor signs each after set passed drills; the list shows beside supervised trainee testing.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Competencies · B. Okafor</span><span class='mk-small'>6 of 14</span></div><div class='mk-list'><div class='mk-li'>CT uniformity <span class='mk-pill ok'>Signed J. Ruiz</span></div><div class='mk-li'>kVp accuracy <span class='mk-pill warn'>2 of 3 drills</span></div><div class='mk-li'>Room survey <span class='mk-pill'>Not started</span></div></div></div>

## SPH.11 Artifact flashcards with spaced review [M, Med impact, Addition]
Cards show an image and ask what is wrong; wrong answers come back sooner. Runs in a small window for quick practice between site visits.

## SPH.13 Link artifact names to CBT sections [S, Med impact, QoL]
Every artifact or test name on a Sim Physics case opens its Physics library section in CBT. Keeps explanation and practice in one place.

## SPH.15 Instructor case builder [L, High impact, Addition]
Combine unit, phantom, a setting and a model answer into a saved case, with a title and hints. Share it with other staff through sync.

## SPH.16 Where is the part picture [M, Low impact, Addition]
For each cause show a labelled drawing of the machine part, from Resources components, so a trainee learns where the grid, filter or detector sits.

## SPH.17 Troubleshooting questions with a cost [M, Med impact, Addition]
The trainee asks the simulated service engineer questions (last service, error codes, room temperature). Each costs points; the best path is shown afterwards.

## SPH.19 Virtual room survey walk-through [XL, High impact, Addition]
Walk a simulated shielded room with a survey meter on the floor map; the trainee clicks readings and finds the weak wall, then compares to the shielding design.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Survey · CT 1 room</span><span class='mk-pill info'>SIMULATED</span></div><div class='mk-row'><div class='mk-canvas mk-grow mk-hl' style='height:100px'>floor plan · survey points</div><div class='mk-card' style='width:34%'><div class='mk-small'>Last reading</div><div class='mk-title'>2.4 µSv/h</div><div class='mk-pill bad'>Above limit</div><div class='mk-btn'>Mark leak</div></div></div></div>

