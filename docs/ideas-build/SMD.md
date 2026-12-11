# Sim Med (SMD): 19 picked ideas

Page summary: Instructor console for a simulated bedside patient with a monitor window, scenarios, treatment, imaging, assessment and run review.
Tabs: Prepare, Run, Treat, Imaging, Assess, Plan

## SMD.01 Audible alarms with set limits [M, High impact, Addition]
The monitor shows numbers but sounds no alarms. Add limits per vital, tiered audible alarms and a silence button for the team, as on a real monitor.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Alarm limits</span><span class='mk-pill bad'>SpO2 low</span></div><div class='mk-list'><div class='mk-li'>SpO2 <span class='mk-mono'>90 - 100</span></div><div class='mk-li'>HR <span class='mk-mono'>50 - 120</span></div><div class='mk-li'>Art sys <span class='mk-mono'>90 - 180</span></div></div><div class='mk-row'><span class='mk-btn mk-hl'>Silence 2 min</span><span class='mk-chip on'>Sound on</span></div></div>

## SMD.02 Lab and blood gas orders [L, High impact, Addition]
Add Order labs in Treat: ABG, lactate, Hb, troponin, K. Results return after a delay and follow the patient state, joining the event log.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Labs</span><span class='mk-btn pri'>Order</span></div><div class='mk-list'><div class='mk-li'>ABG <span class='mk-pill ok'>Back</span> pH 7.21</div><div class='mk-li'>Lactate <span class='mk-pill warn'>Due 2 min</span></div><div class='mk-li'>Hb <span class='mk-pill'>Not ordered</span></div></div></div>

## SMD.03 12-lead ECG on request [M, Med impact, Addition]
A button prints a 12-lead for the current rhythm and ischaemia state. Team reads it, logs a decision, and it joins the run's record for debrief.

## SMD.04 Replay a run on the monitor [L, High impact, Addition]
In Plan › Review, scrub the saved run: the monitor and event log play back vitals and actions at any speed, so the debrief watches what happened again.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Review · Anaphylaxis 09:40</span><span class='mk-btn'>Play 4x</span></div><div class='mk-row'><div class='mk-canvas mk-grow' style='height:70px'>monitor</div><div class='mk-list' style='width:38%'><div class='mk-li mk-small'>04:10 Adrenaline IM</div><div class='mk-li mk-small'>05:30 O2 15 L</div></div></div><div class='mk-barc mk-hl' style='width:55%'></div></div>

## SMD.05 Compare two runs of a scenario [M, Med impact, Addition]
Pick two saved runs of the same scenario (team A and B) and see met, late and missed expectations side by side, with time to each key action.

## SMD.06 Trainee profile across runs [M, Med impact, Addition]
Under Plan, a page per trainee: runs attended, roles, average time to key actions and recurring missed expectations. Helps target the next CBT reading.

## SMD.07 Handover drill at scenario end [M, Med impact, Addition]
After the run, the team gives an SBAR handover into a form. Olympus checks it for vitals, treatments and pending results against the log.

## SMD.08 Ask the patient and family [M, Med impact, Addition]
Instructor holds canned answers (history, allergies, last meal). The team asks; the instructor releases the answer with one click and it is logged.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Ask · Mrs. Hale</span><span class='mk-pill info'>Instructor</span></div><div class='mk-list'><div class='mk-li'>Allergies? <span class='mk-btn'>Release</span></div><div class='mk-li'>Last meal? <span class='mk-btn'>Release</span> <span class='mk-small mk-muted'>2 h ago</span></div><div class='mk-li'>Medicines <span class='mk-pill ok'>Released</span></div></div></div>

## SMD.09 Phase map in the scenario editor [M, Med impact, Addition]
Show scenario phases as a flow chart with time and action triggers drawn as arrows, so authors see branches and dead ends.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Phase map</span></div><div class='mk-row' style='gap:10px'><div class='mk-card'>1 Arrival</div><div class='mk-small'>60 s</div><div class='mk-card mk-hl'>2 Wheeze</div><div class='mk-small'>adrenaline</div><div class='mk-card'>3 Recovery</div></div><div class='mk-row'><div class='mk-card'>2b Collapse</div><span class='mk-small mk-muted'>if not treated in 3 min</span></div></div>

## SMD.10 Radiation dose tally for the sim patient [M, High impact, Addition]
Each CT or X-ray order adds effective dose to the patient's panel, with a gentle ALARA prompt. Teaches medical teams that imaging is not free.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Patient · Imaging dose</span></div><div class='mk-list'><div class='mk-li'>CT head <span class='mk-mono'>2.0 mSv</span></div><div class='mk-li'>CT chest/abd <span class='mk-mono'>14 mSv</span></div><div class='mk-li'>Chest X-ray <span class='mk-mono'>0.1 mSv</span></div></div><div class='mk-tile warn mk-hl'>Total 16.1 mSv · 2nd CT ordered</div></div>

## SMD.11 Imaging safety screening [M, High impact, Addition]
Before CT with contrast or MR the team must answer allergy, eGFR, pregnancy and metal screening. Skipped checks are Missed expectations in the run summary.

## SMD.12 Difficulty dial for scenarios [S, Med impact, Addition]
One setting scales how fast the patient deteriorates and how strongly drugs act: Gentle, Standard, Hard. Lets one scenario fit first years and seniors.

## SMD.13 Session roster with roles and timer [M, Med impact, Addition]
In Prepare list the trainees and assign roles (leader, airway, scribe). A rotation timer swaps roles between runs; roles are stored with the run.

## SMD.14 Freeze and teach [S, Med impact, QoL]
A Time out button freezes the patient and clock, lets the instructor drop a teaching note onto the log, then resumes. Frozen time is not counted in expectations.

## SMD.15 Observer view for the audience [M, Low impact, Addition]
A read-only phone or projector page for observers: monitor, event log and the team's stated decisions, without the instructor controls.

## SMD.16 Scenario pack with readings [M, Med impact, Change]
Export a scenario with its linked CBT readings and Sim Rad studies as one bundle that imports and relinks on another computer.

## SMD.17 Record the session with event marks [XL, Med impact, Addition]
Record the monitor window and room audio with event markers; debrief jumps to a marker. Files stay local to the instructor's computer.

## SMD.18 Imaging suite emergency scenarios [L, High impact, Addition]
Built-in scenarios for the CT and MR suite: contrast reaction, projectile in zone IV, magnet quench, patient fall. Tie to Sim Rad's scanner door.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Scenarios</span><span class='mk-chip on'>Imaging suite</span></div><div class='mk-list'><div class='mk-li'>Contrast reaction in CT <span class='mk-pill warn'>Airway</span></div><div class='mk-li mk-hl'>MR zone IV projectile <span class='mk-pill info'>New</span></div><div class='mk-li'>Quench alarm <span class='mk-pill info'>New</span></div></div></div>

## SMD.19 Print an instructor cue sheet [S, Low impact, QoL]
One printed page per scenario: phases, triggers, expected actions, drug doses, and what to say at each phase. For rooms where the screen is shared.

