# Compliance

Compliance keeps the practice and its people in order: credentials, continuing education, lead aprons, safety notices, badge doses, training, regulator inspections, standard revisions and the team skills matrix. It is in the WORK group of the sidebar. Administrators and physicists open it. Client accounts do not see it. A trainee has the **Logbook** page instead.

## Find your way

1. Open **Compliance**. One tab each: **Credentials**, **Continuing education**, **Lead aprons**, **Safety notices**, **Badge doses**, **Training**, **Inspections**, **Standards** and **Skills**.
2. Each tab shows its lines, and what to do first when it has none. The form under the list adds a line. The pencil changes a line and the bin deletes it.
3. The **site group** filter at the top limits every tab that lists sites. Every number follows it.
4. **Refresh** reads the tab again.

## Credentials and continuing education

Everyone sees their own credentials (board certification, licence, registration). Administrators see the team. A credential warns 90 days before it expires. Continuing education credits add typed entries to CBT items that give credits (the credits per CBT item is a setting; it starts at 0).

## Lead aprons

Each apron, thyroid shield or pair of gloves has an ID. Record the yearly visual and fluoroscopic checks, with photos. A rejected item goes on the reject list, which you can export as a PDF. A wrong check is corrected by a new check with a note; only an administrator deletes one.

## Safety notices

Write a notice (a recall or a safety alert), match it to units by make, model or software text, and see what matched. You confirm or exclude each unit, then follow the action to closure. Olympus never reads a vendor's site for you.

## Badge doses

Badge doses are confidential. Only administrators, and physicists an administrator gave the right for that site, read them. A right is given for one site and one person; a merge of sites that hold doses is for administrators. Import a badge report from CSV or Excel: you map the columns once, review the lines, then import. Investigation levels are a setting (10 % and 30 % to start, with the source named).

## Training, inspections, standards and skills

- **Training** records who was trained on what and when it lapses. At QC sign-off the **Done by** choice appears once a site has at least one training record, and shows why a person's training has lapsed.
- **Inspections** keeps regulator inspections, citations and their deadlines. Deadlines show in the regulatory clock.
- **Standards:** mark a standard as revised. Every place that cites it is listed for you to review. Olympus changes no limit and no signed record.
- **Skills** is the matrix of people and what they can do. In planning, a visit shows a suggestion of who has the skill. It never blocks anything.

## Logbook

A trainee sees their own tests with the signature each got and the time recorded on it. Hours come only from recorded test time. A test with no time says so.

## Import a vendor's badge report

Under the badge results, **Open Report…** takes a CSV or Excel file from your badge vendor. Olympus guesses which column is which; check each one, choose the site and the unit of the doses, then press **Preview**. The preview says how many rows are read, how many are skipped and why. **Import** stores only the rows that are read; rows stored before are skipped. Doses stay on this page: no notice, search result or audit line carries a name with a dose.

## Who reads badge doses

Administrators see **Who reads badge doses** under the results. Choose a physicist and a site to give the right, and delete a line to take it away. After two sites are merged, the right stays on the site that stays, and the merge dialog names who can then also read the other site's doses.

## Delete a badge result

The bin on a line deletes that one result, after a question that names the person, the period and the site. A physicist does not delete a result that was reviewed or that is at Level I or higher. An administrator can use **Delete this import** to take back every result of a site for one period, after its own question.

## Lead item photos and the reject list

Open a lead item with the pencil to attach photos to its newest check. Camera data (the place and time inside a JPEG) is removed when the photo is attached. **Reject List as PDF** saves the items that failed their latest check, by site.

## State forms

An administrator opens a state's fillable PDF under **State forms**, chooses what each field takes (the site, the unit, the test, who signed, a result) and saves the map. Anyone on the staff then chooses the form, the site and a test, reads the preview and saves the filled PDF. Olympus sends nothing. When the test is not signed, the preview says so above the fields. A PDF with no fillable fields says so and is not used.

## Radiation safety

The **Radiation Safety** tab holds six parts. Open a line with the pencil to see what Olympus works out for it, with its PDF.

- **Incidents**: log an incident or near miss with when it was discovered (the clock starts then) and the reporting rule. Record each notice and step as it is done; the RSO closes it once every step and deadline is done. A closed incident can't be changed or deleted; an administrator can **Reopen** it. Each reference ends in four letters of the computer it was logged on, so two offline computers never give the same one. Copy Letter or Letter PDF drafts the report. Never type a patient's name. Open deadlines show in the Regulatory clock on the Dashboard.
- **NM Surveys**: one line per point, "place: reading". A wipe test is worked out as net dpm per 100 cm²; with no action level typed, the practice's suggested level for the nuclide is used. The suggested levels start with Tc-99m and I-131 only; an administrator changes or adds them under **Suggested Wipe Action Levels** to match your licence conditions.
- **Waste Decay**: a sealed container is planned for 10 half-lives. Only nuclides with a known half-life of 120 days or less can be held. Type the release survey at its surface; at background, remove the labels and choose **Labels Removed, Dispose**.
- **MR Implants**: type the labelled conditions, with the gradient in T/m or G/cm (1 T/m = 100 G/cm); any condition left empty or not compared shows as Check, never OK; each MR unit of the site is compared from its reference model. The MR safety officer decides.
- **Technique Charts**: rows "view | size | thickness | kV | mAs | SID | grid | posted kV | posted mAs". **Fill Sizes** adds Small and Large from Medium.
- **Scatter Maps**: the room's size, where the patient lies, readings or the NCRP 147 model, and where the staff stand. **Poster PDF** prints it for the room.

On **Floor Maps**, the **MR Safety** chip draws the 5 G line of each placed MR unit from the extents typed on its reference model (Resources), and lets you paint Zones I to IV. Turn the bore with **Turn Bore**. Set the floor's scale first.
