import json, math
R="2026-12-02"; OUT="/home/claude/phantom-research/acoustic.json"
S=[
 ("culjat2010","Culjat MO, Goldenberg D, Tewari P, Singh RS. A review of tissue substitutes for ultrasound imaging. Ultrasound Med Biol 2010;36(6):861-873","https://www.ccn.ucla.edu/wiki/images/2/26/Culjat2010.pdf"),
 ("mcgarry2020","McGarry CK et al. Tissue mimicking materials for imaging and therapy phantoms: a review. Phys Med Biol 2020;65:23TR01 (Table 4 from IEC 60601-2-37, ICRU 61, Mast 2000, Culjat 2010)","https://discovery-pp.ucl.ac.uk/10134606/1/McGarry_2020_Phys._Med._Biol._65_23TR01.pdf"),
 ("suomi2018","Suomi V, Jaros J, Treeby B, Cleveland R. Full modelling of high-intensity focused ultrasound and thermal heating in the kidney using realistic patient models. IEEE TBME 2018 (arXiv:1708.02860), Table 1 (typical values from Mast 2000; kidney spread from Turnbull 1989)","https://arxiv.org/pdf/1708.02860"),
 ("scott2017","Scott SJ, Adams MS, Salgaonkar V, Sommer FG, ..., Diederich CJ. Theoretical investigation of transgastric and intraductal approaches for ultrasound-based thermal therapy of the pancreas. J Ther Ultrasound 2017;5:10, Table 1 (values from Duck 1990 [ref 52] and Prakash 2012 [ref 16])","https://jtultrasound.biomedcentral.com/articles/10.1186/s40349-017-0090-2/tables/1"),
 ("sode-pinton","Sode M, Pinton G. Spatially heterogeneous power-law attenuation with multiple relaxation mechanisms for ultrasound modeling. arXiv:2606.11103, Table 3 (fat: Errabolu 1987; muscle: Korta Martiartu 2021; liver: Lin/Chen/Sehgal 1986-87; skin: Edwards 1988, Youssef 2018)","https://arxiv.org/pdf/2606.11103"),
 ("frizzell1981","Frizzell LA, Gindorf JD. Measurement of ultrasonic velocity in several biological tissues. Ultrasound Med Biol 1981;7(4):385-387, Table 1 (100 MHz, 23-26 C)","https://scispace.com/pdf/measurement-of-ultrasonic-velocity-in-several-biological-4z1don7hp9.pdf"),
 ("goss1980","Goss SA, Johnston RL, Dunn F. Compilation of empirical ultrasonic properties of mammalian tissues. II. J Acoust Soc Am 1980;68(1):93-108, Table I (text extraction partly garbled)","https://scispace.com/pdf/compilation-of-empirical-ultrasonic-properties-of-mammalian-4ip4j9x24l.pdf"),
 ("szabo-rad225","Stanford RAD 225 lecture slides, Class 3 (tables labelled Szabo and Duck); secondary source","https://web.stanford.edu/class/rad225/subdir/Class3.pdf"),
 ("jimenez2014","Jimenez N, Redondo J, Sanchez-Morcillo V, Camarena F, Hou Y, Konofagou EE. Nonlinear acoustics FDTD method including frequency power law attenuation for soft tissue modeling. arXiv:1401.6669, Table II (exponents after Hill, Bamber & ter Haar 2004)","https://arxiv.org/pdf/1401.6669"),
 ("bjorno1992","Bjorno L. Acoustic nonlinearity parameter B/A of biological media. Proc Inst Acoust 1992;14(3):129-144, Table I","https://www.ioa.org.uk/system/files/publications/L%20BJ%C3%98RN%C3%98%20ACOUSTIC%20NONLINEARITY%20PARAMETER%20B-A%20OF%20BIOLOGICAL%20MEDIA.pdf"),
 ("nowicki2024","Nowicki A et al. Ultrasound imaging of nonlinear media response using a pressure-dependent nonlinearity index. Arch Acoust 2024;49(4):557-563, Introduction (B/A values quoted from Duck 2002, Varray 2010, Zhang 2001)","https://www.ippt.pan.pl/repository/open/o9184.pdf"),
 ("statpearls-biometry","StatPearls: Ultrasound Biometry (ed. Tripathy K), updated 2024-01-11","https://www.statpearls.com/point-of-care/144077"),
 ("deja-ophthalmic","Deja K, Witek M, Tobola A, Zaleska-Zmijewska A, Klekot G, Skopinski P. History of sonography in ophthalmology","https://publikacje.pan.pl/Content/130246"),
 ("wear2000","Wear KA. The effects of frequency-dependent attenuation and dispersion on sound speed measurements: applications in human trabecular bone. IEEE TUFFC 2000;47(1):265-273","https://pmc.ncbi.nlm.nih.gov/articles/PMC9207814/"),
 ("hansen2016","Hansen KL, Nielsen MB, Ewertsen C. Ultrasonography of the kidney: a pictorial review. Diagnostics 2016;6(1):2","https://www.mdpi.com/2075-4418/6/1/2"),
 ("wfumb-ch17","Kim SH, Cantisani V, Bertolotto M. Ultrasound of the kidneys and adrenal glands. WFUMB Course Book, ch. 17","https://arts.units.it/bitstream/11368/2991851/2/Chapter_17.pdf"),
 ("sirli2016","Sirli R, Sporea I. Course of Abdominal Ultrasound for Students. Ed. Victor Babes, Timisoara, 2016","https://www.umft.ro/wp-content/uploads/2021/10/Course_of_abdominal_ultrasound_for_students_EN_ebook.pdf"),
 ("kim2016","Kim SY, Cheon JH, Seo WJ, Yang GY, Choi YM, Kim KH. A pictorial review of signature patterns living in musculoskeletal ultrasonography. Korean J Pain 2016;29(4):217-228","https://synapse.koreamed.org/articles/1159649"),
 ("acep-msk","Gullett JP, Swanson JF. Musculoskeletal ultrasound - overview. ACEP Sonoguide, 2025-10-09","https://www.acep.org/sonoguide/basic/msk"),
 ("russell2022","Russell MD, Orloff LA. Ultrasonography of the thyroid, parathyroids, and beyond. HNO 2022;70(5):333-344","https://link.springer.com/article/10.1007/s00106-022-01162-0"),
 ("lotti2021","Lotti F, Bertolotto M, Maggi M. Historical trends for the standards in scrotal ultrasonography. Andrology 2021;9:1331-1355","https://arts.units.it/bitstream/11368/2991847/4/andr.13062.pdf"),
]
sources=[{"key":k,"citation":c,"url":u,"retrieved":R} for k,c,u in S]
NP=0.08686  # Np/m -> dB/cm
def f(v,src,where,basis,rng=None,note=None,**x):
    d={"value":v,"source":src,"where":where,"basis":basis}
    if rng is not None: d["range"]=rng
    if note: d["note"]=note
    d.update(x); return d
