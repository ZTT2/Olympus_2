namespace Olympus.Simulation.Reference;

/// <summary>Identifies the published source of a reference value (cross-section, composition, density, constant).</summary>
public enum SourceId
{
    /// <summary>NIST XCOM photon cross sections (shipped in xcom.bin).</summary>
    NistXcom,
    /// <summary>Standard atomic weights as distributed with XCOM 3.1 (ATWTS.DAT).</summary>
    XcomAtomicWeights,
    /// <summary>NIST X-Ray Mass Attenuation Coefficients, NISTIR 5632: element tables of mu_en/rho (Z 1-92).</summary>
    NistXrayMassCoefElements,
    /// <summary>NISTIR 5632 Table 2: compositions and densities of compounds and mixtures (human tissues from ICRU Report 44).</summary>
    NistXrayMassCoefTable2,
    /// <summary>NIST ESTAR material composition table (used where Table 2 does not list the wanted density).</summary>
    NistEstarComposition,
    /// <summary>CODATA 2018 / SI 2019 exact value of the Avogadro constant.</summary>
    Codata2018,
    /// <summary>EPDL97 (test-only cross-check, not shipped).</summary>
    Epdl97,
    /// <summary>Radiological Health Handbook, 1970 (test-only cross-check, not shipped).</summary>
    RadiologicalHealthHandbook1970,
    /// <summary>Mass fractions computed from a chemical formula with the XCOM 3.1 atomic weights (exact for the stated formula).</summary>
    Stoichiometry,
    /// <summary>Assumed starting value with no primary source: to be fitted to measured CT numbers or replaced by a cited value.</summary>
    AssumedStartingValue,
    /// <summary>ATSDR Toxicological Profile for Tungsten (2005), Table 4-2 (tungsten carbide density).</summary>
    AtsdrTungsten2005,
    /// <summary>Aalco data sheet for aluminium alloy 6061 (composition limits per BS EN 573-3:2009, density).</summary>
    Aalco6061,
    /// <summary>NISTIR 5632 Table 1: element densities (used for the pure aluminium and copper beam filters).</summary>
    NistXrayMassCoefTable1,
    /// <summary>SpekPy 2.5.4 tungsten-anode x-ray spectra (MIT licence), tabulated by tools/SpectraGen/gen.py.</summary>
    SpekPy254,
    /// <summary>A density fitted so the reference-spectrum CT number of a phantom material meets a measured or nominal target.</summary>
    FittedCtNumber,
    /// <summary>A value entered by the user in the data folder's phantom-materials.json, replacing a cited built-in value (D19).</summary>
    UserEntered,
    /// <summary>Atomic form factors and incoherent scattering functions of Hubbell et al. (1975), as distributed in xraylib (BSD-3-Clause).</summary>
    Hubbell1975Xraylib,
    /// <summary>ASTM D4976-04, polyethylene plastics molding and extrusion materials: density classes (low density 0.910–0.925 g/cm³).</summary>
    AstmD4976,
    /// <summary>The Olympus tissue library (Resources/tissues/tissue-library.json); each value there carries its own citation.</summary>
    TissueLibrary,
    /// <summary>Barium sulfate loading of radiopaque catheter and tube stripes (catheter patents), and barium sulfate's density (PubChem).</summary>
    RadiopaqueStripe,
}

/// <summary>Bibliographic record of one source: citation, where it was obtained, when, and whether it ships in the app.</summary>
public sealed record SourceInfo(SourceId Id, string ShortName, string Citation, string Url, string Retrieved, bool Shipped);

/// <summary>Citations for every <see cref="SourceId"/>; reference values carry one of these ids.</summary>
public static class Sources
{
    /// <summary>Retrieval date of the downloaded tables (yyyy-MM-dd, local date on the generating PC).</summary>
    public const string RetrievalDate = "2026-11-14";

    /// <summary>Source id string written into the xcom.bin header by tools/XsecGen.</summary>
    public const string XcomSourceTag = "NIST XCOM 3.1 data (web version 1.5), retrieved 2026-11-14";

    /// <summary>Source id string written into the xcom.bin header for the mu_en/rho tables.</summary>
    public const string MuEnSourceTag = "NIST NISTIR 5632 v1.4 element tables, retrieved 2026-11-14";

