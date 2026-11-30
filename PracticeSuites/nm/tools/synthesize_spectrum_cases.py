"""The Siemens/Philips V6 and CardioMD/c.cam V2 templates carry no sample readings. This writes plausible readings into a copy of each template,
lets LibreOffice recalculate the workbook (so the Excel's own formulas give the expected results, including the 16-point energy spectrum
interpolated at half maximum) and reads them back as golden cases. Readings are synthetic: no site, serial or staff data.
Needs `soffice` (LibreOffice). Usage: python3 synthesize_spectrum_cases.py siemens.xlsm cardio.xlsx out.json"""
import openpyxl, warnings, math, subprocess, json, sys, tempfile, os, shutil
warnings.filterwarnings("ignore")
SUITE = "nm-gamma-camera.olympus-suite.json"
ex = lambda status, value=None: {"status": status, **({"value": value} if value is not None else {})}
def recalc(path, fill):
    d = tempfile.mkdtemp(); src = os.path.join(d, "in" + os.path.splitext(path)[1])
    wb = openpyxl.load_workbook(path, keep_vba=path.endswith("xlsm")); ws = wb["Data Page"]
    fill(ws); wb.save(src)
    subprocess.run(["soffice", "--headless", "--convert-to", "xlsx", "--outdir", os.path.join(d, "out"), src], check=True, capture_output=True)
    out = openpyxl.load_workbook(os.path.join(d, "out", "in.xlsx"), data_only=True)["Data Page"]
    shutil.rmtree(d, ignore_errors=True)
    return out
def gauss(energies, c, s, a): return [round(a*math.exp(-(e-c)**2/(2*s*s))) for e in energies]

def siemens(path):
    SYS = {14: (0.0121, 0.0134), 15: (0.0102, 0.0111), 16: (0.0113, 0.0098), 17: (0.0256, 0.0291)}
    INT = {34: (0.0187, 0.0204), 35: (0.0311, 0.0452), 36: (0.0123, 0.0151), 37: (0.0188, 0.0201)}
    box = {}
    def fill(ws):
        en = [ws[f"B{r}"].value for r in range(75, 91)]
        box["en"] = en; box["d1"] = gauss(en, 140.3, 5.6, 21500); box["d2"] = gauss(en, 140.9, 5.8, 20100)
        for i, r in enumerate(range(75, 91)): ws[f"F{r}"] = box["d1"][i]; ws[f"O{r}"] = box["d2"][i]
        for r, (a, b) in {**SYS, **INT}.items(): ws[f"W{r}"] = a; ws[f"AC{r}"] = b
        ws["G99"] = 252; ws["K99"] = 247
    o = recalc(path, fill); en, d1, d2 = box["en"], box["d1"], box["d2"]
    t = {}
    t["systemFlood.results.cfovInt"] = [round(SYS[14][0]*100, 4), round(SYS[14][1]*100, 4)]; t["systemFlood.results.cfovX"] = [SYS[15][0]*100, SYS[15][1]*100]
    t["systemFlood.results.cfovY"] = [SYS[16][0]*100, SYS[16][1]*100]; t["systemFlood.results.ufovInt"] = [SYS[17][0]*100, SYS[17][1]*100]
    t["systemFlood.check.answer"] = ["Pass"]
    for col, r in (("cfovInt", 34), ("ufovInt", 35), ("cfovDiff", 36), ("ufovDiff", 37)): t[f"intrinsicFlood.results.{col}"] = [INT[r][0]*100, INT[r][1]*100]
    t["intrinsicFlood.check.answer"] = ["Pass"]
    t["energyRes.low.kev"] = en[:8]; t["energyRes.low.d1"] = d1[:8]; t["energyRes.low.d2"] = d2[:8]
    t["energyRes.high.kev"] = en[8:]; t["energyRes.high.d1"] = d1[8:]; t["energyRes.high.d2"] = d2[8:]
    t["countRate.rate.peak"] = [252, 247]
    er = round(max(o["Z88"].value, o["AE88"].value)*100, 3)
    e = {"intrinsicUniformity": ex(o["AO34"].value if all(o[f"AO{r}"].value == "Pass" for r in range(34, 38)) else "Fail"),
         "systemUniformity": ex("Pass" if all(o[f"AO{r}"].value == "Pass" for r in range(14, 18)) else "Fail"),
         "intrinsicArtifacts": ex("Pass"), "systemArtifacts": ex("Pass"), "energyRes": ex(o["AP86"].value, er), "countRate": ex(o["U99"].value)}
    np_ = ["intrinsicBars", "intrinsicFwhm", "extrinsicRes", "sensitivity", "sensitivityAir", "countRateSeries", "videoDisplay", "videoDisplayRight",
           "spectUniformity", "spectNoise", "spectRods", "spectSpheres", "spectArtifacts", "headAlignment", "interlocks", "doseCal", "techQc"]
    return {"case": "nm-gc-09", "suite": SUITE, "make": "Siemens", "model": "Symbia", "unit": {"spect": "Yes"}, "cells": {}, "tables": t, "expected": e, "notPerformed": np_}

def cardio(path):
    def fill(ws):
        ws["V14"] = 0.0312; ws["AB14"] = 0.0345; ws["V34"] = 0.0268; ws["AB34"] = 0.0291
        ws["T68"] = 141.2; ws["Y68"] = 140.6; ws["T70"] = 0.094; ws["Y70"] = 0.098
        ws["F100"] = 241; ws["J100"] = 236
    o = recalc(path, fill); t = {}
    t["systemFlood.results.ufovInt"] = [3.12, 3.45]; t["systemFlood.check.answer"] = ["Pass"]
    t["intrinsicFlood.results.ufovInt"] = [2.68, 2.91]; t["intrinsicFlood.check.answer"] = ["Pass"]
    t["energyRes.results.peak"] = [141.2, 140.6]; t["energyRes.results.er"] = [9.4, 9.8]
    t["countRate.rate.peak"] = [241, 236]
    def hrs(v): return round(v.hour + v.minute/60, 4)
    c = {"sensitivity.drawTime": hrs(o["J114"].value), "sensitivity.assay": o["J115"].value, "sensitivity.residual": o["J116"].value}
    t["sensitivity.det.acqTime"] = [hrs(o["AA114"].value), hrs(o["AA115"].value)]; t["sensitivity.det.counts"] = [o["AG114"].value, o["AG115"].value]
    e = {"intrinsicUniformity": ex(o["AN34"].value), "systemUniformity": ex(o["AN14"].value), "intrinsicArtifacts": ex("Pass"), "systemArtifacts": ex("Pass"),
         "energyRes": ex(o["AJ68"].value, 9.8), "countRate": ex(o["T100"].value), "sensitivity": ex(o["AR123"].value, round(o["AH123"].value*100, 3))}
    np_ = ["intrinsicBars", "intrinsicFwhm", "extrinsicRes", "sensitivityAir", "countRateSeries", "videoDisplay", "videoDisplayRight", "spectUniformity", "spectNoise",
           "spectRods", "spectSpheres", "spectArtifacts", "headAlignment", "interlocks", "doseCal", "techQc"]
    return {"case": "nm-gc-10", "suite": SUITE, "make": "Philips", "model": "CardioMD", "unit": {"spect": "Yes"}, "cells": c, "tables": t, "expected": e, "notPerformed": np_}

if __name__ == "__main__":
    cases = [siemens(sys.argv[1]), cardio(sys.argv[2])]
    json.dump(cases, open(sys.argv[3], "w"), indent=1)
    for cs in cases: print(cs["case"], cs["make"], cs["model"], {k: v for k, v in cs["expected"].items()})
