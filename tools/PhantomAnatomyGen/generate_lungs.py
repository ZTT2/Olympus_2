"""Generate left and right lung volumes, which BodyParts3D 4.0 does not have as meshes.

Lung = thoracic cavity (inside the body, inside the rib cage slice by slice, above the diaphragm)
       minus every structure already modelled there (dilated 1 mm)
       minus a mediastinal fat layer (8 mm) around the heart, great vessels, trachea, oesophagus and thymus,
       keeping the free-space components that contain the segmental bronchial tree.
The lungs' own vessels and airways stay inside the lung region (they win by priority at imaging time).
"""
import csv
import os
import re
import numpy as np
from scipy import ndimage
from scipy.spatial import ConvexHull, Delaunay

from voxels import Grid, load_closed, dilate

MEDIASTINAL = re.compile(r"heart|atrium|ventricle|aorta|aortic arch|pulmonary trunk|superior vena cava|inferior vena cava|"
                         r"brachiocephalic|trachea|main bronchus|esophagus|oesophagus|thymus|pericardi|azygos", re.I)
RIB_CAGE = re.compile(r"\brib\b|sternum|manubrium|xiphoid|thoracic vertebra|costal cartilage|intercostal", re.I)


def parse_bounds(text):
    nums = [float(x) for x in re.findall(r"-?\d+(?:\.\d+)?", text)]
    return np.array(nums[:3]), np.array(nums[3:6])


def voxelise_solid(mesh, grid):
    """Solid voxels of a closed mesh: gap-free surface voxels, then holes filled inside the mesh's own box. Returns (local mask,
    index of its first voxel in `grid`), or (None, None) outside the grid."""
    import trimesh
    lo = np.maximum(grid.index_of(mesh.bounds[0]) - 1, 0)
    hi = np.minimum(grid.index_of(mesh.bounds[1]) + 2, np.array(grid.shape))
    if np.any(hi <= lo):
        return None, None
    local = np.zeros(hi - lo, bool)
    for start in range(0, len(mesh.faces), 20000):
        v, _ = trimesh.remesh.subdivide_to_size(mesh.vertices, mesh.faces[start:start + 20000], max_edge=grid.pitch / 2.0)
        idx = grid.index_of(v) - lo
        keep = np.all((idx >= 0) & (idx < local.shape), axis=1)
        local[tuple(idx[keep].T)] = True
    return ndimage.binary_fill_holes(local), lo


def paste(mask, local, lo):
    sl = tuple(slice(a, a + s) for a, s in zip(lo, local.shape))
    mask[sl] |= local


def generate(meshdir, mesh_map_csv, body, grid):
    rows = list(csv.DictReader(open(mesh_map_csv, encoding="utf-8")))
    diaphragm = next(r for r in rows if r["name"] == "Diaphragm")
    d_lo, d_hi = parse_bounds(diaphragm["bounds"])
    ribs = [r for r in rows if RIB_CAGE.search(r["name"]) and r["tissue"].startswith("bone")]
    rib_hi = max(parse_bounds(r["bounds"])[1][2] for r in ribs)
    z_lo, z_hi = d_lo[2], rib_hi + 40.0
    kz0, kz1 = grid.index_of([0, 0, z_lo])[2], grid.index_of([0, 0, z_hi])[2]

    occupied = grid.empty()
    cage = grid.empty()
    mediastinal = grid.empty()
    bronchi = grid.empty()
    diaph = grid.empty()
    for r in rows:
        lo, hi = parse_bounds(r["bounds"])
        if hi[2] < z_lo or lo[2] > z_hi or r["tissue"] == "skin":
            continue
        mesh = load_closed(os.path.join(meshdir, r["file"]))
        local, at = voxelise_solid(mesh, grid)
        if local is None:
            continue
        is_bronchus = r["tissue"] == "air" and re.search(r"bronch|segmental", r["name"] + r["ancestors"], re.I)
        if is_bronchus and not re.search(r"main bronchus|trachea", r["name"], re.I):
            paste(bronchi, local, at)      # intrapulmonary airways: seeds, and part of the lung region
            continue
        if r["tissue"] in ("blood-arterial", "blood-venous") and re.search(r"pulmonary|lobar|segmental", r["name"], re.I) \
                and not MEDIASTINAL.search(r["name"]):
            continue                       # intrapulmonary vessels belong inside the lung region
        paste(occupied, local, at)
        if r is diaphragm:
            paste(diaph, local, at)
        if RIB_CAGE.search(r["name"]) and r["tissue"].startswith("bone"):
            paste(cage, local, at)
        if MEDIASTINAL.search(r["name"]) or r["tissue"] in ("myocardium",):
            paste(mediastinal, local, at)

    # inside the rib cage, slice by slice (2D convex hull of the cage's voxels)
    inside = grid.empty()
    for k in range(kz0, kz1 + 1):
        pts = np.argwhere(cage[:, :, k])
        if len(pts) < 10:
            continue
        try:
            hull = Delaunay(pts[ConvexHull(pts).vertices])
        except Exception:
            continue
        ii, jj = np.nonzero(np.ones(cage.shape[:2], bool))
        inside[:, :, k] = (hull.find_simplex(np.column_stack([ii, jj])) >= 0).reshape(cage.shape[:2])

    # above the diaphragm: per (x, y) column, above the diaphragm's highest voxel; below z_lo nothing
    top = np.where(diaph.any(2), diaph.shape[2] - 1 - np.argmax(diaph[:, :, ::-1], axis=2), kz0)
    above = np.arange(grid.shape[2])[None, None, :] > top[:, :, None]

    free = body & inside & above & ~dilate(occupied, 1.0, grid.pitch)
    free |= bronchi & inside
    mediastinum = dilate(mediastinal, 8.0, grid.pitch)
    lung = free & ~(mediastinum & ~bronchi)
    lung = ndimage.binary_opening(lung, iterations=1)

    lab, n = ndimage.label(lung)
    seeds = np.unique(lab[bronchi & (lab > 0)])
    seeded = np.isin(lab, seeds[seeds > 0])
    # The two lungs can touch in front of the heart; split at the patient's midline (x = 0; right is negative x), then keep the
    # largest bronchus-connected piece on each side.
    xs = grid.coords(0)[:, None, None]
    out = {}
    for name, side in (("Right lung", xs < 0), ("Left lung", xs >= 0)):
        part = seeded & side
        lab2, n2 = ndimage.label(part)
        if n2 == 0:
            continue
        sizes = ndimage.sum(part, lab2, range(1, n2 + 1))
        out[name] = ndimage.binary_fill_holes(lab2 == (int(np.argmax(sizes)) + 1))
    return out
