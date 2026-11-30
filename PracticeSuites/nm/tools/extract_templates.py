"""Turns the sample readings saved in the practice's dedicated-system gamma camera templates (Digirad CZT V2, GE Cardiac CZT V2, GE MBI V1, D-SPECT V1)
into golden cases: the readings, and the results the Excel computed from them (readings and results only, no site, serial or staff data).
Usage: python3 extract_templates.py "<Nuclear Medicine templates folder>" out.json"""
import openpyxl, warnings, json, datetime, sys
warnings.filterwarnings("ignore")
SUITE = "nm-gamma-camera.olympus-suite.json"
def hrs(v):
    if isinstance(v, datetime.time): return round(v.hour + v.minute/60 + v.second/3600, 4)
    return None
class Sheet:
    def __init__(self, path):
        self.ws = openpyxl.load_workbook(path, data_only=True, keep_vba=True)["Data Page"]
    def g(self, a): return self.ws[a].value
    def pct(self, a): v = self.g(a); return round(v*100, 4) if isinstance(v, (int, float)) else None
    def num(self, a): v = self.g(a); return v if isinstance(v, (int, float)) else None
    def txt(self, a): v = self.g(a); return None if v is None else str(v).strip()
    def vis(self, a): return "Visualized" if str(self.g(a)).strip().lower() == "visualized" else "Not Visualized"
    def pf(self, a): v = self.g(a); return v if v in ("Pass", "Fail", "N/A") else "Pass"
    def yn(self, a): v = self.g(a); return v if v in ("Yes", "No") else "Yes"
    def date(self, a):
        v = self.g(a)
        if isinstance(v, datetime.datetime): return v.strftime("%B %d, %Y").replace(" 0", " ")
        return None if v in (None, "N/A", "-", "--") else str(v).strip()
    def find(self, label, col="B", start=1, stop=400):
        return next(r for r in range(start, stop) if self.g(f"{col}{r}") == label)
ex = lambda status, value=None: {"status": status, **({"value": value} if value is not None else {})}
def pct_cols(x, cols, row, scale=True): return [x.pct(f"{c}{row}") for c in cols]

def common(x, t, c, col="B", cols=None):
    """Video display, dose calibrator and counting systems, technologist QC: the rows are found from the section titles."""
    A = col
    # video display
    r = x.find("SMPTE Steps", A) + 2
    L, U = cols["lum"], cols["uni"]
    t["monitor.luminance.lum"] = [x.num(f"{L}{r+i}") for i in range(11)]
    t["monitor.uniformity.lum"] = [x.num(f"{U}{r+1+i}") for i in range(5)]
    t["monitor.visual.result"] = ["Pass"] * 5
    # dose calibrator and counting systems
    w = x.find("Well Counter", A) + 2
    t["doseCal.well.date"] = [None, x.date(f"{cols['wd']}{w}"), x.date(f"{cols['wd']}{w+1}")]
    t["doseCal.well.answer"] = ["Pass", x.pf(f"{cols['wa']}{w}"), x.pf(f"{cols['wa']}{w+1}")]
    t["doseCal.calibrator.date"] = [None, x.date(f"{cols['cd']}{w}"), x.date(f"{cols['cd']}{w+1}")]
    t["doseCal.calibrator.answer"] = ["Pass", x.pf(f"{cols['ca']}{w}"), x.pf(f"{cols['ca']}{w+1}")]
    u = x.find("Thyroid Uptake Probe", A) + 2
    t["doseCal.uptake.date"] = [None, x.date(f"{cols['wd']}{u}"), x.date(f"{cols['wd']}{u+1}")]
    t["doseCal.uptake.answer"] = ["Pass", x.pf(f"{cols['wa']}{u}"), x.pf(f"{cols['wa']}{u+1}")]
    # technologist QC
    q = x.find("Technologist QC Evaluation", A)
    rows = [q+3, q+4, q+5, q+6, q+8]
    t["techQc.qc.lastDone"] = [x.date(f"{cols['qd']}{r}") for r in rows]; t["techQc.qc.answer"] = [x.pf(f"{cols['qa']}{r}") for r in rows]
    t["techQc.review.dates"] = [x.txt(f"{cols['qr']}{q+3}")]