def nul(note): return {"value":None,"source":None,"where":None,"basis":None,"note":note}
def px(base,key,why):
    d=dict(base); d["basis"]=f"proxy:{key}"; d["note"]=why+((" | source note: "+base["note"]) if base.get("note") else ""); d.pop("range",None) if False else None; return d
C="Table 1, p.863"; M="Table 4, p.16"; SU="Table 1"; SC="Table 1 (Duck 1990)"; SP="Table 3"
T={}
FIELDS=["speedOfSoundMPerS","acousticDensityGPerCm3","attenuationDbPerCmPerMHz","frequencyExponent","nonlinearityBOverA","backscatterRelativeDb","echogenicity"]
def put(k,**kw):
    T[k]={fl:kw.get(fl) or nul("no value found in opened sources") for fl in FIELDS}
def ref(k,fl): return T[k][fl]

# ---------- measured anchors ----------
put("air",
 speedOfSoundMPerS=f(330,"culjat2010",C+", 'Air'","measured",[330,344],note="szabo-rad225: 344 m/s at 25 C"),
 acousticDensityGPerCm3=f(0.0012,"culjat2010",C+", 'Air' (1.2 kg/m3)","measured",[0.00116,0.0012]),
 attenuationDbPerCmPerMHz=f(12,"szabo-rad225","slide 'Duck' attenuation table, 'Air'","reference",note="secondary source citing Duck"),
 echogenicity=f("hyperechoic (intense reflector, posterior shadowing)","sirli2016","p.5","reference"))
put("liver",
 speedOfSoundMPerS=f(1595,"culjat2010",C+", 'Liver'","measured",[1550,1612],note="mcgarry2020 1595; szabo 1578; sode-pinton 1566; goss1980 human 1550-1612"),
 acousticDensityGPerCm3=f(1.060,"culjat2010",C+", 'Liver'","measured",[1.050,1.064]),
 attenuationDbPerCmPerMHz=f(0.5,"culjat2010",C+", 'Liver'","measured",[0.39,0.5],note="scott2017 (Prakash 2012) 4.5 Np/m/MHz = 0.39; szabo/Duck 0.45"),
 frequencyExponent=f(1.1,"sode-pinton",SP+", 'Liver'","measured",[1.0,1.2],note="jimenez2014 f^1.2; scott2017 f^1"),
 nonlinearityBOverA=f(6.6,"mcgarry2020",M+", 'Liver'","reference",[6.6,7.6],note="bjorno1992 human liver (normal) 7.6 at 30 C; nowicki2024 healthy liver 7"),
 backscatterRelativeDb=f(0.0,"mcgarry2020",M+", 'Liver' BSC 10-150 (table units, x10^-3 m^-1 sr^-1 as extracted) @4 MHz","reference",note="0 dB reference; geometric mean 38.7 of the range used for relative values",absoluteBsc={"range":[10,150],"unit":"1e-3 /(m sr) as extracted","frequencyMHz":4}),
 echogenicity=f("isoechoic (reference; 'normoechoic')","sirli2016","p.11","reference"))
