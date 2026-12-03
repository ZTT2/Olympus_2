"""Independent reader of an anatomy file: checks closure (each directed edge once, its reverse once), volumes and tissue keys."""
import hashlib
import json
import struct
import sys
import brotli
import numpy as np


def read_string(b, i):
    n, shift = 0, 0
    while True:
        c = b[i]; i += 1
        n |= (c & 0x7F) << shift; shift += 7
        if not c & 0x80:
            break
    return b[i:i + n].decode("utf-8"), i + n


def read(path):
    b = open(path, "rb").read()
    assert b[:4] == b"OANA"
    (ver,), (count,) = struct.unpack_from("<H", b, 4), struct.unpack_from("<i", b, 6)
    i = 10
    key, i = read_string(b, i); (pver,) = struct.unpack_from("<i", b, i); i += 4
    src, i = read_string(b, i); date, i = read_string(b, i)
    sha = b[i:i + 32]; i += 32
    plen, clen = struct.unpack_from("<ii", b, i); i += 8
    p = brotli.decompress(b[i:i + clen]); assert len(p) == plen and hashlib.sha256(p).digest() == sha
    out, j = [], 0
    for _ in range(count):
        name, j = read_string(p, j); concept, j = read_string(p, j); tissue, j = read_string(p, j)
        (prio,) = struct.unpack_from("<i", p, j); j += 4
        made, j = read_string(p, j)
        lo = np.array(struct.unpack_from("<3d", p, j)); j += 24
        st = np.array(struct.unpack_from("<3d", p, j)); j += 24
        (n,) = struct.unpack_from("<i", p, j); j += 4
        q = np.frombuffer(p, "<u2", 3 * n, j).reshape(n, 3); j += 6 * n
        v = lo + q * st
        (m,) = struct.unpack_from("<i", p, j); j += 4
        f = np.frombuffer(p, "<i4", 3 * m, j).reshape(m, 3); j += 12 * m
        out.append(dict(name=name, concept=concept, tissue=tissue, priority=prio, madeBy=made, v=v, f=f))
    assert j == len(p)
    return key, pver, src, date, out


def closed(f):
    e = np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]])
    codes = e[:, 0].astype(np.int64) * (1 << 32) + e[:, 1]
    u, c = np.unique(codes, return_counts=True)
    if (c != 1).any():
        return False
    rev = e[:, 1].astype(np.int64) * (1 << 32) + e[:, 0]
    return np.isin(rev, u).all()


def volume_ml(v, f):
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    return np.einsum("ij,ij->i", a, np.cross(b, c)).sum() / 6.0 / 1000.0


if __name__ == "__main__":
    key, ver, src, date, S = read(sys.argv[1])
    lib = json.load(open(sys.argv[2], encoding="utf-8"))
    dens = {t["key"]: t["densityGPerCm3"]["value"] for t in lib["tissues"]}
    bad = [s["name"] for s in S if not closed(s["f"]) or volume_ml(s["v"], s["f"]) <= 0]
    unknown = [s["tissue"] for s in S if s["tissue"] not in dens]
    print(f"{key}@{ver}, {len(S)} structures; not closed or inside-out: {len(bad)} {bad[:8]}; unknown tissues: {sorted(set(unknown))}")
    vol = {}
    for s in S:
        vol[s["tissue"]] = vol.get(s["tissue"], 0) + volume_ml(s["v"], s["f"])
    body = sum(volume_ml(s["v"], s["f"]) for s in S if s["name"].startswith("Body"))
    lungs = {s["name"]: round(volume_ml(s["v"], s["f"])) for s in S if s["tissue"] == "lung"}
    print("body", round(body), "ml; lungs", lungs)
    for t, ref in (("liver", 1800), ("spleen", 150), ("pancreas", 140), ("kidney-cortex", None), ("kidney-medulla", None),
                   ("brain-grey", None), ("brain-white", None), ("myocardium", 330), ("bone-cortical", None), ("muscle-skeletal", 29000)):
        g = vol.get(t, 0) * dens[t]
        print(f"  {t:18s} {vol.get(t, 0):9.0f} ml {g:9.0f} g" + (f"  (ICRP 89: {ref} g, ratio {g / ref:.2f})" if ref else ""))
