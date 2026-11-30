"""Brings Fixtures/practice-dental-golden.json up to the fix pass (idempotent; run after extract-golden.py).

- The four real intraoral cases get the new expectations (HVL margins against the 21 CFR 1020.30(m)(1) dental column, the Nomad
  case's HVL value, a Pass answer for the exposure variability table, the Nomad's stale 80 kV cells).
- The two `dental-shared-*` cases (a handheld replayed as panoramic and CBCT) are removed.
- Intraoral synthetic failing cases, a real panoramic case (Panorex-24.pdf) and two real CBCT cases (the CS 8100 3D and iCAT FLX
  workbooks) are added, with synthetic failing and untouched cases for both.
Run from the repo root: python PracticeSuites/dental/tools/extend-golden.py
"""
import copy, json, os, statistics

PATH = os.path.join("Tests", "Olympus_2.Tests", "Fixtures", "practice-dental-golden.json")
d = json.load(open(PATH, encoding="utf-8"))
SYN = ("dental-syn-", "dental-pano-", "dental-cbct-")
cases = {c["case"]: c for c in d["cases"] if not c["case"].startswith("dental-shared-") and not c["case"].startswith(SYN)}

# ---- the real intraoral cases ----
for c in cases.values():
    c["tables"]["technique.variability.answer"] = ["Pass"]
    c["expected"]["exposureVariability"] = {"status": "Pass"}
cases["dental-dex-2025"]["expected"]["hvl"] = {"value": 0.97, "status": "Pass"}      # min of 2.59/2.6/2.53/2.47 - 1.5 (70 kV, dental column)
cases["dental-kavo-sample"]["expected"]["hvl"] = {"value": 0.14, "status": "Pass"}    # 1.64 - 1.5 at 60 kV
cases["dental-midmark-sample"]["expected"]["hvl"] = {"value": 0.5, "status": "Pass"}  # 2.0 - 1.5 at 60 kV
nomad = cases["dental-nomad-2026"]
nomad["cells"]["linearity.kvp"] = 60          # the workbook's 80 is a stale cell (Data Entry R34) on a fixed 60 kV unit
for key in ("technique.kvp.set", "technique.kvp.m1"):
    nomad["tables"][key][0] = None            # the printed report has one kVp row, the four-exposure station
nomad["tables"]["technique.hvl.kvp"] = [60, 60, None, None]
nomad["expected"]["hvl"] = {"value": 0.06, "status": "Pass"}   # 1.56 - 1.50: the Excel's own margin (HVL!AB23 pass line 1.5)

# ---- intraoral synthetic cases, each derived from a real one ----
def derive(src, name, note, edit, expected):
    c = copy.deepcopy(cases[src]); c["case"] = name; c["synthetic"] = note
    edit(c["tables"]); c["expected"] = expected; c.pop("skip", None); cases[name] = c

derive("dental-kavo-sample", "dental-syn-kvp-minus-12", "synthetic, from dental-kavo-sample: station 3 reads 12 % low (the Excel's one-sided test passes it); limit 10 %",
       lambda t: t["technique.kvp.m1"].__setitem__(2, 52.8), {"kvpAccuracy": {"value": 12, "status": "Fail"}})
derive("dental-kavo-sample", "dental-syn-kvp-minus-7-passes-at-10", "synthetic, from dental-kavo-sample: station 3 reads 7 % low; passes the 10 % the KaVo template prints",
       lambda t: t["technique.kvp.m1"].__setitem__(2, 55.8), {"kvpAccuracy": {"value": 7, "status": "Pass"}})
derive("dental-dex-2025", "dental-syn-dexcowin-kvp-minus-7", "synthetic, from dental-dex-2025: station 1 reads 7 % low; fails the 5 % the Dexcowin template prints",
       lambda t: t["technique.kvp.m1"].__setitem__(0, 65.1), {"kvpAccuracy": {"value": 7, "status": "Fail"}})
derive("dental-kavo-sample", "dental-syn-timer-minus-12", "synthetic, from dental-kavo-sample: 100 ms station reads 88 ms (-12 %): the Excel's ABS(AE>0.1) passes a negative error",
       lambda t: t["technique.time.m1"].__setitem__(0, 88.0), {"timerAccuracy": {"value": 12, "status": "Fail"}})