gm=math.sqrt(1500)
put("blood-arterial",
 speedOfSoundMPerS=f(1584,"culjat2010",C+", 'Blood'","measured",[1570,1584],note="mcgarry2020 1570; no arterial/venous distinction"),
 acousticDensityGPerCm3=f(1.060,"culjat2010",C+", 'Blood'","measured",[1.050,1.060]),
 attenuationDbPerCmPerMHz=f(0.139,"scott2017",SC+", 'Blood' 1.6 Np/m at f^1.21","measured",[0.1,0.2],note="converted 1.6*0.08686; culjat 0.2, mcgarry 0.1, Duck slide 0.14"),
 frequencyExponent=f(1.21,"scott2017",SC+", 'Blood'","measured",[1.0,1.4],note="mcgarry2020 f^1; jimenez2014 f^1.4 and f^1"),
 nonlinearityBOverA=f(6.1,"mcgarry2020",M+", 'Blood'","reference",[6.1,6.2],note="nowicki2024 (Duck 2002) whole blood 6.1 at 26 C; bjorno1992 porcine 6.2"),
 backscatterRelativeDb=f(round(10*math.log10(3.4/gm),1),"mcgarry2020",M+", 'Blood' 3.4 vs 'Liver' 10-150 @4 MHz","computed",[round(10*math.log10(3.4/150),1),round(10*math.log10(3.4/10),1)],note="10*log10(3.4/38.7); blood BSC depends on haematocrit, flow and aggregation; likely too bright for clinical B-mode",absoluteBsc={"value":3.4,"unit":"1e-3 /(m sr) as extracted","frequencyMHz":4}),
 echogenicity=f("anechoic (vessel lumen)","sirli2016","pp.12-13, 21-22 (hepatic veins, portal vein, aorta, IVC)","reference"))
T["blood-venous"]=json.loads(json.dumps(T["blood-arterial"]))
put("adipose",
 speedOfSoundMPerS=f(1478,"suomi2018",SU+", 'Fat' (Mast 2000)","reference",[1412,1478],note="culjat2010 1478; szabo 1430; sode-pinton 1412; goss1980 human ~1476"),
 acousticDensityGPerCm3=f(0.950,"suomi2018",SU+", 'Fat'","reference",[0.928,0.985]),
 attenuationDbPerCmPerMHz=f(0.48,"suomi2018",SU+", 'Fat'","reference",[0.40,0.48],note="culjat2010 0.48; sode-pinton 0.40"),
 frequencyExponent=f(1.1,"sode-pinton",SP+", 'Fat' (Errabolu 1987)","measured"),
 nonlinearityBOverA=f(10.0,"suomi2018",SU+", 'Fat'","reference",[8.5,11.3],note="mcgarry2020 fatty soft tissue 8.5; nowicki2024 fatty soft tissue 9.6-11.3"),
 echogenicity=f("hypoechoic (with hyperechoic septa)","acep-msk","subcutaneous fat","reference",note="russell2022 describes fatty connective tissue in the larynx as hyperechoic; appearance depends on septa"))
put("skin",
 speedOfSoundMPerS=f(1772,"sode-pinton",SP+", 'Skin'","measured",[1566,1772],note="goss1980 human skin in vivo ~1566-1601 (garbled extraction)"),
 acousticDensityGPerCm3=f(1.090,"sode-pinton",SP+", 'Skin'","measured"),
 attenuationDbPerCmPerMHz=f(2.1,"sode-pinton",SP+", 'Skin'","measured"),
 frequencyExponent=f(1.0,"sode-pinton",SP+", 'Skin'","measured",[0.6,1.0],note="jimenez2014 f^0.6"))
