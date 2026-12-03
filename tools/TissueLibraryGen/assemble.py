"""Assemble Olympus.Simulation/Resources/tissues/{tissue-library,tracer-library}.json from the research files in research/.

Run from the repository root:  python tools/TissueLibraryGen/assemble.py
The research files (composition, mr, acoustic, perfusion, tracers) are the cited working tables; this script only reshapes them.
It never invents a value: a null in research stays absent in the library. It fails on an unknown basis or a dangling source.
Released library versions must not change: bump VERSION (TRACER_VERSION for the tracer library) and copy the old file to released/ if values change after release.
"""
import json
import re
import os
import sys

VERSION = 2
TRACER_VERSION = 1
HERE = os.path.dirname(os.path.abspath(__file__))
RESEARCH = os.path.join(HERE, "research")
OUT = os.path.join(HERE, "..", "..", "Olympus.Simulation", "Resources", "tissues")
BASES = {"reference", "measured", "proxy", "generic", "computed", "physiology"}
TISSUE_KEYS = set()


# Explicit roles where the name alone misleads. (tracer key, region name) -> role. Reason in the comment.
ROLE_OVERRIDES = {
    # ICRP 53 iodide: iodide secreted into the stomach and passed down the small intestine is a pathway, not held uptake.
    ("i123-nai", "Stomach"): "transit", ("i123-nai", "Small intestine"): "transit",
    ("i131-nai", "Stomach"): "transit", ("i131-nai", "Small intestine"): "transit",
}


def region_role(name, fraction, tracer=None):
    if (tracer, name) in ROLE_OVERRIDES:
        return ROLE_OVERRIDES[(tracer, name)]
    n = name.lower()
    if re.search(r"total body|whole body", n):
        return "wholeBody"
    if re.search(r"bladder contents|urine|excret|faec|feces", n):
        return "excretion"
    if re.search(r"contents", n) or (re.search(r"kidney", n) and fraction >= 0.3):
        return "transit"   # ICRP 53 pathway compartments: the fraction is what passes through
    if re.search(r"other organs|other tissues|remainder|remaining tissues|rest of body", n):
        return "remainder"
    return "organ"
FIELDS = ("1.5", "3.0")


def load(name):
    with open(os.path.join(RESEARCH, name + ".json"), encoding="utf-8") as f:
        return json.load(f)


class Assembler:
    def __init__(self):
        self.sources = {}
        self.used = set()
        self.errors = []

    def add_sources(self, items):
        for s in items:
            key = s["key"]
            rec = {"key": key, "citation": s.get("citation", ""), "url": s.get("url", "") or "", "retrieved": s.get("retrieved", "") or ""}
            if key in self.sources and self.sources[key]["citation"] != rec["citation"] and rec["citation"]:
                # same key, different text: keep the longer citation
                if len(rec["citation"]) > len(self.sources[key]["citation"]):
                    self.sources[key] = rec
            else:
                self.sources.setdefault(key, rec)

    def value(self, v, where_from):
        """Research value dict -> library TissueValue dict, or None when absent."""
        if not isinstance(v, dict) or v.get("value") is None or isinstance(v.get("value"), (dict, list, str)):
            return None
        basis = str(v.get("basis") or "")
        proxy_of = None
        if basis.startswith("proxy:"):
            label = basis.split(":", 1)[1].strip()
            plain = re.sub(r"\(.*\)$", "", label).strip()
            alias = {"brain": "brain-grey", "connective-tissue": "tendon"}.get(plain, plain)
            if alias in TISSUE_KEYS:
                basis, proxy_of = "proxy", alias
            else:
                basis, proxy_of = "generic", plain
        if basis not in BASES:
            self.errors.append(f"{where_from}: basis '{v.get('basis')}' is not allowed")
            return None
        src = v.get("source")
        if not src and basis == "physiology":
            src = "physiology"
            self.sources.setdefault("physiology", {"key": "physiology", "citation": "Set by physiology, not measured: no blood flow, "
                                    "uptake or MR-visible protons where the tissue has none (urine, gut contents, air, enamel); the note says which.",
                                    "url": "", "retrieved": ""})
        if not src:
            self.errors.append(f"{where_from}: value without source")
            return None
        self.used.add(src)
        out = {"value": float(v["value"]), "source": src, "where": v.get("where") or "", "basis": basis}
        if proxy_of:
            out["proxyOf"] = proxy_of
        r = v.get("range")
        if isinstance(r, list) and len(r) == 2 and all(isinstance(x, (int, float)) for x in r):
            out["range"] = sorted(float(x) for x in r)
        if v.get("note"):
            out["note"] = v["note"]
        return out

    def check_sources(self, what):
        for s in sorted(self.used):
            if s not in self.sources:
                self.errors.append(f"{what}: source '{s}' is used but not listed")


