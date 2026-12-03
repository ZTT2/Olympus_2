"""Index BodyParts3D 4.0 OBJ meshes and classify each to a tissue key via its own name, then its IS-A ancestors."""
import csv, glob, os, re, sys, json, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from map_structures import COMPILED
import classify as C

SRC = os.environ.get('BP3D_DIR', '.')  # folder with the BodyParts3D 4.0 lists (isa_*.txt) and the unzipped OBJ folder
parents = collections.defaultdict(list)
names = {}
with open(f'{SRC}/isa_inclusion_relation_list.txt', encoding='utf-8') as f:
    r = csv.reader(f, delimiter='\t'); next(r)
    for pid, pn, cid, cn in r:
        parents[cid].append(pid); names[pid] = pn; names[cid] = cn

def ancestors(cid):
    seen, out, frontier = set(), [], [cid]
    while frontier:   # breadth first: nearest ancestors first
        nxt = []
        for c in frontier:
            for p in parents.get(c, []):
                if p not in seen:
                    seen.add(p); out.append(p); nxt.append(p)
        frontier = nxt
    return out

def classify(chain_names):
    for n in chain_names:
        for rx, key in COMPILED:
            if rx.search(n):
                return key, n
    return 'UNMAPPED', ''

elem = collections.defaultdict(list); count = collections.Counter()
with open(f'{SRC}/isa_element_parts.txt', encoding='utf-8') as f:
    rr = csv.reader(f, delimiter='\t'); next(rr)
    for cid_, n_, fj in rr:
        elem[fj].append((cid_, n_)); count[cid_] += 1
rows = []
for path in sorted(glob.glob(os.path.join(SRC, 'isa_BP3D_4.0_obj_99', '*.obj'))):
    meta = {}
    nv = nf = 0
    with open(path, encoding='utf-8', errors='replace') as f:
        for line in f:
            if line.startswith('# ') and ':' in line and not line.startswith('# http'):
                k, v = line[2:].split(':', 1); meta[k.strip()] = v.strip()
            elif line.startswith('v '): nv += 1
            elif line.startswith('f '): nf += 1
    cid = meta.get('Concept ID', ''); name = meta.get('English name', '')
    if not name:
        fj = os.path.basename(path)[:-4]
        cands = sorted(elem.get(fj, []), key=lambda c: count[c[0]])
        if cands: cid, name = cands[0]
    chain = [name] + [names.get(a, '') for a in ancestors(cid)]
    tissue, why = C.classify(chain, COMPILED)
    rows.append(dict(file=os.path.basename(path), concept=cid, name=name, tissue=tissue, matched_on=why,
                     bounds=meta.get('Bounds(mm)', ''), volume_cm3=meta.get('Volume(cm3)', ''), vertices=nv, faces=nf, ancestors=' > '.join(chain[1:6])))
with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'mesh_map.csv'), 'w', newline='', encoding='utf-8') as f:
    w = csv.DictWriter(f, fieldnames=list(rows[0])); w.writeheader(); w.writerows(rows)
c = collections.Counter(r['tissue'] for r in rows)
print(len(rows), 'meshes;', sum(r['faces'] for r in rows), 'triangles')
print(c.most_common())
for r in [r for r in rows if r['tissue']=='UNMAPPED'][:40]: print('  U:', r['name'], '|', r['ancestors'][:120])
