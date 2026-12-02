# Olympus 2 — Windows, macOS and Ubuntu

Olympus runs on **Windows 10/11**, **macOS 13+** (Intel and Apple Silicon) and **Ubuntu 22.04+**
(x64 and arm64) from the same code base. All native dependencies (Skia, HarfBuzz, SQLite,
QuestPDF, Avalonia.Native) ship inside the NuGet packages for every one of those platforms.

## Building and running

Install the .NET 10 SDK, then from the project folder:

```bash
dotnet run                    # debug run on the current machine
```

Release packages (self-contained, no .NET install needed on the target):

| Host       | Command                                   | Output                                   |
|------------|-------------------------------------------|------------------------------------------|
| Windows    | `.\Packaging\publish.ps1 win-x64`         | `artifacts\olympus-win-x64.zip`          |
| macOS      | `./Packaging/publish.sh`                  | `artifacts/osx-arm64/Olympus.app` (signed ad hoc) |
| Ubuntu     | `./Packaging/publish.sh`                  | `artifacts/olympus-linux-x64.tar.gz`     |

Pass several RIDs to cross-build, e.g. `./Packaging/publish.sh osx-arm64 osx-x64 linux-x64`.
A macOS build produced on another OS must be ad-hoc signed on a Mac before Apple Silicon will
run it: `codesign --force --deep --sign - Olympus.app`.

### Ubuntu prerequisites

Desktop Ubuntu already has these; minimal/server installs need:

```bash
sudo apt install libx11-6 libice6 libsm6 libfontconfig1
```

Olympus runs through XWayland on Wayland sessions. To install system-wide, extract the tarball to
`/opt/olympus` and copy `olympus.desktop` to `~/.local/share/applications/`.

## Where data lives

| OS      | Folder                                              |
|---------|-----------------------------------------------------|
| Windows | `%APPDATA%\Olympus\Olympus2` (unchanged)            |
| macOS   | `~/Library/Application Support/Olympus/Olympus2`    |
| Ubuntu  | `~/.local/share/Olympus/Olympus2` (or `$XDG_DATA_HOME`) |

Set `OLYMPUS_DATA_DIR` to use any other folder. The folder, the asset sub-folders and the
database tables are created automatically on first launch.

**Moving data between machines:** copy the whole `Olympus2` folder (database + `Assets`). Photo
paths are now stored portably (`Sites/Name_State.png`); older rows that contain absolute Windows
paths such as `C:\Users\…\Assets\Sites\x.png` are resolved automatically on macOS/Linux.

## Database encryption

From 2.19.0 the database is encrypted with SQLite3 Multiple Ciphers (NuGet `SQLite3MC.PCLRaw.bundle`, MIT licence), in the SQLCipher 4 format, through `Microsoft.Data.Sqlite.Core`. The key (the device key) is random, made on first run or at the one-time upgrade, and kept in the computer's secret store. The recovery key is the same key as text. Asset files are not encrypted. The data folder also holds `Secrets/` (Windows and the Linux fallback) and `database-encryption.json` (installation id and whether the recovery key was saved; no secrets).

| OS | Secret store | Where |
|----|--------------|-------|
| Windows | DPAPI, current Windows account | `<data folder>\Secrets\*.dpapi` |
| macOS | login Keychain | service "Olympus" |
| Ubuntu | libsecret through `secret-tool` (GNOME Keyring) | the user's keyring |
| Ubuntu, no secret service (headless) | files readable only by the user | `<data folder>/Secrets/*.secret`, files 0600, folder 0700 |

### Still to check on macOS and Ubuntu

- The SQLite3MC native library loads on osx-arm64, osx-x64, linux-x64 and linux-arm64, and the round trip works: a new database, the upgrade of a plain one, a backup and a restore.
- `KeychainSecrets`: the first-run prompt, the item surviving a restart, and deleting it. It has never been compiled and run on a Mac.
- `LibsecretSecrets` with GNOME Keyring, and the 0600 file fallback when no secret service runs (also on headless Ubuntu).
- A data folder with spaces in its path on macOS (`Application Support`) opens, backs up and restores.

## Display scaling

The views are designed on a **2560 × 1440** reference canvas. On every launch Olympus detects the
monitor it opens on (the primary display), converts its resolution to device-independent pixels
using the OS scaling setting, and scales the entire UI — controls, spacing and fonts — uniformly so
it fills the same proportion of the screen everywhere:

| Display                                   | Logical size | UI scale |
|-------------------------------------------|--------------|----------|
| 2560×1440 @ 100 % (design target)         | 2560×1440    | 1.00     |
| 3840×2160 @ 150 % (Windows 4K default)    | 2560×1440    | 1.00     |
| 1920×1080 @ 100 %                         | 1920×1080    | 0.75     |
| 3840×2160 @ 100 %                         | 3840×2160    | 1.50     |
| MacBook Pro 14" (default "looks like")    | 1512×982     | 0.60*    |

\* clamped to the minimum readable scale; the layouts are star-sized so they reflow instead of
overflowing. The scale is re-evaluated if the OS scaling changes, the window moves to another
monitor, or monitors are plugged/unplugged. The detected display and chosen scale are logged to
the console at start-up (`[Olympus] Primary display: …`).

Tune it in `display-settings.json` (created in the data folder on first launch):

```json
{
  "ReferenceWidth": 2560,
  "ReferenceHeight": 1440,
  "MinScale": 0.6,
  "MaxScale": 2.5,
  "UserScaleMultiplier": 1.0,
  "ScaleOverride": null,
  "StartFullScreen": true
}
```

`OLYMPUS_UI_SCALE=1.25` (environment variable) forces a scale for a single run.
`StartFullScreen: false` starts maximized with normal window controls instead.

## Building views

Use the shared tokens in `Styles/Theme.axaml` and classes in `Styles/Controls.axaml` rather than
literal sizes/colours:

* Surfaces: `Border.Panel` (+ `Padded`), `Border.PanelHeader`, `Border.PhotoFrame`
* Text: `PageTitle`, `Title`, `SectionTitle`, `PanelTitle`, `GroupLabel`, `Body`, `Secondary`,
  `FieldLabel` / `FieldValue`, `StatValue`, `Hint`
* Buttons: ShadUI `Primary` / `Outline` / `Ghost` / `Destructive`, plus `IconButton`
* Spacing: `SpaceXs…Space2Xl`, `PagePadding`, `PanelPadding`; font sizes `FontSizeCaption…FontSizeDisplay`

Lay pages out with star-sized `Grid` rows/columns, not fixed widths, so they adapt to non-16:9
displays.

## DICOM codecs

The DICOM Viewer decodes compressed images (JPEG, JPEG-LS, JPEG 2000, RLE) with the native libraries
shipped in the `fo-dicom.Codecs` package (Windows x64/arm64, Linux x64/arm64, macOS x64/arm64).

* **Windows** needs the Visual C++ v14 runtime (already present on most machines;
  https://aka.ms/vs/17/release/vc_redist.x64.exe).
* **Linux** needs glibc 2.27 or later and GLIBCXX 3.4.
* If the native library can't load, Olympus logs a warning and shows compressed slices as skipped
  ("Codec not available"); uncompressed images still work.
