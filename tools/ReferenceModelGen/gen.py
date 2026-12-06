"""Builds ReferenceModels/built-in-models.json, the built-in reference models (architecture.md D118).

Source: the 'Reference models' sheet of
reports/imaging-equipment-reference/reference-model-characteristics-review.xlsx.

  Keep, Verify -> a model as listed (Verify rows say so in Notes)
  Rename       -> a model under the new name; the listed name becomes an Other name
  Merge        -> no model; the name becomes an Other name of the target row
  Remove       -> left out

Specification values come from reports/imaging-equipment-reference/specifications/<group>.json (one
file per modality group: values that passed the three-pass check, with their evidence), keyed by
"<make>|<model>". A model's Specification source then names those documents after the model-list source.

Run from the repository root:  python tools/ReferenceModelGen/gen.py
Needs openpyxl. Output is sorted and stable, so re-running on the same inputs changes nothing.
Raise CATALOGUE_VERSION whenever the output changes: the app adds models whose "since" is newer than the
version a database last had and fills blank fields of the built-in models it has (architecture.md D118).

Since catalogue version 8 the catalogue is also edited outside this script (hand-added models; researched values by
tools/ReferenceModelGen/apply-research.mjs). The script refuses to run while the catalogue is newer than
CATALOGUE_VERSION, so those additions are never dropped (see refuse_newer_catalogue).
"""
import json, re, sys
from pathlib import Path
import openpyxl

CATALOGUE_VERSION = 7
# Version 1 added every model in the list; a model added later gets the version that first lists it.
FIRST_VERSION = 1
ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "reports/imaging-equipment-reference/reference-model-characteristics-review.xlsx"
OUTPUT = ROOT / "ReferenceModels/built-in-models.json"
SPECS = ROOT / "reports/imaging-equipment-reference/specifications"

GROUPS = {
    "X-Ray (Room)": "X-Ray", "X-Ray (Portable)": "X-Ray",
    "Fluoroscopy (Room)": "Fluoroscopy", "Fluoroscopy (C-Arm)": "Fluoroscopy",
    "Fluoroscopy (Mini C-Arm)": "Fluoroscopy", "Fluoroscopy (Cath Lab)": "Fluoroscopy",
    "CT": "CT", "MRI": "MRI", "Ultrasound": "Ultrasound",
    "Mammography (Room)": "Mammography", "Mammography (Stereotactic)": "Mammography",
    "Mammography (Monitor)": "Mammography",
    "Nuclear Medicine (Gamma Camera)": "Nuclear Medicine", "Nuclear Medicine (PET)": "Nuclear Medicine",
}


PROSE = re.compile(r"\b(is|per|not|page|says|split|wording|predicate|older|existing|mapped|name|edition not|available)\b",
                   re.IGNORECASE)


def clean(s):
    return re.sub(r"\s+", " ", str(s or "")).strip()


def aliases_in(note):
    """Names after 'Alias:' in a review note, up to the end of that sentence; parentheses dropped."""
    found = []
    for m in re.finditer(r"\bAlias(?:es)?:\s*(.+?)(?:\.\s|\.$|$)", note or ""):
        for part in re.split(r"[;,]", m.group(1)):
            name = clean(re.sub(r"\([^)]*\)", "", part))
            # Review prose that follows an alias ("not split", "per K133657", "page says …") is not a name.
            if name and len(name) <= 40 and not PROSE.search(name) and "(" not in part.replace("(", "", 1) \
                    and part.count("(") == part.count(")"):
                found.append(name)
    return found


def refuse_newer_catalogue():
    """Stops when the catalogue is newer than this script's output.

    Catalogue version 8 added 16 models by hand (Dental, Bone Densitometry, X-Ray Cabinet; source ids OLY-8-nn) and
    version 9 added researched values with tools/ReferenceModelGen/apply-research.mjs. Neither is in the workbook or in
    specifications/*.json, so a re-run would drop them. Edit the catalogue with apply-research.mjs instead, or bring
    those additions into this script's inputs first and then raise CATALOGUE_VERSION above the catalogue's version.
    """
    if not OUTPUT.exists():
        return
    current = json.load(open(OUTPUT, encoding="utf-8")).get("version", 0)
    if current > CATALOGUE_VERSION:
        sys.exit(f"{OUTPUT.relative_to(ROOT)} is version {current}, newer than this script's version "
                 f"{CATALOGUE_VERSION}: a re-run would drop the models and values added after version "
                 f"{CATALOGUE_VERSION}. Nothing written. Use tools/ReferenceModelGen/apply-research.mjs.")