    private static readonly SourceInfo[] All =
    [
        new(SourceId.NistXcom, "NIST XCOM 1.5 (data of XCOM 3.1)",
            "Berger, M.J., Hubbell, J.H., Seltzer, S.M., Chang, J., Coursey, J.S., Sukumar, R., Zucker, D.S., and Olsen, K. (2010), "
            + "XCOM: Photon Cross Section Database (version 1.5). National Institute of Standards and Technology, Gaithersburg, MD. "
            + "Originally published as Berger, M.J. and Hubbell, J.H., NBSIR 87-3597 (1987). Data files MDATX3.001-100 of the "
            + "standalone XCOM 3.1 (M.J. Berger and S.M. Seltzer, 23 June 1999), archive SHA-256 "
            + "B2BDD0608BBECE4809A337B7264C85B7997F608A1F8E2181CE5201421EFCC0DE. Shipped with permission of NIST (granted 2026-11-14).",
            "https://physics.nist.gov/PhysRefData/Xcom/XCOM.tar.gz", RetrievalDate, true),
        new(SourceId.XcomAtomicWeights, "XCOM 3.1 atomic weights (ATWTS.DAT)",
            "Atomic weights table ATWTS.DAT distributed with XCOM 3.1 (Berger and Seltzer, 1999); the values XCOM itself uses to convert barns/atom to cm2/g.",
            "https://physics.nist.gov/PhysRefData/Xcom/XCOM.tar.gz", RetrievalDate, true),
        new(SourceId.NistXrayMassCoefElements, "NISTIR 5632 element tables (mu_en/rho)",
            "Hubbell, J.H. and Seltzer, S.M. (2004), Tables of X-Ray Mass Attenuation Coefficients and Mass Energy-Absorption "
            + "Coefficients (version 1.4). National Institute of Standards and Technology, Gaithersburg, MD. Originally published as NISTIR 5632 (1995). "
            + "Element pages ElemTab/z01.html-z92.html.",
            "https://physics.nist.gov/PhysRefData/XrayMassCoef/ElemTab/z01.html", RetrievalDate, true),
        new(SourceId.NistXrayMassCoefTable2, "NISTIR 5632 Table 2 (compositions; tissues per ICRU Report 44)",
            "Hubbell, J.H. and Seltzer, S.M. (2004), NISTIR 5632 version 1.4, Table 2: material constants and composition assumed for compounds and "
            + "mixtures. Human-tissue compositions taken from ICRU Report 44, Tissue Substitutes in Radiation Dosimetry and Measurement (1989).",
            "https://physics.nist.gov/PhysRefData/XrayMassCoef/tab2.html", RetrievalDate, true),
        new(SourceId.NistEstarComposition, "NIST ESTAR composition table",
            "Berger, M.J., Coursey, J.S., Zucker, M.A., and Chang, J. (2005), ESTAR, PSTAR, and ASTAR (version 1.2.3), NIST; "
            + "material composition page (matno 221, polyethylene).",
            "https://physics.nist.gov/cgi-bin/Star/compos.pl?matno=221", RetrievalDate, true),
        new(SourceId.Codata2018, "CODATA 2018",
            "Tiesinga, E., Mohr, P.J., Newell, D.B., and Taylor, B.N. (2021), CODATA recommended values of the fundamental physical "
            + "constants: 2018. Rev. Mod. Phys. 93, 025010.",
            "https://physics.nist.gov/cuu/Constants/", "", true),
        new(SourceId.Epdl97, "EPDL97 (test only)",
            "Cullen, D.E., Hubbell, J.H., and Kissel, L. (1997), EPDL97: the Evaluated Photon Data Library, '97 Version. UCRL-50400 Vol. 6 Rev. 5, "
            + "Lawrence Livermore National Laboratory. Read from the ENDF/B-VII.1 photo-atomic sublibrary (MF23/MT501), which is EPDL97 in ENDF-6 format.",
            "https://www.nndc.bnl.gov/endf-b7.1/zips/ENDF-B-VII.1-photoat.zip", RetrievalDate, false),
        new(SourceId.RadiologicalHealthHandbook1970, "Radiological Health Handbook (1970, test only)",
            "U.S. Department of Health, Education, and Welfare, Public Health Service (1970), Radiological Health Handbook, revised edition; "
            + "attenuation coefficients from Hubbell, J.H. (1969), NSRDS-NBS 29. Water values: January 1970 printing, printed p. 138 "
            + "(PDF p. 146), H2O column, mass attenuation coefficients 'with coherent'; 3 significant figures, read from a scanned page.",
            "", "", false),
        new(SourceId.Stoichiometry, "Chemical formula (stoichiometry)",
            "Mass fractions computed from the chemical formula stated with the material, using the XCOM 3.1 atomic weights (ATWTS.DAT).",
            "", "", true),
        new(SourceId.AssumedStartingValue, "Assumed (to be fitted or replaced)",
            "Assumed starting value with no primary source behind it. Kept only until it is fitted to measured CT numbers or replaced "
            + "by a cited value; the material's VariantName and Fit say which.",
            "", "", true),
        new(SourceId.AtsdrTungsten2005, "ATSDR Toxicological Profile for Tungsten (2005)",
            "Agency for Toxic Substances and Disease Registry (2005), Toxicological Profile for Tungsten, U.S. Department of Health and "
            + "Human Services, chapter 4, Table 4-2 (physical and chemical properties; tungsten carbide density 15.6 g/cm3, from HSDB 2004).",
            "https://www.atsdr.cdc.gov/toxprofiles/tp186-c4.pdf", "2026-11-15", true),
        new(SourceId.AstmD4976, "ASTM D4976-04 (polyethylene density classes)",
            "ASTM International (2004), D4976-04 Standard Specification for Polyethylene Plastics Molding and Extrusion Materials, "
            + "section 4, Note 5 and Table PE: Class 1 (0.910 to 0.925 g/cm3) = low density, Class 2 (>0.925 to 0.940) = medium density.",
            "https://store.astm.org/d4976-04.html", "2026-11-15", true),
        new(SourceId.Aalco6061, "Aalco aluminium alloy 6061 data sheet",
            "Aalco Metals Ltd, Aluminium Alloy - Commercial Alloy - 6061 - T6 Extrusions, data sheet 145: chemical composition limits "
            + "per BS EN 573-3:2009 and density 2.70 g/cm3.",
            "https://www.aalco.co.uk/datasheets/Aluminium-Alloy-6061-T6-Extrusions_145.ashx", "2026-11-15", true),
        new(SourceId.NistXrayMassCoefTable1, "NISTIR 5632 Table 1 (element densities)",
            "Hubbell, J.H. and Seltzer, S.M. (2004), NISTIR 5632 version 1.4, Table 1: material constants for elemental media "
            + "(density of aluminium 2.699 g/cm3, copper 8.960 g/cm3).",
            "https://physics.nist.gov/PhysRefData/XrayMassCoef/tab1.html", RetrievalDate, true),
        new(SourceId.SpekPy254, "SpekPy 2.5.4",
            "Poludniowski, G., Omar, A., Bujila, R., and Andreo, P. (2021), Technical Note: SpekPy v2.0 - a software toolkit for modeling "
            + "x-ray tube spectra. Med. Phys. 48(7), 3630-3637. Version 2.5.4 (MIT licence), default 'casim' physics model; tungsten anode "
            + "spectra at 7, 10, 12 and 16 degrees, 40-150 kVp, no added filtration, tabulated by tools/SpectraGen/gen.py.",
            "https://bitbucket.org/spekpy/spekpy_release", "2026-11-15", true),
        new(SourceId.FittedCtNumber, "Fitted to a CT number (Olympus reference spectrum)",
            "Density fitted (composition fixed) so that the material's CT number under the reference CT spectrum "
            + "(Physics/Ct/CtNumberReference.cs: generic-ct-64@1 beam at the body-bowtie centre, hardened by 100 mm of water, "
            + "energy-integrating weights) meets the target stated in the material's Fit record.",
            "", "", true),
        new(SourceId.UserEntered, "User-entered (phantom-materials.json)",
            "Value entered by a user of this installation in phantom-materials.json in the Olympus data folder, replacing the cited "
            + "built-in value; the entry's own Source text, when given, says where it came from.",
            "", "", false),
        new(SourceId.Hubbell1975Xraylib, "Hubbell et al. 1975 form factors and incoherent scattering functions (xraylib)",
            "Hubbell, J.H., Veigele, Wm.J., Briggs, E.A., Brown, R.T., Cromer, D.T., and Howerton, R.J. (1975), Atomic form factors, "
            + "incoherent scattering functions, and photon scattering cross sections. J. Phys. Chem. Ref. Data 4, 471-538. Tabulation as "
            + "distributed in xraylib (Schoonjans et al., Spectrochim. Acta B 66 (2011) 776-784; BSD-3-Clause, see THIRD-PARTY-NOTICES.md), "
            + "data/FF.dat (SHA-256 9ACA1801042ADEE51AAC62AB32C9D9445E37CE5C947A7E685B42311F520C530A) and data/SF.dat "
            + "(SHA-256 45BED1BB58C57F64A969A2485D0305C6AA2A24117BDB263F54B4696AA3ECE154) at commit 17c3e7287a750bdda3e78ba088ad54e56000e69e; "
            + "converted by tools/FormFactorGen into Resources/scattering-factors.bin.",
            "https://github.com/tschoonj/xraylib/tree/master/data", "2026-11-15", true),
        new(SourceId.TissueLibrary, "Olympus tissue library",
            "Olympus tissue library (Resources/tissues/tissue-library.json), compiled from ICRP Publications 110 and 145, ICRU Reports 44 and 46, "
            + "and peer-reviewed MR, acoustic and perfusion measurements; every value in the library names its own source, table and page.",
            "", "2026-12-02", true),
        new(SourceId.RadiopaqueStripe, "Radiopaque stripe: barium sulfate in a polymer",
            "Barium sulfate (BaSO4) as the X-ray marker of medical tubing: 35 weight % in PVC, where the patents' ranges meet: 18-45 wt % "
            + "(18-35 typical) in polyurethane catheter tubing (US 6,200,338 B1, Enhanced radiopacity of peripheral and central catheter "
            + "tubing) and 35-70 wt % (about 50 preferred) in silicone catheter stripes (US 4,469,483, Radiopaque catheter). Density of "
            + "BaSO4 4.5 g/cm3 (PubChem CID 24414, Barium sulfate, Density, from HSDB).",
            "https://patents.google.com/patent/US6200338B1/en", "2026-12-04", true),
    ];

    /// <summary>The citation record for <paramref name="id"/>.</summary>
    public static SourceInfo Get(SourceId id) =>
        Array.Find(All, s => s.Id == id) ?? throw new ArgumentOutOfRangeException(nameof(id), id, "No citation recorded for this source.");

    /// <summary>Every recorded source, shipped and test-only.</summary>
    public static IReadOnlyList<SourceInfo> List => All;
}
