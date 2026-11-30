"""Reads the GE (Xeleris) gamma camera workbooks' Data Page into golden cases (readings and the Excel's results only).
Two layouts: 2026 (one count rate cell per detector, one sensitivity row per detector) and 2025 (copper count rate series 0 to 15 plates,
sensitivity on the surface and 10 cm in air). In the 2025 layout the rows after the energy resolution move by the length of the count rate
block, which differs between the Hawkeye (d = 0) and NM/CT 850 (d = -12) workbooks; d is found from the "Count Rate Performance" title."""
import openpyxl, warnings, json, datetime, sys
warnings.filterwarnings("ignore")
def hrs(v):
    if isinstance(v, datetime.time): return round(v.hour + v.minute/60 + v.second/3600, 4)
    return None
def case(path, cid, year):
    ws = openpyxl.load_workbook(path, data_only=True)["Data Page"]
    g = lambda a: ws[a].value
    pct = lambda a: None if not isinstance(g(a), (int, float)) else round(g(a)*100, 4)
    num = lambda a: g(a) if isinstance(g(a), (int, float)) else None
    txt = lambda a: None if g(a) is None else str(g(a)).strip()
    vis = lambda a: "Visualized" if str(g(a)).strip() == "Visualized" else "Not Visualized"
    date = lambda a: g(a).strftime("%B %d, %Y").replace(" 0", " ") if isinstance(g(a), datetime.datetime) else None
    pf = lambda a: g(a) if g(a) in ("Pass", "Fail", "N/A") else "Pass"
    t = {}
    y25 = year == 2025
    d = 0
    if y25:
        cr = next(r for r in range(60, 140) if g(f"B{r}") == "Count Rate Performance")
        d = cr - 96
    b = -1 if y25 else 0           # intrinsic resolution and energy resolution
    s = 5 + d if y25 else 0        # extrinsic resolution onward
    def setup(page, r0, extra):
        t[f"{page}.setup.matrix"] = [txt(f"H{r0}")]; t[f"{page}.setup.counts"] = [txt(f"H{r0+1}")]; t[f"{page}.setup.isotope"] = [txt(f"H{r0+2}")]
        t[f"{page}.setup.peak"] = [num(f"H{r0+3}")]; t[f"{page}.setup.window"] = [round(num(f"H{r0+4}")*100, 2)]
        t[f"{page}.setup.activity"] = [num(f"H{r0+5}")]
        for k, a in extra.items(): t[f"{page}.setup.{k}"] = [a]
    def sp(page, r0, ids):
        for i, (k, kind) in enumerate(ids):
            a = f"H{r0+i}"
            t[f"{page}.setup.{k}"] = [{"t": txt, "n": num, "w": lambda x: round(num(x)*100, 2)}[kind](a)]
    for page, r0, col_rows in (("systemFlood", 13, 14), ("intrinsicFlood", 33, 34)):
        for i, c in enumerate(["cfovInt", "cfovX", "cfovY", "ufovInt", "ufovX", "ufovY"]):
            t[f"{page}.results.{c}"] = [pct(f"W{col_rows+i}"), pct(f"AC{col_rows+i}")]
        t[f"{page}.check.answer"] = [pf(f"AO{col_rows+8}")]
    setup("systemFlood", 13, {"collimator": txt("H20"), "time": num("H19"), "qcK": None})
    setup("intrinsicFlood", 33, {"rate": num("H39"), "time": num("H40")})
    t["systemFlood.setup.activity"] = [num("H18")]; t["systemFlood.setup.peak"] = [num("H16")]; t["systemFlood.setup.window"] = [round(num("H17")*100, 2)]
    t["systemFlood.setup.isotope"] = [txt("H15")]; t["systemFlood.setup.counts"] = [txt("H14")]
    t["intrinsicFlood.setup.peak"] = [num("H36")]; t["intrinsicFlood.setup.window"] = [round(num("H37")*100, 2)]
    t["intrinsicFlood.setup.activity"] = [num("H38")]; t["intrinsicFlood.setup.isotope"] = [txt("H35")]; t["intrinsicFlood.setup.counts"] = [txt("H34")]
    # intrinsic resolution
    t["intrinsicRes.bars.d1"] = [vis(f"Z{r}") for r in range(51+b, 55+b)]; t["intrinsicRes.bars.d2"] = [vis(f"AF{r}") for r in range(51+b, 55+b)]
    t["intrinsicRes.linearity.answer"] = [pf(f"AR{57+b}")]
    t["intrinsicRes.fwhm.bar"] = [num(f"H{60+b}"), num(f"N{60+b}")]; t["intrinsicRes.fwhm.profMean"] = [num(f"H{61+b}"), num(f"N{61+b}")]
    t["intrinsicRes.fwhm.profSd"] = [num(f"H{62+b}"), num(f"N{62+b}")]
    sp("intrinsicRes", 50+b, [("matrix","t"),("counts","t"),("isotope","t"),("peak","n"),("window","w"),("activity","n"),("time","n")])
    # energy resolution
    sp("energyRes", 69+b, [("isotope","t"),("peak","n"),("window","w"),("collimator","t")])
    t["energyRes.results.peak"] = [num(f"G{75+b}"), num(f"L{75+b}")]; t["energyRes.results.er"] = [pct(f"G{77+b}"), pct(f"L{77+b}")]
    # extrinsic resolution (planar Jaszczak)
    t["extrinsicRes.rods.d1"] = [vis(f"Z{r}") for r in range(140+s, 146+s)]; t["extrinsicRes.rods.d2"] = [vis(f"AF{r}") for r in range(140+s, 146+s)]
    sp("extrinsicRes", 139+s, [("matrix","t"),("counts","t"),("isotope","t"),("peak","n"),("window","w"),("time","n"),("collimator","t")])
    # sensitivity and count rate
    if y25:
        cells = {"sensitivity.drawTime": hrs(g(f"K{119+d}")), "sensitivity.assay": num(f"K{120+d}"), "sensitivity.residual": num(f"K{121+d}")}
        t["sensitivity.det.acqTime"] = [hrs(g(f"AB{119+d}")), hrs(g(f"AB{121+d}"))]; t["sensitivity.det.counts"] = [num(f"AH{119+d}"), num(f"AH{121+d}")]
        t["sensitivity.air.acqTime"] = [hrs(g(f"AB{120+d}")), hrs(g(f"AB{122+d}"))]; t["sensitivity.air.counts"] = [num(f"AH{120+d}"), num(f"AH{122+d}")]
        sp("sensitivity", 126+d, [("isotope","t"),("peak","n"),("window","w"),("time","n"),("collimator","t")])
        t["countRate.rate.peak"] = [num(f"AC{99+d}"), num(f"AG{99+d}")]
        t["countRate.series.d1"] = [num(f"G{r}") for r in range(99+d, 115+d)]; t["countRate.series.d2"] = [num(f"O{r}") for r in range(99+d, 115+d)]
        t["countRate.setup.window"] = [(txt(f"X{103+d}") or "").replace("Window:", "").strip() or None]
    else:
        cells = {"sensitivity.drawTime": hrs(g("K114")), "sensitivity.assay": num("K115"), "sensitivity.residual": num("K116")}
        t["sensitivity.det.acqTime"] = [hrs(g("AB114")), hrs(g("AB115"))]; t["sensitivity.det.counts"] = [num("AH114"), num("AH115")]
        sp("sensitivity", 121, [("isotope","t"),("peak","n"),("window","w"),("time","n"),("collimator","t")])
        t["countRate.rate.peak"] = [num("G100"), num("K100")]
        t["countRate.setup.window"] = [(txt("B104") or "").replace("Window:", "").strip() or None]
    # SPECT
    cells.update({"spect.maxPixel": num(f"H{164+s}"), "spect.minPixel": num(f"H{165+s}"), "spect.sd": num(f"H{168+s}"), "spect.mean": num(f"H{169+s}"),
                  "spect.rods": num(f"AL{164+s}"), "spect.spheresSeen": num(f"AL{167+s}"), "spect.bkg": num(f"AF{170+s}")})
    A = lambda col, r: f"{col}{r+s}"
    t["spect.acq.matrix"] = [txt(A("H",153))]; t["spect.acq.isotope"] = [txt(A("H",155))]; t["spect.acq.activity"] = [num(A("H",154))]; t["spect.acq.peak"] = [num(A("H",156))]
    t["spect.acq.window"] = [round(num(A("H",157))*100, 2)]; t["spect.acq.zoom"] = [num(A("H",158))]; t["spect.acq.orbit"] = [txt(A("H",159))]
    t["spect.acq.radius"] = [num(A("X",153))]; t["spect.acq.technique"] = [txt(A("X",154))]; t["spect.acq.shape"] = [txt(A("X",155))]; t["spect.acq.projections"] = [num(A("X",156))]
    t["spect.acq.rate"] = [num(f"CF{165+s}" if y25 else "BJ153")]; t["spect.acq.total"] = [num(A("X",158))]; t["spect.acq.proj1"] = [num(A("X",159))]
    t["spect.recon.filter"] = [txt(A("AO",153))]; t["spect.recon.order"] = [num(A("AO",154))]; t["spect.recon.cutoff"] = [num(A("AO",155))]
    t["spect.recon.pixel"] = [num(A("AO",156))]; t["spect.recon.atten"] = [num(A("AO",158))]
    t["spect.spheres.minPx"] = [num(f"AK{r+s}") for r in range(171, 177)]
    t["spect.alignment.answer"] = [pf(A("Q",181)), pf(A("Q",182))]; t["spect.artifact.answer"] = [pf(A("Q",172))]
    # video display
    t["monitor.luminance.lum"] = [num(f"J{r+s}") for r in range(188, 199)]
    t["monitor.uniformity.lum"] = [num(f"AA{r+s}") for r in range(189, 194)]
    t["monitor.visual.result"] = ["Pass"] * 5
    # dose calibrator and counting systems
    t["doseCal.well.date"] = [None, date(A("I",207)), date(A("I",208))]
    t["doseCal.well.answer"] = ["Pass", pf(A("Q",207)), pf(A("Q",208))]
    t["doseCal.calibrator.date"] = [None, date(A("AF",207)), date(A("AF",208))]; t["doseCal.calibrator.answer"] = ["Pass", pf(A("AN",207)), pf(A("AN",208))]
    t["doseCal.uptake.date"] = [None, date(A("I",212)), date(A("I",213))]; t["doseCal.uptake.answer"] = ["Pass", pf(A("Q",212)), pf(A("Q",213))]
    rows = [218, 219, 220, 221, 223]
    t["techQc.qc.lastDone"] = [date(A("S", r)) for r in rows]; t["techQc.qc.answer"] = [pf(A("AB", r)) for r in rows]
    t["techQc.review.dates"] = [txt(A("AH", 218))]
    if not y25: t["interlocks.items.answer"] = ["Pass"] * 18
    ex = lambda status, value=None: {"status": status, **({"value": value} if value is not None else {})}
    expected = {
        "intrinsicUniformity": ex("Pass" if all(g(f"AO{r}") == "Pass" for r in range(34, 40)) else "Fail"),
        "intrinsicArtifacts": ex(pf("AO42")),
        "systemUniformity": ex("Pass" if all(g(f"AO{r}") == "Pass" for r in range(14, 20)) else "Fail"),
        "systemArtifacts": ex(pf("AO22")),
        "intrinsicFwhm": ex(pf(f"Z{60+b}"), round(max(num(f"H{64+b}"), num(f"N{64+b}")), 4)),
        "extrinsicRes": ex(pf(f"AR{140+s}")),
        "energyRes": ex(pf(f"W{75+b}")),
        "videoDisplay": ex(pf(A("J", 201))),
        "spectRods": ex(pf(A("AR",164))), "spectSpheres": ex(pf(A("AR",167))), "spectArtifacts": ex(pf(A("Q",172))),
        "headAlignment": ex("Pass" if pf(A("Q",181)) == "Pass" and pf(A("Q",182)) == "Pass" else "Fail"),
        "techQc": ex("Pass"), "doseCal": ex("Pass")}
    if y25:
        expected["sensitivity"] = ex(pf(f"AS{128+d}"), round(num(f"AI{128+d}")*100, 3))
        air = round(num(f"AI{129+d}")*100, 3)
        expected["sensitivityAir"] = ex("Pass" if air <= 5 else "Fail", air)
        expected["countRate"] = ex(pf(f"AQ{99+d}"))
        expected["countRateSeries"] = ex(pf(f"AQ{99+d}"))
    else:
        expected["sensitivity"] = ex(pf("AS123"), round(num("AI123")*100, 3))
        expected["countRate"] = ex(pf("U100"))
        expected["interlocks"] = ex("Pass")
    notp = ["videoDisplayRight"] + (["interlocks"] if y25 else ["sensitivityAir", "countRateSeries"])
    return {"case": cid, "suite": "nm-gamma-camera.olympus-suite.json", "make": "GE", "model": str(g("AM4")), "unit": {"spect": "Yes"},
            "cells": cells, "tables": t, "expected": expected, "notPerformed": notp}
if __name__ == "__main__":
    base26, base25, out = sys.argv[1], sys.argv[2], sys.argv[3]
    cases = [case(f"{base26}/PAMC NM Infinia 10_13_26.xlsm", "nm-gc-01", 2026), case(f"{base26}/PAMC NM NMCT850 10_13_26.xlsm", "nm-gc-02", 2026),
             case(sys.argv[4], "nm-gc-03", 2025), case(sys.argv[5], "nm-gc-04", 2025)]
    json.dump(cases, open(out, "w", encoding="utf8"), indent=1, ensure_ascii=False)
    for c in cases: print(c["case"], c["model"], {k: v["status"] for k, v in c["expected"].items()})
