"""Builds DemoData/demo-readings.json, the readings Demonstration Data starts from.

Reads the practice golden fixtures (Tests/Olympus_2.Tests/Fixtures/practice-*-golden.json: real completed reports and
a few synthetic passing ones) and writes them in one page-entry format: per case the suite file, make, model, unit
fields, page cells, page table columns and the tests the physicist marked Not performed. The X-ray fixture's own layout
is laid out on the X-ray suites' input pages, as PracticeXRaySuiteTests.Entries does. Cases left out: the "untouched"
(empty) templates and synthetic cases written to fail. Run from the repository root: python3 DemoData/build-readings.py
"""
import glob, json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FIXTURES = os.path.join(ROOT, "Tests", "Olympus_2.Tests", "Fixtures")

SUITE_MODALITY = {
    "xray-room.olympus-suite.json": "X-Ray (Room)", "xray-portable.olympus-suite.json": "X-Ray (Portable)",
    "xray-cabinet.olympus-suite.json": "X-Ray (Cabinet)", "fluoro-room.olympus-suite.json": "Fluoroscopy (Room)",
    "fluoro-c-arm.olympus-suite.json": "Fluoroscopy (C-Arm)", "fluoro-mini-c-arm.olympus-suite.json": "Fluoroscopy (Mini C-Arm)",
    "fluoro-cath-lab.olympus-suite.json": "Fluoroscopy (Cath Lab)", "ct.olympus-suite.json": "CT", "mri.olympus-suite.json": "MRI",
    "ultrasound.olympus-suite.json": "Ultrasound", "mammo-room.olympus-suite.json": "Mammography (Room)",
    "stereo.olympus-suite.json": "Mammography (Stereotactic)", "mammography-monitor.olympus-suite.json": "Mammography (Monitor)",
    "nm-gamma-camera.olympus-suite.json": "Nuclear Medicine (Gamma Camera)", "nm-pet.olympus-suite.json": "Nuclear Medicine (PET)",
    "dental-intraoral.olympus-suite.json": "Dental (Intraoral)", "dental-panoramic.olympus-suite.json": "Dental (Panoramic)",
    "dental-cbct.olympus-suite.json": "Dental (CBCT)", "dexa.olympus-suite.json": "Bone Densitometry (DEXA)",
}

SUMMARY_ROW = {
    "kVp Reproducibility": "kvpRepro", "kVp Accuracy": "kvpAccuracy", "Timer Reproducibility": "timerRepro",
    "Timer Accuracy": "timerAccuracy", "kVp vs. mR/mAs": "kvpVsOutput", "Half Value Later (HVL)": "hvl",
    "Exposure Linearity (mR/mAs) at fixed kVp": "linearity", "Exposure Variablility": "exposureVariability",
    "Exposure Reproducibility": "exposureRepro", "Wall AEC Balance": "wallAecBalance", "Wall AEC Reproducibility": "wallAecRepro",
    "Table AEC Balance": "tableAecBalance", "Table AEC Reproducibility": "tableAecRepro",
    "Light Field vs. Numerical Indicator Accuracy": "fieldIndicator", "Light Field vs. X-Ray Field Alignment": "fieldAlignment",
    "Light Field Indicator Brightness": "lightBrightness", "Entrance Skin Exposure": "ese",
}
# Tests a capability flag makes N/A (not the physicist's own Not performed).
FLAG_TESTS = {"wallAecBalance": "wallAec", "wallAecRepro": "wallAec", "tableAecBalance": "tableAec", "tableAecRepro": "tableAec",
              "timerAccuracy": "timerControl", "linearity": "masControl"}


def nums(obj, name):
    v = obj.get(name)
    return [x for x in v if isinstance(x, (int, float))] if isinstance(v, list) else []


