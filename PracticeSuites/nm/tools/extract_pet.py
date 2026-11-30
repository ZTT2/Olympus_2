"""PET golden cases. Readings and the Excel's own results only, no site, serial or staff data.
  nm-pet-01  the completed 2019 GE Discovery ST workbook (PET/Sample Material), read cell by cell;
  nm-pet-02..04  the slice rows saved in PET Template V2 (Sensitivity.Uniformity A23:AL34): the 3 rows near 1.08 kBq/ml, the 9 rows near 2500 kBq/ml, and all
                 12 as the template holds them (the template mixes two magnitudes, so across slices that is a Fail by any reading);
  nm-pet-05 / nm-pet-06  synthetic and clearly labelled: nm-pet-01 with failing values (GE), and a Siemens unit, so each vendor layer and each limit bites.
Usage: python3 extract_pet.py "<Olympus2_DataResources folder>" out.json"""
import openpyxl, warnings, json, datetime, sys, copy
warnings.filterwarnings("ignore")
SUITE = "nm-pet.olympus-suite.json"
def ex(status=None, value=None): return {**({"status": status} if status else {}), **({"value": value} if value is not None else {})}
def derived(*lists):
    a = [v for l in lists for v in l]
    return None if any(v is None for v in a) else ("Pass" if all(v in ("Pass", "N/A") for v in a) else "Fail")
YN = {"Yes": "Visualized", "No": "Not Visualized"}
def clean(v): return v.strip() if isinstance(v, str) else v
def pf(v): v = clean(v); return v if v in ("Pass", "Fail", "N/A") else None
def num(v): return v if isinstance(v, (int, float)) else None
def txt(v): return None if v is None else str(v).strip()
def date(v): return v.strftime("%B %d, %Y").replace(" 0", " ") if isinstance(v, datetime.datetime) else txt(v)
def clock(v): return v.strftime("%H:%M") if isinstance(v, datetime.time) else txt(v)
def mm(v): return num(v) if isinstance(v, (int, float)) else (float(v.split()[0]) if isinstance(v, str) and v.split() and v.split()[0].replace(".", "").isdigit() else None)

def across(t):
    """Integral uniformity across slices, per ROI position, in percent (the suite's cells), and within each slice."""
    cols = ["roiTop", "roiRight", "roiBottom", "roiLeft", "roiCenter"]
    out = []
    for c in cols:
        v = [x for x in t[f"uniformity.slices.{c}"] if x is not None]
        out.append((max(v) - min(v)) / (max(v) + min(v)) * 100)
    return out
def within(t):
    rows = zip(*[t[f"uniformity.slices.{c}"] for c in ["roiTop", "roiRight", "roiBottom", "roiLeft", "roiCenter"]])
    return [(max(r) - min(r)) / (max(r) + min(r)) * 100 for r in rows if None not in r]