put("muscle-skeletal",
 speedOfSoundMPerS=f(1547,"culjat2010",C+", 'Muscle'","measured",[1527,1580],note="mcgarry 1547; szabo 1580; sode-pinton 1527"),
 acousticDensityGPerCm3=f(1.050,"culjat2010",C+", 'Muscle'","measured",[1.041,1.070]),
 attenuationDbPerCmPerMHz=f(1.09,"culjat2010",C+", 'Muscle'","measured",[0.15,1.09],note="sode-pinton 0.15; Duck slide 1.0; anisotropic"),
 frequencyExponent=f(1.0,"sode-pinton",SP+", 'Muscle'","measured"),
 nonlinearityBOverA=f(7.8,"bjorno1992","Table I, 'Pig muscle' 30 C, 7.5-8.1","measured",[6.5,8.1],note="porcine; midpoint of 7.5-8.1"),
 backscatterRelativeDb=nul("mcgarry2020 skeletal muscle BSC 920 (table units) @4 MHz would be +13.8 dB vs liver; not used because it conflicts with hypoechoic B-mode appearance and depends on fibre orientation"),
 echogenicity=f("hypoechoic (fascicles) with hyperechoic fascial septa","acep-msk","muscle","reference",note="kim2016 mixed echogenicity; russell2022 strap muscles hypoechoic to thyroid"))
put("myocardium",
 speedOfSoundMPerS=f(1576,"culjat2010",C+", 'Cardiac'","measured"),
 acousticDensityGPerCm3=f(1.060,"culjat2010",C+", 'Cardiac'","measured"),
 attenuationDbPerCmPerMHz=f(0.52,"culjat2010",C+", 'Cardiac'","measured"),
 frequencyExponent=px(ref("muscle-skeletal","frequencyExponent"),"muscle-skeletal","no myocardium exponent found"),
 nonlinearityBOverA=f(7.1,"bjorno1992","Table I, 'Beef heart' 30 C, 6.8-7.4","measured",[6.8,7.4],note="bovine; midpoint"),
 backscatterRelativeDb=nul("mcgarry2020 cardiac BSC 316 (table units) given over 2-10 MHz, not comparable at 4 MHz; anisotropic"))
put("tendon",
 speedOfSoundMPerS=f(1670,"culjat2010",C+", 'Tendon'","measured"),
 acousticDensityGPerCm3=f(1.100,"culjat2010",C+", 'Tendon'","measured"),
 attenuationDbPerCmPerMHz=f(4.7,"culjat2010",C+", 'Tendon'","measured"),
 frequencyExponent=px(ref("muscle-skeletal","frequencyExponent"),"muscle-skeletal","no tendon exponent found"),
 nonlinearityBOverA=px(ref("muscle-skeletal","nonlinearityBOverA"),"muscle-skeletal","no tendon B/A found"),
 echogenicity=f("hyperechoic, fibrillar (anisotropic)","kim2016","tendon/ligament","reference"))
put("brain-grey",
 speedOfSoundMPerS=f(1560,"culjat2010",C+", 'Brain'","measured",note="single 'brain' value; grey/white not distinguished"),
 acousticDensityGPerCm3=f(1.040,"culjat2010",C+", 'Brain'","measured"),
 attenuationDbPerCmPerMHz=f(0.6,"culjat2010",C+", 'Brain'","measured"),
 nonlinearityBOverA=f(7.1,"mcgarry2020",M+", 'Brain'","reference",[7.1,7.6],note="bjorno1992 beef brain 7.6"))
