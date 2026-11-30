"""The Siemens/Philips V6 and CardioMD/c.cam V2 templates carry no sample readings. This writes plausible (made-up) readings into a copy of each template,
lets LibreOffice recalculate the workbook (so the Excel's own formulas give the expected results, including the 16-point energy spectrum
interpolated at half maximum) and reads them back as golden cases: a passing and a failing case for each template. No site, serial or staff data.
Needs `soffice` (LibreOffice). Usage: python3 synthesize_spectrum_cases.py siemens.xlsm cardio.xlsx out.json"""
import openpyxl, warnings, math, subprocess, json, sys, tempfile, os, shutil
warnings.filterwarnings("ignore")
SUITE = "nm-gamma-camera.olympus-suite.json"
def ex(status, value=None): return {**({"status": status} if status else {}), **({"value": value} if value is not None else {})}
def recalc(path, fill):
    d = tempfile.mkdtemp(); src = os.path.join(d, "in" + os.path.splitext(path)[1])
    wb = openpyxl.load_workbook(path, keep_vba=path.endswith("xlsm")); ws = wb["Data Page"]
    fill(ws); wb.save(src)
    subprocess.run(["soffice", "--headless", "--convert-to", "xlsx", "--outdir", os.path.join(d, "out"), src], check=True, capture_output=True)
    out = openpyxl.load_workbook(os.path.join(d, "out", "in.xlsx"), data_only=True)["Data Page"]
    shutil.rmtree(d, ignore_errors=True)
    return out
def gauss(energies, c, s, a): return [round(a*math.exp(-(e-c)**2/(2*s*s))) for e in energies]
def pf(o, a): v = o[a].value; return v if v in ("Pass", "Fail", "N/A") else None

# Siemens / Philips V6 limits (the template's Pass Criteria cells): system CFOV 5, CFOV X 6, CFOV Y 3.5, UFOV 4; intrinsic CFOV 5, UFOV 6, CFOV diff 2.5, UFOV diff 3
SYS_LIM, INT_LIM = [5, 6, 3.5, 4], [5, 6, 2.5, 3]
def excess(rows, lims): return round(max(max(r) - l for r, l in zip(rows, lims)), 4)

def siemens(path, cid, spec):
    SYS, INT = spec["sys"], spec["int"]
    box = {}
    def fill(ws):
        en = [ws[f"B{r}"].value for r in range(75, 91)]
        box["en"] = en; box["d1"] = gauss(en, 140.3, spec["sigma"][0], 21500); box["d2"] = gauss(en, 140.9, spec["sigma"][1], 20100)
        for i, r in enumerate(range(75, 91)): ws[f"F{r}"] = box["d1"][i]; ws[f"O{r}"] = box["d2"][i]
        for r, (a, b) in {**SYS, **INT}.items(): ws[f"W{r}"] = a; ws[f"AC{r}"] = b
        ws["G99"], ws["K99"] = spec["rate"]
        ws["AO20"], ws["AO40"] = "Pass", "Pass"          # the artifact answers are inputs in the template
    o = recalc(path, fill); en, d1, d2 = box["en"], box["d1"], box["d2"]
    t = {}
    for col, r in (("cfovInt", 14), ("cfovX", 15), ("cfovY", 16), ("ufovInt", 17)): t[f"systemFlood.results.{col}"] = [round(SYS[r][0]*100, 4), round(SYS[r][1]*100, 4)]
    t["systemFlood.check.answer"] = [o["AO20"].value]
    for col, r in (("cfovInt", 34), ("ufovInt", 35), ("cfovDiff", 36), ("ufovDiff", 37)): t[f"intrinsicFlood.results.{col}"] = [round(INT[r][0]*100, 4), round(INT[r][1]*100, 4)]
    t["intrinsicFlood.check.answer"] = [o["AO40"].value]
    t["energyRes.setup.peak"] = [o["H69"].value]
    t["energyRes.low.kev"] = en[:8]; t["energyRes.low.d1"] = d1[:8]; t["energyRes.low.d2"] = d2[:8]
    t["energyRes.high.kev"] = en[8:]; t["energyRes.high.d1"] = d1[8:]; t["energyRes.high.d2"] = d2[8:]
    t["countRate.rate.peak"] = list(spec["rate"])
    er = round(max(o["Z88"].value, o["AE88"].value)*100, 3)
    sysv = [[SYS[r][d]*100 for d in (0, 1)] for r in (14, 15, 16, 17)]; intv = [[INT[r][d]*100 for d in (0, 1)] for r in (34, 35, 36, 37)]
    e = {"intrinsicUniformity": ex("Pass" if all(o[f"AO{r}"].value == "Pass" for r in range(34, 38)) else "Fail", excess(intv, INT_LIM)),
         "systemUniformity": ex("Pass" if all(o[f"AO{r}"].value == "Pass" for r in range(14, 18)) else "Fail", excess(sysv, SYS_LIM)),
         "intrinsicArtifacts": ex(o["AO40"].value), "systemArtifacts": ex(o["AO20"].value),
         "energyRes": ex(pf(o, "AP86"), er), "countRate": ex(pf(o, "U99"), min(spec["rate"]))}
    np_ = ["intrinsicBars", "intrinsicFwhm", "extrinsicRes", "sensitivity", "sensitivityAir", "countRateSeries", "videoDisplay", "videoDisplayRight",
           "spectUniformity", "spectNoise", "spectRods", "spectSpheres", "spectArtifacts", "headAlignment", "interlocks", "doseCal", "techQc"]
    return {"case": cid, "suite": SUITE, "make": "Siemens Healthineers", "model": "Symbia Intevo", "unit": {"spect": "Yes"}, "cells": {}, "tables": t, "expected": e, "notPerformed": np_,
            "source": spec["source"]}