def pet01(path):
    wb = openpyxl.load_workbook(path, data_only=True); P, S, A, M, D = wb["Phantom"], wb["SUV Evaluation"], wb["Alignment.Count Rate"], wb["Monitor.Interlocks"], wb["DoseCal.QC"]
    t = {}
    def acq(page):
        for k, a in (("beds", "D4"), ("timeBed", "D5"), ("matrix", "D6"), ("zoom", "D7"), ("isotope", "D8"), ("activity", "D9")): t[f"{page}.setup.{k}"] = [P[a].value if k in ("matrix", "isotope") else num(P[a].value)]
        for k, a in (("topoMas", "K4"), ("topoKvp", "K5"), ("mas", "K6"), ("kvp", "K7"), ("slices", "K8")): t[f"{page}.ct.{k}"] = [num(P[a].value)]
        t[f"{page}.ct.thickness"] = [mm(P["K9"].value)]
        t[f"{page}.recon.recon"] = [txt(P["R4"].value)]; t[f"{page}.recon.iterations"] = [num(P["R5"].value)]; t[f"{page}.recon.subsets"] = [num(P["R6"].value)]
        t[f"{page}.recon.filter"] = [txt(P["R7"].value)]; t[f"{page}.recon.setting"] = [txt(P["R8"].value)]; t[f"{page}.recon.thickness"] = [mm(P["R9"].value)]
    acq("resolution"); acq("imageQuality")
    t["resolution.rods.seen"] = [YN.get(clean(P[f"G{r}"].value)) for r in range(39, 45)]
    t["countRate.run.mode"] = ["3D"]; t["countRate.run.activity"] = [num(A["D31"].value)]; t["countRate.run.rate"] = [num(A["H31"].value)]
    t["countRate.check.answer"] = [pf(A["O30"].value)]
    t["imageQuality.doses.dose"] = [num(P[f"H{r}"].value) for r in range(14, 19)] + [None]
    t["imageQuality.doses.time"] = [None] + [clock(P[f"L{r}"].value) for r in range(15, 20)]
    t["imageQuality.uniformity.answer"] = [pf(P["K25"].value), pf(P["K29"].value)]
    t["imageQuality.rods.seen"] = [YN.get(clean(P[f"G{r}"].value)) for r in range(39, 45)]
    t["imageQuality.cylinders.seen"] = [YN.get(clean(P[f"G{r}"].value)) for r in range(59, 66)]
    order = [10, 11, 12, 13, 6, 7, 8, 15]          # 25, 16, 12, 8 mm, bone, air, water, background
    for k, c in (("minSuv", "P"), ("meanSuv", "R"), ("maxSuv", "T")): t[f"suv.values.{k}"] = [num(S[f"{c}{r}"].value) for r in order]
    t["suv.check.answer"] = [pf(S["Q42"].value)]
    t["monitor.luminance.lum"] = [num(M[f"D{r}"].value) for r in range(5, 16)]; t["monitor.uniformity.lum"] = [num(M[f"K{r}"].value) for r in range(20, 25)]
    t["monitor.visual.result"] = [pf(M[f"E{r}"].value) for r in range(22, 27)]
    # the 2019 workbook records one Pass per category; the suite's items under it take that answer; it has no angle indicator or safety rows (N/A)
    cat = {"Gantry Housing": ("Q33", 2), "Cables": ("Q35", 2), "Switches": ("Q38", 2), "Gantry Controls & Motions": ("Q41", 2), "Table": ("Q43", 3), "Emergency Stop": ("Q46", 2)}
    items = []
    for name, (cell, n) in cat.items(): items += [pf(M[cell].value)] * n
    t["interlocks.items.answer"] = items[:8] + ["N/A"] + items[8:] + ["N/A", "N/A"]      # Angle indicators sits after the controls; safety rows last
    t["doseCal.calibrator.date"] = [date(D[f"E{r}"].value) for r in (5, 6, 7)]; t["doseCal.calibrator.answer"] = [pf(D[f"I{r}"].value) for r in (5, 6, 7)]
    t["techQc.qc.lastDone"] = [date(D[f"R{r}"].value) for r in (13, 14, 15, 16, 18, 19, 20, 22)]
    e = {"spatialResolution": ex(pf(P["J39"].value)), "countRate": ex(pf(A["O30"].value)),
         "imageQuality": ex(derived([pf(P["K25"].value), pf(P["K29"].value), pf(P["J39"].value), pf(P["J59"].value)])),
         # the suite's SUV test counts failures: 0 when every ACR criterion holds (25 mm max SUV above 1.8 and below 2.8, mean background 0.85 to 1.15, 16/25 ratio above 0.7)
         "suvAccuracy": ex(derived([pf(S["R26"].value), pf(S["R31"].value), pf(S["Q39"].value), pf(S["Q42"].value)]), 0),
         "videoDisplay": ex(pf(M["R20"].value)),
         "doseCal": ex(derived(t["doseCal.calibrator.answer"]))}
    e["interlocks"] = ex(derived(t["interlocks.items.answer"]))
    return {"case": "nm-pet-01", "suite": SUITE, "make": "GE HealthCare", "model": "Discovery ST", "unit": {"hybrid": "PET/CT"}, "cells": {}, "tables": t, "expected": e,
            # no Pass / Fail is recorded for the technologist QC rows (only dates), and the 2019 layout has no sensitivity, uniformity, CT number or co-registration sheets
            "notPerformed": ["techQc", "sensitivity", "activityFactor", "imageUniformity", "ctNumber", "coRegistration"],
            "source": "Completed PET/CT report, GE Discovery ST, 2019 layout (PET/Sample Material); N/A for the interlock rows the 2019 layout lacks"}

