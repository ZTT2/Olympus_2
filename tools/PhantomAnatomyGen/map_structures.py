"""Map BodyParts3D structure names to tissue keys (first matching rule wins).

Usage: python map_structures.py <parts_list.tsv> <out.csv>
Rules are ordered from most specific to most generic. Unmatched names are written with tissue 'UNMAPPED'.
"""
import csv
import re
import sys

RULES = [
    # gas spaces and contents
    (r"\b(lumen|cavity of|air space|sinus(?! venosus)|nasal cavity)\b", "air"),
    (r"\burine\b", "urine"),
    (r"\bbile\b|gallbladder", "gallbladder-bile"),
    # eye
    (r"\blens\b", "eye-lens"),
    (r"vitreous", "eye-vitreous"),
    (r"sclera|cornea", "eye-sclera"),
    # teeth
    (r"enamel", "tooth-enamel"),
    (r"\b(tooth|incisor|canine|premolar|molar|dentin)\b", "tooth-dentin"),
    # cartilage / discs / tendons
    (r"intervertebral disc|meniscus|annulus fibrosus|nucleus pulposus|symphysis", "fibrocartilage-disc"),
    (r"cartilage", "cartilage-hyaline"),
    (r"tendon|ligament|aponeurosis|retinaculum|fascia", "tendon"),
    # vessels and heart
    (r"\b(artery|aorta|arterial|arch of aorta|trunk of|arteriole)\b", "blood-arterial"),
    (r"\b(vein|vena cava|venous|sinus venosus|portal)\b", "blood-venous"),
    (r"\b(atrium|ventricle)\b(?!.*brain)", "blood-venous"),  # cardiac chambers: blood pool (wall meshes are separate)
    (r"myocardium|wall of heart|papillary|trabecula carnea|valve|leaflet|cusp", "myocardium"),
    # neuro
    (r"white matter|corpus callosum|internal capsule|fornix|tract|peduncle|commissure", "brain-white"),
    (r"cerebell", "cerebellum"),
    (r"spinal cord|conus medullaris", "spinal-cord"),
    (r"\bventricle of brain|lateral ventricle|third ventricle|fourth ventricle|cerebral aqueduct|central canal", "csf"),
    (r"gyrus|cortex of cerebr|thalamus|caudate|putamen|globus pallidus|amygdala|hippocamp|nucleus|lobe of cerebr|insula|brainstem|pons|medulla oblongata|midbrain|cerebral hemisphere|brain", "brain-grey"),
    (r"\bnerve\b|plexus|ganglion|cauda equina", "nerve"),
    # glands and organs
    (r"thyroid", "thyroid"),
    (r"adrenal|suprarenal", "adrenal"),
    (r"thymus", "thymus"),
    (r"parotid|submandibular gland|sublingual gland|salivary", "salivary-gland"),
    (r"pituitary|hypophysis", "pituitary"),
    (r"lymph|tonsil", "lymph-node"),
    (r"mammary|breast", "breast-glandular"),
    (r"\bliver\b|lobe of liver|hepatic segment", "liver"),
    (r"pancrea", "pancreas"),
    (r"spleen", "spleen"),
    (r"renal medulla|renal pyramid", "kidney-medulla"),
    (r"kidney|renal cortex", "kidney-cortex"),
    (r"ureter|renal pelvis", "smooth-muscle"),
    (r"stomach", "stomach-wall"),
    (r"duodenum|jejunum|ileum|small intestine", "small-intestine-wall"),
    (r"colon|caecum|cecum|rectum|appendix|large intestine|anal canal", "colon-wall"),
    (r"oesophagus|esophagus", "oesophagus"),
    (r"urinary bladder", "bladder-wall"),
    (r"prostat", "prostate"),
    (r"testis|epididymis", "testis"),
    (r"seminal vesicle|vas deferens|ductus deferens", "smooth-muscle"),
    (r"uterus|cervix", "uterus"),
    (r"ovary", "ovary"),
    (r"trachea|bronch|larynx", "airway-wall"),
    (r"\blung\b|lobe of lung|bronchopulmonary segment|pulmonary segment", "lung"),
    (r"skin|integument", "skin"),
    (r"hair|nail", "skin"),
    (r"mucosa|mucous membrane", "mucosa"),
    (r"diaphragm|tongue", "muscle-skeletal"),
    # bones (marrow split by site in phase 2: axial vs peripheral)
    (r"vertebra|sacrum|coccyx|rib\b|sternum|ilium|ischium|pubis|hip bone|pelvic|skull|cranial|occipital|parietal|frontal bone|temporal bone|sphenoid|ethmoid", "bone-trabecular-axial"),
    (r"bone|femur|tibia|fibula|humerus|radius|ulna|carpal|metacarpal|phalanx|patella|clavicle|scapula|tarsal|metatarsal|talus|calcaneus|mandible|maxilla|hyoid|scaphoid|lunate|triquetrum|pisiform|trapezium|trapezoid|capitate|hamate|cuboid|navicular|cuneiform", "bone-trabecular-peripheral"),
    (r"muscle|\b(head|belly) of\b|muscul", "muscle-skeletal"),
    (r"fat|adipose|fat pad|omentum|mesentery", "adipose"),
]

COMPILED = [(re.compile(p, re.I), k) for p, k in RULES]


def classify(name: str) -> str:
    for rx, key in COMPILED:
        if rx.search(name):
            return key
    return "UNMAPPED"


def main(src: str, out: str) -> None:
    rows = []
    with open(src, encoding="utf-8") as f:
        r = csv.reader(f, delimiter="\t")
        next(r)
        for concept, rep, name in r:
            rows.append((concept, rep, name, classify(name)))
    with open(out, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["concept_id", "representation_id", "name", "tissue"])
        w.writerows(rows)
    unmapped = [r for r in rows if r[3] == "UNMAPPED"]
    print(f"{len(rows)} names, {len(unmapped)} unmapped")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