def main():
    refuse_newer_catalogue()
    ws = openpyxl.load_workbook(SOURCE, read_only=True)["Reference models"]
    rows = [r for r in ws.iter_rows(min_row=2, values_only=True) if r[0]]
    by_id = {r[0]: r for r in rows}

    def target_of(rid, seen=()):
        r = by_id[rid]
        if r[6] != "Merge":
            return rid
        m = re.search(r"IM-\d+", r[7] or "")
        if not m or m.group(0) in seen:
            sys.exit(f"{rid}: merge target not found in '{r[7]}'")
        return target_of(m.group(0), seen + (rid,))

    models, problems = {}, []
    for r in rows:
        rid, make, model, unit_type, equip, _, verdict, action, note, _, _, title, url = r[:13]
        if verdict not in ("Keep", "Rename", "Verify"):
            continue
        if unit_type not in GROUPS:
            problems.append(f"{rid}: unknown unit modality {unit_type!r}")
            continue
        name, aliases = clean(model), aliases_in(note)
        if verdict == "Rename":
            m = re.match(r"(?:Rename )?to (.+)", clean(action))
            if not m:
                problems.append(f"{rid}: Rename without a new name")
                continue
            aliases.insert(0, name)
            name = m.group(1).strip()
        notes = clean(equip)
        if verdict == "Verify":
            notes = (notes + ". " if notes else "") + "Name not yet confirmed on a real unit."
        spec = " — ".join(x for x in (clean(title), clean(url)) if x)
        models[rid] = {"modality": GROUPS[unit_type], "unitType": unit_type, "make": clean(make),
                       "model": name, "notes": notes or None, "aliases": aliases, "specSource": spec or None}

    for r in rows:
        if r[6] == "Merge":
            t = target_of(r[0])
            if t in models:
                models[t]["aliases"].append(clean(r[2]))
            else:
                problems.append(f"{r[0]}: merge target {t} is not imported")

    specs = {}
    for f in sorted(SPECS.glob("*.json")) if SPECS.exists() else []:
        for key, entry in json.load(open(f, encoding="utf-8"))["models"].items():
            specs[key.lower()] = entry

    seen, out = {}, []
    for rid, m in models.items():
        key = (m["modality"].lower(), m["make"].lower(), m["model"].lower())
        if key in seen:
            problems.append(f"{rid}: duplicate of {seen[key]} ({m['make']} {m['model']}); dropped")
            continue
        seen[key] = rid
        own = m["model"].lower()
        m["aliases"] = sorted({a for a in m["aliases"] if a.lower() != own}, key=str.lower)
        m["source"] = rid
        m["since"] = FIRST_VERSION
        spec = specs.pop(f"{m['make']}|{m['model']}".lower(), None)
        if spec and spec.get("values"):
            m["values"] = dict(sorted(spec["values"].items()))
            docs = "; ".join(spec.get("sources", []))
            if docs:
                # The v1 text names only the model list; it is replaced while nobody has changed it.
                m["replaces"] = {"specSource": m["specSource"]} if m["specSource"] else {}
                m["specSource"] = f"Model: {m['specSource']}. Specifications (checked three times): {docs}" \
                    if m["specSource"] else f"Specifications (checked three times): {docs}"
        out.append(m)
    for key in specs:
        problems.append(f"specifications for {key} match no model in the list")
    out.sort(key=lambda m: (m["modality"], m["make"].lower(), m["model"].lower()))

    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    doc = {"version": CATALOGUE_VERSION,
           "source": "reports/imaging-equipment-reference/reference-model-characteristics-review.xlsx",
           "models": out}
    with open(OUTPUT, "w", encoding="utf-8", newline="\r\n") as f:
        json.dump(doc, f, ensure_ascii=False, indent=1)
        f.write("\n")
    for p in problems:
        print("note:", p)
    print(f"{len(out)} models written to {OUTPUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
