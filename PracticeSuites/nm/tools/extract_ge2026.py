"""Reads the 2026 GE (Xeleris layout) gamma camera workbooks' Data Page into golden cases (readings and the Excel's results only)."""
import openpyxl, warnings, json, datetime, sys
warnings.filterwarnings("ignore")
def hrs(v):
    if isinstance(v, datetime.time): return round(v.hour + v.minute/60 + v.second/3600, 4)
    return None
def case(path, cid):
    ws = openpyxl.load_workbook(path, data_only=True)["Data Page"]
    g = lambda a: ws[a].value
    pct = lambda a: None if not isinstance(g(a), (int, float)) else round(g(a)*100, 4)
    num = lambda a: g(a) if isinstance(g(a), (int, float)) else None
    txt = lambda a: None if g(a) is None else str(g(a)).strip()
    vis = lambda a: "Visualized" if str(g(a)).strip() == "Visualized" else "Not Visualized"
    date = lambda a: g(a).strftime("%B %d, %Y").replace(" 0", " ") if isinstance(g(a), datetime.datetime) else None
    pf = lambda a: g(a) if g(a) in ("Pass", "Fail", "N/A") else "Pass"
    t = {}
    def setup(page, r0, extra):
        t[f"{page}.setup.matrix"] = [txt(f"H{r0}")]; t[f"{page}.setup.counts"] = [txt(f"H{r0+1}")]; t[f"{page}.setup.isotope"] = [txt(f"H{r0+2}")]
        t[f"{page}.setup.peak"] = [num(f"H{r0+3}")]; t[f"{page}.setup.window"] = [round(num(f"H{r0+4}")*100, 2)]
        t[f"{page}.setup.activity"] = [num(f"H{r0+5}")]
        for k, a in extra.items(): t[f"{page}.setup.{k}"] = [a]
    # system (the Excel's "Extrinsic") and intrinsic floods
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
    t["intrinsicRes.bars.d1"] = [vis(f"Z{r}") for r in range(51, 55)]; t["intrinsicRes.bars.d2"] = [vis(f"AF{r}") for r in range(51, 55)]
    t["intrinsicRes.linearity.answer"] = [pf("AR57")]
    t["intrinsicRes.fwhm.bar"] = [num("H60"), num("N60")]; t["intrinsicRes.fwhm.profMean"] = [num("H61"), num("N61")]; t["intrinsicRes.fwhm.profSd"] = [num("H62"), num("N62")]
    # extrinsic resolution (planar Jaszczak)
    t["extrinsicRes.rods.d1"] = [vis(f"Z{r}") for r in range(140, 146)]; t["extrinsicRes.rods.d2"] = [vis(f"AF{r}") for r in range(140, 146)]
    # sensitivity
    cells = {"sensitivity.drawTime": hrs(g("K114")), "sensitivity.assay": num("K115"), "sensitivity.residual": num("K116"),
             "spect.maxPixel": num("H164"), "spect.minPixel": num("H165"), "spect.sd": num("H168"), "spect.mean": num("H169"),
             "spect.rods": num("AL164"), "spect.spheresSeen": num("AL167"), "spect.bkg": num("AF170")}
    t["sensitivity.det.acqTime"] = [hrs(g("AB114")), hrs(g("AB115"))]; t["sensitivity.det.counts"] = [num("AH114"), num("AH115")]
    # energy resolution and count rate
    t["energyRes.results.peak"] = [num("G75"), num("L75")]; t["energyRes.results.er"] = [pct("G77"), pct("L77")]
    t["countRate.rate.peak"] = [num("G100"), num("K100")]
    # SPECT
    t["spect.acq.matrix"] = [txt("H153")]; t["spect.acq.isotope"] = [txt("H155")]; t["spect.acq.activity"] = [num("H154")]; t["spect.acq.peak"] = [num("H156")]
    t["spect.acq.window"] = [round(num("H157")*100, 2)]; t["spect.acq.zoom"] = [num("H158")]; t["spect.acq.orbit"] = [txt("H159")]
    t["spect.acq.radius"] = [num("X153")]; t["spect.acq.technique"] = [txt("X154")]; t["spect.acq.shape"] = [txt("X155")]; t["spect.acq.projections"] = [num("X156")]
    t["spect.acq.rate"] = [num("BJ153")]; t["spect.acq.total"] = [num("X158")]; t["spect.acq.proj1"] = [num("X159")]
    t["spect.recon.filter"] = [txt("AO153")]; t["spect.recon.order"] = [num("AO154")]; t["spect.recon.cutoff"] = [num("AO155")]; t["spect.recon.pixel"] = [num("AO156")]; t["spect.recon.atten"] = [num("AO158")]
    t["spect.spheres.minPx"] = [num(f"AK{r}") for r in range(171, 177)]
    t["spect.alignment.answer"] = [pf("Q181"), pf("Q182")]; t["spect.artifact.answer"] = [pf("Q172")]
    # video display
    t["monitor.luminance.lum"] = [num(f"J{r}") for r in range(188, 199)]
    t["monitor.uniformity.lum"] = [num(f"AA{r}") for r in range(189, 194)]
    t["monitor.visual.result"] = ["Pass"] * 5
    # dose calibrator and counting systems
    t["doseCal.well.date"] = [date("I207") and None, date("I207"), date("I208")]
    t["doseCal.well.answer"] = ["Pass", pf("Q207"), pf("Q208")]
    t["doseCal.calibrator.date"] = [None, date("AF207"), date("AF208")]; t["doseCal.calibrator.answer"] = ["Pass", pf("AN207"), pf("AN208")]
    t["doseCal.uptake.date"] = [None, date("I212"), date("I213")]; t["doseCal.uptake.answer"] = ["Pass", pf("Q212"), pf("Q213")]
    t["techQc.qc.lastDone"] = [date(f"S{r}") for r in (218, 219, 220, 221, 223)]; t["techQc.qc.answer"] = [pf(f"AB{r}") for r in (218, 219, 220, 221, 223)]
    t["techQc.review.dates"] = [txt("AH218")]
    t["interlocks.items.answer"] = ["Pass"] * 18
    ex = lambda status, value=None: {"status": status, **({"value": value} if value is not None else {})}
    expected = {
        "intrinsicUniformity": ex(pf("AO34") if all(g(f"AO{r}") == "Pass" for r in range(34, 40)) else "Fail"),
        "intrinsicArtifacts": ex(pf("AO42")),
        "systemUniformity": ex("Pass" if all(g(f"AO{r}") == "Pass" for r in range(14, 20)) else "Fail"),
        "systemArtifacts": ex(pf("AO22")),
        "intrinsicFwhm": ex(pf("Z60"), round(max(num("H64"), num("N64")), 4)),
        "extrinsicRes": ex(pf("AR140")), "sensitivity": ex(pf("AS123"), round(num("AI123")*100, 3)),
        "energyRes": ex(pf("W75")), "countRate": ex(pf("U100")), "videoDisplay": ex(pf("J201")),
        "spectRods": ex(pf("AR164")), "spectSpheres": ex(pf("AR167")), "spectArtifacts": ex(pf("Q172")), "headAlignment": ex("Pass"),
        "techQc": ex("Pass"), "interlocks": ex("Pass"), "doseCal": ex("Pass")}
    # the cells (page cells) keep only what the suite defines
    return {"case": cid, "suite": "nm-gamma-camera.olympus-suite.json", "make": "GE", "model": str(g("AM4")), "unit": {"spect": "Yes"},
            "cells": cells, "tables": t, "expected": expected}
if __name__ == "__main__":
    base = sys.argv[1]
    cases = [case(f"{base}/PAMC NM Infinia 10_13_26.xlsm", "nm-gc-01"), case(f"{base}/PAMC NM NMCT850 10_13_26.xlsm", "nm-gc-02")]
    json.dump(cases, open(sys.argv[2], "w", encoding="utf8"), indent=1, ensure_ascii=False)
    for c in cases: print(c["case"], c["model"], {k: v["status"] for k, v in c["expected"].items()})