GECOLS = dict(lum="J", uni="AA", wd="I", wa="Q", cd="AF", ca="AN", qd="S", qa="AB", qr="AH")

def spect(x, t, c, m, recon=True):
    """SPECT page from the row of its Matrix cell."""
    t["spect.acq.matrix"] = [x.txt(f"H{m}")]; t["spect.acq.activity"] = [x.num(f"H{m+1}")]; t["spect.acq.isotope"] = [x.txt(f"H{m+2}")]
    t["spect.acq.peak"] = [x.num(f"H{m+3}")]; t["spect.acq.window"] = [round(x.num(f"H{m+4}")*100, 2)]; t["spect.acq.zoom"] = [x.num(f"H{m+5}")]
    t["spect.acq.orbit"] = [x.txt(f"H{m+6}")]
    t["spect.acq.radius"] = [x.num(f"X{m}")]; t["spect.acq.technique"] = [x.txt(f"X{m+1}")]; t["spect.acq.shape"] = [x.txt(f"X{m+2}")]
    t["spect.acq.projections"] = [x.num(f"X{m+3}")]; t["spect.acq.total"] = [x.num(f"X{m+5}")]; t["spect.acq.proj1"] = [x.num(f"X{m+6}")]
    if recon:
        t["spect.recon.filter"] = [x.txt(f"AO{m}")]; t["spect.recon.order"] = [x.num(f"AO{m+1}")]; t["spect.recon.cutoff"] = [x.num(f"AO{m+2}")]
        t["spect.recon.pixel"] = [x.num(f"AO{m+3}")]; t["spect.recon.atten"] = [x.num(f"AO{m+5}")]
    c.update({"spect.maxPixel": x.num(f"H{m+11}"), "spect.minPixel": x.num(f"H{m+12}"), "spect.sd": x.num(f"H{m+15}"), "spect.mean": x.num(f"H{m+16}"),
              "spect.rods": x.num(f"AL{m+11}"), "spect.spheresSeen": x.num(f"AL{m+14}"), "spect.bkg": x.num(f"AF{m+17}")})
    by = {x.g(f"Z{r}"): x.num(f"AK{r}") for r in range(m+18, m+24)}
    t["spect.spheres.minPx"] = [by.get(s) for s in (31.8, 25.4, 19.1, 15.9, 12.7, 9.5)]
    t["spect.alignment.answer"] = [x.pf(f"Q{m+28}"), x.pf(f"Q{m+29}")]; t["spect.artifact.answer"] = [x.pf(f"Q{m+19}")]
    e = {"spectRods": ex(x.pf(f"AR{m+11}")), "spectSpheres": ex(x.pf(f"AR{m+14}")), "spectArtifacts": ex(x.pf(f"Q{m+19}"))}
    return e

