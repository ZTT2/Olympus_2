# Sim Med

Run a bedside patient monitor for teaching. You change the patient's vitals on the Sim Med page (the
instructor console); the students watch the **Patient Monitor** window, ideally on a second screen or a
projector.

**Who can see it:** administrators and physicists (sidebar, EDUCATION AND TRAINING › **Sim Med**).
Nothing on this page is saved: leaving the page closes the monitor and the next visit starts again
from a normal adult.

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
* **Vitals:** type any values, then click **Apply**. "Not yet on the monitor" shows until you do.
  **Revert** puts the fields back to what the monitor is moving towards.
* **Cycle NIBP:** the cuff pressure (NIBP) changes only when you click this, as with a real cuff. The
  monitor shows the reading with the time it was taken ("Manual 10:42").

A heart rate of 0 gives a flat line; a respiratory rate of 0 flattens RESP and CO2.

| Message | What to do |
|---|---|
| Fill in every vital before applying. | A field is empty: type a value, or click **Revert**. |
| Arterial diastolic must be lower than systolic. | Lower the diastolic or raise the systolic. |
| NIBP diastolic must be lower than systolic. | Lower the diastolic or raise the systolic. |
