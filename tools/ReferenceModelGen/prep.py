"""Prepares one research batch for the specification pipeline.

Usage (repo root):  python tools/ReferenceModelGen/prep.py "<unit type>" [<unit type> ...]
  e.g. python tools/ReferenceModelGen/prep.py "Nuclear Medicine (Gamma Camera)" "Nuclear Medicine (PET)"

Writes, under "Claude outputs/spec-research/<slug>/" (git-ignored scratch):
  fields.json   the fields a research agent may fill, per unit type (parsed from Models/ReferenceModelFields.cs)
  models.json   the built-in models of those unit types: key ("make|model"), unit type, aliases, model-list source
"""
import json, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FIELDS_CS = ROOT / "Models/ReferenceModelFields.cs"
BUILT_IN = ROOT / "ReferenceModels/built-in-models.json"

ARRAY_OF = {
    "X-Ray (Room)": "XRayFields", "X-Ray (Portable)": "XRayFields",
    "Fluoroscopy (Room)": "FluoroscopyFields", "Fluoroscopy (C-Arm)": "FluoroscopyFields",
    "Fluoroscopy (Mini C-Arm)": "FluoroscopyFields", "Fluoroscopy (Cath Lab)": "FluoroscopyFields",
    "CT": "CtFields", "MRI": "MriFields", "Ultrasound": "UltrasoundFields",
    "Mammography (Room)": "MammographyFields", "Mammography (Stereotactic)": "MammographyFields",
    "Mammography (Monitor)": "MammographyMonitorFields",
    "Nuclear Medicine (Gamma Camera)": "GammaCameraFields", "Nuclear Medicine (PET)": "PetFields",
}
FIELD = re.compile(r'new\("(?P<key>\w+)",\s*"(?P<label>[^"]*)",\s*"(?P<section>[^"]*)",\s*ReferenceFieldKind\.(?P<kind>\w+)(?P<rest>.*)')


def parse_fields():
    text = FIELDS_CS.read_text(encoding="utf-8").splitlines()
    arrays, cur = {}, None
    for line in text:
        m = re.search(r"static readonly ReferenceField\[\] (\w+)", line)
        if m:
            cur = m.group(1)
            arrays[cur] = []
            continue
        if cur and (m := FIELD.search(line)):
            rest = m.group("rest")
            f = {"key": m.group("key"), "label": m.group("label"), "kind": m.group("kind")}
            for name, rx in (("unit", r'Unit:\s*"([^"]*)"'), ("hint", r'Hint:\s*"([^"]*)"'),
                             ("tier", r"Tier = ReferenceFieldTier\.(\w+)")):
                if x := re.search(rx, rest):
                    f[name] = x.group(1)
            if x := re.search(r"Choices:\s*new\[\]\s*\{([^}]*)\}", rest):
                f["choices"] = re.findall(r'"([^"]*)"', x.group(1))
            if "NumericItems = true" in rest:
                f["numericItems"] = True
            if x := re.search(r"AppliesTo = new\[\]\s*\{([^}]*)\}", rest):
                f["appliesTo"] = [t.strip() for t in x.group(1).split(",")]
            if f["kind"] == "Link":
                continue   # picked from another catalogue, not researched here
            arrays[cur].append(f)
    return arrays


def main():
    types = sys.argv[1:]
    if not types or any(t not in ARRAY_OF for t in types):
        sys.exit("unit types: " + "; ".join(ARRAY_OF))
    arrays = parse_fields()
    slug = re.sub(r"[^A-Za-z0-9]+", "-", "+".join(types)).strip("-")
    out = ROOT / "Claude outputs/spec-research" / slug
    out.mkdir(parents=True, exist_ok=True)
    fields = {t: arrays[ARRAY_OF[t]] for t in types}
    models = [{"key": f"{m['make']}|{m['model']}", "unitType": m["unitType"], "aliases": m.get("aliases", []),
               "listSource": m.get("specSource"), "notes": m.get("notes")}
              for m in json.load(open(BUILT_IN, encoding="utf-8"))["models"] if m["unitType"] in types]
    json.dump(fields, open(out / "fields.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    json.dump(models, open(out / "models.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    print(f"{out.relative_to(ROOT)}: {len(models)} models; fields per type:",
          {t: len(v) for t, v in fields.items()})


if __name__ == "__main__":
    main()
