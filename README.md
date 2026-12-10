<!--
  Olympus project README
  Brand assets are maintained in Assets/Logos and Assets/Icons.
-->

<div align="center">
  <img src="Assets/Logos/Olympus Logo-on-light.png" alt="Olympus" width="520" />
  <h1>Olympus</h1>
  <p><strong>Medical Physics Practice Management & Imaging Quality Assurance</strong></p>
  <p>
    A desktop workspace for managing imaging equipment, performing physics testing,
    documenting results, and supporting the day-to-day work of a medical physics practice.
  </p>
</div>

---

## Overview

**Olympus** is a cross-platform desktop application built for medical physics teams. It brings practice operations, imaging equipment records, quality assurance workflows, shielding calculations, imaging tools, and report generation together in one application.

The goal is to make routine physics work more organized and traceable: keep client sites and equipment information in one place, guide testing through structured protocols, preserve performance history, and produce consistent documentation.

Olympus is built with C# and .NET, using Avalonia for its desktop interface and SQLite for local data storage.

## Key capabilities

### Practice and equipment management
- Organize client facilities, locations, rooms, and imaging equipment.
- Maintain equipment-specific information and service history.
- Track work with calendars, tasks, and follow-up workflows.
- Review practice activity from a centralized dashboard.

### Medical physics testing and quality assurance
- Run structured, step-by-step testing protocols.
- Work with configurable and versioned test suites and report templates.
- Record measurements, observations, and test outcomes.
- Generate PDF reports and retain historical results for performance trending and comparison.
- Start with built-in practice suites covering a broad range of imaging modalities.

| Modality / equipment | Included practice coverage |
|---|---|
| Radiography | Fixed and portable X-ray |
| Fluoroscopy | Rooms, C-arms, cath labs, and mini C-arms |
| Computed tomography | CT |
| Magnetic resonance | MRI |
| Ultrasound | Ultrasound |
| Breast imaging | Mammography and mammography monitors |
| Nuclear medicine | Gamma camera and PET |
| Bone densitometry | DEXA |
| Dental imaging | Intraoral, panoramic, and CBCT |
| Other systems | Cabinet X-ray and stereotactic mammography |

The available protocols and report templates are designed to be configurable; adapt them to the needs and procedures of your practice.

### Radiation shielding
- Perform shielding calculations based on NCRP Report No. 147.
- Use a 2D floor-plan editor to describe rooms and barriers.
- Document shielding assumptions and verification results.

### Imaging and DICOM tools
- Open and inspect DICOM imaging studies.
- Use phantom-oriented image analysis workflows to support QA.
- Work with image display and analysis utilities within the same application.

### Imaging simulation
- A dedicated simulation component provides reusable geometry, material, cross-section, phantom, and raster functionality.
- A separate GPU-oriented simulation backend is included in the solution.
- Simulation capabilities are organized as supporting components rather than being coupled entirely to the desktop UI.

### Reporting and reference resources
- Generate PDF documentation from testing and practice workflows.
- Use built-in report templates and reference models.
- Keep reports and supporting records associated with the relevant facility and equipment.

### Optional multi-user synchronization
The repository also includes a separate synchronization service for deployments that need shared data across multiple users. The sync service is optional and is not required for the normal standalone desktop workflow. See the [sync service documentation](Olympus.SyncService/README.md) for setup and deployment details.

## Technology

| Area | Technology |
|---|---|
| Language and runtime | C# / .NET 10 |
| Desktop UI | Avalonia 12 |
| UI components | ShadUI |
| MVVM | CommunityToolkit.Mvvm |
| Local database | SQLite |
| Charts | LiveChartsCore / SkiaSharp |
| PDF generation | QuestPDF |
| PDF / document rendering | Docnet |
| DICOM | fo-dicom |
| Simulation GPU backend | WebGPU-based component |
| Tests | xUnit v3 and Avalonia.Headless |

## Screenshots and branding

The repository includes the Olympus brand assets in [Assets/Logos](Assets/Logos) and application icons in [Assets/Icons](Assets/Icons). The README uses the existing light-background logo rather than introducing a separate or duplicated project graphic.

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- A supported operating system:
  - Windows 10 or later
  - macOS 13 or later
  - Ubuntu 22.04 or later

See [CROSS_PLATFORM.md](CROSS_PLATFORM.md) for the current platform and architecture notes, including supported CPU architectures and platform-specific dependencies.

### Clone and run

~~~bash
git clone https://github.com/ZTT2/Olympus_2.git
cd Olympus_2
dotnet restore
dotnet run
~~~

If the solution contains multiple runnable projects or your IDE does not select the desktop application automatically, launch the Olympus_2 desktop project explicitly:

~~~bash
dotnet run --project Olympus_2.csproj
~~~

### Build

Build the solution from the repository root:

~~~bash
dotnet build Olympus_2.sln
~~~

### Run tests

~~~bash
dotnet test Olympus_2.sln
~~~

Some platform-specific functionality may require native dependencies or a supported host environment. Consult the cross-platform documentation before treating a successful compile as proof that every runtime feature is available on every platform.

## Publishing

Platform-specific publishing scripts are provided in the Packaging directory.

Examples:

**Windows (PowerShell):**

~~~powershell
.\Packaging\publish.ps1 win-x64
~~~

**macOS / Linux:**

~~~bash
./Packaging/publish.sh
~~~

Review the script options and [CROSS_PLATFORM.md](CROSS_PLATFORM.md) before creating a distributable. Packaging requirements can differ by operating system and target runtime.

## Repository guide

| Path | Purpose |
|---|---|
| Olympus_2.csproj | Main desktop application project |
| Olympus_2.sln | Solution and project organization |
| Assets/ | Logos, icons, fonts, and other application assets |
| PracticeSuites/ | Built-in practice test suites |
| TestProtocols/ | Testing protocol resources |
| ReportTemplates/ | Report templates |
| ReferenceModels/ | Reference model resources |
| Packaging/ | Platform publishing scripts |
| Olympus.SyncService/ | Optional multi-user synchronization service |
| Olympus.Simulation/ | Imaging simulation component |
| Olympus.PhantomQa/ | Phantom QA component |
| Olympus.Simulation.Gpu/ | GPU simulation component |
| Tests/ | Automated test projects |

## Documentation

- [Codebase guide](CODEBASE.md) — detailed overview of application capabilities and implementation.
- [Architecture](architecture.md) — architectural notes and component relationships.
- [Glossary](glossary.md) — project terminology.
- [Cross-platform guide](CROSS_PLATFORM.md) — operating-system support, dependencies, and publishing.
- [Practice suites](PracticeSuites/README.md) — built-in practice suite information.
- [Sync service](Olympus.SyncService/README.md) — optional multi-user synchronization setup.
- [Third-party notices](THIRD-PARTY-NOTICES.md) — notices for third-party components.

## Clinical and operational note

Olympus is a software tool intended to support medical physics practice workflows. It does not replace professional judgment, applicable regulations, manufacturer instructions, facility procedures, or independent verification. Users are responsible for reviewing calculations, measurements, protocols, and generated reports before relying on them in clinical or regulatory settings.

## Project status

Olympus is under active development. Features, workflows, platform support, and documentation may change between versions. Check the repository's issues and release information for current development status.

## License

No root-level license file is currently present in this repository. Unless and until a license is added, all rights are reserved by the copyright holder; do not assume that the source is licensed for redistribution or reuse.
