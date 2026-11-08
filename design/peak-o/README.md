# Peak O brand sources (OLY-31)

Design sources for the Olympus logo, badge and app icon. Nothing here ships in the app.

- `build-brand.mjs`: draws the badge from an exact Gaussian (with the apex correction),
  outlines the Inter wordmark and writes every file below and in `Assets/Logos` and
  `Assets/Icons`. Run instructions are at the top of the script. Change the geometry or
  colours there, never by editing the output files.
- `masters/`: one-colour logo and badge (black and white), SVG + PNG, for print, fax and
  partner material. Not embedded in the app.
- `../Olympus Icon.af`, `../Olympus Logo.af`: the retired atom mark (Affinity), kept for history.

The rules (clear space, minimum sizes, colours, typography, do/don't) are in the `brand-guide`
document on OLY-31. The app wiring is in its `wiring-spec` document.