put("kidney-cortex",
 speedOfSoundMPerS=f(1560,"suomi2018",SU+", 'Kidney' 1560 +/-10","reference",[1550,1578],note="whole kidney; frizzell1981 porcine cortex 1578, medulla 1564 (100 MHz, room temp)"),
 acousticDensityGPerCm3=f(1.050,"suomi2018",SU+", 'Kidney'","reference",note="scott2017 (Duck) 1050"),
 attenuationDbPerCmPerMHz=f(1.0,"suomi2018",SU+", 'Kidney' 1.00 +/-0.24","reference",[0.52,1.24],note="scott2017 (Duck) 6 Np/m/MHz = 0.52"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Kidney' (6 f)","measured"),
 nonlinearityBOverA=f(7.4,"suomi2018",SU+", 'Kidney'","reference",[7.2,7.4],note="mcgarry2020 7.4; bjorno1992 dog kidney 7.2"),
 echogenicity=f("hypoechoic (slightly) to isoechoic vs liver/spleen in adults","hansen2016","Normal anatomy","reference",note="wfumb-ch17 'slightly lower than liver or spleen'; neonates <6 months: cortex more echogenic than liver"))
put("kidney-medulla",
 speedOfSoundMPerS=dict(T["kidney-cortex"]["speedOfSoundMPerS"]),
 acousticDensityGPerCm3=dict(T["kidney-cortex"]["acousticDensityGPerCm3"]),
 attenuationDbPerCmPerMHz=dict(T["kidney-cortex"]["attenuationDbPerCmPerMHz"]),
 frequencyExponent=dict(T["kidney-cortex"]["frequencyExponent"]),
 nonlinearityBOverA=dict(T["kidney-cortex"]["nonlinearityBOverA"]),
 echogenicity=f("hypoechoic (pyramids slightly less echogenic than cortex)","hansen2016","Normal anatomy","reference"))
T["kidney-medulla"]["speedOfSoundMPerS"]["note"]="whole kidney value; frizzell1981 porcine medulla 1564 m/s"
put("spleen",
 speedOfSoundMPerS=f(1575,"frizzell1981","Table 1, pig spleen 1575 +/-9.7","measured",note="porcine, 100 MHz, 23-26 C"),
 acousticDensityGPerCm3=f(1.050,"scott2017",SC+", 'Spleen'","reference"),
 attenuationDbPerCmPerMHz=f(round(13.2*NP,3),"scott2017",SC+", 'Spleen' 13.2 Np/m/MHz","reference",note="converted to dB/cm"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Spleen' (13.2 f)","reference"),
 nonlinearityBOverA=f(7.8,"bjorno1992","Table I, 'Human spleen (Normal)' 30 C, 7.8 +/-0.8","measured"),
 echogenicity=f("isoechoic (similar to liver)","sirli2016","p.20","reference"))
put("pancreas",
 speedOfSoundMPerS=f(1591,"frizzell1981","Table 1, pig pancreas (exocrine) 1591 +/-9.2","measured",note="porcine, 100 MHz, 23-26 C; Gray et al 2023 (Med Phys) report human pancreas lower than animal literature (values not opened)"),
 acousticDensityGPerCm3=f(1.050,"scott2017",SC+", 'Pancreas'","reference"),
 attenuationDbPerCmPerMHz=f(round(11.9*NP,3),"scott2017",SC+", 'Pancreas' 11.9 Np/m at f^0.78","reference",note="converted to dB/cm at 1 MHz"),
 frequencyExponent=f(0.78,"scott2017",SC+", 'Pancreas'","reference"),
 echogenicity=f("isoechoic to slightly hypoechoic vs liver; hyperechoic with age/obesity","sirli2016","p.18","reference"))
put("stomach-wall",
 acousticDensityGPerCm3=f(1.050,"scott2017",SC+", 'Duodenal wall'","proxy:small-intestine-wall",note="stomach-wall density cell garbled; duodenal wall value"),
 attenuationDbPerCmPerMHz=f(round(5*NP,3),"scott2017",SC+", 'Stomach wall' 5 Np/m/MHz","reference"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Stomach wall' (5 f)","reference"))
put("small-intestine-wall",
 acousticDensityGPerCm3=f(1.050,"scott2017",SC+", 'Duodenal wall'","reference"),
 attenuationDbPerCmPerMHz=f(round(5*NP,3),"scott2017",SC+", 'Duodenal wall' 5 Np/m/MHz","reference"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Duodenal wall'","reference"))
put("colon-wall",
 acousticDensityGPerCm3=f(1.040,"scott2017",SC+", 'Bowel'","reference"),
 attenuationDbPerCmPerMHz=f(round(5.6*NP,3),"scott2017",SC+", 'Bowel' 5.6 Np/m/MHz","reference"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Bowel'","reference"))
WATER=dict(
 speedOfSoundMPerS=f(1520,"suomi2018",SU+", 'Water' (body-temperature simulation value)","physiology",[1480,1520],note="fluid assumed water-like; culjat2010 water 1480 (room temp)"),
 acousticDensityGPerCm3=f(1.000,"suomi2018",SU+", 'Water'","physiology"),
 attenuationDbPerCmPerMHz=f(round(0.025*NP,5),"scott2017",SC+", 'Water, pancreatic juices, gastric contents' 0.025 Np/m at f^2","physiology",note="culjat2010 water 0.0022"),
 frequencyExponent=f(2.0,"scott2017",SC+", same row (f^2)","physiology"),
 nonlinearityBOverA=f(5.2,"suomi2018",SU+", 'Water'","physiology",[4.96,5.38],note="nowicki2024 (Duck 2002): 4.96 at 20 C, 5.38 at 40 C"))
def water(note,ech=None):
    d=json.loads(json.dumps(WATER))
    for v in d.values(): v["note"]=(note+"; "+v.get("note","")).strip("; ")
    if ech: d["echogenicity"]=ech
    return d
put("urine",**water("urine treated as water",f("anechoic","sirli2016","p.23 (bladder) and p.5","reference")))
put("gallbladder-bile",**water("bile treated as water",f("anechoic","sirli2016","p.16 (gallbladder)","reference")))
put("synovial-fluid",**water("synovial fluid treated as water (real fluid is viscous)",f("anechoic","acep-msk","joint fluid","reference",note="kim2016: simple effusion anechoic")))
put("csf",**water("CSF treated as water",f("anechoic","sirli2016","p.5 (fluid 'completely black')","proxy:urine",note="no CSF-specific statement; simple fluid")))
put("stomach-contents",**water("gastric contents (Scott row includes gastric contents)",f("hypoechoic early (air bubbles), then anechoic/transonic","sirli2016","p.18 (after drinking water)","reference")))
T["stomach-contents"]["attenuationDbPerCmPerMHz"]["basis"]="reference"; T["stomach-contents"]["frequencyExponent"]["basis"]="reference"
put("eye-vitreous",**water("vitreous treated as water for density/attenuation/B/A"))
T["eye-vitreous"]["speedOfSoundMPerS"]=f(1532,"deja-ophthalmic","text: vitreous at 37 C","measured",note="statpearls-biometry 1532")
T["eye-vitreous"]["echogenicity"]=px(T["csf"]["echogenicity"],"csf","clear fluid")
put("eye-lens",
 speedOfSoundMPerS=f(1641,"statpearls-biometry","text: lens velocity","reference",note="deja-ophthalmic: healthy lens 1641"))
put("eye-sclera",
 speedOfSoundMPerS=f(1586,"culjat2010",C+", 'Cornea'","measured",[1586,1641],note="statpearls uses 1641 for cornea; sclera not separately available"),
 acousticDensityGPerCm3=f(1.076,"culjat2010",C+", 'Cornea'","measured"))
put("prostate",
 speedOfSoundMPerS=f(1614,"mcgarry2020",M+", 'Prostate'","measured"),
 attenuationDbPerCmPerMHz=f(1.86,"mcgarry2020",M+", 'Prostate'","measured"))
put("testis",
 speedOfSoundMPerS=f(1595,"goss1980","Table I entry 142, human testis in vivo 30 C, 4 MHz","measured"),
 echogenicity=f("isoechoic ('normoechoic'), homogeneous; similar to thyroid","lotti2021","normal testis","reference"))
put("breast-glandular",
 speedOfSoundMPerS=f(1510,"culjat2010",C+", 'Breast'","measured",note="whole breast (fat + glandular); glandular alone likely faster"),
 acousticDensityGPerCm3=f(1.020,"culjat2010",C+", 'Breast'","measured"),
 attenuationDbPerCmPerMHz=f(0.75,"culjat2010",C+", 'Breast'","measured"),
 frequencyExponent=f(1.2,"jimenez2014","Table II, 'Breast' (f^0.9, f^1.2)","measured",[0.9,1.2]))
put("bone-cortical",
 speedOfSoundMPerS=f(3476,"culjat2010",C+", 'Bone, Cortical'","measured",[3360,4080],note="mcgarry 3635; szabo 3360; suomi 4080"),
 acousticDensityGPerCm3=f(1.975,"culjat2010",C+", 'Bone, Cortical'","measured",[1.6,1.975]),
 attenuationDbPerCmPerMHz=f(6.9,"culjat2010",C+", 'Bone, Cortical'","measured",[6.9,22],note="mcgarry 14-22; suomi 20; wide uncertainty"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Bone' (105 f)","reference",[0.5,2.1],note="jimenez2014 skull f^0.9, f^2.1, f^0.5"),
 nonlinearityBOverA=f(7.4,"suomi2018",SU+", 'Bone'","reference",note="simulation value from a Mast-based table; bone B/A poorly characterised"),
 echogenicity=f("hyperechoic surface with posterior acoustic shadowing","kim2016","bone cortex","reference",note="acep-msk: no echoes deep to cortex"))
put("bone-trabecular-axial",
 speedOfSoundMPerS=f(1886,"culjat2010",C+", 'Bone, Trabecular'","measured",[1475,1886],note="wear2000 calcaneus ~1475-1650"),
 acousticDensityGPerCm3=f(1.055,"culjat2010",C+", 'Bone, Trabecular'","measured",[1.055,1.420],note="scott2017 (Duck) bone 1420"),
 attenuationDbPerCmPerMHz=f(9.94,"culjat2010",C+", 'Bone, Trabecular'","measured",[4,32],note="wear2000 calcaneus 4-32; scott2017 bone 105 Np/m/MHz = 9.1"),
 frequencyExponent=f(1.0,"scott2017",SC+", 'Bone' (105 f)","reference"),
 nonlinearityBOverA=px(T["bone-cortical"]["nonlinearityBOverA"],"bone-cortical","no trabecular B/A"),
 echogenicity=px(T["bone-cortical"]["echogenicity"],"bone-cortical","bone surface"))
T["bone-trabecular-peripheral"]=json.loads(json.dumps(T["bone-trabecular-axial"]))
T["bone-trabecular-peripheral"]["speedOfSoundMPerS"]["note"]="generic trabecular row; wear2000 calcaneus (peripheral, fatty marrow) ~1475-1650"
put("marrow-red",
 speedOfSoundMPerS=f(1435,"culjat2010",C+", 'Marrow'","measured",note="not split red/yellow"),
 attenuationDbPerCmPerMHz=f(0.5,"culjat2010",C+", 'Marrow'","measured"))
T["marrow-yellow"]=json.loads(json.dumps(T["marrow-red"]))
put("tooth-enamel",
 speedOfSoundMPerS=f(5700,"culjat2010",C+", 'Enamel'","measured",[5700,6250],note="goss1980 entry 146: 6250 +/-410 at 150 MHz"),
 acousticDensityGPerCm3=f(2.9,"culjat2010",C+", 'Enamel'/'Dentin'","measured",note="extracted density column read enamel 2100/dentin 2900, but printed impedances (16.5, 8.0 MRayl) fit enamel 2900/dentin 2100; swapped. Verify in PDF."),
 attenuationDbPerCmPerMHz=f(120,"culjat2010",C+", 'Enamel'","measured"))
put("tooth-dentin",
 speedOfSoundMPerS=f(3800,"culjat2010",C+", 'Dentin'","measured",note="goss1980 entry 145: 3800 +/-370"),
 acousticDensityGPerCm3=f(2.1,"culjat2010",C+", 'Enamel'/'Dentin'","measured",note="see tooth-enamel"),
 attenuationDbPerCmPerMHz=f(80,"culjat2010",C+", 'Dentin'","measured"))
put("thyroid",echogenicity=f("homogeneous; hyperechoic relative to strap muscles","russell2022","thyroid section","reference"))
put("salivary-gland",echogenicity=f("homogeneous; similar to thyroid","russell2022","salivary glands","reference"))
put("lymph-node",echogenicity=f("hypoechoic with central hyperechoic (fatty) hilum","russell2022","lymph nodes","reference"))
put("adrenal",echogenicity=f("mixed: medulla more echogenic than cortex","wfumb-ch17","adrenal section","reference"))
put("uterus",echogenicity=f("hypoechoic (myometrium)","sirli2016","p.23","reference"))
put("ovary",echogenicity=f("slightly hypoechoic","sirli2016","p.23","reference"))
put("bladder-wall",echogenicity=f("hyperechoic (wall)","sirli2016","p.23","reference"))
put("vessel-wall",echogenicity=f("hyperechoic (thin wall)","sirli2016","pp.12-13","reference"))
put("cartilage-hyaline",
 speedOfSoundMPerS=f(1613,"culjat2010",C+", 'Connective Tissue'","proxy:tendon",note="no cartilage-specific value; Culjat generic connective-tissue row"),
 echogenicity=f("anechoic to homogeneously hypoechoic","kim2016","hyaline cartilage","reference",note="acep-msk: very hypoechoic rim"))
put("nerve",echogenicity=f("fascicular; hypoechoic relative to tendon","kim2016","peripheral nerve","reference",note="acep-msk describes hyperechoic fibrinous cords longitudinally"))
put("lung",echogenicity=px(T["air"]["echogenicity"],"air","aerated lung behaves as gas"))
put("small-intestine-contents",**water("fluid contents assumed (Scott row: water/gastric contents)"))
for v in T["small-intestine-contents"].values():
    if v.get("basis")=="physiology": v["basis"]="proxy:stomach-contents"
T["small-intestine-contents"]["echogenicity"]=px(T["stomach-contents"]["echogenicity"],"stomach-contents","fluid contents")

T["brain-grey"]["frequencyExponent"]=px(T["liver"]["frequencyExponent"],"liver","no brain exponent found in opened sources; soft parenchymal tissue")
for _k in ("tooth-enamel","tooth-dentin"): T[_k]["echogenicity"]=px(T["bone-cortical"]["echogenicity"],"bone-cortical","mineralised hard tissue")
# ---------- proxy fill: remaining null fields from named keys ----------
P={ # key: proxy target per tissue for any null acoustic field
 "brain-white":"brain-grey","cerebellum":"brain-grey","spinal-cord":"brain-grey","nerve":"brain-grey",
 "smooth-muscle":"muscle-skeletal","oesophagus":"muscle-skeletal","bladder-wall":"muscle-skeletal","uterus":"muscle-skeletal",
 "stomach-wall":"muscle-skeletal","small-intestine-wall":"muscle-skeletal","colon-wall":"muscle-skeletal","mucosa":"muscle-skeletal",
 "cartilage-hyaline":"tendon","fibrocartilage-disc":"tendon","vessel-wall":"tendon","airway-wall":"cartilage-hyaline","eye-sclera":"tendon",
 "skin":"tendon","eye-lens":"eye-sclera",
 "thyroid":"liver","adrenal":"liver","thymus":"liver","salivary-gland":"liver","pituitary":"liver","lymph-node":"liver","ovary":"liver",
 "testis":"liver","prostate":"liver","spleen":"liver","pancreas":"liver","breast-glandular":"liver",
 "marrow-red":"liver","marrow-yellow":"adipose","colon-contents":"liver","lung":"air",
 "tooth-enamel":"bone-cortical","tooth-dentin":"bone-cortical","myocardium":"muscle-skeletal","tendon":"muscle-skeletal",
 "eye-vitreous":"csf",
}
WHY={"brain-grey":"neural tissue; no separate value","muscle-skeletal":"muscular wall; no organ-specific value","tendon":"collagen-rich connective tissue; no tissue-specific value",
 "cartilage-hyaline":"cartilage-supported wall","liver":"parenchymal soft tissue; no organ-specific value (IT'IS fills missing tissues by histological similarity)",
 "adipose":"yellow marrow is mostly fat","air":"aerated lung acts as gas for ultrasound","bone-cortical":"mineralised hard tissue","eye-sclera":"adjacent ocular tissue","csf":"clear water-like fluid"}
ACO=["speedOfSoundMPerS","acousticDensityGPerCm3","attenuationDbPerCmPerMHz","frequencyExponent","nonlinearityBOverA"]
keys=[l.split("|")[1].strip() for l in open("/home/claude/phantom-research/tissues.md") if l.startswith("| ") and not l.startswith("| key")]
keys=[k for k in keys if k and not k.startswith("---")]
for k in keys:
    if k not in T: put(k)
order=["air","liver","muscle-skeletal","tendon","brain-grey","adipose","bone-cortical","csf","eye-sclera","cartilage-hyaline"]+keys
done=set()
for k in order:
    if k in done: continue
    done.add(k); t=P.get(k)
    if not t: continue
    for fl in ACO:
        if T[k][fl]["value"] is None and T[t][fl]["value"] is not None:
            src=T[t][fl]; d=json.loads(json.dumps(src)); d["basis"]=f"proxy:{t}"
            d["note"]=WHY.get(t,"no tissue-specific value")+(f" | {t}: "+src["note"] if src.get("note") else "")
            d.pop("range",None) if k in ("lung",) else None
            T[k][fl]=d
# second pass for chains (e.g. eye-lens->eye-sclera->tendon, airway-wall->cartilage-hyaline->tendon)
for _ in range(2):
    for k in keys:
        t=P.get(k)
        if not t: continue
        for fl in ACO:
            if T[k][fl]["value"] is None and T[t][fl]["value"] is not None:
                d=json.loads(json.dumps(T[t][fl])); d["basis"]=f"proxy:{t}"; d["note"]=WHY.get(t,"no tissue-specific value")+" | via "+t; T[k][fl]=d
# impedance
for k in keys:
    d=T[k]; s=d["speedOfSoundMPerS"]["value"]; r=d["acousticDensityGPerCm3"]["value"]
    d["acousticImpedanceMRayl"]={"value":round(r*s/1000,4 if r<0.01 else 3),"source":None,"where":"density x speed / 1000","basis":"computed"} if s and r else nul("missing speed or density")
ALLOWED={"reference","measured","computed","physiology"}
bad=[]
for k in keys:
    for fl,v in T[k].items():
        b=v["basis"]
        if v["value"] is None: continue
        if not (b in ALLOWED or (b.startswith("proxy:") and b[6:] in keys)): bad.append((k,fl,b))
assert not bad, bad
json.dump({"sources":sources,"tissues":{k:T[k] for k in keys}},open(OUT,"w"),indent=1,ensure_ascii=False)
from collections import Counter
for fl in FIELDS+["acousticImpedanceMRayl"]:
    c=Counter("null" if T[k][fl]["value"] is None else ("proxy" if T[k][fl]["basis"].startswith("proxy") else T[k][fl]["basis"]) for k in keys); print(fl,dict(c))
print("null list:",{fl:[k for k in keys if T[k][fl]["value"] is None] for fl in ["echogenicity","nonlinearityBOverA","attenuationDbPerCmPerMHz"]})