def tissue_rows():
    rows = []
    with open(os.path.join(RESEARCH, "tissues.md"), encoding="utf-8") as f:
        for line in f:
            parts = [p.strip() for p in line.strip().strip("|").split("|")]
            if len(parts) >= 3 and parts[0] and parts[0] not in ("key",) and not parts[0].startswith("---"):
                rows.append((parts[0], parts[1], parts[2]))
    return rows


def build_tissues():
    a = Assembler()
    comp, mr, ac, pf = load("composition"), load("mr"), load("acoustic"), load("perfusion")
    for d in (comp, mr, ac, pf):
        a.add_sources(d.get("sources", []))
    tissues = []
    TISSUE_KEYS.update(k for k, _, _ in tissue_rows())
    for key, name, group in tissue_rows():
        c = comp["tissues"].get(key)
        if c is None:
            a.errors.append(f"{key}: no composition")
            continue
        cb = str(c.get("basis") or "reference")
        cproxy = cb.split(":", 1)[1] if cb.startswith("proxy:") else None
        cb = "proxy" if cproxy else cb
        a.used.add(c["compositionSource"])
        a.used.add(c["densitySource"])
        composition = {"massFractionsPercent": c["massFractionsPercent"], "source": c["compositionSource"],
                       "where": c.get("compositionWhere", ""), "basis": cb}
        if cproxy:
            composition["proxyOf"] = cproxy
        if c.get("note"):
            composition["note"] = c["note"]
        density = {"value": float(c["densityGPerCm3"]), "source": c["densitySource"], "where": c.get("densityWhere", ""), "basis": cb}
        if cproxy:
            density["proxyOf"] = cproxy
        t = {"key": key, "displayName": name, "group": group, "composition": composition, "densityGPerCm3": density}

        m = mr["tissues"].get(key, {})
        by_field = {}
        for fld in FIELDS:
            f = m.get(fld, {})
            vals = {n: a.value(f.get(n), f"{key}.mr.{fld}.{n}") for n in ("protonDensity", "t1Ms", "t2Ms", "t2StarMs")}
            if any(vals.values()):
                by_field[fld] = {k: v for k, v in vals.items() if v}
        mrv = {"byFieldTesla": by_field}
        for n in ("adcMm2PerS", "fatFraction", "magneticSusceptibilityPpm"):
            v = a.value(m.get(n), f"{key}.mr.{n}")
            if v:
                mrv[n] = v
        if by_field or len(mrv) > 1:
            t["mr"] = mrv

        x = ac["tissues"].get(key, {})
        acoustic = {}
        for src_name, dst in (("speedOfSoundMPerS", "speedOfSoundMPerS"), ("acousticDensityGPerCm3", "densityGPerCm3"),
                              ("attenuationDbPerCmPerMHz", "attenuationDbPerCmPerMHz"), ("frequencyExponent", "frequencyExponent"),
                              ("nonlinearityBOverA", "nonlinearityBOverA"), ("backscatterRelativeDb", "backscatterRelativeDb")):
            v = a.value(x.get(src_name), f"{key}.acoustic.{src_name}")
            if v:
                acoustic[dst] = v
        e = x.get("echogenicity")
        label = e.get("value") if isinstance(e, dict) else e
        if isinstance(label, str) and label:
            acoustic["echogenicity"] = label
        if acoustic:
            t["acoustic"] = acoustic

        p = pf["tissues"].get(key, {})
        perf = {}
        for n in ("bloodVolumeFraction", "perfusionMlPer100gPerMin", "extravascularExtracellularVolumeFraction", "kTransPerMin",
                  "regionalBloodVolumeMl"):
            v = a.value(p.get(n), f"{key}.perfusion.{n}")
            if v:
                perf[n] = v
        if perf:
            t["perfusion"] = perf
        tissues.append(t)

    lib = {"key": "tissue-library", "version": VERSION}
    bold = {}
    for n, v in (mr.get("bold") or {}).items():
        name = n.replace("boldSignalChangePercent1_5T", "signalChangePercent1.5").replace("boldSignalChangePercent3T", "signalChangePercent3.0")
        tv = a.value(v, f"bold.{n}")
        if tv:
            bold[name] = tv
    if bold:
        lib["bold"] = {"values": bold}
    fat = mr.get("fat") or {}
    peaks = fat.get("spectrum", {}).get("peaks") if isinstance(fat.get("spectrum"), dict) else None
    if peaks:
        fb = {}
        for fld in FIELDS:
            vals = {n: a.value((fat.get(fld) or {}).get(n), f"fat.{fld}.{n}") for n in ("t1Ms", "t2Ms", "t2StarMs")}
            if any(vals.values()):
                fb[fld] = {"protonDensity": None, **{k: v for k, v in vals.items() if v}}
        sp = fat["spectrum"]
        a.used.add(sp["source"])
        lib["fatSpectrum"] = {"peaks": [{"offsetPpm": float(pk["offsetPpm"]), "relativeAmplitude": float(pk["relativeAmplitude"])} for pk in peaks],
                              "source": sp["source"], "where": sp.get("where", ""), "byFieldTesla": fb}
    agents = []
    for ag in (pf.get("contrastAgents") or {}).get("agents", []):
        vals = {n: a.value(v, f"contrast.{ag.get('key')}.{n}") for n, v in (ag.get("values") or {}).items()}
        vals = {k: v for k, v in vals.items() if v}
        if vals:
            agents.append({"key": ag["key"], "displayName": ag["displayName"], "kind": ag["kind"],
                           "distribution": ag.get("distribution", ""), "values": vals})
    if agents:
        lib["contrastAgents"] = agents
    a.check_sources("tissue library")
    lib["sources"] = [a.sources[k] for k in sorted(a.used) if k in a.sources]
    lib["tissues"] = tissues
    return lib, a.errors


