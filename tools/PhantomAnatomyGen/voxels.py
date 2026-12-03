"""Voxel helpers for the anatomy build: put closed meshes into a shared grid, and turn a mask back into a closed mesh."""
import numpy as np
import trimesh
from scipy import ndimage
from skimage import measure


class Grid:
    """An axis-aligned grid (origin = centre of voxel [0,0,0], in mm) with isotropic pitch."""

    def __init__(self, lo, hi, pitch):
        self.pitch = float(pitch)
        self.origin = np.floor(np.asarray(lo, float) / pitch) * pitch
        self.shape = tuple(int(n) for n in np.ceil((np.asarray(hi, float) - self.origin) / pitch).astype(int) + 1)

    def empty(self, dtype=bool):
        return np.zeros(self.shape, dtype=dtype)

    def coords(self, axis):
        return self.origin[axis] + self.pitch * np.arange(self.shape[axis])

    def index_of(self, point_mm):
        return np.round((np.asarray(point_mm, float) - self.origin) / self.pitch).astype(int)


def load_closed(path):
    """Load an OBJ and merge its seam-duplicated vertices (BodyParts3D splits vertices at every normal seam)."""
    m = trimesh.load(path, force="mesh", process=True)
    m.merge_vertices()
    return m


def rasterise(mesh, grid, out=None):
    """Solid voxels of a closed mesh in `grid` (inside = winding-parity of +x rays through voxel centres, slice by slice)."""
    mask = out if out is not None else grid.empty()
    lo = np.maximum(grid.index_of(mesh.bounds[0]) - 1, 0)
    hi = np.minimum(grid.index_of(mesh.bounds[1]) + 2, np.array(grid.shape))
    if np.any(hi <= lo):
        return mask
    ys, zs = grid.coords(1)[lo[1]:hi[1]], grid.coords(2)[lo[2]:hi[2]]
    yy, zz = np.meshgrid(ys, zs, indexing="ij")
    origins = np.column_stack([np.full(yy.size, grid.origin[0] - grid.pitch), yy.ravel(), zz.ravel()])
    dirs = np.tile([1.0, 0.0, 0.0], (len(origins), 1))
    locs, ray_idx, _ = mesh.ray.intersects_location(origins, dirs, multiple_hits=True)
    if len(ray_idx) == 0:
        return mask
    xs = grid.coords(0)
    order = np.lexsort((locs[:, 0], ray_idx))
    ray_idx, hx = ray_idx[order], locs[order, 0]
    for r in np.unique(ray_idx):
        x = np.unique(np.round(hx[ray_idx == r], 6))
        if len(x) < 2:
            continue
        j, k = divmod(int(r), len(zs))
        for a, b in zip(x[0::2], x[1::2]):
            i0, i1 = np.searchsorted(xs, a), np.searchsorted(xs, b)
            mask[i0:i1, lo[1] + j, lo[2] + k] = True
    return mask


def ball(radius_mm, pitch):
    r = max(1, int(round(radius_mm / pitch)))
    z, y, x = np.ogrid[-r:r + 1, -r:r + 1, -r:r + 1]
    return (x * x + y * y + z * z) <= r * r


def erode(mask, thickness_mm, pitch):
    """Inward offset by `thickness_mm` (exact Euclidean distance, so thin plates vanish cleanly)."""
    if thickness_mm <= 0:
        return mask.copy()
    d = ndimage.distance_transform_edt(mask, sampling=pitch)
    return d > thickness_mm


def dilate(mask, thickness_mm, pitch):
    d = ndimage.distance_transform_edt(~mask, sampling=pitch)
    return d <= thickness_mm


def mask_to_mesh(mask, grid, smooth_iterations=10, target_faces=None):
    """Closed triangle mesh of a voxel mask (marching cubes on a padded, lightly smoothed field), in mm."""
    if not mask.any():
        return None
    padded = np.pad(mask, 1).astype(np.float32)
    field = ndimage.gaussian_filter(padded, 0.6)
    verts, faces, _, _ = measure.marching_cubes(field, 0.5)
    verts = (verts - 1.0) * grid.pitch + grid.origin
    m = trimesh.Trimesh(verts, faces, process=True)
    if smooth_iterations:
        trimesh.smoothing.filter_taubin(m, iterations=smooth_iterations)
    if target_faces and len(m.faces) > target_faces:
        import fast_simplification
        v, f = fast_simplification.simplify(m.vertices, m.faces, target_count=target_faces)
        m = trimesh.Trimesh(v, f, process=True)
    m.fix_normals()
    return m


def surface_voxels(mesh, grid, chunk=20000):
    """Every grid voxel the surface passes through: triangles are subdivided (in chunks, to bound memory) until no edge is
    longer than half the pitch, and every resulting vertex marks its voxel. Deterministic and gap-free."""
    mask = grid.empty()
    faces = mesh.faces
    for start in range(0, len(faces), chunk):
        v, f = trimesh.remesh.subdivide_to_size(mesh.vertices, faces[start:start + chunk], max_edge=grid.pitch / 2.0)
        idx = grid.index_of(v)
        keep = np.all((idx >= 0) & (idx < np.array(grid.shape)), axis=1)
        mask[tuple(idx[keep].T)] = True
    return mask


def body_interior(skin_mesh, grid, close_mm=8.0):
    """Solid body inside the skin: surface voxels, closed by `close_mm` (shuts the mouth, nostrils and other openings), filled."""
    surf = surface_voxels(skin_mesh, grid)
    closed = ndimage.binary_closing(surf, structure=ball(close_mm, grid.pitch), border_value=0)
    return ndimage.binary_fill_holes(closed)
