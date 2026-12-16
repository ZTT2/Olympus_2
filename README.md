<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="Assets/Logos/Olympus%20Logo-on-dark.svg">
    <img alt="Olympus — Medical Physics Solutions" src="Assets/Logos/Olympus%20Logo-on-light.svg" width="460">
  </picture>
</p>

<p align="center">
  <b>The desktop workbench for a diagnostic medical physics practice.</b><br>
  Equipment tracking, testing and reports, QC, shielding design, dosimetry, a DICOM viewer and teaching simulators in one app.
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="Avalonia 12" src="https://img.shields.io/badge/UI-Avalonia%2012-104378">
  <img alt="SQLite" src="https://img.shields.io/badge/data-SQLite-0B7268?logo=sqlite&logoColor=white">
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-2DD4BF">
  <img alt="Status" src="https://img.shields.io/badge/status-active%20development-F59E0B">
</p>

---

Olympus is a non-commercial desktop application for diagnostic medical physics practices,
written in C# on .NET 10 and Avalonia. It keeps track of the client sites a practice looks
after and the imaging equipment (units) at each one, and wraps the physicist's real work
around that equipment: performance testing, QC, follow-ups, shielding design, patient
dosimetry, image analysis and reports. It runs offline on one computer, or syncs between
several.

**Contents:** [Features](#features) · [Screenshots](#screenshots) ·
[Getting started](#getting-started) · [Tests](#tests) ·
[Repository layout](#repository-layout) · [Documentation](#documentation) ·
[Data and notices](#data-and-notices)

<p align="center">
  <img alt="Equipment Manager: a site's units grouped by modality" src="docs/assets/screenshots/equipment-manager.png" width="900">
</p>

## Features

### Daily work

| Page | What it does |
|---|---|
| **Site Workspace** | The work hub. Everything about one site or unit in one place: units and due dates, tests, QC, follow-ups, dose reports, shielding, documents and contacts, edited in place. |
| **Dashboard** | How up to date the units are, which sites need attention, and the weeks ahead. |
| **Boards** | Kanban boards for the practice's tasks, with a unit pipeline and an archive. |
| **Messages** | Conversations between a site and its physicists, with visit and retest requests. |
| **Equipment Manager** | The register of every unit at every site, with details, images, service log, attached reports and bulk changes. |
| **Follow-ups** | Failed tests, failed barriers and out-of-range QC values, tracked until they are resolved. |
| **Test Equipment** | Meters, ion chambers and phantoms, with their calibration. |

### Testing, QC and reports

- **Testing.** Step-by-step tests with pass/fail evaluation, calculated values, signing,
  performance history and comparison with other units.
- **Test suites.** Versioned suites with a [formula language](docs/formula-language.md),
  published together as releases. A new installation starts with none; import or make your
  own. The [practice suites](PracticeSuites/README.md) of the practice Olympus was made for cover:

  | Area | Suites |
  |---|---|
  | X-ray | Room, portable and cabinet |
  | Fluoroscopy | Room, C-arm, cath lab and mini C-arm |
  | CT, MRI and ultrasound | One suite each |
  | Breast imaging | Mammography, stereotactic and mammography monitors |
  | Nuclear medicine | Gamma camera and PET |
  | Dental and bone density | Intraoral, panoramic, CBCT and DEXA |

- **QC.** Checklists per unit, with limits, trends, history and review.
- **Reports and report designer.** PDF test reports built from templates that
  administrators lay out in the app.

### Radiation safety

- **Shielding.** Designs for radiographic and CT rooms (NCRP Report No. 147) and nuclear
  medicine (TG-108 method), with floor plans, barrier calculations, verification of
  installed barriers and PDF reports.
- **Dosimetry.** Patient dose reports with a worksheet that calculates as you type.

### Imaging and reference data

- **DICOM Viewer.** Multi-pane layouts, MPR, linked scrolling and window/level,
  measurements, line profiles and header tools.
- **Phantom analysis.** Finds and measures the ACR CT, ACR MRI (large) and ACR digital
  mammography phantoms, plus water CT, detector flat fields, and fluoroscopy and
  ultrasound test images. Some results are scored or confirmed by eye.
- **Resources.** Reference unit models to compare against, and a document library per
  modality.

### Clients and multi-user

- **Client Dashboard and Client Report Viewer.** Client accounts see what is overdue and
  booked, read their reports, and ask for visits or retests, for their own sites only.
- **Sync.** An optional [sync service](Olympus.SyncService/README.md) keeps several
  computers on one set of records, with accounts, roles, per-site access and an audit
  trail.

### Education and training

| Module | What it does | Status |
|---|---|---|
| **CBT** | A training library of written and video content. | Available |
| **Sim Physics** | Interactive physics demonstrations. | Available |
| **Sim Rad** | CT, X-ray and MR scanner simulator with a 3D scanner room. | In development |
| **Sim Med** | Bedside patient monitor and clinical scenarios for teaching. | In development |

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
| Data | SQLite with hand-written SQL, encrypted with SQLite3 Multiple Ciphers |
| Reports | QuestPDF (output), Docnet.Core / PDFium (viewing) |
| Imaging | fo-dicom; `Olympus.Simulation` (+ WebGPU back end) for phantoms and simulated images |
| Updates | Velopack (installed Windows and macOS copies) |
| Tests | xUnit v3, Avalonia.Headless |

## Getting started

### Requirements

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows 10 or 11, macOS 13+, or Ubuntu 22.04+
- On a minimal Ubuntu install, a few system packages: see
  [CROSS_PLATFORM.md](CROSS_PLATFORM.md). On Linux, CBT videos play inside the app only
  when the `vlc` package is installed.

### Build and run

```bash
git clone https://github.com/ZTT2/Olympus_2.git
cd Olympus_2
dotnet build Olympus_2.sln
dotnet run --project Olympus_2.csproj
```

A new database starts with one account, `Admin`. Its starting password is the
`DefaultAdminPassword` constant in
[Models/EquipmentManager.cs](Models/EquipmentManager.cs), and Olympus asks for a new one
at the first sign-in.

To explore with made-up sites and units, open **Administration › Maintenance** and click
**Add Demonstration Data**.

### Where data is kept

The database, files and logs stay outside the repository:

| OS | Data folder |
|---|---|
| Windows | `%APPDATA%\Olympus\Olympus2` |
| macOS | `~/Library/Application Support/Olympus/Olympus2` |
| Ubuntu | `~/.local/share/Olympus/Olympus2` (or under `$XDG_DATA_HOME`) |

Set `OLYMPUS_DATA_DIR` to use another folder.

### Files downloaded on first use

| Files | Used by | Source |
|---|---|---|
| Real-anatomy phantoms | Sim Rad | The public [ZTT2/olympus-data](https://github.com/ZTT2/olympus-data) repository |
| Whisper speech model | Sim Med voice orders | Hugging Face |
| Kokoro voice model | Sim Rad scanner room voices | sherpa-onnx releases on GitHub |

Only the head phantom is on `olympus-data` so far. While a phantom is missing, Sim Rad
uses its built-in mesh anatomy.

### Packaging

[Packaging/publish.ps1](Packaging/publish.ps1) (Windows) and
[Packaging/publish.sh](Packaging/publish.sh) (macOS, Linux) make self-contained builds.
[CROSS_PLATFORM.md](CROSS_PLATFORM.md) has the commands and the output of each.

## Tests

Build in Release and run every test project, in PowerShell (the script splits the main
test project and the sync tests over several processes):

```powershell
./tools/Run-Tests.ps1 -Build
```

Run only the test classes that match a name:

```powershell
./tools/Run-Tests.ps1 -Build -Class '*Shielding*'
```

## Repository layout

| Path | Contents |
|---|---|
| `Models/` | Domain classes and their SQLite managers |
| `Data/` | Schema, migrations, configuration and lookup tables |
| `Services/` | Cross-cutting services: reports, export, images, updates |
| `ViewModels/`, `Views/` | One view model and view per page or dialog |
| `Controls/`, `Styles/`, `Themes/` | Custom controls, control styles and colour themes |
| `PracticeSuites/`, `TestProtocols/` | Built-in test suites, report templates and sample protocols |
| `ReferenceModels/`, `Accreditation/` | Built-in reference models and accreditation requirements |
| `Olympus.Simulation/`, `Olympus.Simulation.Gpu/` | Phantom and imaging simulation, and its GPU back end |
| `Olympus.PhantomQa/` | Phantom image analysis |
| `Olympus.SyncService/`, `Olympus.Sync.Contracts/` | Sync service and its shared contracts |
| `Olympus.Browser/` | Client pages for a web browser, served by the sync service |
| `deploy/` | Deployment files and runbook for the sync service |
| `Packaging/` | Build and release scripts |
| `Tests/`, `tools/` | Test projects; test runner and data generators |
| `docs/` | User guide, specs, design notes and backlog |

## Documentation

| Document | What it holds |
|---|---|
| [User guide](docs/user-guide/README.md) | How to use each page. It can lag behind the app. |
| [Formula language](docs/formula-language.md) | Writing calculations in test suites |
| [CODEBASE.md](CODEBASE.md) | Classes, data and pages |
| [architecture.md](architecture.md) | Layers, access rules and the decision record |
| [glossary.md](glossary.md) | One name per concept |
| [deploy/README.md](deploy/README.md) | Running the sync service on a server |
| [docs/backlog.md](docs/backlog.md) | Known bugs and wanted changes |
| [AGENTS.md](AGENTS.md) | Rules for AI agents working in this repository |

## Clinical note

Olympus supports medical physics work; it does not replace professional judgement,
regulations, manufacturer instructions or independent verification. Review calculations,
measurements, protocols and reports before relying on them clinically or for compliance.

## Data and notices

The repository is public. It has no licence file.

Third-party data, models and libraries are listed with their licences in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The real-anatomy phantoms come from the
CQ500 and RSNA RATIC research datasets, which allow non-commercial use only.

<p align="center">
  <img alt="Olympus badge" src="Assets/Logos/Olympus%20Badge-on-light.svg" width="56">
</p>