derive("dental-kavo-sample", "dental-syn-timer-cov-8", "synthetic, from dental-kavo-sample: the four 500 ms exposures give COV 8 % (the Excel compares COV with 10 %, the form prints 5 %)",
       lambda t: [t.__setitem__("technique.time.m%d" % (i + 1), [None, None, v, None]) for i, v in enumerate([460.0, 540.0, 460.0, 540.0])], {"timerRepro": {"value": 8, "status": "Fail"}})
derive("dental-kavo-sample", "dental-syn-hvl-1.40-at-60kv", "synthetic, from dental-kavo-sample: HVL 1.40 at 60 kV passed the old template table (1.3) and fails 21 CFR 1020.30(m)(1) (1.5)",
       lambda t: t["technique.hvl.hvl"].__setitem__(0, 1.40), {"hvl": {"value": -0.1, "status": "Fail"}})
derive("dental-kavo-sample", "dental-syn-hvl-interpolated-70.5kv", "synthetic, from dental-kavo-sample: at 70.5 kV the minimum is 1.8 mm Al (between 1.5 at 70 and 2.1 at 71); HVL 1.85 passes by 0.05",
       lambda t: (t["technique.hvl.kvp"].__setitem__(0, 70.5), t["technique.hvl.hvl"].__setitem__(0, 1.85), t["technique.hvl.hvl"].__setitem__(1, 1.9), t["technique.hvl.hvl"].__setitem__(2, 1.9), t["technique.hvl.hvl"].__setitem__(3, 1.9)),
       {"hvl": {"value": 0.05, "status": "Pass"}})
def lin_edit(t):
    t["linearity.steps.mr"][4] = 592.7
derive("dental-kavo-sample", "dental-syn-linearity-14", "synthetic, from dental-kavo-sample: the 2.5 mAs station reads 20 % high",
       lin_edit, {"linearity": {"value": None, "status": "Fail"}})
mas = [0.125, 0.25, 0.625, 1.25, 2.5]; mr = [25.48, 50.91, 124.2, 247.65, 592.7]
rate = [a / b for a, b in zip(mr, mas)]; m = statistics.mean(rate)
cases["dental-syn-linearity-14"]["expected"]["linearity"]["value"] = round(max(max(rate) / m - 1, 1 - min(rate) / m) * 100, 3)

# ---- panoramic: the Panorex annual survey form, completed 2024 (Alaska Medical Center past reports, Panorex-24.pdf) ----
pano = {"case": "dental-pano-alaska-2024", "suite": "dental-panoramic.olympus-suite.json", "make": "Planmeca", "model": "ProMax",
        "tables": {"regulatory.items.answer": ["N/A", "N/A", "Yes", "Yes", "Yes", "Yes", "N/A", "N/A", "Yes"],
                   "regulatory.filtration.kvRange": ["Above 70 kVp (at least 2.5 mm Al)"],
                   "exposure.program.name": ["Standard Panoramic"],
                   "exposure.settings.kvp": [64, 66, 70, 72, 74], "exposure.settings.ma": [7, 9, 11, 13, 14],
                   "exposure.settings.time": [13, 15, 15, 15, 16], "exposure.settings.eak": [4.7, 7.3, 11.0, 12.1, 13.8]},
        "expected": {"regulatory": {"value": 0, "status": "Pass"}, "exposureValues": {"value": 13.8, "status": "Recorded"}}}
cases[pano["case"]] = pano
bad = copy.deepcopy(pano); bad["case"] = "dental-pano-syn-deadman-fails"; bad["synthetic"] = "synthetic, from dental-pano-alaska-2024: the exposure switch is not a dead-man type"
bad["tables"]["regulatory.items.answer"][4] = "No"; bad["expected"] = {"regulatory": {"value": 1, "status": "Fail"}}
cases[bad["case"]] = bad
cases["dental-pano-untouched"] = {"case": "dental-pano-untouched", "suite": "dental-panoramic.olympus-suite.json", "make": "Planmeca", "model": "ProMax", "tables": {},
                                  "expected": {"regulatory": {"status": "Incomplete"}}}

