# Resources

Resources keeps two libraries, one tab per modality: reference models (the baseline make-and-model information the rest of Olympus compares units against) and resources (documents and web links such as manuals, standards and forms).

## Who can see it

Resources is in the PHYSICS TOOLS group of the sidebar, so only Administrator and Physicist accounts see it.

## The page header

The header says **Resources** and what the page holds. On the right:

- The **site** picker beside the title: **All sites**, **In use at my sites** or one site. It keeps only the reference models used by units there (retired units don't count), in both views.
- The **⋯** menu: **Refresh** (F5), **Standard Findings…** and **Fleet Export…** (physicists and administrators).
- **Add** (Ctrl+N): adds to the list you are looking at on the selected tab, for example **Add Reference Model** or **Add Document**. The arrow beside it offers the tab's other lists (**Add Reference Model**, **Add X-ray Detector**, **Add Document**). Trainees don't see Add.

## Find a reference model or document

One filter bar under the header serves both views: **Search the library** (Ctrl+F) on the left, then the filters as chips (**Kind**, **Manufacturer**, **Product line**, **Needs specs**, and **Type** for documents in Simple), **Clear all**, the count, and the **Library** / **Simple** switch at the right. A filter you set stays when you change view. Both views share the selected entry.

- **Library**: type in the search. The results appear once you stop typing for a moment; the last results stay on screen until the new ones are ready. The search looks through names, types, other names, report numbers, notes and every specification. On the left, pick a modality to see its overview, or open its tree (manufacturers, product lines, models). **Manufacturer** and **Product line** narrow the reference models of that tab.
- **Simple**: choose a modality tab (each shows how many entries it holds), then **Reference Models**, the tab's parts catalogue or **Documents** (with a **Kind** chosen, the table follows it). The search narrows the table; if nothing matches, click **Clear Filter**.

**Needs specs** (with its count) keeps only the reference models that still have an empty core field or an unconfirmed name. Turn it on with a site chosen to work through the models your sites use first.

## Regulations

The page has two tabs: **Reference Library** (everything above) and **Regulations**. The Regulations tab has two views, and a **Country** box above them: the **United States** (Federal and every state), the **European Union**, France, Germany, Italy, Spain, the United Kingdom, China, Japan or South Korea. Both views show the country you choose.

### Requirements

One table of what the regulations ask for: the requirement, its limit, how often, and the citation. It works without a network.

1. Type in the search box: part of a requirement, a limit or a citation.
2. Choose a **Jurisdiction**, **Modality** or **Topic** to make the table shorter. With a state, **Federal as well** keeps the federal rows on the table; in an EU country, **European Union as well** keeps the EU's rows.
3. **Open Web Page** shows the regulation of the selected row on the official website (this needs a network).

The table is a summary in Olympus's own words, with the day it was read at the source. It doesn't hold every rule, and rules change: read the regulation itself before you rely on it. A line under the table says so when a state has no built-in requirements yet.

Administrators can also change the table for the whole team:

- **Add Requirement** (Ctrl+N): your own row. It shows **Added**.
- **Edit**, or a double click: changes a row. A built-in row then shows **Edited**; **Restore** puts the original text back.
- **Remove**: takes a row that doesn't apply to you off the table. To see removed rows, turn on **Removed** next to the search box; **Restore** puts one back. A row your team added is deleted instead.

### Agencies and links

1. Choose **Agencies and Links**. In the United States, choose **Federal** or a state in the next box; each has its own page. Another country has one page.
2. The top card names the agencies for X-ray machines and radioactive materials. **Open Website** opens the agency's page. An **Agreement State** licenses radioactive materials itself; elsewhere the NRC does. A state's page links to **Federal**, an EU country's to the **European Union**.
3. Below, the regulations are grouped: **General** first, then each modality. The second box keeps one modality. **Open** shows the regulation on the official website.

The built-in entries are citations and links, with the day Olympus collected them. Outside the United States they are Olympus's English summary of the official texts; some of those are in the country's own language. They don't list every rule, and rules change: read the regulation itself before you rely on it.

Physicists and administrators can also:

- **Add Regulation** (Ctrl+N): your team's own entry for a state and modality, with a citation, title, requirement, web address, dates and notes. It shows **Added by your team** and can be edited or deleted.
- Add **notes** and a **review date** to any entry with the pencil button. On the review date the entry shows **Review due**, and the state's name in the box shows how many are waiting.
- **Mark as Reviewed** with the tick button: it records today and your name, and takes off a review date that has come.

Your team's entries, notes and dates sync to your colleagues. Trainees see the built-in entries only.

## Built-in reference models

Olympus comes with about 800 makes and models from the major manufacturers (CT, MRI, X-ray, fluoroscopy, mammography and monitors, ultrasound, gamma cameras and PET), each on its modality tab with its unit type, other names and the source it came from. They are added once, the first time this version starts; a unit already in the Equipment Manager with the same make and model is linked to its model straight away. Their specifications are empty: fill them in from the spec sheet. A model whose notes say "Name not yet confirmed on a real unit" came from a weaker source and shows a **Name unconfirmed** pill; correct or delete it. A model you delete is not added back, and a model you had already entered yourself is left as it is.

## Create or edit a reference model

Reference models, documents and catalogue entries open in a side sheet at the right of the page, not a window over it, so the list and the selected entry stay in view while you copy specifications across. The reference model sheet is wider, for its two columns of fields. Only one sheet is open at a time: save or cancel it before adding or editing another entry. **Save** (or Ctrl+S) saves; Esc, Close or **Cancel** closes, and asks first if you changed something. Leaving the page with unsaved changes asks too.

1. With the models list showing, click **Add Reference Model** in the header (or **Edit** / **Fill Missing Fields**, F2, for the selected one).
2. Enter the **Make** and **Model** (both required), optionally the **Unit type**, and any **Notes**.
3. Fill in the reference fields for that modality. These are the specifications shared by every unit of that make and model. The **Unit type** decides the list: a mammography monitor or a PET scanner gets its own fields, and fields that apply only to another unit type (for example **Power source** on portables) are hidden. Hover over a field to see why a physicist needs it.
   - Fields with several values (kV settings, collimations, target/filter combinations) take one item at a time: type it and press Enter, or pick the chips that apply. Separate several typed items with **;**.
   - Link fields pick a record instead of typing it: a room's **Compatible detectors**, an ultrasound system's **Compatible transducers**, a gamma camera's **Collimators**, or the CT reference model of a SPECT/CT or PET/CT.
   - Less-used fields wait under **More details**.
4. Select **Save**.

The **Specifications** column shows how complete a model is: **Specs empty**, **Partly filled 6/14** or **Complete**. It counts only the Core fields, the ones needed to set up or judge a test, a regulation check or DICOM matching. Opening a model saved before November 2026 fills the new fields from the old values (for example **DAP meter fitted: Yes** becomes **KAP (DAP) meter: Built-in chamber**); saving keeps the change. Test suites that read the old names still work.

## X-ray detectors, transducers and collimators

The X-Ray, Ultrasound and Nuclear Medicine tabs have a third list in the view menu: **X-ray Detectors**, **Transducers** or **Collimators**. These are catalogues of parts that are optional, swapped between units and tested one by one. Add an entry once (make, model and its specifications) and link it from the reference models and from each unit's **Components** tab in the [Equipment Manager](equipment-manager.md). An entry fitted to a unit can't be deleted.

A selected reference model has the same tabs in both views:

- **Specifications** — the reference fields and any notes.
- **Performance averages** — averages worked out from the completed tests of every unit of that make and model at every site: results by test with limits, average, standard deviation and range, how many units contributed, and the share of results within limits. It stays empty until units exist and tests are completed.
- **Protocols** — CT only. It lists the four ACR CT accreditation protocols with the ACR reference value and the pass/fail limit for each. These are not test protocols.

- **Linked units** (with how many) — the units that use the model, grouped by site. **Open in Site Workspace** beside a site opens that site; the arrow beside a unit opens the unit. A retired unit shows a **Retired** pill.

Deleting a reference model is refused while units in the [Equipment Manager](equipment-manager.md) have that make and model.

## Add or edit a document

1. With the documents list showing, click **Add Document** in the header (or the pencil button, F2, for the selected one).
2. Enter a **Title** and choose a **Type** (for example Publication, ACR Manual, AAPM Report, Manufacturer Manual, Protocol or Form / Template; the General tab offers kinds such as Shielding, Dosimetry, Radiation Safety and Policy / Procedure).
3. Choose a file with **Choose File**, and/or enter a **Web address**. You can also fill in **Publisher**, **Year** and **Description**.
4. Leave **Copy the file into the Olympus resources folder (otherwise link to it where it is)** ticked to keep a copy in the resource library. Untick it to link to the original file instead.
5. Select **Save**.

## Read a document

Select a document, then use its buttons. The same words are used in the right-click menu:

- **Read** (Enter, or double-click) reads the document inside Olympus (PDF, Word, images and text). The viewer has one toolbar along the top: the page arrows and the page box (type a page number and press Enter), the zoom buttons (zoom out, the zoom level that resets to 100 %, zoom in) and **Fit Width**, and **Open in Default App** at the right. A PDF opens zoomed to fit the width of the window. The pages either side of the one you are reading are prepared in the background ("Pages 2 and 4 ready"), so the arrows turn at once. Hold Ctrl and turn the mouse wheel to zoom; hold the middle mouse button and drag to pan; turning the wheel past the bottom or top of a page moves to the next or previous page. A PDF of more than one page has a strip of small page pictures down the left; click one to go to that page. The pictures are made as the strip scrolls to them, so a long document opens as fast as a short one. The report designer's Preview tab uses the same toolbar.
- **Open in Default App** opens the file in the application your computer uses for it.
- The folder button (**Show in Folder**) shows the file in its folder, and the web button (**Open Web Page**) opens the web address.

The **File** line says whether the file is stored in the Olympus resources folder, linked from its original location, missing, or "No file — web link only".

## Delete a document or reference model

Select it and use the trash button (tooltip "Delete the selected reference model" or "Delete the selected document"), then confirm. Deleting a document removes its copy in the Olympus resources folder; a linked file itself is never deleted.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Reference model created / Reference model saved / Document added / Document saved | The change was stored. | Nothing. |
| Reference model deleted / Document deleted | Removed. | Nothing. |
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
| Only the first 2 MB of this file is shown. | A large text file was cut for display. | Select **Open in Default App** to read all of it. |

## Related pages

- [Equipment Manager](equipment-manager.md) — units are linked to reference models by make and model.
- [Dosimetry](dosimetry.md) and [Shielding](shielding.md) — General resources cover these topics.
- [Admin](admin.md) — back up the resource files with the asset backup.
