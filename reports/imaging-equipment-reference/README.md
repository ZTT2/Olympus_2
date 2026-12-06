# Imaging equipment reference catalogue

Source check date: 2026-11-17.

Open imaging-equipment-models.csv in Excel. Each row identifies a manufacturer model or product family.
Each row includes a specific unit modality, a source URL, source evidence, and uncertainty notes.

## Coverage

The list contains 647 records from 31 manufacturer or brand names.
The source register contains 120 unique source URLs.
- CT: 152
- Fluoroscopy: 91
- Mammography: 33
- Mammography monitors: 21
- MRI: 104
- Ultrasound: 162
- X-Ray: 84

## Use and limits

This is a discovery list. It is not a complete worldwide or historical inventory.
The research gives priority to manufacturer websites, catalogues, documents, and DICOM conformance lists.
Some records use manufacturer search excerpts. Their notes identify this limit when recorded.
A live page or DICOM listing does not prove that a model remains for sale.
Not established means that the research did not confirm the value.
Models, product families, regional variants, and named generations remain separate when sources distinguish them.
Closely related commercial names can share one row when the source identifies them together.
Canon Medical and Canon Medical Systems use the single manufacturer name Canon Medical Systems.
Samsung, Samsung Medison, Fujifilm, and Fujifilm Sonosite retain their source brand names.
The unit modality is a research classification. It is not an Olympus import schema.
Mammography monitor inclusion does not establish local regulatory clearance.
The list does not yet contain detector specifications, MRI field strengths, or configuration details.
PET and SPECT catalogues are outside this first export.
record_id identifies this export row. It is not a permanent database key.

## Checks

Validated 647 exported rows, required fields, URL syntax, and spreadsheet formula prefixes.
Exact manufacturer/model/modality duplicate groups: 0.
The CSV uses UTF-8 with a byte order mark and CRLF line endings.
sources.csv groups repeated model-source URLs. Additional status links can also appear in row notes.

## Specification research 2026-12 (app 2.43.0, catalogue version 9)

The folder research-2026-12 holds the reports of the specification research that filled the built-in catalogue.

- Method: 49 research batches by modality, then a second, independent pass per batch that re-checked the values against the sources. The second pass re-checked 4157 of 4564 values, dropped 320 and fixed 473 (verification.csv, verification-changes.csv).
- Sources: manufacturer data sheets, technical reference guides, DICOM conformance statements, FDA 510(k) and PMA summaries, and papers. A value from a paper is marked secondary, with the note "measured (paper), not the manufacturer spec".
- Rules: research fills blank fields only. A value that differs from the catalogue goes to conflicts.csv and is not applied. A single-number field holds a value only when it is true for every unit of the model. A model sold with several generator or tube options keeps the field blank, and the notes list the options.
- Result: 3231 values added to 635 models, and 471 built-in components (398 transducers, 21 collimators, 52 X-ray detectors) linked from the models. Core fields filled went from 13.1 % to 32.7 % (coverage.csv, per modality and unit type).
- New field: CT anode heat capacity (anodeHeat, kHU). It holds the physical anode value. An "MHU equivalent" value is not used.
- Open items: conflicts.csv (161 rows to review), field-gaps.csv (field proposals from the research), rejects.csv (detector links on fluoroscopy models, which have no detector link field).
