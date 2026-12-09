# Simulation

The Simulation page images a synthetic phantom on a simulated unit, so you can see what a change of technique, physics or
reconstruction does to the image and check analysis against values that are known exactly. Every image it makes is marked
SIMULATED: it is never a record of a real unit.

## Who can see it

Simulation is in the PHYSICS TOOLS group of the sidebar, for Administrator and Physicist accounts.

## The page

The header carries one main button that follows the tab: **New Study** on Studies, **New Phantom from Selected** on Phantoms
and **New Simulated Unit** on Simulated Units (Ctrl+N runs it). Its **⋯** menu holds **Reload** (F5) and **Open Cache Folder**.
The tabs (Ctrl+1 to Ctrl+4; Cmd on a Mac) show how many items each holds; while a study is acquiring, Studies also shows
"Running 1".

Every tab has the same filter bar: type to search (Ctrl+F), or click a chip to show only those rows. The numbers on the chips
count every row. **Clear all** turns the filters off.

- **Studies:** every simulated study, with its thumbnail, state and date. Chips: **Draft**, **Running**, **Complete**,
  **Failed** and **Raw data not here**. Select a study to see its images, key facts and reconstructions in the preview pane.
  **Open** (Enter) and **⋯** appear at the end of the selected row and at the foot of the preview pane; **⋯** holds
  **Reconstruct…**, **Export DICOM…**, **Open in DICOM Viewer**, **Duplicate** (Ctrl+D) and **Delete** (Delete). A thumbnail
  that is still being drawn shows a grey placeholder.
- **Phantoms:** the built-in synthetic phantoms (read-only, marked **Built-in**) and the ones you saved, each with axial,
  coronal and sagittal slices. Chips: **Built-in** and **Mine**. **Edit a Copy** (a built-in) or **Open** (yours; Enter or F2)
  opens the phantom's generator parameters in a panel beside the list. **New Phantom from Selected** (Ctrl+N or Ctrl+D) saves a
  new phantom of yours starting from the selected one. Delete your own from the row's **⋯** or with Delete.
- **Simulated Units:** the built-in simulated units and your own, with their key parameters and physics defaults. Chips:
  **Built-in**, **Mine** and **Modality**. **Edit a Copy** (a built-in) or **Edit** (yours; Enter or F2) opens its CT
  parameters and physics defaults in a panel beside the list; **New Simulated Unit** starts from the selected one. A built-in
  unit is never changed: saving a copy (**Save as Mine**) makes your own.

The edit panel keeps the list in view. **Save** (Ctrl+S) saves and closes it; **Cancel** or Esc closes it and asks first if
you changed something. Going to another page with unsaved changes in the panel asks first too: **Discard**
leaves, **Keep Editing** stays.

## Make a study

1. On the **Studies** tab, click **New Study**.
2. Pick a **Synthetic phantom** and a **Simulated unit**, give the study a **Name** and click **Create**.
3. The study opens as a Draft on the study screen.

## The study screen