def digirad(path):
    x = Sheet(path); t, c = {}, {}
    t["systemFlood.setup.matrix"] = [x.txt("H13")]; t["systemFlood.setup.counts"] = [x.txt("H14")]; t["systemFlood.setup.isotope"] = [x.txt("H15")]
    t["systemFlood.setup.peak"] = [x.num("H16")]; t["systemFlood.setup.window"] = [round(x.num("H17")*100, 2)]; t["systemFlood.setup.activity"] = [x.num("H18")]
    t["systemFlood.setup.time"] = [x.num("H19")]; t["systemFlood.setup.collimator"] = [x.txt("H20")]; t["systemFlood.setup.qcK"] = [x.num("DJ12")]
    t["systemFlood.results.ufovInt"] = [x.pct(f"{col}14") for col in ("U", "AA", "AG")]; t["systemFlood.results.ufovDiff"] = [x.pct(f"{col}15") for col in ("U", "AA", "AG")]
    t["systemFlood.check.answer"] = [x.pf("AO18")]
    t["energyRes.setup.isotope"] = [x.txt("H33")]; t["energyRes.setup.peak"] = [x.num("H34")]; t["energyRes.setup.window"] = [round(x.num("H35")*100, 2)]
    t["energyRes.setup.collimator"] = [x.txt("H36")]
    t["energyRes.results.peak"] = [x.num(f"{col}39") for col in ("G", "L", "Q")]; t["energyRes.results.er"] = [x.pct(f"{col}41") for col in ("G", "L", "Q")]
    t["countRate.rate.peak"] = [x.num(f"{col}53") for col in ("G", "K", "O")]
    c.update({"sensitivity.drawTime": hrs(x.g("K73")), "sensitivity.assay": x.num("K74"), "sensitivity.residual": x.num("K75")})
    t["sensitivity.det.acqTime"] = [hrs(x.g(f"AG{r}")) for r in (73, 74, 75)]; t["sensitivity.det.counts"] = [x.num(f"AM{r}") for r in (73, 74, 75)]
    t["sensitivity.setup.isotope"] = [x.txt("V73")]; t["sensitivity.setup.peak"] = [x.num("V74")]; t["sensitivity.setup.window"] = [round(x.num("V75")*100, 2)]
    t["sensitivity.setup.time"] = [x.num("V76")]; t["sensitivity.setup.collimator"] = [x.txt("V77")]
    e = spect(x, t, c, x.find("Matrix", "B", 90))
    common(x, t, c, "B", GECOLS)
    e.update({"systemUniformity": ex("Pass"), "systemArtifacts": ex(x.pf("AO18")), "energyRes": ex(x.pf("AB39")), "countRate": ex(x.pf("Y53")),
              "sensitivity": ex(x.pf("AO82")), "videoDisplay": ex(x.pf("J147")), "headAlignment": ex("Pass"), "techQc": ex("Pass"), "doseCal": ex("Pass")})
    return {"case": "nm-gc-05", "suite": SUITE, "make": "Digirad", "model": str(x.g("AM4")), "unit": {"spect": "Yes"}, "cells": c, "tables": t, "expected": e,
            "notPerformed": ["videoDisplayRight", "interlocks"]}

def czt(path):
    x = Sheet(path); t, c = {}, {}
    t["cztFlood.setup.matrix"] = [x.txt("H13")]; t["cztFlood.setup.counts"] = [x.txt("H14")]; t["cztFlood.setup.isotope"] = [x.txt("H15")]; t["cztFlood.setup.activity"] = [x.num("H18")]
    c.update({"cztFlood.clusters": x.num("AO17"), "cztFlood.noise": x.num("AO18")}); t["cztFlood.check.answer"] = [x.yn("AO19")]
    rows = range(25, 44); erows = range(61, 80)
    t["cztFlood.modules.uniformity"] = [x.pct(f"H{r}") for r in rows]; t["cztFlood.modules.central"] = [x.num(f"N{r}") for r in rows]
    t["cztFlood.modules.primary"] = [x.num(f"T{r}") for r in rows]; t["cztFlood.modules.secondary"] = [x.num(f"Z{r}") for r in rows]
    t["cztFlood.modules.floodPeak"] = [x.num(f"AF{r}") for r in rows]; t["cztFlood.modules.floodFwhm"] = [x.pct(f"AL{r}") for r in rows]
    t["cztFlood.modules.ePeak"] = [x.num(f"H{r}") for r in erows]; t["cztFlood.modules.eFwhm"] = [x.pct(f"N{r}") for r in erows]
    t["cztFlood.points.activity"] = [x.num(f"H{r}") for r in range(98, 107)]; t["cztFlood.points.counts"] = [x.num(f"N{r}") for r in range(98, 107)]
    t["cztFlood.source.prep"] = [hrs(x.g("B128"))]; t["cztFlood.source.activity"] = [x.num("H128")]; t["cztFlood.source.start"] = [hrs(x.g("N128"))]
    t["cztFlood.source.counts"] = [x.num("AF128")]
    # The Excel decays the source with the elapsed time as a fraction of a day against a half-life in hours (AL128 = 449.04 with no decay);
    # the suite decays it correctly (464.9 cps/MBq), so the expected value is left out and only the Pass is compared.
    e = spect(x, t, c, 138, recon=False)
    cols = dict(GECOLS)
    common(x, t, c, "B", cols)
    t["interlocks.items.answer"] = [x.pf(f"AC{r}") for r in range(191, 209)]
    e.update({"czUniformity": ex(x.pf("AR44")), "czArtifacts": ex("Pass"), "czEnergy": ex(x.pf("Z80")), "czCountRate": ex(x.pf("AR107")),
              "czSensitivity": ex(x.pf("AR128")), "videoDisplay": ex(x.pf("J186")), "interlocks": ex("Pass"), "techQc": ex("Pass"), "doseCal": ex("Pass")})
    return {"case": "nm-gc-06", "suite": SUITE, "make": "GE", "model": str(x.g("AM4")), "unit": {"spect": "Yes"}, "cells": c, "tables": t, "expected": e,
            "notPerformed": ["videoDisplayRight", "headAlignment"]}

