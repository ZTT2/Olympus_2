"""Build the anatomical phantom's structure list from BodyParts3D 4.0 plus generated anatomy.

    BP3D_DIR=<folder with isa_BP3D_4.0_obj_99/> python build_anatomy.py <out_dir>

Steps (every generated part is a closed mesh; overlaps are resolved by priority, then smaller volume, at imaging time):
 1. Each mapped mesh: merge seam-duplicated vertices; a mesh that is still not closed is remeshed from its voxels.
 2. Exterior hair (head hair, eyebrows, eyelashes, pubic hair) is left out: it is outside the body and close to air.
 3. Hollow organs (stomach, small intestine, colon, urinary bladder): the mesh is the wall; an inward offset by the wall
    thickness is the contents.
 4. Bones: the mesh is cortical bone; an inward offset by the cortical thickness is the trabecular core (its mapped tissue).
 5. Kidneys: an inward offset by the cortex thickness is the medulla.
 6. Airways: an outward offset of each bronchial-tree lumen by the wall thickness is the airway wall.
 7. Lungs and the body filler (fat inside the skin) are generated from voxels (generate_lungs.py, voxels.body_interior).
Geometry parameters (wall and cortical thicknesses) come from geometry.json, each with its source.
Output: <out_dir>/structures.json (name, FMA concept, tissue, priority, generated-by, mesh file) and one .ply per structure.
"""
import csv
import json
import os
import re
import sys

import numpy as np
import trimesh

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from voxels import Grid, load_closed, erode, dilate, mask_to_mesh, body_interior  # noqa: E402
from generate_lungs import voxelise_solid, generate as generate_lungs  # noqa: E402

EXTERIOR_HAIR = re.compile(r"hair of head|eyebrow|eyelash|cilia of eyelid|pubic hair|axillary hair|beard", re.I)
HOLLOW = {"stomach-wall": "stomach-contents", "small-intestine-wall": "small-intestine-contents",
          "colon-wall": "colon-contents", "bladder-wall": "urine"}
HOLLOW_WALL_PARAM = {"stomach-wall": "stomachWallMm", "small-intestine-wall": "smallBowelWallMm",
                     "colon-wall": "colonWallMm", "bladder-wall": "bladderWallEmptyMm"}  # the model's bladder holds ~76 ml
SKULL = re.compile(r"frontal bone|parietal bone|occipital bone|temporal bone|sphenoid|ethmoid|skull|cranial", re.I)
VERTEBRA = re.compile(r"vertebra|sacrum|coccyx|atlas|axis", re.I)
RIB = re.compile(r"\brib\b|sternum|costal", re.I)
PELVIS = re.compile(r"hip bone|ilium|ischium|pubis", re.I)
LONG_BONE = re.compile(r"femur|tibia|fibula|humerus|radius|ulna", re.I)

# Overlap priority by tissue: higher wins where structures overlap; ties go to the smaller structure.
PRIORITY = {
    "adipose": 0, "lung": 10,
    "muscle-skeletal": 20, "tendon": 20, "smooth-muscle": 20, "cartilage-hyaline": 21, "fibrocartilage-disc": 21,
    "mucosa": 21, "vessel-wall": 21,
    "bone-cortical": 30, "bone-trabecular-axial": 31, "bone-trabecular-peripheral": 31, "marrow-red": 32, "marrow-yellow": 32,
    "liver": 40, "spleen": 40, "pancreas": 40, "kidney-cortex": 40, "thyroid": 40, "adrenal": 40, "thymus": 40,
    "salivary-gland": 40, "pituitary": 40, "lymph-node": 40, "breast-glandular": 40, "stomach-wall": 40,
    "small-intestine-wall": 40, "colon-wall": 40, "oesophagus": 40, "bladder-wall": 40, "prostate": 40, "testis": 40,
    "uterus": 40, "ovary": 40, "brain-grey": 40, "cerebellum": 40, "spinal-cord": 40, "eye-sclera": 40,
    "gallbladder-bile": 40, "myocardium": 40,
    "kidney-medulla": 41, "stomach-contents": 41, "small-intestine-contents": 41, "colon-contents": 41, "urine": 41,
    "brain-white": 41, "eye-vitreous": 41,
    "csf": 42, "eye-lens": 42,
    "blood-arterial": 50, "blood-venous": 50, "nerve": 55,
    "airway-wall": 60, "air": 61,
    "tooth-dentin": 70, "tooth-enamel": 71,
    "skin": 90,
}