def v2_uniformity(path, rows, cid, note):
    ws = openpyxl.load_workbook(path, keep_vba=True, data_only=True)["Sensitivity.Uniformity"]
    t = {}
    cols = ["H", "N", "T", "Z", "AF"]
    t["uniformity.slices.slice"] = [num(ws[f"A{r}"].value) if isinstance(ws[f"A{r}"].value, (int, float)) else float(ws[f"A{r}"].value) for r in rows]
    for c, k in zip(cols, ["roiTop", "roiRight", "roiBottom", "roiLeft", "roiCenter"]): t[f"uniformity.slices.{k}"] = [num(ws[f"{c}{r}"].value) for r in rows]
    w = within(t)           # recomputed with the centre ROI included (the Excel's AL formula points at a blank AFA cell, so its cached values leave the centre out)
    a = across(t); worst = max(max(w), max(a))
    e = {"imageUniformity": ex("Pass" if worst <= 5 else "Fail", round(worst, 4))}
    return {"case": cid, "suite": SUITE, "make": "GE HealthCare", "model": "Discovery MI", "unit": {"hybrid": "PET/CT"}, "cells": {"uniformity.activity": 1.253}, "tables": t, "expected": e,
            "notPerformed": ["spatialResolution", "countRate", "sensitivity", "activityFactor", "imageQuality", "ctNumber", "suvAccuracy", "coRegistration", "videoDisplay", "interlocks", "doseCal", "techQc"],
            "source": note, "skip": {}}

def synthetic(base, sensitivity_make):
    c = copy.deepcopy(base); t = c["tables"]
    if sensitivity_make == "GE":
        c.update(case="nm-pet-05", source="Synthetic and failing: nm-pet-01 with a failing sensitivity, activity factor, CT numbers, SUV and co-registration; the status follows the limits written in "
                 "PET Template V2 (CT#!O4:V6, Coregistration!AM37, Sensitivity.Uniformity!T4:AH4) and the ACR PET phantom instructions (SUV)")
        c["notPerformed"] = ["techQc", "imageUniformity"]
        c["cells"] = {"sensitivity.factor": 1.62, "sensitivity.activityFactor": 1.5}
        t["ctNumber.materials.hu"] = [840, -990, 12]
        t["coreg.alignment.answer"] = ["Pass"]
        t["coreg.position.distance"] = [1.2, 1.5, 2.4, 1.1, 1.0, 1.3]; t["coreg.position.tolerance"] = [2.0] * 6
        mx = t["suv.values.maxSuv"]; mean = t["suv.values.meanSuv"]
        mx[0] = 2.95; mean[7] = 0.87                        # 25 mm max SUV above 2.8 (fails ACR); background 0.87 (inside ACR 0.85 to 1.15, outside the Excel's 0.9 to 1.1)
        c["expected"] = {"sensitivity": ex(None, 1.62), "activityFactor": ex("Fail", 1.5), "ctNumber": ex("Fail", 2), "coRegistration": ex("Fail", 0.4001),
                         "suvAccuracy": ex("Fail", 1), "spatialResolution": ex("Pass"), "imageQuality": ex("Pass")}
        c["expected"]["sensitivity"] = ex("Fail", 1.62)
    else:
        c.update(case="nm-pet-06", make="Siemens Healthineers", model="Biograph mCT", source="Synthetic: nm-pet-01 on a Siemens unit, ECAT calibration factor 4.2 (informational: no Siemens limits are known), "
                 "with a passing activity factor and CT numbers inside the template ranges")
        c["notPerformed"] = ["techQc", "imageUniformity", "coRegistration"]
        c["cells"] = {"sensitivity.factor": 4.2, "sensitivity.activityFactor": 5.5}
        t["ctNumber.materials.hu"] = [910, -990, 3]
        c["expected"] = {"sensitivity": ex(None, 4.2), "activityFactor": ex("Pass", 5.5), "ctNumber": ex("Pass", 0), "suvAccuracy": ex("Pass", 0)}
    return c

def cases(base):
    v2 = f"{base}/ReportTemplates/Report Templates/PET/PET Template V2 Apr 2025.xltm"
    p1 = pet01(f"{base}/PET/Sample Material/FH SCI GE PETCT 6_6_2019 56183.xlsx")
    c2 = v2_uniformity(v2, [23, 24, 25], "nm-pet-02", "PET Template V2, Sensitivity.Uniformity rows 23 to 25 (the three slices near 1.08 kBq/ml); within-slice results are the template's cached values")
    c3 = v2_uniformity(v2, range(26, 35), "nm-pet-03", "PET Template V2, Sensitivity.Uniformity rows 26 to 34 (the nine slices near 2500 kBq/ml); within-slice results are the template's cached values")
    c4 = v2_uniformity(v2, range(23, 35), "nm-pet-04", "PET Template V2, all twelve slice rows as the template holds them (two magnitudes: Fail across slices)")
    return [p1, c2, c3, c4, synthetic(p1, "GE"), synthetic(p1, "Siemens")]

if __name__ == "__main__":
    out = cases(sys.argv[1])
    json.dump(out, open(sys.argv[2], "w", encoding="utf8"), indent=1, ensure_ascii=False)
    for c in out: print(c["case"], c["make"], {k: (v.get("status"), v.get("value")) for k, v in c["expected"].items()})
