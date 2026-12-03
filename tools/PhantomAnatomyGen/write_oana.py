"""Write the anatomy file (layout: Olympus.Simulation/Phantoms/Anatomy/AnatomyFormat.cs) from build_anatomy.py's output.

    python write_oana.py <build_dir> <out.oana> <key> <version> <generation-date yyyy-MM-dd>

Before writing, every structure is simplified to about one triangle per SIMPLIFY_MM2 of surface (never fewer than MIN_FACES, never
more than it had), keeping it closed (see simplify). The output is deterministic for the same inputs.
"""
import hashlib
import json
import os
import struct
import sys

import brotli
import numpy as np
import trimesh

SIMPLIFY_MM2 = 12.0
MIN_FACES = 300
SOURCE_TAG = ("BodyParts3D 4.0 isa tree (c) The Database Center for Life Science, CC BY 4.0, "
              "https://dbarchive.biosciencedbc.jp/en/bodyparts3d/; generated anatomy by tools/PhantomAnatomyGen")


def dotnet_string(s):
    data = s.encode("utf-8")
    n, out = len(data), bytearray()
    while True:
        b = n & 0x7F
        n >>= 7
        out.append(b | (0x80 if n else 0))
        if not n:
            break
    return bytes(out) + data


def _closed(m):
    return m.is_watertight and m.is_winding_consistent


def simplify(mesh):
    """About one triangle per SIMPLIFY_MM2 of surface, still closed and within 2 % of the volume: try the target, then twice and four
    times as many triangles; failing that, the target repaired by MeshFix (it drops detached fragments of no measurable volume);
    failing that, the full mesh."""
    import fast_simplification
    import pymeshfix
    base = int(np.clip(mesh.area / SIMPLIFY_MM2, MIN_FACES, len(mesh.faces)))
    if base >= len(mesh.faces):
        return mesh
    vol = abs(mesh.volume)

    def ok(m):
        return m is not None and _closed(m) and abs(abs(m.volume) - vol) <= 0.02 * vol

    first = None
    for factor in (1, 2, 4):
        target = base * factor
        if target >= len(mesh.faces):
            break
        v, f = fast_simplification.simplify(mesh.vertices, mesh.faces, target_count=target)
        m = trimesh.Trimesh(v, f, process=True)
        m.merge_vertices()
        if first is None:
            first = (v, f)
        if ok(m):
            return m
    if first is not None:
        fix = pymeshfix.MeshFix(*first)
        fix.repair()
        m = trimesh.Trimesh(fix.points, fix.faces, process=True)
        m.merge_vertices()
        if ok(m):
            return m
    return mesh


def payload_of(structures, build_dir):
    """Payload bytes, triangle count and the structures written. A structure whose mesh is identical to an earlier one is left out
    (BodyParts3D lists a few elements twice: celiac artery, hyoid bone, cricoid cartilage, two hepatic artery branches)."""
    import hashlib
    out = bytearray()
    faces_total = 0
    seen = set()
    written = []
    for s in structures:
        m = trimesh.load(os.path.join(build_dir, s["mesh"]), force="mesh", process=True)
        key = hashlib.sha1(np.round(np.asarray(m.vertices), 3).tobytes() + np.asarray(m.faces).tobytes()).hexdigest()
        if key in seen:
            continue
        seen.add(key)
        written.append(s)
        m.merge_vertices()
        m = simplify(m)
        if m.volume < 0:
            m.invert()
        v = np.asarray(m.vertices, dtype=np.float64)
        f = np.asarray(m.faces, dtype=np.int32)
        faces_total += len(f)
        lo = v.min(0)
        span = v.max(0) - lo
        step = np.where(span > 0, span / 65535.0, 1e-6)
        q = np.round((v - lo) / step).astype(np.uint16)
        out += dotnet_string(s["name"]) + dotnet_string(s["concept"]) + dotnet_string(s["tissue"])
        out += struct.pack("<i", s["priority"]) + dotnet_string(s["madeBy"])
        out += struct.pack("<3d", *lo) + struct.pack("<3d", *step)
        out += struct.pack("<i", len(v)) + q.astype("<u2").tobytes()
        out += struct.pack("<i", len(f)) + f.astype("<i4").tobytes()
    return bytes(out), faces_total, written


def main(build_dir, out_path, key, version, date):
    meta = json.load(open(os.path.join(build_dir, "structures.json"), encoding="utf-8"))
    structures = meta["structures"]
    payload, faces, structures = payload_of(structures, build_dir)
    sha = hashlib.sha256(payload).digest()
    compressed = brotli.compress(payload, quality=11, lgwin=22)
    header = b"OANA" + struct.pack("<H", 1) + struct.pack("<i", len(structures)) + dotnet_string(key) + struct.pack("<i", int(version))
    header += dotnet_string(SOURCE_TAG) + dotnet_string(date) + sha + struct.pack("<ii", len(payload), len(compressed))
    with open(out_path, "wb") as fh:
        fh.write(header + compressed)
    print(f"{len(structures)} structures, {faces} triangles, payload {len(payload)/1e6:.1f} MB, file {(len(header)+len(compressed))/1e6:.1f} MB, "
          f"sha256 {sha.hex().upper()}")


if __name__ == "__main__":
    main(*sys.argv[1:6])
