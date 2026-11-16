# Simulation

How to simulate imaging of a synthetic phantom. The guide to the simulation screens follows when they
are finished; this page starts with what the reconstruction kernels are.

## Siemens-style approximations

Siemens-style kernels, SAFIRE-style and ADMIRE-style are Olympus approximations built from Siemens'
published resolution table and published phantom measurements. They are not Siemens' filters or
algorithms; use them for teaching and for testing analysis, not to predict a real scanner.

## Iterative reconstruction (SAFIRE-style and ADMIRE-style)

SAFIRE-style and ADMIRE-style reconstruct with a Siemens-style kernel and a strength from 1 to 5
(3 by default). Each strength aims at a fixed noise ratio against filtered back projection (FBP) with
the same kernel, measured on a 200 mm water cylinder:

| Strength | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|
| SAFIRE-style | 0.89 | 0.78 | 0.67 | 0.56 | 0.46 |
| ADMIRE-style | 0.90 | 0.80 | 0.70 | 0.58 | 0.47 |

Strengths 1, 3 and 5 come from published phantom measurements (von Falck et al. 2013 for SAFIRE,
Muti et al. 2023 for ADMIRE); 2 and 4 are in between. Things to know:

- The ratio compares with FBP at the same pixel limit. When a sharp kernel is limited on large
  pixels, the comparison is FBP with that limited kernel, and the image says so.
- ADMIRE-style gives less noise at the edges of the object than SAFIRE-style. It does not reduce
  streaks. It smooths over thin 1.25 mm slices and combines them, so the slice thickness must be a
  whole number of 1.25 mm (1.25, 2.5, 3.75, 5, 10 mm and so on). Each slice is reconstructed on its
  own, so a slice looks the same whether you reconstruct it alone or in a series.
- The Preview recipe runs a quick 2D version for both ("IR preview (2D)").
- The strengths were set up on one simulated unit for 0.4–1.0 mm pixels and, for ADMIRE-style, 5 mm
  slices. Outside that (another unit, smaller or larger pixels, another ADMIRE-style slice
  thickness, or a sharp kernel such as Br64 on 0.4 mm pixels with SAFIRE-style), Olympus first
  checks the strength on a water cylinder ("Check strength") and adjusts it, and records that with the result.
  The check runs once per unit, kernel, pixel size and slice thickness, and is kept when you restart.
- Saved images name the method in the series description (for example "Br40 S3 SAFIRE-style") and
  show it as "SAFIRE-style 3" in the corner text, next to the kernel.
- Noise in a real phantom also depends on its texture and the dose, so the ratio you measure there
  will not match the table exactly.
