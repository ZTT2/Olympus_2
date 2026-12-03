# PhantomAnatomyGen

Builds the anatomical phantom `Olympus.Simulation/Resources/anatomy/bp3d-adult-male.oana` (architecture D151) from BodyParts3D 4.0.

Source data (not in the repo): https://dbarchive.biosciencedbc.jp/en/bodyparts3d/download.html —
`isa_BP3D_4.0_obj_99.zip` (unzipped to `isa_BP3D_4.0_obj_99/`), `isa_parts_list_e.txt`, `isa_inclusion_relation_list.txt`,
`isa_element_parts.txt`. On the user's PC: `Olympus2_DataResources\BodyParts3D\`.
Licence: CC BY 4.0. Credit: "BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International"
(also in THIRD-PARTY-NOTICES.md).

Python 3 with numpy, scipy, scikit-image, trimesh, rtree, fast-simplification, pymeshfix, brotli.

## Steps

    BP3D_DIR=<data folder> python mesh_index.py            # -> mesh_map.csv: every mesh, its FMA concept, tissue, bounds, volume
    BP3D_DIR=<data folder> python build_anatomy.py <build> # -> <build>/structures.json + one .ply per structure (about 25 min)
    python write_oana.py <build> ../../Olympus.Simulation/Resources/anatomy/bp3d-adult-male.oana bp3d-adult-male 1 2026-12-02
    python verify_oana.py <file.oana> ../../Olympus.Simulation/Resources/tissues/tissue-library.json   # independent check

- `classify.py`: tissue class per mesh — curated overrides by name, then IS-A category rules on the ancestor chain, then name
  keywords (`map_structures.py`). All 2,234 meshes map.
- `build_anatomy.py`: merges seam-duplicated vertices (the OBJ files repeat a vertex at every normal seam, so meshes only look
  open), remeshes the 21 that stay open, leaves out exterior hair, and generates:
  - **bone**: the mesh is cortical bone; an inward offset by the cortical thickness is the trabecular core (long bones taper from
    the shaft value over the middle 60 % to the femoral-neck value at the ends);
  - **hollow organs** (stomach, small intestine, colon, bladder): inward offset by the wall thickness = contents;
  - **kidneys**: inward offset by the renal cortex thickness = medulla;
  - **airways**: outward offset of each bronchial lumen by the wall thickness = airway wall;
  - **lungs** (`generate_lungs.py`; the atlas has none): thoracic cavity (inside the rib cage slice by slice, above the
    diaphragm) minus every structure there, minus an 8 mm mediastinal fat layer, split at the midline, the bronchus-connected
    piece on each side;
  - **body fat**: inside the skin (skin surface voxels, 8 mm closing to shut the mouth and nostrils, filled).
  Thicknesses come from `geometry.json`, each with its source.
- `write_oana.py`: simplifies each structure to about one triangle per 12 mm² while keeping it closed and within 2 % of its volume
  (MeshFix as a fallback), drops the six exact duplicates the atlas lists twice, quantises vertices to 16 bits per structure box,
  Brotli-compresses with a SHA-256 (layout in `AnatomyFormat.cs`).
- Overlap priority by tissue (`PRIORITY` in build_anatomy.py): skin 90, teeth 70, airway lumen 61, airway wall 60, nerves 55,
  vessels and heart chambers 50, organs 40 (their contents, white matter, medulla 41; CSF, lens 42), bone 30/31, muscle and
  connective tissue 20/21, lung 10, body fat 0; ties go to the smaller structure.

## Known limits (version 1)

- One man (BodyParts3D); no female, child or other body sizes yet.
- Lungs are generated, not segmented: about 3.3 L, smooth but schematic at the mediastinum; lobes and fissures are not separate.
- The 8 mm closing that makes the body fills about 0.46 L of skin creases (groin, between fingers and toes) with fat.
- Cortical thickness is one value per bone family (tapered for long bones); real thickness varies within each bone.
- Liver segments overlap in the atlas, so a summed liver volume over-counts (about 1.95 L against ICRP's 1.8 kg).
- Kidney medulla is a uniform inner core, not pyramids; the renal sinus is not separate.
- About 25 MB: the atlas's own surface detail (it is already about one triangle per 12 mm²).
