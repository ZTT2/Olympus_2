"""Tissue classification of BodyParts3D meshes: explicit overrides, then IS-A category rules, then name keywords.

The chain is [own name, nearest ancestor, next ancestor, ...]. Category rules look at the whole chain joined with ' > '.
"""
import re

AXIAL_BONE = re.compile(r"vertebra|sacrum|coccyx|\brib\b|sternum|hip bone|ilium|ischium|pubis|skull|cranial|occipital bone|"
                        r"parietal bone|frontal bone|temporal bone|sphenoid|ethmoid|clavicle|scapula", re.I)

# (pattern on own name) -> tissue: curated fixes for names the rules get wrong
OVERRIDES = [
    (r"^(left|right) iliotibial tract$", "tendon"),
    (r"tentorium cerebelli|falx|dura mater", "tendon"),
    (r"suspensory ligament of .*lens", "tendon"),
    (r"caudate lobe of liver", "liver"),
    (r"(duct|tributary|biliary|bile duct|hepatic duct|cystic duct)", None),  # handled by biliary rule below (no forced value)
    (r"^cavity of left (ventricle|atrium)$", "blood-arterial"),
    (r"^cavity of right (ventricle|atrium)$", "blood-venous"),
    (r"anterior chamber of .*eyeball|posterior chamber of .*eyeball", "eye-vitreous"),  # aqueous humour: water-like, vitreous is closest class
    (r"choroid|iris|ciliary|retina", "eye-sclera"),
    (r"lacrimal gland", "salivary-gland"),
    (r"lacrimal (canaliculus|sac|lake)|nasolacrimal duct", "mucosa"),
    (r"gingiva", "mucosa"),
    (r"interosseous membrane|linea alba", "tendon"),
    (r"^urethra$", "smooth-muscle"),
    (r"choroid plexus", "brain-grey"),
    (r"^pancreatic duct$", "pancreas"),
    (r"mesocolon|mesoappendix|mesentery|omentum", "adipose"),   # peritoneal folds: fat-carrying, not hollow bowel
    (r"taenia (mesocolica|omentalis|libera)", "smooth-muscle"),  # the colon's longitudinal muscle bands
    (r"set of .*arter|intercostal arter", "blood-arterial"),
    (r"set of .*vein", "blood-venous"),
    (r"corona ciliaris", "eye-sclera"),
    (r"part of (left|right) trapezius", "muscle-skeletal"),
    (r"interpeduncular fossa|interventricular foramen", "csf"),
    (r"tuber cinereum|habenula|pineal body|septum of telencephalon", "brain-grey"),
    (r"hepatovenous segment", "liver"),
    (r"ileocecal junction", "colon-wall"),
    (r"raphe", "tendon"),
    (r"epiglottis|external ear", "cartilage-hyaline"),
    (r"^lip$", "muscle-skeletal"),
    (r"corpus cavernosum|corpus spongiosum|glans penis", "blood-venous"),
    (r"deferent duct", "smooth-muscle"),
    (r"xiphoid process", "bone-trabecular-axial"),
]


CATEGORY_RULES = [
    (r"ventricular system of brain|cerebral aqueduct|central canal of spinal cord", "csf"),
    (r"papillary muscle|wall of heart|wall of cardiac chamber|cardiac valve|leaflet of (mitral|tricuspid)|cusp of (aortic|pulmonary)", "myocardium"),
    (r"biliary tree|bile duct|hepatic duct|cystic duct", "gallbladder-bile"),
    (r"intervertebral dis|articular disk|meniscus", "fibrocartilage-disc"),
    (r"bone organ|\bbone\b > |ossicle", "BONE"),
    (r"tooth|dental", "tooth-dentin"),
    (r"cartilage organ|laryngeal cartilage|nasal cartilage|costal cartilage", "cartilage-hyaline"),
    (r"muscle organ|zone of muscle|muscle of |skeletal muscle", "muscle-skeletal"),
    (r"ligament|tendon|aponeurosis|fascia(?!e latae)|retinaculum|membrane organ|tendinous", "tendon"),
    (r"bronchial tree|bronchus|trachea", "air"),  # airway meshes are lumens inside lung; walls are added by the phase-2 shell step
    (r"arterial tree|segment of artery|systemic artery|pulmonary artery|aorta|arterial trunk", "blood-arterial"),
    (r"venous tree|segment of vein|systemic vein|pulmonary vein|vena cava|venous trunk|dural venous sinus", "blood-venous"),
    (r"white matter|commissure|internal capsule|fornix|peduncle|optic tract|brachium of", "brain-white"),
    (r"cerebell", "cerebellum"),
    (r"lobe of cerebral hemisphere|cerebral lobe|occipital lobe|frontal lobe|temporal lobe|parietal lobe", "brain-grey"),
    (r"spinal cord", "spinal-cord"),
    (r"gyrus|cerebral cortex|basal nuclei|thalamus|hypothalamus|brainstem|midbrain|pons|medulla oblongata|colliculus|"
     r"geniculate|amygdala|hippocamp|caudate nucleus|putamen|globus pallidus|lamina terminalis|mammillary|stria", "brain-grey"),
    (r"\bnerve\b|nerve > |ganglion|plexus|optic chiasm", "nerve"),
]

COMPILED_OVERRIDES = [(re.compile(p, re.I), k) for p, k in OVERRIDES]
COMPILED_CATEGORIES = [(re.compile(p, re.I), k) for p, k in CATEGORY_RULES]


def bone_tissue(name: str) -> str:
    return "bone-trabecular-axial" if AXIAL_BONE.search(name) else "bone-trabecular-peripheral"


def classify(chain: list[str], keyword_rules) -> tuple[str, str]:
    """Returns (tissue key, reason)."""
    name = chain[0]
    for rx, key in COMPILED_OVERRIDES:
        if rx.search(name) and key is not None:
            return key, "override"
    joined = " > ".join(chain)
    for rx, key in COMPILED_CATEGORIES:
        if rx.search(joined):
            return (bone_tissue(name) if key == "BONE" else key), "category: " + rx.pattern[:40]
    for n in chain:
        for rx, key in keyword_rules:
            if rx.search(n):
                return key, "keyword: " + n
    return "UNMAPPED", ""