def xray_case(c):
    flags = c["flags"]
    yes = lambda n: str(flags.get(n, "")).lower() == "yes"
    room = yes("wallAec") or yes("tableAec")
    tables, cells = {}, {}

    def cell(page, table, col, row, v):
        if isinstance(v, (int, float)):
            key = f"{page}.{table}.{col}"
            lst = tables.setdefault(key, [])
            while len(lst) < row: lst.append(None)
            lst[row - 1] = v

    def text(page, table, col, row, v):
        key = f"{page}.{table}.{col}"
        lst = tables.setdefault(key, [])
        while len(lst) < row: lst.append(None)
        lst[row - 1] = v

    st = c["stations"]
    kv_set, mas = nums(st, "kvSet"), nums(st, "mas")
    kvs = c["kvSingle"]
    # One shot table (technique.shots): shot 1 = 60 kV, shots 2 to 5 = the four 80 kV exposures, shot 6 = 100 kV, shot 7 = 120 kV.
    stations = ((1,), (2, 3, 4, 5), (6,), (7,))
    ms_set = st["msSet"]; ms = c["msSingle"]; mr = st["mR"]
    for i, rows in enumerate(stations):
        for row in rows:
            cell("technique", "shots", "kvp", row, kv_set[i] if i < len(kv_set) else None)
            cell("technique", "shots", "mas", row, mas[i] if i < len(mas) else None)
            if len(ms_set) == 4: cell("technique", "shots", "ms", row, ms_set[i])
    cell("technique", "shots", "mkvp", 1, kvs.get("60"))
    for j, v in enumerate(nums(c, "kv80")): cell("technique", "shots", "mkvp", 2 + j, v)
    cell("technique", "shots", "mkvp", 6, kvs.get("100")); cell("technique", "shots", "mkvp", 7, kvs.get("120"))
    cell("technique", "shots", "mms", 1, ms.get("ms60"))
    for j, v in enumerate(nums(c, "ms100")): cell("technique", "shots", "mms", 2 + j, v)
    cell("technique", "shots", "mms", 6, ms.get("ms100kv")); cell("technique", "shots", "mms", 7, ms.get("ms120"))
    cell("technique", "shots", "mr", 1, mr[0])
    for j, v in enumerate(nums(c, "mR80")): cell("technique", "shots", "mr", 2 + j, v)
    cell("technique", "shots", "mr", 6, mr[2]); cell("technique", "shots", "mr", 7, mr[3])
    for i, v in enumerate(nums(st, "hvl")): cell("technique", "shots", "hvl", stations[i][0], v)
    if isinstance(c.get("linKvp"), (int, float)): cells["linearity.kvp"] = c["linKvp"]
    r = 0
    for prop in ("linLarge", "linSmall"):
        for row in c[prop]:
            r += 1
            if row[1] is None: continue
            cell("linearity", "steps", "mas", r, row[0]); cell("linearity", "steps", "mr", r, row[1])
    for prop, page in (("wallAec", "aecWall"), ("tableAec", "aecTable")):
        a = c[prop]
        cell(page, "setup", "kvp", 1, a.get("kvp")); cell(page, "setup", "sid", 1, a.get("sid"))
        for r, row in enumerate(a["rows"], 1):
            for k, col in enumerate(("mrL", "masL", "mrC", "masC", "mrR", "masR")): cell(page, "exposures", col, r, row[k])
    units = c.get("collUnits")
    if units: text("collimator", "indicator", "units", 1, units.strip()); text("collimator", "indicator", "units", 2, units.strip())
    for i, v in enumerate(nums(c, "coll")): cell("collimator", "indicator", "indicated" if i % 2 == 0 else "measured", i // 2 + 1, v)
    for i, v in enumerate(nums(c, "lux")): cell("collimator", "lux", "lux", i + 1, v)
    for i, v in enumerate(nums(c, "ticks")): cell("collimator", "edges", "ticks", i + 1, v)
    for exam, name in enumerate(("lspine", "chest", "abdomen"), 1):
        v = c["ese"][name]
        cell("ese", "exams", "kvp", exam, v[0]); cell("ese", "exams", "mas", exam, v[1]); cell("ese", "exams", "sid", exam, v[2])

    unit = {"selectableTimer": "Yes" if yes("timerControl") else "No", "selectableMas": "Yes" if yes("masControl") else "No"}
    if room:
        unit["aecWall"] = "Yes" if yes("wallAec") else "No"
        unit["aecTable"] = "Yes" if yes("tableAec") else "No"
    marked = []
    for name, value in c["excel"]["summary"].items():
        tid = SUMMARY_ROW.get(name)
        if value == "N/A" and tid and tid not in FLAG_TESTS: marked.append(tid)
    suite = "xray-room.olympus-suite.json" if room else "xray-portable.olympus-suite.json"
    return {"case": c["case"], "suite": suite, "modality": SUITE_MODALITY[suite], "make": c["make"], "model": c["model"],
            "unit": unit, "cells": cells, "tables": tables, "notPerformed": marked}


def expected_fails(c):
    return sum(1 for v in (c.get("expected") or {}).values() if isinstance(v, dict) and v.get("status") == "Fail")


def keep(c):
    name = c["case"].lower()
    if "untouched" in name or "fail" in name: return False
    if ("syn" in name or c.get("synthetic")) and expected_fails(c) > 0: return False
    return True


cases = []
for path in sorted(glob.glob(os.path.join(FIXTURES, "practice-*-golden.json"))):
    with open(path, encoding="utf-8") as f:
        fixture = json.load(f)
    for c in fixture["cases"]:
        if "flags" in c:
            if c["case"] == "rad-10": continue          # fixed-kV handheld entered in the 80 kV rows (PracticeXRaySuiteTests)
            cases.append(xray_case(c)); continue
        if not keep(c): continue
        cases.append({"case": c["case"], "suite": c["suite"], "modality": SUITE_MODALITY[c["suite"]], "make": c["make"],
                      "model": c["model"], "unit": c.get("unit") or {}, "cells": c.get("cells") or {}, "tables": c.get("tables") or {},
                      "notPerformed": c.get("notPerformed") or []})

out = {"source": "Built by DemoData/build-readings.py from Tests/Olympus_2.Tests/Fixtures/practice-*-golden.json "
                  "(readings of completed practice reports; no site, serial or patient data).", "cases": cases}
with open(os.path.join(ROOT, "DemoData", "demo-readings.json"), "w", encoding="utf-8", newline="\r\n") as f:
    json.dump(out, f, ensure_ascii=False, separators=(",", ":"))
    f.write("\n")
from collections import Counter
print(len(cases), "cases"); print(Counter(c["modality"] for c in cases))