# ---- CBCT: Carestream CS 8100 3D (Pac Endo CBCT Nordstrom Tower 6_22_2020.xlsx) ----
cs = {"case": "dental-cbct-cs8100-2020", "suite": "dental-cbct.olympus-suite.json", "make": "Carestream", "model": "CS 8100 3D",
      "cells": {"generator.tkv": 80, "generator.tma": 5, "generator.ttime": 15, "generator.tdap": 1301,
                "beam.kvp": 80, "beam.hvl": 4.29,
                "dose.pkv": 84, "dose.pma": 6.3, "dose.pscan": 15, "dose.pdap": 714, "dose.voxel": 150, "dose.last": 3.614,
                "collimation.width": 118.3, "collimation.height": 81.2, "collimation.ckv": 60, "collimation.cma": 2, "collimation.ctime": 2,
                "quality.snr": 32.59, "quality.hom": 0.0126, "quality.con": 11.76, "quality.sr10": 1.69, "quality.sr50": 0.92,
                "quality.aid": 10.31, "quality.distMm": 39.97, "quality.distUm": 150.11},
      "tables": {"generator.kvp.set": [80], "generator.kvp.m1": [79.9], "generator.kvp.m2": [79.9], "generator.kvp.m3": [79.9],
                 "dose.readings.iso": [442.5, 442.1, 441.8], "dose.readings.top": [402, 401.3, 400.7],
                 "display.patches.lum": [178, 177, 180, 198, 200], "display.visual.answer": ["Pass"] * 5,
                 "collimation.check.answer": ["Pass"], "receptor.doses.dose": [10.42, 10.41, 10.42]},
      "expected": {"kvpAccuracy": {"value": 0.125, "status": "Pass"}, "kvpRepro": {"value": 0, "status": "Pass"},
                   "hvl": {"value": 1.39, "status": "Pass"},   # the Excel's margin is 1.99 (criterion 2.3, the intraoral column); the suite uses 2.9 at 80 kV ("all other systems")
                   "ctdiw": {"value": 3.60992, "status": "Recorded"}, "ctdiwChange": {"value": 0.1129, "status": "Pass"},
                   "monitorUniformity": {"value": 12.2016, "status": "Pass"}, "monitorVisual": {"value": 0, "status": "Pass"}, "collimation": {"value": 0, "status": "Pass"},
                   "maxDose": {"value": 10.4167, "status": "Pass"}, "doseRepro": {"value": 0.0554, "status": "Pass"},
                   "snr": {"value": 32.59, "status": "Pass"}, "homogeneity": {"value": 0.0126, "status": "Pass"}, "contrast": {"value": 11.76, "status": "Pass"},
                   "spatialRes": {"value": 1.69, "status": "Pass"}, "positionAid": {"value": 0.31, "status": "Pass"}, "distanceAccuracy": {"value": 0.075, "status": "Pass"}}}
cases[cs["case"]] = cs
f = copy.deepcopy(cs); f["case"] = "dental-cbct-syn-everything-fails"
f["synthetic"] = "synthetic, from dental-cbct-cs8100-2020: every limit missed (hvl 2.5 at 80 kV passes the Excel's 2.3 and fails 21 CFR 1020.30(m)(1)'s 2.9)"
f["cells"].update({"beam.hvl": 2.5, "dose.last": 3.0, "quality.snr": 8, "quality.con": 2.5, "quality.sr10": 0.8, "quality.aid": 16.5, "quality.distMm": 41.5})
f["tables"].update({"generator.kvp.m1": [71.9], "generator.kvp.m2": [72.0], "generator.kvp.m3": [71.9], "receptor.doses.dose": [12.4, 12.5, 12.6],
                    "display.patches.lum": [150, 177, 180, 198, 200], "display.visual.answer": ["Pass", "Pass", "Pass", "Fail", "Pass"], "collimation.check.answer": ["Fail"]})
f["expected"] = {"kvpAccuracy": {"value": 10.0833, "status": "Fail"}, "kvpRepro": {"value": 0.0803, "status": "Pass"}, "hvl": {"value": -0.4, "status": "Fail"},
                 "ctdiwChange": {"value": 20.3307, "status": "Fail"}, "monitorUniformity": {"value": 28.5714, "status": "Fail"}, "monitorVisual": {"value": 1, "status": "Fail"},
                 "collimation": {"value": 1, "status": "Fail"}, "maxDose": {"value": 12.5, "status": "Fail"}, "doseRepro": {"value": 0.8, "status": "Pass"},
                 "snr": {"value": 8, "status": "Fail"}, "contrast": {"value": 2.5, "status": "Fail"}, "spatialRes": {"value": 0.8, "status": "Fail"},
                 "positionAid": {"value": 6.5, "status": "Fail"}, "distanceAccuracy": {"value": 3.75, "status": "Fail"}}
