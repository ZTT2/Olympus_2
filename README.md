<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="Assets/Logos/Olympus%20Logo-on-dark.svg">
    <img alt="Olympus — Medical Physics Solutions" src="Assets/Logos/Olympus%20Logo-on-light.svg" width="460">
  </picture>
</p>

<p align="center">
  <b>The desktop workbench for a diagnostic medical physics practice.</b><br>
  Equipment tracking, in-app testing and report generation, QC management, shielding design, dosimetry, DICOM viewer, and teaching simulators in one app.
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="Avalonia 12" src="https://img.shields.io/badge/UI-Avalonia%2012-104378">
  <img alt="SQLite" src="https://img.shields.io/badge/data-SQLite-0B7268?logo=sqlite&logoColor=white">
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-2DD4BF">
  <img alt="Status" src="https://img.shields.io/badge/status-active%20development-F59E0B">
</p>

---

Olympus keeps track of the client sites a physics practice looks after and the imaging
equipment (units) at each one, then wraps the physicist's real jobs around that
equipment: performance testing against versioned test suites, daily and weekly QC,
follow-ups, NCRP 147 shielding design, patient dosimetry, a DICOM viewer with live MPR,
and a set of scanner simulators for teaching. It runs offline on one computer or syncs
between several.

<p align="center">
  <img alt="Equipment Manager: a site's units grouped by modality" src="docs/assets/screenshots/equipment-manager.png" width="900">
</p>

## Features

### Physics testing

- **Equipment Manager and Site Workspace.** Sites, units, rooms and floor plans, unit
  details, photos, service status, attached reports, contacts and a full unit timeline.
- **Testing.** Step-by-step test sessions driven by test suites, with pass/fail
  evaluation, a formula language for derived values, PDF reports, performance history
  and comparison against every other unit of the same make and model.
- **Test Suites and Report Templates.** Versioned practice suites (CT, radiography,
  fluoroscopy, mammography, MR, cabinet and more) and a drag-and-drop report layout
  editor.
- **QC.** Daily and weekly checklists per room, with missed and out-of-limit tracking.

  Built-in practice suites ([PracticeSuites](PracticeSuites/README.md)) cover:

  | Modality / equipment | Coverage |
  |---|---|
  | Radiography | Fixed and portable X-ray |
  | Fluoroscopy | Rooms, C-arms, cath labs and mini C-arms |
  | CT · MR · Ultrasound | CT, MRI, ultrasound |
  | Breast imaging | Mammography, stereotactic and mammography monitors |
  | Nuclear medicine | Gamma camera and PET |
  | Bone densitometry · Dental | DEXA; intraoral, panoramic and CBCT |
  | Other | Cabinet X-ray |
- **Follow-ups and Test Equipment.** Open findings through to "site told" and resolved,
  and calibration due dates for meters and phantoms.
- **Dashboard and Boards.** Overdue units, things due in 30 days, open follow-ups,
  expired calibrations, and a planning board for the week.

### Radiation safety

- **Shielding.** NCRP Report No. 147 designs with a 2D floor plan editor, barrier
  calculations and PDF reports.
- **Dosimetry.** Dose reports per site and unit.

### Physics tools

- **DICOM Viewer.** Multi-pane layouts, live MPR (axial, coronal, sagittal, oblique,
  MIP), linked scrolling and window/level, measurements, header and profile tools.
- **Resources.** Reference unit models (baseline specs, CT default protocols,
  performance averages), CT and MR protocol managers, and a document library per
  modality.

### Education and training

- **Sim Rad.** A CT, DX and MR scanner simulator: a 3D scanner room, patient
  positioning, topograms and simulated images from voxel phantoms.
- **Sim Physics and Sim Med.** Physics demonstrations and a clinical scenario
  simulator with voice orders.
- **CBT.** A computer-based training library of sections, text, video, pictures, files
  and web links.

### Multi-user

- **Sync.** An optional sync service (`Olympus.SyncService`) keeps several workstations
  in step, with accounts, roles, client-site access rules and an audit trail.
- **Client Report Viewer.** A read-only view for client accounts, limited to their own
  sites.

## Screenshots

<table>
  <tr>
    <td width="50%"><img alt="QC site cards" src="docs/assets/screenshots/qc-sites.png"><br><sub><b>QC.</b> Pick a site, then its rooms' daily and weekly checks.</sub></td>
    <td width="50%"><img alt="CBT library" src="docs/assets/screenshots/cbt-library.png"><br><sub><b>CBT.</b> The training library, edited in place.</sub></td>
  </tr>
  <tr>
    <td><img alt="Sim Rad scanner room" src="docs/assets/screenshots/sim-rad-scanner-room.png"><br><sub><b>Sim Rad.</b> Position the patient in a 3D CT room before the scan.</sub></td>
    <td><img alt="DICOM Viewer MPR" src="docs/assets/screenshots/dicom-viewer-mpr.png"><br><sub><b>DICOM Viewer.</b> Live MPR on a simulated phantom CT.</sub></td>
  </tr>
  <tr>
    <td colspan="2"><img alt="Simulated MR chest series" src="docs/assets/screenshots/sim-rad-mr-chest.png"><br><sub><b>Sim Rad MR.</b> Simulated DWI, T1 and T2 chest series.</sub></td>
  </tr>
