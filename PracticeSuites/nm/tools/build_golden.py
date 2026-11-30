"""Rebuilds Tests/Olympus_2.Tests/Fixtures/practice-nm-golden.json from the practice's workbooks (run on a machine with the data folder and LibreOffice):
  python3 build_golden.py "<Olympus2_DataResources folder>" "<fixture path>"
Gamma camera: completed GE workbooks (extract_ge.py), the sample readings in the dedicated-system templates (extract_templates.py), synthetic readings recalculated
by LibreOffice in the Siemens / Philips and CardioMD templates (synthesize_spectrum_cases.py). PET: extract_pet.py. A case lists only readings and the Excel's results;
an expected entry whose Excel cell was blank is left out (never read as a Pass)."""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import extract_ge, extract_templates as et, synthesize_spectrum_cases as syn, extract_pet

CHECKLISTS = {"techQc": ["techQc.qc.answer"], "doseCal": ["doseCal.calibrator.answer", "doseCal.well.answer", "doseCal.uptake.answer"], "interlocks": ["interlocks.items.answer"]}
def checklist_status(c):
    """The checklist tests have no Excel result cell: Pass when every printed answer is Pass or N/A, Fail when one is Fail, nothing when one is empty."""
    for test, keys in CHECKLISTS.items():
        if test in c.get("notPerformed", []) or not any(k in c["tables"] for k in keys): continue
        a = [v for k in keys if k in c["tables"] for v in c["tables"][k]]
        st = None if any(v is None for v in a) else ("Pass" if all(v in ("Pass", "N/A") for v in a) else "Fail")
        c["expected"][test] = {"status": st} if st else {}
def fill_defaults(c):
    """The entry view stores a fixed table's default readings (the sphere sizes, say) when a row becomes used; a stored session therefore has them, so the case does too."""
    d = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", c["suite"]), encoding="utf8"))["definition"]
    for page in d["pages"]:
        for table in page.get("tables", []):
            if table.get("rows", {}).get("mode") != "fixed": continue
            n = len(table["rows"]["labels"]); cols = table["columns"]
            def at(col, r):
                v = c["tables"].get(f"{page['id']}.{table['id']}.{col['id']}")
                return v[r] if v is not None and r < len(v) else None
            for col in cols:
                if col["kind"] != "reading" or "defaults" not in col: continue
                key = f"{page['id']}.{table['id']}.{col['id']}"
                vals = list(c["tables"].get(key, [None] * n)) + [None] * n
                vals = vals[:n]
                for r in range(n):
                    used = any(at(o, r) is not None for o in cols if o is not col and o["kind"] in ("reading", "choice", "text"))
                    if vals[r] is None and used: vals[r] = col["defaults"][r]
                if any(v is not None for v in vals): c["tables"][key] = vals
def round_inputs(c):
    """Workbook readings carry float noise (6.665757059057343 uCi); a reading is recorded to 4 decimals at most."""
    r = lambda v: round(v, 4) if isinstance(v, float) else v
    c["cells"] = {k: r(v) for k, v in c.get("cells", {}).items()}
    c["tables"] = {k: [r(v) for v in vs] for k, vs in c.get("tables", {}).items()}
def tidy(c):
    checklist_status(c)
    exp = {}
    for k, v in c["expected"].items():
        v = {a: b for a, b in v.items() if b is not None}
        if v: exp[k] = v
        else: print("  no Excel result for", c["case"], k, "(left out)")
    c["expected"] = exp
    return c

