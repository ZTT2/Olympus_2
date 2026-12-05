# TissueLibraryGen

Builds `Olympus.Simulation/Resources/tissues/tissue-library.json` and `tracer-library.json` (architecture D159).

    python tools/TissueLibraryGen/assemble.py

`research/` holds the cited working tables, one per property group: `composition.json` (ICRP 110/145, ICRU 44/46),
`mr.json` (T1, T2, T2*, PD at 1.5/3 T, ADC, fat fraction, susceptibility, BOLD constants, fat spectrum), `acoustic.json`,
`perfusion.json` (blood volume, flow, ve, Ktrans, contrast agents) and `tracers.json` (13 radiopharmaceuticals), plus
`tissues.md`, the list of tissue classes. Every value records its source key, table or page and basis; a gap is null.

The assembler only reshapes: it drops nulls, turns `proxy:<key>` into a proxy of a tissue class (or a generic class value
when `<key>` is not a tissue class), gives tracer regions a role, and fails on an unknown basis or an unlisted source.

To fill gaps: edit the research table with a value from a source you opened (citation, table/page), run the assembler,
run `TissueLibraryTests`. After a release, bump `VERSION` and copy the previous library file to `released/` (never change a released version).
`released/tissue-library@1.json` is version 1; version 2 takes GM and WM T1/T2 from West 2013, the source of their PD, and sets
the brain fat fraction to 0. Version 3 (D253) fills the MR gaps of the body label classes (Sim Rad body MR): proton density from the IT'IS v5.0 water-content table, kidney PDFF, lung susceptibility, and marked proxies. Version 4 (D255) puts muscle's PD on the same water-content scale (0.800) and gives venous blood a 1.5 T T2 of its own (143 ms, the Wright model with Langham 2017's literature constants).