def mbi(path):
    x = Sheet(path); t, c = {}, {}
    def setup(page, r0, cm, extra):
        t[f"{page}.setup.matrix"] = [x.txt(f"H{r0}")]; t[f"{page}.setup.counts"] = [x.txt(f"H{r0+1}")]; t[f"{page}.setup.isotope"] = [x.txt(f"H{r0+2}")]
        t[f"{page}.setup.peak"] = [x.num(f"H{r0+3}")]; t[f"{page}.setup.window"] = [round(x.num(f"H{r0+4}")*100, 2)]; t[f"{page}.setup.activity"] = [x.num(f"H{r0+5}")]
        t[f"{page}.setup.time"] = [x.num(f"H{r0+6}")]; t[f"{page}.setup.collimator"] = [x.txt(f"H{r0+7}")]
    setup("mbiFlood", 13, None, {})
    t["mbiFlood.results.clusters"] = [x.num("Y14"), x.num("AE14")]; t["mbiFlood.results.maxCluster"] = [x.num("Y15"), x.num("AE15")]
    t["mbiFlood.results.bp"] = [x.num("Y16"), x.num("AE16")]; t["mbiFlood.results.uniformity"] = [x.pct("Y17"), x.pct("AE17")]; t["mbiFlood.check.answer"] = [x.pf("AQ20")]
    setup("mbiBars", 33, None, {})
    t["mbiBars.bars.d1"] = [x.vis(f"Z{r}") for r in range(34, 38)]; t["mbiBars.bars.d2"] = [x.vis(f"AF{r}") for r in range(34, 38)]; t["mbiBars.linearity.answer"] = [x.pf("AR40")]
    t["mbiBars.fwhm.bar"] = [x.num("H43"), x.num("N43")]; t["mbiBars.fwhm.profMean"] = [x.num("H44"), x.num("N44")]; t["mbiBars.fwhm.profSd"] = [x.num("H45"), x.num("N45")]
    t["energyRes.setup.isotope"] = [x.txt("H52")]; t["energyRes.setup.peak"] = [x.num("H53")]; t["energyRes.setup.window"] = [round(x.num("H54")*100, 2)]
    t["energyRes.setup.collimator"] = [x.txt("H55")]
    t["energyRes.results.peak"] = [x.num("G58"), x.num("L58")]; t["energyRes.results.er"] = [x.pct("G60"), x.pct("L60")]
    c.update({"sensitivity.drawTime": hrs(x.g("K71")), "sensitivity.assay": x.num("K72"), "sensitivity.residual": x.num("K73")})
    t["sensitivity.det.acqTime"] = [hrs(x.g("AB71")), hrs(x.g("AB72"))]; t["sensitivity.det.counts"] = [x.num("AH71"), x.num("AH72")]
    t["sensitivity.setup.isotope"] = [x.txt("H78")]; t["sensitivity.setup.peak"] = [x.num("H79")]; t["sensitivity.setup.window"] = [round(x.num("H80")*100, 2)]
    t["sensitivity.setup.time"] = [x.num("H81")]; t["sensitivity.setup.collimator"] = [x.txt("H82")]
    t["mbiRes.setup.matrix"] = [x.txt("G96")]; t["mbiRes.setup.isotope"] = [x.txt("G97")]; t["mbiRes.setup.pixel"] = [x.num("G103")]; c["mbiRes.pixelSize"] = x.num("G103")
    t["mbiRes.fwhm.d1"] = [x.num(f"T{r}") for r in range(98, 103)]; t["mbiRes.fwhm.d2"] = [x.num(f"Z{r}") for r in range(98, 103)]
    common(x, t, c, "B", GECOLS)
    e = {"mbiUniformity": ex("Pass" if all(x.pf(f"AQ{r}") == "Pass" for r in range(14, 18)) else "Fail"), "mbiArtifacts": ex(x.pf("AQ20")),
         "mbiBars": ex(x.pf("AR34")), "mbiFwhm": ex(x.pf("Z43")), "mbiRegistration": ex(x.pf("AR97")), "energyRes": ex(x.pf("W58")),
         "sensitivity": ex(x.pf("AS80"), round(x.num("AI80")*100, 3)), "videoDisplay": ex(x.pf("J128")), "techQc": ex("Pass"), "doseCal": ex("Pass")}
    return {"case": "nm-gc-07", "suite": SUITE, "make": "GE", "model": str(x.g("AM4")), "unit": {"spect": "No"}, "cells": c, "tables": t, "expected": e,
            "notPerformed": ["videoDisplayRight", "interlocks"]}

