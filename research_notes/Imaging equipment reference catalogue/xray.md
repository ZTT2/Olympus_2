# X-ray equipment catalogue

## Models and source support

### Takeaway
175 model and product-family records cover 14 manufacturers. Each JSON row contains a source URL and unit modality.

### Cited Findings
- GE sources cover fixed radiography, portable radiography, surgical C-arms, R/F rooms, and interventional angiography. [Fixed radiography](https://www.gehealthcare.com/en-us/products/radiography-and-fluoroscopy/fixed-rad-systems) [Surgical portfolio](https://landing1.gehealthcare.com/rs/005-SHS-767/images/OEC_Surgery_Portfolio_Brochure.pdf?version=0)
- Siemens lists historical and newer radiography models in its IHE conformance table. Software releases are not separate models. [IHE radiography](https://www.siemens-healthineers.com/services/it-standards/ihe-radiography)
- Philips catalogue entries retain linked commercial names in one row. [Radiography catalogue](https://acc.usa.philips.com/healthcare/solutions/radiography) [Interventional catalogue](https://acc.usa.philips.com/healthcare/solutions/image-guided-therapy/all-products)
- Canon lists named radiography, fluoroscopy, and angiography models. Alphenix 4D CT is an integrated Angio-CT suite. [X-ray](https://global.medical.canon/products/xray/) [Angiography](https://global.medical.canon/products/angiography/)
- Shimadzu explicitly lists Trinias variants. Shared prefixes were expanded into individual model rows. [Angiography](https://www.shimadzu.com/med/products/angio/)
- Ziehm's portfolio includes Ziehm mobile C-arms and Orthoscan mini C-arms. [Product portfolio](https://www.ziehm.com/en/products/)
- Medtronic identifies O-arm O2 as mobile 2D/3D imaging. Its brochure also names first-generation O-arm 1000. [O-arm product page](https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-navigation-imaging/surgical-imaging-systems/o-arm-surgical-imaging-system.html) [Generation history](https://www.medtronic.com/content/dam/medtronic-wide/public/western-europe/products/spine-orthopedic/software-systems-technologies/2024-o-arm-and-steathstation-value-summary-brochure-en-gb-emea-13219107.pdf)

### Inferences
- Unit modality is a research classification. It does not assert regulatory clearance or compatibility with Olympus import fields.
- Where the source lists a single detector configuration, Trinias C/F variants are classified as monoplane. Mounting type is not inferred from model letters.

### Gaps
- This is a broad discovery catalogue, not a complete worldwide or historical inventory.
- No clinical specifications, detector part numbers, or installed configurations were collected in this phase.
- The source check date is 2026-11-17. A page or search excerpt does not prove current sale status.
- Most records use manufacturer search excerpts. Fetched catalogue content confirms Siemens IHE/mobile C-arms, Canon X-ray/angiography, Agfa rooms, DRGEM products, Ziehm products, and Fujifilm case summaries.
- GE and Philips aliases are combined when the source explicitly identifies equivalent commercial names. Other families and generations remain distinct.
- Regional catalogues were used where available. United Imaging China-only names remain marked China. Local availability is not established.
- Excluded software, standalone detectors, retrofit kits, generators, and accessories. No claim of US availability follows from inclusion.
