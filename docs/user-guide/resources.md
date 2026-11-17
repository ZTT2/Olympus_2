# Resources

Resources keeps two libraries, one tab per modality: reference models (the baseline make-and-model information the rest of Olympus compares units against) and resources (documents and web links such as manuals, standards and forms).

## Who can see it

Resources is in the PHYSICS TOOLS group of the sidebar, so only Administrator and Physicist accounts see it.

## Find a reference model or resource

1. Open **Resources**.
2. Choose a tab: **X-Ray**, **Fluoroscopy**, **CT**, **MRI**, **Ultrasound**, **Mammography**, **Nuclear Medicine** or **General**.
3. In the first drop-down at the top of the left panel (tooltip "Show reference models or resources"), choose the reference models or **Resources**. The **General** tab holds resources only, so it has no choice.
4. Type in the filter box to narrow the list; if nothing matches, click **Clear Filter**. In the resource list you can also pick one type to show (tooltip "Show one type of resource"), or "All types". The reload button (F5) reloads the lists.
5. Select an item to see its **Details** on the right.

## Built-in reference models

Olympus comes with about 800 makes and models from the major manufacturers (CT, MRI, X-ray, fluoroscopy, mammography and monitors, ultrasound, gamma cameras and PET), each on its modality tab with its unit type, other names and the source it came from. They are added once, the first time this version starts; a unit already in the Equipment Manager with the same make and model is linked to its model straight away. Their specifications are empty: fill them in from the spec sheet. A model whose notes say "Name not yet confirmed on a real unit" came from a weaker source; correct or delete it. A model you delete is not added back, and a model you had already entered yourself is left as it is.

## Create or edit a reference model

1. With the models list showing, click **Create Reference Model** (or the pencil button, tooltip "Edit the selected reference model", for the selected one).
2. Enter the **Make** and **Model** (both required), optionally the **Unit type**, and any **Notes**.
3. Fill in the reference fields for that modality. These are the specifications shared by every unit of that make and model. The **Unit type** decides the list: a mammography monitor or a PET scanner gets its own fields, and fields that apply only to another unit type (for example **Power source** on portables) are hidden. Hover over a field to see why a physicist needs it.
   - Fields with several values (kV settings, collimations, target/filter combinations) take one item at a time: type it and press Enter, or pick the chips that apply. Separate several typed items with **;**.
   - Link fields pick a record instead of typing it: a room's **Compatible detectors**, an ultrasound system's **Compatible transducers**, a gamma camera's **Collimators**, or the CT reference model of a SPECT/CT or PET/CT.
   - Less-used fields wait under **More details**.
4. Select **Save**.

The **Filled** column counts only the Core fields, the ones needed to set up or judge a test, a regulation check or DICOM matching. Opening a model saved before November 2026 fills the new fields from the old values (for example **DAP meter fitted: Yes** becomes **KAP (DAP) meter: Built-in chamber**); saving keeps the change. Test suites that read the old names still work.

## X-ray detectors, transducers and collimators

The X-Ray, Ultrasound and Nuclear Medicine tabs have a third list in the view menu: **X-ray Detectors**, **Transducers** or **Collimators**. These are catalogues of parts that are optional, swapped between units and tested one by one. Add an entry once (make, model and its specifications) and link it from the reference models and from each unit's **Components** tab in the [Equipment Manager](equipment-manager.md). An entry fitted to a unit can't be deleted.

A selected reference model has these tabs:

- **Basic Details** — the reference fields and any notes.
- **Performance Averages** — averages worked out from the completed tests of every unit of that make and model at every site: results by test with limits, average, standard deviation and range, how many units contributed, and the share of results within limits. It stays empty until units exist and tests are completed.
- **Default Manufacturer Protocols** — CT only. It lists the four ACR CT accreditation protocols with the ACR reference value and the pass/fail limit for each. These are not test protocols.

Deleting a reference model is refused while units in the [Equipment Manager](equipment-manager.md) have that make and model.

## Add or edit a resource

1. With the resources list showing, click **Add Resource** (or the pencil button, tooltip "Edit the selected resource", for the selected one).
2. Enter a **Title** and choose a **Type** (for example Publication, ACR Manual, AAPM Report, Manufacturer Manual, Protocol or Form / Template; the General tab offers kinds such as Shielding, Dosimetry, Radiation Safety and Policy / Procedure).
3. Choose a file with **Choose File**, and/or enter a **Web address**. You can also fill in **Publisher**, **Year** and **Description**.
4. Leave **Copy the file into the Olympus resources folder (otherwise link to it where it is)** ticked to keep a copy in the resource library. Untick it to link to the original file instead.
5. Select **Save**.

## Read a resource

Select a resource, then use the buttons in **Details**:

- **View** reads the document inside Olympus (PDF, Word, images and text). The viewer opens in a large window. A PDF opens zoomed to fit the width of the window. Use the page arrows, the zoom buttons (zoom in, reset to 100 %, zoom out) or hold Ctrl and turn the mouse wheel to zoom. Hold the middle mouse button and drag to pan around a zoomed page. Turning the wheel past the bottom or top of a page moves to the next or previous page. **Open in app** opens the file in its default application. Double-clicking a resource does the same as **View**.
- **Open** opens the file in its default application.
- The folder button shows the file in its folder, and the web button opens the web address.

The **File** line says whether the file is stored in the Olympus resources folder, linked from its original location, missing, or "No file — web link only".

## Delete a resource or reference model

Select it and use the trash button (tooltip "Delete the selected reference model" or "Delete the selected resource"), then confirm. Deleting a resource removes its copy in the Olympus resources folder; a linked file itself is never deleted.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Reference model created / Reference model saved / Resource added / Resource saved | The change was stored. | Nothing. |
| Reference model deleted / Resource deleted | Removed. | Nothing. |
| Enter the make and model. | Make or Model is blank. | Fill both in. |
| Enter a title. | A resource needs a title. | Type one. |
| Choose a file or enter a web address. | A resource needs something to open. | Add a file or address. |
| The web address doesn't look right (e.g. https://www.acr.org/…). | The address is not valid. | Correct it. |
| The chosen file no longer exists. | The picked file was moved or deleted. | Choose it again. |
| N unit(s) in the Equipment Manager are this make and model. Change or delete those units first. | A linked reference model cannot be deleted. | Change or delete the units first. |
| Could not delete: ... / Could not save the ... : ... | The action failed. | Read the reason and try again. |
| The file could not be found. / The file could not be opened. | The resource's file is missing or no application opens it. | Check the **File** line; re-add the file. |
| The folder could not be opened. / The web address could not be opened. | Olympus could not start the file manager or browser. | Open it by hand. |
| File not found: <path> | A linked file has moved. | Edit the resource and choose the file again. |
| The file could not be found. It may have been moved or deleted. (in the viewer) | Same, shown in the document viewer. | As above. |
| Only the first 2 MB of this file is shown. | A large text file was cut for display. | Select **Open in app** to read all of it. |

## Related pages

- [Equipment Manager](equipment-manager.md) — units are linked to reference models by make and model.
- [Dosimetry](dosimetry.md) and [Shielding](shielding.md) — General resources cover these topics.
- [Admin](admin.md) — back up the resource files with the asset backup.