cases[f["case"]] = f
cases["dental-cbct-untouched"] = {"case": "dental-cbct-untouched", "suite": "dental-cbct.olympus-suite.json", "make": "Carestream", "model": "CS 8100 3D", "tables": {},
    "expected": {k: {"status": "Incomplete"} for k in ["kvpAccuracy", "hvl", "ctdiwChange", "monitorUniformity", "monitorVisual", "collimation", "maxDose", "snr", "distanceAccuracy"]}}

# ---- CBCT: iCAT FLX (SMG 600 Broadway Suite 460 5_7_2019.xlsx) ----
ic = {"case": "dental-cbct-icat-flx-2019", "suite": "dental-cbct.olympus-suite.json", "make": "iCAT", "model": "FLX",
      "cells": {"dose.pkv": 120, "dose.pma": 5, "dose.pscan": 26.9, "dose.pdap": 797.4, "dose.voxel": 200, "dose.last": 3.065, "icat.resNow": 3, "icat.resPrev": 3},
      "tables": {"dose.readings.iso": [343.8667, 344.5, 343.3], "dose.readings.top": [337.8, 337.3, 337.1],
                 "icat.ctnum.hu": [-115, 116, 947, -999, 28], "icat.unif.ct": [28, 8, 10, 8, 7],
                 "icat.artifacts.present": ["No", "No", "No"], "icat.artifacts.answer": ["Pass"] * 3, "icat.judge.answer": ["Pass", "Pass"]},
      # The report removed the acquisition monitor review and has no kV, HVL or collimation test: the physicist's own N/A.
      "notPerformed": ["kvpAccuracy", "kvpRepro", "hvl", "collimation", "monitorUniformity", "monitorVisual"],
      "expected": {"resolutionChange": {"value": 0, "status": "Pass"}, "ctNumber": {"status": "Pass"}, "ctUniformity": {"status": "Pass"}, "artifacts": {"value": 0, "status": "Pass"},
                   "ctdiw": {"value": 2.954, "status": "Recorded"}, "ctdiwChange": {"value": 3.617, "status": "Pass"}}}
# The Excel's isocenter mean is the mean of 344.5, 343.3, 343.8 (343.867): enter the three readings.
ic["tables"]["dose.readings.iso"] = [344.5, 343.3, 343.8]
cases[ic["case"]] = ic
g = copy.deepcopy(ic); g["case"] = "dental-cbct-icat-syn-fails"
g["synthetic"] = "synthetic, from dental-cbct-icat-flx-2019: resolution a group lower, an artifact seen, the physicist fails the CT numbers"
g["cells"]["icat.resNow"] = 2
g["tables"]["icat.artifacts.present"] = ["No", "Yes", "No"]; g["tables"]["icat.artifacts.answer"] = ["Pass", "Fail", "Pass"]; g["tables"]["icat.judge.answer"] = ["Fail", "Fail"]
g["expected"] = {"resolutionChange": {"value": -1, "status": "Fail"}, "ctNumber": {"status": "Fail"}, "ctUniformity": {"status": "Fail"}, "artifacts": {"value": 1, "status": "Fail"}}
cases[g["case"]] = g

d["source"] = ("Completed dental reports and the dental Excel templates' own sample readings. Intraoral: Dexcowin V1 Jun 2025 completed report; KaVo V1 and MidmarkProgeny V1 template samples "
    "(Excel cached results); Nomad Pro 2026 report (timer not selectable; its stale 80 kV cells are not used: the unit is fixed at 60 kV, the printed report has one kVp row). The HVL expectations are the margins "
    "against the dental (intraoral) column of 21 CFR 1020.30(m)(1) Table 1 (1.5 mm Al to 70 kVp), not the template's table. Cases named dental-syn-* are synthetic (derived from a real case, named in the case). "
    "Panoramic: the completed Panorex annual survey of 2024 (Alaska Medical Center past reports, Panorex-24.pdf, the State of Alaska dental unit checklist and exposure values). "
    "CBCT: the completed Carestream CS 8100 3D workbook (2020) and iCAT FLX workbook (2019) in the dental manufacturer documentation folder; dental-cbct-*-syn-* cases are synthetic. "
    "dental-*-untouched cases have no entries: every judged test must be Incomplete, never Pass. No site, serial or staff data. The case ids dental-shared-* of the earlier fixture are gone: "
    "a handheld's readings replayed as panoramic and CBCT were no evidence.")
d["cases"] = list(cases.values())
json.dump(d, open(PATH, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print(len(d["cases"]), "cases")
