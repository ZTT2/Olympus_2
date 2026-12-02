# Sim Rad anatomical phantom: tissue classes (phase 1)

Each key is lower-case kebab. Every anatomical structure of the phantom (BodyParts3D meshes) maps to one of these.
"Group" is for display only.

| key | display name | group | notes |
|---|---|---|---|
| air | Air (external, airways, sinuses, bowel gas) | gas | |
| adipose | Adipose tissue (subcutaneous, visceral, breast fat) | soft | |
| skin | Skin (epidermis + dermis) | soft | |
| muscle-skeletal | Skeletal muscle | soft | also tongue, diaphragm |
| myocardium | Cardiac muscle (myocardium) | soft | |
| smooth-muscle | Smooth muscle / hollow-organ wall | soft | generic GI/bladder wall fallback |
| tendon | Tendon and ligament | connective | |
| cartilage-hyaline | Hyaline cartilage (articular, costal, tracheal rings) | connective | |
| fibrocartilage-disc | Intervertebral disc / meniscus | connective | |
| vessel-wall | Arterial / venous wall | connective | |
| blood-arterial | Blood, arterial (oxygenated) | fluid | |
| blood-venous | Blood, venous (deoxygenated) | fluid | |
| csf | Cerebrospinal fluid | fluid | |
| brain-grey | Brain grey matter (cortex, deep nuclei) | neuro | |
| brain-white | Brain white matter | neuro | |
| cerebellum | Cerebellum | neuro | |
| spinal-cord | Spinal cord | neuro | |
| nerve | Peripheral nerve | neuro | |
| eye-lens | Eye lens | eye | |
| eye-vitreous | Vitreous humour | eye | |
| eye-sclera | Sclera / cornea | eye | |
| thyroid | Thyroid | gland | |
| adrenal | Adrenal gland | gland | |
| thymus | Thymus | gland | |
| salivary-gland | Salivary gland (parotid, submandibular) | gland | |
| pituitary | Pituitary gland | gland | |
| lymph-node | Lymph node / lymphatic tissue (incl. tonsils) | gland | |
| breast-glandular | Breast fibroglandular tissue | gland | |
| liver | Liver | abdomen | |
| gallbladder-bile | Bile (gallbladder contents) | abdomen | |
| pancreas | Pancreas | abdomen | |
| spleen | Spleen | abdomen | |
| kidney-cortex | Kidney cortex | abdomen | |
| kidney-medulla | Kidney medulla | abdomen | |
| stomach-wall | Stomach wall | gi | |
| stomach-contents | Stomach contents | gi | |
| small-intestine-wall | Small intestine wall | gi | |
| small-intestine-contents | Small intestine contents | gi | |
| colon-wall | Colon wall | gi | |
| colon-contents | Colon contents (faeces) | gi | |
| oesophagus | Oesophagus wall | gi | |
| bladder-wall | Urinary bladder wall | pelvis | |
| urine | Urine | pelvis | |
| prostate | Prostate | pelvis | |
| testis | Testis | pelvis | |
| uterus | Uterus (myometrium) | pelvis | |
| ovary | Ovary | pelvis | |
| lung | Lung parenchyma (inflated, end-inspiration ~ functional) | thorax | |
| airway-wall | Trachea / bronchus wall | thorax | |
| bone-cortical | Cortical bone | bone | |
| bone-trabecular-axial | Trabecular bone + red marrow (vertebrae, pelvis, sternum, ribs, skull diploe) | bone | spongiosa, red-marrow rich |
| bone-trabecular-peripheral | Trabecular bone + yellow marrow (long-bone ends, adult) | bone | spongiosa, fatty |
| marrow-red | Red (haematopoietic) marrow | bone | |
| marrow-yellow | Yellow (fatty) marrow | bone | |
| tooth-enamel | Tooth enamel | bone | |
| tooth-dentin | Tooth dentin | bone | |
| synovial-fluid | Synovial fluid | fluid | |
| mucosa | Mucosa (nasal, oral) | soft | |