def local_pitch(mesh, thickness_mm, max_voxels=40e6):
    """A pitch fine enough for the offset (≤ thickness / 2, 0.3 mm at least) but with at most `max_voxels` in the mesh's box."""
    ext = mesh.bounds[1] - mesh.bounds[0] + 4 * max(thickness_mm, 1.0)
    p = float(np.clip(thickness_mm / 2.0, 0.3, 1.0))
    while np.prod(ext / p) > max_voxels:
        p *= 1.25
    return p


def local_solid(mesh, pitch, margin_mm):
    g = Grid(mesh.bounds[0] - margin_mm, mesh.bounds[1] + margin_mm, pitch)
    local, at = voxelise_solid(mesh, g)
    full = g.empty()
    if local is not None:
        full[tuple(slice(a, a + s) for a, s in zip(at, local.shape))] = local
    return full, g


def offset_mesh(mesh, thickness_mm, inward=True, target_faces=None, end_thickness_mm=None):
    """Closed mesh offset inward (core) or outward (shell outer surface) by `thickness_mm`; None when nothing is left.
    With `end_thickness_mm` (long bones), the inward offset tapers from `thickness_mm` over the middle 60 % of the long axis to
    `end_thickness_mm` at both ends (diaphysis to metaphysis/epiphysis)."""
    p = local_pitch(mesh, min(thickness_mm, end_thickness_mm or thickness_mm))
    solid, g = local_solid(mesh, p, margin_mm=thickness_mm + 3 * p)
    if not solid.any():
        return None
    if inward and end_thickness_mm is not None:
        from scipy import ndimage
        d = ndimage.distance_transform_edt(solid, sampling=p)
        pts = np.argwhere(solid)
        centre = pts.mean(0)
        axis = np.linalg.svd(pts - centre, full_matrices=False)[2][0]
        u = (pts - centre) @ axis
        f = np.abs(u) / max(np.abs(u).max(), 1e-9)                    # 0 at mid-shaft, 1 at the ends
        w = np.clip((f - 0.3) / 0.5, 0.0, 1.0)                        # flat over the middle 60 %, then linear to the ends
        t = thickness_mm + (end_thickness_mm - thickness_mm) * w
        out = np.zeros_like(solid)
        out[tuple(pts.T)] = d[tuple(pts.T)] > t
    else:
        out = erode(solid, thickness_mm, p) if inward else dilate(solid, thickness_mm, p)
    if out.sum() < 8:
        return None
    return mask_to_mesh(out, g, smooth_iterations=5, target_faces=target_faces)


def repair(mesh):
    p = local_pitch(mesh, 0.8)
    solid, g = local_solid(mesh, p, margin_mm=3 * p)
    return mask_to_mesh(solid, g, smooth_iterations=5)


CARPAL_TARSAL = re.compile(r"scaphoid|lunate|triquetr|pisiform|trapezi|capitate|hamate|talus|calcane|navicular|cuboid|cuneiform|"
                           r"sesamoid|patella", re.I)


def cortical_mm(name, geo):
    """(thickness, end thickness or None) of the cortical shell of a bone, from geometry.json."""
    v = lambda key: geo["parameters"][key]["valueMm"]  # noqa: E731
    if SKULL.search(name):
        return (v("skullOuterTableMm") + v("skullInnerTableMm")) / 2.0, None
    if VERTEBRA.search(name):
        return v("vertebralBodyCorticalShellMm"), None
    if RIB.search(name):
        return v("ribCorticalMm"), None
    if PELVIS.search(name):
        return v("iliacCorticalMm"), None
    if re.search(r"mandible", name, re.I):
        return v("mandibleCorticalMm"), None
    if re.search(r"femur", name, re.I):
        return v("femoralShaftCorticalMm"), v("femoralNeckCorticalMm")
    if re.search(r"tibia", name, re.I):
        return v("tibialShaftCorticalMm"), v("femoralNeckCorticalMm")
    if re.search(r"humerus|radius|ulna|fibula", name, re.I):
        return v("humeralShaftCorticalMm"), v("femoralNeckCorticalMm")
    if CARPAL_TARSAL.search(name):
        return v("smallBoneCarpalTarsalCorticalMm"), None
    return v("smallBoneTubularCorticalMm"), None


