# Generates Olympus.Simulation/Resources/spectra/w-thNN.csv with SpekPy 2.5.4 (MIT licence). Not built; run by hand:
#   pip install spekpy==2.5.4 ; cd Olympus.Simulation/Resources/spectra ; python ../../../tools/SpectraGen/gen.py
# shift=0.5 puts SpekPy's 1 keV bin centres on integer keV (without it the centres are at n + 0.5, and rounding them with
# Python's round-half-to-even folded two bins onto every even energy and left the odd ones empty: the first version had that bug).
import spekpy as sp, numpy as np, io, hashlib
angles=[7,10,12,16]; kvs=range(40,151)
for th in angles:
    out=io.StringIO()
    out.write(f"# SpekPy {sp.__version__} tungsten anode, angle {th} deg, no added filtration (SpekPy defaults: physics model 'casim', 100 cm, 1 mAs), 1 keV bins centred at integer keV (shift=0.5)\n")
    out.write("# columns: kVp, then fluence (photons/cm^2/keV/mAs at 100 cm) for E = 1..150 keV\n")
    for kv in kvs:
        s=sp.Spek(kvp=kv, th=th, dk=1, shift=0.5)
        k,f=s.get_spectrum()
        row=np.zeros(150)
        for e,v in zip(k,f):
            i=int(round(e))
            assert abs(e-i)<1e-9, f"bin centre {e} is not an integer keV"
            if 1<=i<=150: row[i-1]=v
        out.write(str(kv)+","+",".join(f"{v:.6g}" for v in row)+"\n")
    data=out.getvalue().encode()
    open(f"w-th{th:02d}.csv","wb").write(data)
    print(th, len(data), hashlib.sha256(data).hexdigest()[:12])