def cardio(path, cid, spec):
    def fill(ws):
        ws["V14"], ws["AB14"] = spec["sys"]; ws["V34"], ws["AB34"] = spec["int"]
        ws["T68"], ws["Y68"] = spec["peak"]; ws["T70"], ws["Y70"] = spec["er"]
        ws["F100"], ws["J100"] = spec["rate"]
    o = recalc(path, fill); t = {}
    t["systemFlood.results.ufovInt"] = [round(v*100, 4) for v in spec["sys"]]; t["systemFlood.check.answer"] = [o["AN20"].value]
    t["intrinsicFlood.results.ufovInt"] = [round(v*100, 4) for v in spec["int"]]; t["intrinsicFlood.check.answer"] = [o["AN40"].value]
    t["energyRes.results.peak"] = list(spec["peak"]); t["energyRes.results.er"] = [round(v*100, 4) for v in spec["er"]]
    t["countRate.rate.peak"] = list(spec["rate"])
    def hrs(v): return round(v.hour + v.minute/60, 4)
    c = {"sensitivity.drawTime": hrs(o["J114"].value), "sensitivity.assay": o["J115"].value, "sensitivity.residual": o["J116"].value}
    t["sensitivity.det.acqTime"] = [hrs(o["AA114"].value), hrs(o["AA115"].value)]; t["sensitivity.det.counts"] = [o["AG114"].value, o["AG115"].value]
    e = {"intrinsicUniformity": ex(pf(o, "AN34"), round(max(spec["int"])*100 - 5, 4)), "systemUniformity": ex(pf(o, "AN14"), round(max(spec["sys"])*100 - 5, 4)),
         "intrinsicArtifacts": ex(o["AN40"].value), "systemArtifacts": ex(o["AN20"].value),
         "energyRes": ex(pf(o, "AJ68"), round(max(spec["er"])*100, 3)), "countRate": ex(pf(o, "T100"), min(spec["rate"]))}
    e["sensitivity"] = ex(pf(o, "AR123"), round(o["AH123"].value*100, 3))
    np_ = ["intrinsicBars", "intrinsicFwhm", "extrinsicRes", "sensitivityAir", "countRateSeries", "videoDisplay", "videoDisplayRight", "spectUniformity", "spectNoise",
           "spectRods", "spectSpheres", "spectArtifacts", "headAlignment", "interlocks", "doseCal", "techQc"]
    return {"case": cid, "suite": SUITE, "make": "Philips", "model": "CardioMD", "unit": {"spect": "Yes"}, "cells": c, "tables": t, "expected": e, "notPerformed": np_,
            "source": spec["source"]}

SIEMENS_PASS = dict(sys={14: (0.0121, 0.0134), 15: (0.0102, 0.0111), 16: (0.0113, 0.0098), 17: (0.0256, 0.0291)},
                    int={34: (0.0187, 0.0204), 35: (0.0311, 0.0452), 36: (0.0123, 0.0151), 37: (0.0188, 0.0201)}, sigma=(5.6, 5.8), rate=(252, 247),
                    source="Synthetic readings in the Siemens and Philips V6 template, recalculated by LibreOffice; all within the limits")
SIEMENS_FAIL = dict(sys={14: (0.0521, 0.0334), 15: (0.0102, 0.0111), 16: (0.0113, 0.0098), 17: (0.0256, 0.0291)},
                    int={34: (0.0187, 0.0204), 35: (0.0311, 0.0452), 36: (0.0123, 0.0151), 37: (0.0188, 0.0301)}, sigma=(8.4, 8.8), rate=(252, 138),
                    source="Synthetic failing readings in the Siemens and Philips V6 template (CFOV integral 5.21 %, UFOV differential 3.01 %, FWHM about 13.5 %, count rate 138 kcps), recalculated by LibreOffice")
CARDIO_PASS = dict(sys=(0.0312, 0.0345), int=(0.0268, 0.0291), peak=(141.2, 140.6), er=(0.094, 0.098), rate=(241, 236),
                   source="Synthetic readings in the CardioMD / c.cam V2 template, recalculated by LibreOffice; all within the limits")
CARDIO_FAIL = dict(sys=(0.0312, 0.0545), int=(0.0268, 0.0291), peak=(141.2, 140.6), er=(0.094, 0.118), rate=(241, 136),
                   source="Synthetic failing readings in the CardioMD / c.cam V2 template (system UFOV integral 5.45 %, energy resolution 11.8 %, count rate 136 kcps), recalculated by LibreOffice")

if __name__ == "__main__":
    cases = [siemens(sys.argv[1], "nm-gc-09", SIEMENS_PASS), cardio(sys.argv[2], "nm-gc-10", CARDIO_PASS),
             siemens(sys.argv[1], "nm-gc-11", SIEMENS_FAIL), cardio(sys.argv[2], "nm-gc-12", CARDIO_FAIL)]
    json.dump(cases, open(sys.argv[3], "w"), indent=1)
    for cs in cases: print(cs["case"], cs["make"], cs["model"], {k: (v.get("status"), v.get("value")) for k, v in cs["expected"].items()})