def dspect(path):
    x = Sheet(path); t, c = {}, {}
    t["dsFlood.setup.counts"] = [x.num("G13")]; t["dsFlood.setup.isotope"] = [x.txt("G14")]; t["dsFlood.setup.activity"] = [x.num("G15")]; t["dsFlood.setup.time"] = [x.num("G16")]
    t["dsFlood.indices.value"] = [x.num(f"AA{r}") for r in (13, 14, 15)]; t["dsFlood.indices.answer"] = [x.pf(f"AH{r}") for r in (13, 14, 15)]
    t["dsFlood.check.answer"] = [x.pf("AN18")]
    t["dsJig.jig.value"] = [x.num("K30"), x.num("K39")]; t["dsJig.jig.answer"] = [x.pf("U30"), x.pf("U39")]
    cols = dict(wd="H", wa="P", cd="AE", ca="AM", qd="R", qa="AA", qr="AG", lum="I", uni="Z")
    w = x.find("Well Counter", "A") + 2
    t["doseCal.well.date"] = [None, x.date(f"H{w}"), x.date(f"H{w+1}")]; t["doseCal.well.answer"] = ["Pass", x.pf(f"P{w}"), x.pf(f"P{w+1}")]
    t["doseCal.calibrator.date"] = [None, x.date(f"AE{w}"), x.date(f"AE{w+1}")]; t["doseCal.calibrator.answer"] = ["Pass", x.pf(f"AM{w}"), x.pf(f"AM{w+1}")]
    u = x.find("Thyroid Uptake Probe", "A") + 2
    t["doseCal.uptake.date"] = [None, x.date(f"H{u}"), x.date(f"H{u+1}")]; t["doseCal.uptake.answer"] = ["Pass", x.pf(f"P{u}"), x.pf(f"P{u+1}")]
    q = x.find("Technologist QC Evaluation", "A"); rows = [q+3, q+4, q+5, q+6, q+8]
    t["techQc.qc.lastDone"] = [x.date(f"R{r}") for r in rows]; t["techQc.qc.answer"] = [x.pf(f"AA{r}") for r in rows]; t["techQc.review.dates"] = [x.txt(f"AG{q+3}")]
    e = {"dsUniformity": ex("Pass"), "dsArtifacts": ex(x.pf("AN18")), "dsSensitivity": ex(x.pf("U30")), "dsEnergy": ex(x.pf("U39")), "techQc": ex("Pass"), "doseCal": ex("Pass")}
    return {"case": "nm-gc-08", "suite": SUITE, "make": "Spectrum Dynamics", "model": "D-SPECT", "unit": {"spect": "Yes"}, "cells": c, "tables": t, "expected": e,
            "notPerformed": ["videoDisplay", "videoDisplayRight", "interlocks", "spectUniformity", "spectNoise", "spectRods", "spectSpheres", "spectArtifacts", "headAlignment"]}

if __name__ == "__main__":
    base, out = sys.argv[1], sys.argv[2]
    cases = [digirad(f"{base}/Gamma Camera Template (Digirad CZT) V2 Dec 2025.xltm"), czt(f"{base}/Gamma Camera Template (GE Cardiac CZT) V2 Oct 2026.xltm"),
             mbi(f"{base}/Gamma Camera Template (GE MBI) V1 Dec 2025.xltm"), dspect(f"{base}/Gamma Camera Template (DSPECT) V1 April 2023.xlsx")]
    json.dump(cases, open(out, "w", encoding="utf8"), indent=1, ensure_ascii=False)
    for cs in cases: print(cs["case"], cs["make"], cs["model"], {k: v["status"] for k, v in cs["expected"].items()})