def build_tracers(tissue_keys):
    a = Assembler()
    tr = load("tracers")
    a.add_sources(tr.get("sources", []))
    out = []
    for key, t in tr["tracers"].items():
        hl = a.value(t.get("halfLifeMin"), f"{key}.halfLifeMin")
        if not hl:
            a.errors.append(f"{key}: no half-life")
            continue
        regions = []
        for r in t.get("regions", []):
            fr = a.value(r.get("fraction"), f"{key}.{r.get('region')}.fraction")
            if not fr:
                continue
            reg = {"region": r["region"], "role": region_role(r["region"], fr["value"], key), "tissueKeys": r.get("tissueKeys", []), "fraction": fr,
                   "uptakeHalfTimeH": r.get("uptakeHalfTimeH"),
                   "retention": [{"a": float(x["a"]), "tHalfH": x.get("tHalfH"), "infinite": bool(x.get("infinite", False))}
                                 for x in r.get("retention", []) if x.get("a") is not None]}
            ca = a.value(r.get("cumulatedActivityH"), f"{key}.{r['region']}.cumulatedActivityH")
            if ca:
                reg["cumulatedActivityH"] = ca
            if r.get("note"):
                reg["note"] = r["note"]
            regions.append(reg)
        emissions = []
        for e in t.get("emissions", []):
            if e.get("keV") is not None and e.get("yieldPerDecay") is not None:
                if e.get("source"):
                    a.used.add(e["source"])
                emissions.append({k: e[k] for k in ("keV", "yieldPerDecay", "type", "source", "where") if e.get(k) is not None})
        suv = {k: a.value(v, f"{key}.suv.{k}") for k, v in (t.get("normalSuv") or {}).items()}
        rec = {"key": key, "displayName": t["displayName"], "nuclide": t["nuclide"], "halfLifeMin": hl, "emissions": emissions,
               "positronYield": a.value(t.get("positronYield"), f"{key}.positronYield"),
               "typicalActivityMBq": a.value(t.get("typicalActivityMBq"), f"{key}.typicalActivityMBq"),
               "uptakeTimeMin": a.value(t.get("uptakeTimeMin"), f"{key}.uptakeTimeMin"),
               "model": t.get("model", ""), "regions": regions,
               "normalSuv": {k: v for k, v in suv.items() if v} or None,
               "excretion": json.dumps(t["excretion"]) if isinstance(t.get("excretion"), (dict, list)) else t.get("excretion"),
               "note": t.get("note")}
        out.append({k: v for k, v in rec.items() if v is not None})
    a.check_sources("tracer library")
    lib = {"key": "tracer-library", "version": TRACER_VERSION, "sources": [a.sources[k] for k in sorted(a.used) if k in a.sources], "tracers": out}
    return lib, a.errors


def main():
    tissues, e1 = build_tissues()
    tracers, e2 = build_tracers({t["key"] for t in tissues["tissues"]})
    errors = e1 + e2
    for e in errors:
        print("ERROR:", e, file=sys.stderr)
    if errors and "--force" not in sys.argv:
        sys.exit(1)
    os.makedirs(OUT, exist_ok=True)
    for name, lib in (("tissue-library", tissues), ("tracer-library", tracers)):
        with open(os.path.join(OUT, name + ".json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(lib, f, indent=1, ensure_ascii=False)
            f.write("\n")
    print(f"{len(tissues['tissues'])} tissue classes, {len(tracers['tracers'])} tracers, "
          f"{len(tissues['sources'])} + {len(tracers['sources'])} sources")


if __name__ == "__main__":
    main()
