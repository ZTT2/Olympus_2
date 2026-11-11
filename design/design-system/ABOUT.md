# Olympus design system (source copy)

A copy of the files of the "Olympus Design System" artifact on claude.ai
(https://claude.ai/artifact/TDo741oHdD2G2XAB9x3aE6). Nothing here ships in the app.

- `README.md`: the brand book (principles, content, colour, type, space, components, icons, logo).
- `tokens.json`: every colour in the 8 app themes, the type roles, spacing, padding, radius and size tokens.
- `components/`: static HTML renditions of the style classes in `Styles/Controls.axaml`, with
  `bundle.css`; each component has a `README.md` with its rules.
- `assets/*/README.md`: notes for the logo files. The SVG files are in `Assets/` and `design/peak-o/masters/`.

The app is the source of truth: `Styles/Theme.axaml`, `Themes/*.json` and `Styles/Controls.axaml`.
When they change, regenerate and republish the artifact:

1. `node design/design-system/tools/gen-tokens.js . <dir>/project` writes `tokens.json` and prints
   the text pairs below 4.5:1 contrast.
2. `node design/design-system/tools/gen-components.js <dir>` writes `<dir>/ds/project/components/`.
3. Copy the results here and publish them to the artifact.