</table>

## Tech stack

| Concern | Technology |
|---|---|
| Runtime | .NET 10, C# with nullable reference types |
| UI | Avalonia 12, ShadUI, Lucide icons, TreeDataGrid, LiveChartsCore |
| MVVM | CommunityToolkit.Mvvm |
| Data | SQLite (Microsoft.Data.Sqlite, hand-written SQL) |
| Reports | QuestPDF (output), Docnet.Core / PDFium (viewing) |
| Imaging | fo-dicom; `Olympus.Simulation` (+ WebGPU backend) for phantoms and simulated images |
| Tests | xUnit v3, Avalonia.Headless |

## Getting started

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on
Windows 10+, macOS 13+ or Ubuntu 22.04+ ([CROSS_PLATFORM.md](CROSS_PLATFORM.md) has the
architecture and native-dependency details). Then, from the repository root:

```bash
dotnet build Olympus_2.sln
```

```bash
dotnet run --project Olympus_2.csproj
```

A brand-new database starts with an `Admin` account that must choose a password on
first sign-in. Demonstration data can be loaded from Admin › Demonstration data.

App data (database, logs, downloaded voice models) lives outside the repository:

| OS | Data folder |
|---|---|
| Windows | `%APPDATA%\Olympus\Olympus2` |
| macOS | `~/Library/Application Support/Olympus/Olympus2` |

### Tests

Quick, filtered run while iterating:

```bash
dotnet test Olympus_2.sln --no-build --filter "FullyQualifiedName~Name"
```

The full check (Release build with warnings as errors, then every test project in
parallel, about 2 minutes):

```bash
dotnet build Olympus_2.sln -c Release --no-incremental -warnaserror
```

```bash
pwsh -NoProfile -File tools/Run-Tests.ps1
```

### Packaging

`Packaging/publish.sh` (macOS, Linux) and `Packaging/publish.ps1` (Windows, e.g.
`.\Packaging\publish.ps1 win-x64`) produce self-contained builds. Read
[CROSS_PLATFORM.md](CROSS_PLATFORM.md) before making a distributable.

## Repository layout

```
Olympus_2/
├── Models/                  Domain classes and their SQLite managers (Testing, Reporting …)
├── Data/                    Schema, migrations, configuration, lookup tables
├── Services/                Cross-cutting services (reports, export, images, charts)
├── ViewModels/ · Views/     One view model and view per page or dialog
├── Controls/                Custom controls (floor plan canvas, DICOM panes …)
├── Styles/ · Themes/        Theme tokens and control styles
├── PracticeSuites/          Built-in practice test suites
├── Olympus.Simulation/      Phantom and imaging simulation library (+ .Gpu backend)
├── Olympus.PhantomQa/       Phantom image-quality analysis
├── Olympus.SyncService/     Multi-user sync server (+ Olympus.Sync.Contracts)
├── tools/                   Data generators and the test runner script
├── Tests/                   Test projects for the app, simulation, sync and phantom QA
└── docs/                    User guide, specs, design notes, backlog
```

Deeper docs: [CODEBASE.md](CODEBASE.md) (classes, data, pages),
[architecture.md](architecture.md) (layers, access, decisions),
[glossary.md](glossary.md) (one name per concept),
[Olympus.SyncService/README.md](Olympus.SyncService/README.md) (sync setup) and
[AGENTS.md](AGENTS.md) (rules for AI agents working in this repo).

## Clinical note

Olympus supports medical physics work; it does not replace professional judgement,
regulations, manufacturer instructions or independent verification. Review
calculations, measurements, protocols and reports before relying on them clinically
or for compliance.

## Data, licences and distribution

- **Third-party data and models** are listed with their licences in
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (NIST XCOM cross sections, SpekPy
  spectra, Montserrat, and the Whisper and Kokoro voice models, which are downloaded on
  request, not shipped).
- **Anatomical phantoms** used by the simulators are derived in part from the RSNA
  RATIC dataset. They are not redistributable and must not be published with a release
  until that is resolved.
- **Licence.** The repository is private and has no open-source licence yet; all rights
  reserved. The goal is to distribute Olympus free of charge to hospitals and medical
  physics groups.

<p align="center">
  <img alt="Olympus badge" src="Assets/Logos/Olympus%20Badge-on-light.svg" width="56">
</p>
