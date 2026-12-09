# Sim Med

Run a bedside patient monitor for teaching. You change the patient's vitals on the Sim Med page (the
instructor console); the students watch the **Patient Monitor** window, ideally on a second screen or a
projector.

**Who can see it:** administrators and physicists (sidebar, EDUCATION AND TRAINING › **Sim Med**).
Scenarios and saved runs are kept; the live patient is not: leaving the page closes the monitor and
the next visit starts again from a normal adult.

## The patient monitor

1. Open **Sim Med**. The **Patient Monitor** window opens with it:
   * with a second screen connected, it fills that screen;
   * with one screen, it opens as a window over Olympus. Drag it wherever you like.
2. In the monitor, **F11** switches full screen on and off; **Esc** leaves full screen.
3. The monitor shows six traces (ECG lead II, RESP, Pleth, CO2, Art, CVP) and the numbers beside
   them. The numbers refresh once a second, as on a real monitor.
4. Closed it by mistake? Click **Show Monitor** on the Sim Med page. If it is open but hidden,
   **Show Monitor** brings it to the front.
5. Minimising Olympus leaves the monitor on screen. Closing Olympus, or opening another page, closes it.

The **Patient Monitor** panel at the top of the page shows the same numbers the students see, and
"moving to the new vitals…" while a transition is under way.

## Change the patient

* **Patient Presets:** click one (Normal Adult, Tachycardia, Bradycardia, Hypoxia, Hypotension,
  Hypertension). The vitals fields fill in and the monitor starts moving to them.
* **Transition:** how quickly the monitor moves to new vitals: **Instant**, **Over 30 s** (the
  default) or **Over 2 min**. A slow transition lets a desaturation unfold in front of the class.
* **Vitals:** type any values, then click **Send to Patient** (or press **Ctrl+Enter**). Until you do,
  each changed field shows the monitor's value beside it ("now 96") and the panel shows a pill such as
  "3 changes not on the monitor". The transition is named beside the button ("over 30 s").
  **Revert** puts the fields back to what the monitor is moving towards.
* **Cycle NIBP:** the cuff pressure (NIBP) changes only when you click this, as with a real cuff. The
  monitor shows the reading with the time it was taken ("Manual 10:42").

A heart rate of 0 gives a flat line; a respiratory rate of 0 flattens RESP and CO2.

| Message | What to do |
|---|---|
| Fill in every vital before applying. | A field is empty: type a value, or click **Revert**. |
| Arterial diastolic must be lower than systolic. | Lower the diastolic or raise the systolic. |
| NIBP diastolic must be lower than systolic. | Lower the diastolic or raise the systolic. |

## The console header

The header names the scenario and its phase while one runs. On the right:

* a pill that says what the students see: **Monitor full screen**, **Monitor in a window** or
  **Monitor closed** (click **Show Monitor** to bring it back);
* **Show Monitor** and **Cycle NIBP**;
* the main button, which follows the run (**Ctrl+Shift+Enter**):
  * **Start Scenario** starts the scenario chosen in Prepare;
  * **End and Save Run** saves the run with its team, trainees and notes, ends it and opens the
    run's summary (below);
  * **Debrief** opens the saved run in Plan › Review, with the **Debrief PDF** and the events CSV.
* the **⋯** menu: **Pop Out** (a panel in its own window), **Devices**, **Drugs and Comorbidities**,
  **Import Scenario…**, **Export Scenario…** and **Dark Console While a Run Is Live**.

Under it are the workspaces, the **Resus bay**, the rhythm, the run clock and the order bar.

**Dark console:** while a scenario runs the Sim Med page switches to the dark theme, so the console
is not the brightest thing in a dimmed room. The rest of Olympus keeps your theme, and the page
goes back when you click **End and Save Run**. Turn it off in the **⋯** menu (it is remembered on
this computer).

## End of a run

**End and Save Run** opens the run's summary in a side sheet on the right: how long it took, the
expected actions as **Met**, **Late** and **Missed** pills, the team, trainees and notes, and
**Debrief PDF** and **Events CSV**. Under each late or missed action, **Link CBT Reading…** picks a
CBT section for the trainees to read before the next session; it is saved as soon as you choose
it, and shows with the run in Plan › Review under "Read before the next session". Choose **No
reading** to remove it. **Close** closes the summary; the run is already saved.

## Keys

| Key | What it does |
|---|---|
| Ctrl+1 to Ctrl+6 | Prepare, Run, Treat, Imaging, Assess, Plan |
| Ctrl+Shift+Enter | Start Scenario, End and Save Run or Debrief |
| Ctrl+B | Open or close the Resus bay (Esc closes it) |
| Ctrl+L | Go to the order bar |
| Ctrl+Enter | Send the changed vitals to the patient (Run) |

## Run

* At the top, a small copy of the monitor's six traces shows what the students see, so you need
  not turn round.
* The **Event log** lists the whole run, newest first. Each line has a pill for its kind: Drug,
  Decision, Phase, Assessed, Bleeding, A to E or Note.
* Everything that changes the patient uses **Send to Patient** (vitals, rhythm, a dose, the patient
  in Assess); everything that only records uses **Log** (**Log Decision**). Imaging orders open
  with **Open Images** wherever they show.
* Team decisions, imaging orders and pumps look and work the same wherever they show: a chip per
  decision with a box for the team's own words and **Log Decision** (Run, Assess and the rail), the
  study list with **Send to imaging** and each order's status (Treat, Imaging and the bay's door to
  CT), and the full pump row with drug, rate, slower, faster and Start or Stop (Treat and the bay's
  IV pole).
* A workspace is built the first time you open it and kept while you are elsewhere, so it comes
  back with its scroll position; its lists catch up with the patient as soon as it shows.

## Scenarios (Prepare)

The scenario list fills the left column. Above it, type in **Search scenarios** to find a scenario by
its name or brief; **Built-in** and **Mine** keep only those; **System** keeps Trauma, Cardiac or Airway
scenarios, read from what their phases do (a bleed or injury is Trauma, a STEMI, massive PE or a rhythm
on arrival is Cardiac, laryngospasm or anaphylaxis is Airway). Each row has its own actions at its
end: **Start** (the play button), **Edit** (the pencil: your own scenario, or a copy of a built-in
one or someone else's) and **⋯** with **Edit a Copy**, **Export…** and **Delete** (your own).
**New Scenario** is under the list. Edit opens the scenario in a side sheet beside the
list: **Save Scenario** (Ctrl+S) or **Cancel** (Esc; it asks first if you changed something).
Import and export of scenario files, the devices and your drugs and comorbidities are in the
header's **⋯** menu.