The header is the same in every workspace. Top left, **Sim Rad / Studies /** shows where you are: click **Studies** to go
back to the list. Then the study's name, its state (Draft, Running, Complete, Failed or Interrupted), the SIMULATED chip and
the recipe line (phantom, simulated unit, kV, mAs, quality; click a part to open that part of the set-up). On the right, in
order: **⋯** (Reconstruct…, Open in DICOM Viewer, Rename, Duplicate, Acquire a Series…, Delete), the Workspace menu (Ctrl+Shift+L),
**Focus Image** (Ctrl+Shift+F; Esc gives the space back) and the main button.

The main button follows the state and shows its key: **Acquire** (Ctrl+Enter) in Draft, none while Running, **Export
DICOM…** when Complete, **Retry** after a failure, **Acquire Again** after an interruption and **Reconstruct…** (Ctrl+R) when
the reconstruction's files are missing but the raw data is here.

The side panel (and the Pipeline workspace's drawer) shows how many reconstructions and ground-truth checks the study has.
When a ground-truth check fails, the **Ground truth** tab shows "1 failed" in red before you open it.

**Notes** opens a box for what to look for in the study; it is saved as you type.

## The four workspaces

The Workspace menu arranges the same study in one of four ways. Switching keeps everything: the set-up, a running job, the
image and its measurements. Olympus remembers your workspace; **Settings › Simulation › Workspace** sets the one studies
open in.

- **Ribbon console** (the default): ribbon tabs **Study**, **Acquire**, **Reconstruct** and **View** over the image, and a
  side panel with **Set-up**, **Reconstructions**, **Ground truth** and **Details**. The View tab holds the viewer's own tabs
  (Home, Layout, Image), the ACR window presets and **Measurements**.
- **Pipeline canvas:** the acquisition as a row of nodes, left to right: Phantom, Unit · Technique, Primary, Scatter,
  Detector, Noise, Reconstruct, Image. Each node shows its status, its key value and, when the stage has one, a preview of
  what it made. For an acquired study a node's value is what actually ran (a Preview-quality study's Scatter node says "Off
  in Preview"); for a Draft it is what the set-up will run. Pick a node to see its settings in the **Inspector** beside the
  image; the arrow keys move along the nodes and Enter opens the inspector. Reconstructions, Ground truth and Details are in
  the drawer under the image (drag its edge to resize it).
- **Instrument console:** the image in the middle; on the right the console column with the window presets, **Ground
  Truth**, **Details**, **Export DICOM…**, the set-up as readouts and a drawing of the gantry with the job's stages around
  it; the reconstructions as a filmstrip along the bottom.
- **Teaching notebook:** the study as a scrolling document of numbered cells: §1 Phantom, §2 Acquisition (the set-up written
  as sentences whose values you can change), §3 Result (the image), §4 Reconstructions, §5 Ground truth, §6 Details and
  §7 Notes, with the contents in the right margin. Over the image the mouse wheel scrolls the page; Ctrl and the wheel, or
  the viewer's keys, change slice.

In every workspace **Measurements** opens the viewer's Measurements, Header and Profile panel beside the image, and the study
browser on the left lists your studies (click one to open it in place).

## Set up a study

Set-up has the sections **Technique** (scan preset, tube voltage, tube current-time product, rotation time, bowtie filter),
**Geometry** (slices), **Detector**, **Physics**, **Placement** (where the phantom sits) and **Default reconstruction** (the
method, its strength and the kernel). Changes are saved as you make them. A scan preset sets the default reconstruction too: the
presets follow Siemens go.Top protocols and reconstruct SAFIRE-style at the protocol's strength (2 for adult head, 3 otherwise; the
method is assumed, so check your protocol).

- **Quality:** **Preview** is fast and approximate (no scatter, one slice); **Realistic** is full physics.
- **Scatter** (Realistic only): **Monte Carlo** is the most faithful and the slowest, **Kernel** a fast approximate model,
  **Off** leaves scatter out. **Scatter correction** subtracts the estimated scatter before reconstruction, as a scanner
  does; off leaves the cupping in.
- **Bone beam-hardening correction:** off shows bone reading low and streaks between dense objects.
- **Noise (quantum and electronic):** off gives noise-free images, to see other effects alone.
- **Anti-scatter grid:** removes most scatter and a little primary (an approximate model).

Set-up can be changed only in Draft. While a study runs it says "Cancel to change settings"; once acquired it is read-only
(dashed outline) with **Duplicate to Change…**, which makes a new Draft with the same settings.

## Preview

**Preview Image** (Ctrl+P) makes a fast, approximate slice of the set-up in about 2 s, in the preview pane beside the
viewer. It is never stored. With **Auto Preview** ticked it runs again 600 ms after each change (saved for your account).
The estimate gives the expected time, the size of the raw data, the processor it will use and CTDIvol. With SAFIRE-style or
ADMIRE-style the preview runs a quick 2D version and says **IR preview (2D)** under the image; with ADMIRE-style it adds "Preview
shows ADMIRE-style in 2D. Its edge gains appear after Acquire." The estimate counts the iterative loops: SAFIRE-style adds about
8 backprojections per slice, ADMIRE-style about 4 times that at 5 mm (more for thicker slices, since it works on 1.25 mm
sub-slices).

## Acquire

Click **Acquire** (Ctrl+Enter). Olympus checks there is room for the raw data first. The job strip under the image shows
each stage as it runs, with **Cancel**: a cancelled study keeps nothing of the run and goes back to Draft. You can leave the
study or the page: the jobs indicator in the top bar shows the work in progress and opens the queue in order, each job with
its place in line, how long it takes, Cancel and Open; **Move to Top** runs a waiting job next (after the one running now). A
message with **Open** appears when a study is ready. When the study is Complete, its first reconstruction opens in the
viewer.

### Acquire a series

To show one parameter side by side (80, 100, 120 and 140 kV, or IR strength 1 to 5), open a Draft and choose **⋯ › Acquire a
Series…**. Pick the parameter (tube voltage, tube current-time, or IR strength, which needs SAFIRE-style or ADMIRE-style in
Set-up) and type its values separated by commas (2 to 8). **Acquire Series** makes one Draft per value with the rest of the
set-up and the seed of this study, named by its value ("ACR CT · 80 kV"), and queues them one after another. In the Studies
list each carries a **Series · 80 kV** pill. The study you started from stays as it was.

## Reconstruct

**Reconstruct…** (Ctrl+R) makes another reconstruction of a Complete study: choose the **Method** (FBP;
the iterative OS-SART with **Iterations**, **Subsets** and optional **Total-variation smoothing**; or SAFIRE-style or
ADMIRE-style with a **Strength**, see "Iterative reconstruction" below), the **Kernel**, the
**Matrix**, the **Field of view (mm)**, the **Slice thickness (mm)** and the **Increment (mm)**. A new slice thickness or
increment computes the projections again and takes about as long as the acquisition. Reconstruct… runs the study's
acquisition again from Olympus's stage cache (not from the raw data file), so it is quick while the cache still holds that
acquisition; otherwise the projections are computed again with the study's seed. When the study was acquired with an earlier
physics version, the dialog says so before you start, and the new series says it in its image comments. A series can have at
most 64 slices, the same limit as **Slices** in Set-up; the dialog shows how many slices the increment makes. A reconstruction never changes once
made. On the Reconstructions tab, **Open in Viewer** shows one, **Set as Default** stars the one that opens first and that
Export DICOM… exports, and **Delete** removes one (a study keeps at least one). A reconstruction that fails leaves a row
under the list with the reason, **Copy Details** (for a support note) and **Retry** (the same settings again).

## Ground truth

The **Ground truth** tab shows the values the phantom really has (**True**) beside the values measured on the reconstruction
on screen (**Measured**), and their **Difference**. The true values come from a noise-free, scatter-free reconstruction of
the same set-up that Olympus works out the first time you open the tab ("Working out the true values…", with Cancel; Retry
if it fails).

- **Protocol family** and **Criteria table** choose the pass and fail limits; **ROI sizes** chooses **ACR 2017** or
  **70 % of diameter**. The ROIs are drawn on the image; they are not saved.
- The rows are the ACR-style checks: CT numbers of the inserts and of water, uniformity (largest edge − centre), noise SD
  (the true value is the noise alone), CNR, limiting resolution and slice width, each with its verdict. A row whose module
  is not in the reconstructed slices says which slice it needs.
- **Low-contrast d′** (6 mm and 25 mm rods) says how visible a rod is to a model observer; unlike CNR it counts noise grain
  and blur. It is reported only: there is no ACR limit for it.
- Each check has a window preset (400 / 0, Low contrast 100 / 100, Uniformity 100 / 0, Bar patterns 100 / 1100,
  Alignment and wires 1000 / 0). **Export CSV…** saves the rows.

The **Details** tab shows the recipe and the fingerprint (what ran, how, and what came from the cache). **Copy** puts them
on the clipboard. Acquire Again gives a statistically equivalent result: the same set-up and seed. If you cancel Acquire
Again, or it fails, the study stays exactly as it was: Complete, with its reconstructions and files.

## Storage

- Reconstructions are stored with Olympus's assets. Raw data (the projections) and the stage results live in the simulation
  cache on this computer and are **not backed up**.
- The footer of the Studies tab shows the number of studies, their size and the size of the raw data.
- **Delete Raw Data…** (in that footer) frees the space of the selected study's raw data. Its reconstructions stay and
  still open, but a new reconstruction then needs Acquire Again; the study shows "Raw data not on this computer".
- **Settings › Simulation** shows the cache location (**Open Folder**) and its size, and sets the **Quota (GB)** (above it
  the Studies tab warns) and the **Stage cache cap (GB)** (above it the least recently used stage results are deleted).
  **Clear Cache** deletes the stage results, thumbnails and stage previews; raw data and reconstructions are kept.

## GPU or CPU

**Settings › Compute** (in the Simulation panel) chooses where acquisitions and reconstructions run on this computer:

- **Auto** (the default): the GPU when this computer has one that works, otherwise the CPU.
- **CPU only**: always the CPU. Slower; use it to compare results or when the GPU misbehaves. Choosing it closes the GPU
  at once and frees its memory (a job that is running finishes its current GPU step first).

Under the choice, Settings shows the GPU's state: "The GPU is checked the first time a simulation runs.", "Checking the
GPU.", the GPU's name once it is ready (for example "GPU: NVIDIA GeForce RTX 5080 (D3D12)"), or why it is not used; the
line changes by itself while Settings is open (a GPU lost by a running job shows at once). **Try the GPU Again** checks it
again. The choice belongs to this computer, not to your account. The set-up's estimate names the GPU when the job will use
it. Its time comes from this computer's own past runs on that GPU or CPU ("about 2 min on GPU"); until a job has run there
it comes from a short CPU benchmark, so with a GPU the first job is usually quicker than it says. The job strip shows a
**GPU** or **CPU** pill while the job runs; "CPU (GPU not used)" in amber means a working GPU was expected but the job ran on
the CPU.

| Part of the job | Where it runs under Auto |
|---|---|
| Primary projections (the analytic projector) | GPU |
| Monte Carlo scatter | GPU (its stopping rule, smoothing and the scatter kernel tables stay on the CPU) |
| FBP (the backprojection) | GPU |
| OS-SART | GPU |
| SAFIRE-style and ADMIRE-style | CPU, always (only their FBP steps, for the HU calibration and the bone correction, use the GPU) |
| Kernel scatter, detector and noise | CPU |
| Preview Image, the Ground truth true values and the set-up estimate | CPU |

GPU and CPU images agree closely (within 0.1 HU on the ACR phantom's inserts in Olympus's own tests) but are not identical
to the last digit, so GPU and CPU stage results are cached separately.

**If the GPU fails.** When the GPU is lost or stops answering during a job, Olympus turns it off for the rest of the
session, shows "GPU turned off" and finishes the job on the CPU, so the job still completes. The GPU stays off until you
click **Try the GPU Again** in Settings or restart Olympus. A part the GPU does not cover (a size or setting it can't take,
or a job too big for the GPU's memory) also runs on the CPU; the GPU stays on for the next job.

**If Olympus crashes on the GPU.** The first time each GPU part runs in a session, Olympus leaves itself a note and removes
it when that part finishes. If a faulty graphics driver takes Olympus down there, the note is still there at the next start,
so Olympus keeps the GPU off and Settings says which part did not finish, instead of crashing on every study. Update the
graphics driver, then click **Try the GPU Again**.

**In the fingerprint.** The **Details** tab lists each stage with where it actually ran: GPU or CPU, then the operator. A
stage that fell back to the CPU reads CPU, and so does every stage after it; SAFIRE-style and ADMIRE-style's Reconstruct
stage always reads CPU. A stage taken from the stage cache says "from the stage cache".

## Keys

| Where | Key | Does |
|---|---|---|
| Page | Ctrl+1, Ctrl+2, Ctrl+3, Ctrl+4 | Studies, Phantoms, Simulated Units, Scanner |
| Page | Ctrl+N · Ctrl+D · Ctrl+F · F5 | The header's main button · Duplicate (or New from Selected) · search · read the tab again |
| Studies tab | Enter · Delete | Open · Delete |
| Phantoms and Simulated Units | Enter or F2 · Delete | Open or edit · Delete your own |
| Edit panel | Ctrl+S · Esc | Save · Cancel |
| Study screen | Ctrl+Enter | Acquire |
| Study screen | Ctrl+P | Preview Image |
| Study screen | Ctrl+R | Reconstruct… |
| Study screen | Ctrl+Shift+F · Esc | Focus Image on · off |
| Study screen | Ctrl+Shift+L | Workspace menu |
| Pipeline canvas | Arrows · Home · End · Enter | Move along the nodes · first · last · open the inspector |
| Image | The DICOM Viewer's keys | Slices, tools and window presets, as in the DICOM Viewer |

On a Mac use Cmd for Ctrl.

## Add to CBT

On a Complete study, **⋯ › Add to CBT…** (administrators and physicists) opens a panel at the right:

1. Choose the CBT **Section**.
2. Under **Add as**, choose **Picture** (the slice on screen with its window, stamped SIMULATED; open the images first) or **Exercise** (a CBT exercise whose **Start Exercise** shows this study in Sim Rad).
3. Check the **Title** and write a **Caption**, then click **Add to CBT**.

A message confirms it; click **Open** on it to go to that section in CBT. A picture is copied into the CBT library and syncs with it. Sim Rad studies stay on the computer that made them, so an exercise opens its study only on this computer.

## Simulated images stay marked

- The SIMULATED chip is in the study screen's header and on the preview, and the read-only viewer window's title ends with
  SIMULATED.
- Every simulated DICOM file says so: Synthetic Data (0008,001C) = YES, SIMULATED in Image Type, the patient name
  SIMULATED^PHANTOM and the manufacturer "Olympus simulation".
- A picture added to CBT carries a SIMULATED stamp in its top-left corner.
- **Open in DICOM Viewer** opens simulated images in a read-only viewer window. The DICOM Viewer page does not import
  simulated series, and they can't be saved to a unit or picked for a test.

## Siemens-style approximations

Siemens-style kernels, SAFIRE-style and ADMIRE-style are Olympus approximations built from Siemens'
published resolution table and published phantom measurements. They are not Siemens' filters or
algorithms; use them for teaching and for testing analysis, not to predict a real scanner.

## Iterative reconstruction (SAFIRE-style and ADMIRE-style)

Choose the method in **Set-up › Default reconstruction** (how Acquire makes the first reconstruction; in the Ribbon also
**Reconstruct › Method**, on the Instrument console, and in the Notebook under **Reconstruction Settings**) or in
**Reconstruct…**:

- **Method:** FBP, SAFIRE-style or ADMIRE-style (Reconstruct… also offers OS-SART). Each has a short hint: SAFIRE-style (2D)
  gives less noise, coarser grain and softer faint edges, keeping HU and sharp edges; ADMIRE-style (3D, count-weighted) gives
  finer grain than SAFIRE-style and less noise at edges, and is a looser match to ADMIRE.
- **Strength:** 1 to 5 (3 by default; most protocols use 3, adult head 2). Each item says the noise it aims at, for example
  "3 · ≈ 67 % of FBP noise (water)". Strength changes noise and texture, not time.
- Pick the method your scanner's protocol uses. Not sure? Reconstruct both.
- Both need a Siemens-style kernel (for example Br40f), and ADMIRE-style a slice thickness that is a multiple of 1.25 mm.
  Set-up and Reconstruct… say so under the method, and Acquire waits until it is fixed.
- While it runs, the job strip says which loop of the slice is running ("Reconstruct · loop 3 of 10": 2 raw-data loops and
  the image loops), and shows **Check strength** as a step when Olympus first checks the strength on water (below).
- **Details** lists the method, profile, strength, the loops, what the noise ratio is against, and a note when a water check
  set the strength or the kernel was limited by the pixel size. The recipe line under the study's name shows "SAFIRE-style 3".

SAFIRE-style and ADMIRE-style reconstruct with a Siemens-style kernel and a strength from 1 to 5
(3 by default). Each strength aims at a fixed noise ratio against filtered back projection (FBP) with
the same kernel, measured on a 200 mm water cylinder:

| Strength | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| SAFIRE-style | 0.89 | 0.78 | 0.67 | 0.56 | 0.46 |
| ADMIRE-style | 0.90 | 0.80 | 0.70 | 0.58 | 0.47 |

Strengths 1, 3 and 5 come from published phantom measurements (von Falck et al. 2013 for SAFIRE,
Muti et al. 2023 for ADMIRE); 2 and 4 are in between. Things to know:

- The ratio compares with FBP at the same pixel limit. When a sharp kernel is limited on large
  pixels, the comparison is FBP with that limited kernel, and the image says so.
- ADMIRE-style gives less noise at the edges of the object than SAFIRE-style. It does not reduce
  streaks. It smooths over thin 1.25 mm slices and combines them, so the slice thickness must be a
  whole number of 1.25 mm (1.25, 2.5, 3.75, 5, 10 mm and so on). Each slice is reconstructed on its
  own, so a slice looks the same whether you reconstruct it alone or in a series.
- With **Quality** set to **Preview**, and in **Preview Image**, both run a quick 2D version ("IR preview (2D)").
- The strengths were set up on one simulated unit for 0.4–1.0 mm pixels and, for ADMIRE-style, 5 mm
  slices. Outside that (another unit, smaller or larger pixels, another ADMIRE-style slice
  thickness, or a sharp kernel such as Br64 on 0.4 mm pixels with SAFIRE-style), Olympus first
  checks the strength on a water cylinder (the job stage "Check strength") and adjusts it, and records
  that with the result. The check runs once per unit, kernel, pixel size and slice thickness, and is
  kept when you restart.
- Saved images name the method in the series description (for example "Br40 S3 SAFIRE-style") and
  show it as "SAFIRE-style 3" in the corner text, next to the kernel.
- Noise in a real phantom also depends on its texture and the dose, so the ratio you measure there
  will not match the table exactly.