def main(base, out):
    nm = f"{base}/ReportTemplates/Report Templates/Nuclear Medicine"
    gc = f"{base}/Alaska Medical Center/GC"
    cases = [extract_ge.case(f"{gc}/2026/PAMC NM Infinia 10_13_26.xlsm", "nm-gc-01", 2026, "GE HealthCare"),
             extract_ge.case(f"{gc}/2026/PAMC NM NMCT850 10_13_26.xlsm", "nm-gc-02", 2026, "GE HealthCare"),
             extract_ge.case(f"{gc}/2025/PAMC NM Hawkeye 10_07_25.xlsm", "nm-gc-03", 2025, "GE"),
             extract_ge.case(f"{gc}/2025/PAMC NM NMCT850 10_07_25.xlsm", "nm-gc-04", 2025, "GE")]
    cases += [et.digirad(f"{nm}/Gamma Camera Template (Digirad CZT) V2 Dec 2025.xltm"), et.czt(f"{nm}/Gamma Camera Template (GE Cardiac CZT) V2 Oct 2026.xltm"),
              et.mbi(f"{nm}/Gamma Camera Template (GE MBI) V1 Dec 2025.xltm"), et.dspect(f"{nm}/Gamma Camera Template (DSPECT) V1 April 2023.xlsx")]
    sv, cm = f"{nm}/Gamma Camera Template (Siemens and Philips) V6 May 2026.xlsm", f"{nm}/Gamma Camera Template (CardioMD or c.cam) V2 May 2026.xlsx"
    cases += [syn.siemens(sv, "nm-gc-09", syn.SIEMENS_PASS), syn.cardio(cm, "nm-gc-10", syn.CARDIO_PASS), syn.siemens(sv, "nm-gc-11", syn.SIEMENS_FAIL), syn.cardio(cm, "nm-gc-12", syn.CARDIO_FAIL)]
    cases += extract_pet.cases(base)
    src = {"nm-gc-01": "Completed report, GE Infinia Hawkeye 4, October 2026", "nm-gc-02": "Completed report, GE NM/CT 850, October 2026",
           "nm-gc-03": "Completed report, GE Infinia Hawkeye, 2025 layout (copper count rate series, sensitivity in air)", "nm-gc-04": "Completed report, GE NM/CT 850, 2025 layout",
           "nm-gc-05": "Sample readings saved in Gamma Camera Template (Digirad CZT) V2", "nm-gc-06": "Sample readings saved in Gamma Camera Template (GE Cardiac CZT) V2",
           "nm-gc-07": "Sample readings saved in Gamma Camera Template (GE MBI) V1", "nm-gc-08": "Sample readings saved in Gamma Camera Template (DSPECT) V1"}
    for c in cases:
        c.setdefault("source", src.get(c["case"], ""))
        if c["case"] in ("nm-gc-05", "nm-gc-06", "nm-gc-07", "nm-gc-08"):
            # the dedicated templates leave rows blank that do not apply to the system (no Pass / Fail printed): those are N/A, never a Pass
            for key, v in c["tables"].items():
                if key == "techQc.qc.answer" or (key.startswith("doseCal.") and key.endswith(".answer")): c["tables"][key] = ["N/A" if a is None else a for a in v]
            c["source"] += "; rows the template leaves without a Pass / Fail are N/A"
        if c["case"] in ("nm-gc-06", "nm-gc-07"): c["expected"].pop("headAlignment", None)  # the cardiac CZT and MBI layers have no head alignment test
        fill_defaults(c)
        round_inputs(c)
        tidy(c)
    doc = {"source": "Completed gamma camera reports (GE Infinia Hawkeye 4 and NM/CT 850, 2026; GE Hawkeye and NM/CT 850, 2025), the sample readings saved in the Digirad CZT, GE Cardiac CZT, GE MBI "
                     "and D-SPECT templates, synthetic readings recalculated by LibreOffice in the Siemens / Philips and CardioMD templates (a passing and a failing case each), the completed 2019 GE "
                     "PET/CT report, the slice rows saved in PET Template V2 and two synthetic PET cases. Readings and the Excel's own results only, no site or serial data. Rebuilt by PracticeSuites/nm/tools/build_golden.py.",
           "cases": cases}
    json.dump(doc, open(out, "w", encoding="utf8"), indent=1, ensure_ascii=False)
    print(len(cases), "cases ->", out)

if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
