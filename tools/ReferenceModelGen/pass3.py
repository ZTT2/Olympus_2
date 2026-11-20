"""Pass 3 of the specification pipeline: merge the research (pass 1) and verification (pass 2) files.

Usage (repo root):  python tools/ReferenceModelGen/pass3.py <scratch slug> <output name>
  e.g. python tools/ReferenceModelGen/pass3.py Nuclear-Medicine-Gamma-Camera-Nuclear-Medicine-PET NuclearMedicine

Reads  "Claude outputs/spec-research/<slug>/": fields.json, models.json, pass1/*.json, pass2/*.json
  pass1: {key: {field: {value, source, locator, quote}}}
  pass2: {key: {field: {verdict: confirmed|corrected|rejected, value?, source?, locator?, quote?}}}
Writes reports/imaging-equipment-reference/specifications/<output name>.json  ({"models": {key: {values, sources}}}),
merging into an existing file of that name (so unit types of one group can be added in turns).

A value is kept only when pass 2 confirmed it (pass-1 value) or corrected it (pass-2 value, which must carry a
source and quote), and it passes the field's own format rules (Number parses and is > 0 unless the field allows 0,
Choice / YesNo is one of the options, List items are numbers or among the choices, Text is non-empty).
Everything else is dropped and counted in the printed summary.
"""
import json, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPECS = ROOT / "reports/imaging-equipment-reference/specifications"


def load_dir(d):
    merged = {}
    for f in sorted(d.glob("*.json")):
        for key, fields in json.load(open(f, encoding="utf-8")).items():
            merged.setdefault(key, {}).update(fields)
    return merged


def number(text):
    try:
        return float(str(text).strip().replace(",", "."))
    except ValueError:
        return None


def check(field, value):
    """Returns an error text or None, mirroring ReferenceModelSchema.Validate plus basic sanity."""
    value = str(value).strip()
    if not value:
        return "empty"
    kind = field["kind"]
    if kind == "Number":
        n = number(value)
        if n is None:
            return "not a number"
        if n <= 0:
            return "not positive"
    elif kind in ("Choice", "YesNo"):
        options = ["Yes", "No"] if kind == "YesNo" else field.get("choices", [])
        if value not in options:
            return f"not one of {options}"
    elif kind == "List":
        items = [i.strip() for i in value.replace("\n", ";").split(";") if i.strip()]
        if not items:
            return "empty list"
        if field.get("numericItems") and any(number(i) is None for i in items):
            return "list item not a number"
        if field.get("choices") and any(i not in field["choices"] for i in items):
            return "list item not among the choices"
    return None


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    slug, name = sys.argv[1:]
    work = ROOT / "Claude outputs/spec-research" / slug
    fields = json.load(open(work / "fields.json", encoding="utf-8"))
    models = {m["key"]: m for m in json.load(open(work / "models.json", encoding="utf-8"))}
    p1, p2 = load_dir(work / "pass1"), load_dir(work / "pass2")

    out_path = SPECS / f"{name}.json"
    doc = json.load(open(out_path, encoding="utf-8")) if out_path.exists() else {"models": {}}
    stats = {"proposed": 0, "kept": 0, "corrected": 0, "rejected": 0, "unverified": 0, "invalid": 0, "unknown": 0}
    notes = []
    for key, claims in sorted(p1.items()):
        if key not in models:
            notes.append(f"{key}: not a model in this batch")
            continue
        by_key = {f["key"]: f for f in fields[models[key]["unitType"]]}
        values, sources = {}, []
        for fk, claim in claims.items():
            stats["proposed"] += 1
            field = by_key.get(fk)
            if field is None:
                stats["unknown"] += 1
                notes.append(f"{key}.{fk}: not a field of {models[key]['unitType']}")
                continue
            verdict = (p2.get(key, {}).get(fk) or {})
            v = verdict.get("verdict")
            if v == "confirmed":
                value, source = claim["value"], claim["source"]
            elif v == "corrected" and verdict.get("value") and verdict.get("source") and verdict.get("quote"):
                value, source = verdict["value"], verdict["source"]
                stats["corrected"] += 1
            elif v in ("rejected", "corrected"):
                stats["rejected"] += 1
                continue
            else:
                stats["unverified"] += 1
                continue
            error = check(field, value)
            if error:
                stats["invalid"] += 1
                notes.append(f"{key}.{fk}={value!r}: {error}")
                continue
            values[fk] = str(value).strip()
            if source not in sources:
                sources.append(source)
            stats["kept"] += 1
        if values:
            doc["models"][key] = {"values": dict(sorted(values.items())), "sources": sources}
    doc["models"] = dict(sorted(doc["models"].items()))
    SPECS.mkdir(parents=True, exist_ok=True)
    with open(out_path, "w", encoding="utf-8", newline="\r\n") as f:
        json.dump(doc, f, ensure_ascii=False, indent=1)
        f.write("\n")
    for n in notes:
        print("note:", n)
    print(stats)
    print(f"{len(doc['models'])} models with values in {out_path.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