def build(bp3d_dir, out_dir):
    meshdir = os.path.join(bp3d_dir, "isa_BP3D_4.0_obj_99")
    rows = list(csv.DictReader(open(os.path.join(HERE, "mesh_map.csv"), encoding="utf-8")))
    geo = json.load(open(os.path.join(HERE, "geometry.json"), encoding="utf-8"))
    os.makedirs(out_dir, exist_ok=True)
    structures = []

    def add(name, concept, tissue, mesh, made_by, source_file=""):
        fn = f"{len(structures):04d}.ply"
        mesh.export(os.path.join(out_dir, fn))
        structures.append({"name": name, "concept": concept, "tissue": tissue, "priority": PRIORITY[tissue],
                           "madeBy": made_by, "sourceFile": source_file, "mesh": fn,
                           "volumeMl": round(abs(mesh.volume) / 1000.0, 3), "faces": int(len(mesh.faces))})

    skipped = []
    for i, r in enumerate(rows):
        if EXTERIOR_HAIR.search(r["name"]):
            skipped.append(r["name"])
            continue
        m = load_closed(os.path.join(meshdir, r["file"]))
        made = "bodyparts3d"
        if not (m.is_watertight and m.is_winding_consistent):
            m = repair(m)
            made = "bodyparts3d, remeshed"
        tissue = r["tissue"]
        if tissue.startswith("bone-trabecular"):
            t, t_end = cortical_mm(r["name"], geo)
            add(r["name"], r["concept"], "bone-cortical", m, made, r["file"])
            core = offset_mesh(m, t, end_thickness_mm=t_end)
            how = f"inward offset {t} mm" + (f", tapering to {t_end} mm at the ends" if t_end else "")
            if core is not None:
                add(r["name"] + " (trabecular core)", r["concept"], tissue, core, how, r["file"])
            continue
        add(r["name"], r["concept"], tissue, m, made, r["file"])
        if tissue in HOLLOW:
            t = geo["parameters"][HOLLOW_WALL_PARAM[tissue]]["valueMm"]
            core = offset_mesh(m, t)
            if core is not None:
                add(r["name"] + " (contents)", r["concept"], HOLLOW[tissue], core, f"inward offset {t} mm", r["file"])
        if tissue == "kidney-cortex":
            t = geo["parameters"]["renalCortexThicknessMm"]["valueMm"]
            core = offset_mesh(m, t)
            if core is not None:
                add(r["name"] + " (medulla)", r["concept"], "kidney-medulla", core, f"inward offset {t} mm", r["file"])
        if tissue == "air" and re.search(r"bronch|trachea|segmental", r["name"] + r["ancestors"], re.I):
            t = geo["parameters"]["trachealWallMm" if re.search("trachea", r["name"], re.I) else
                                  "mainBronchusWallMm" if re.search("main bronchus", r["name"], re.I) else
                                  "segmentalBronchusWallMm"]["valueMm"]
            shell = offset_mesh(m, t, inward=False)
            if shell is not None:
                add(r["name"] + " (wall)", r["concept"], "airway-wall", shell, f"outward offset {t} mm", r["file"])
        if i % 100 == 0:
            print(f"{i}/{len(rows)} meshes, {len(structures)} structures", flush=True)

    skin = load_closed(os.path.join(meshdir, next(r["file"] for r in rows if r["name"] == "Skin")))
    g = Grid(skin.bounds[0] - 20, skin.bounds[1] + 20, 2.0)
    body = body_interior(skin, g)
    add("Body (fat between structures)", "", "adipose", mask_to_mesh(body, g, 10, target_faces=300_000), "generated: inside skin")
    for name, lung in generate_lungs(meshdir, os.path.join(HERE, "mesh_map.csv"), body, g).items():
        add(name, "FMA7333" if name == "Right lung" else "FMA7334", "lung", mask_to_mesh(lung, g, 10, target_faces=150_000),
            "generated: thoracic cavity minus mediastinum")

    with open(os.path.join(out_dir, "structures.json"), "w", encoding="utf-8") as f:
        json.dump({"source": "BodyParts3D 4.0 (CC BY 4.0) + generated", "skippedExteriorHair": skipped,
                   "structures": structures}, f, indent=1)
    print(f"{len(structures)} structures, {sum(s['faces'] for s in structures)} triangles; skipped {len(skipped)} hair meshes")


if __name__ == "__main__":
    build(os.environ.get("BP3D_DIR", "."), sys.argv[1])
