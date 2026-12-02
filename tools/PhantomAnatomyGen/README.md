# PhantomAnatomyGen

Maps the BodyParts3D 4.0 meshes (2,234 OBJ files, "isa" tree, 99 % polygon reduction) to tissue classes of the tissue library.

Source data (not in the repo): https://dbarchive.biosciencedbc.jp/en/bodyparts3d/download.html —
`isa_BP3D_4.0_obj_99.zip`, `isa_parts_list_e.txt`, `isa_inclusion_relation_list.txt`, `isa_element_parts.txt`.
Licence: CC BY 4.0. Credit: "BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International".

Run: `BP3D_DIR=<folder with the lists and the unzipped isa_BP3D_4.0_obj_99/> python mesh_index.py` → `mesh_map.csv`
(file, FMA concept, name, tissue, why, bounds, vertex and face counts, nearest IS-A ancestors).

Classification (`classify.py`): curated overrides by name, then IS-A category rules on the ancestor chain (muscle organ, bone organ,
arterial tree …), then name keywords (`map_structures.py`). All 2,234 meshes map; none are left unmapped.

Known gaps for phase 2 (the anatomy is not complete as meshes):
- No lung meshes: lungs are generated from the thoracic cavity around the bronchial tree.
- Bones are whole-bone surfaces: cortical shell and trabecular/marrow core are made by erosion.
- Bronchial-tree meshes are lumens (air); airway walls are added as a shell.
- Kidney medulla and the space between structures (fat) are generated.
