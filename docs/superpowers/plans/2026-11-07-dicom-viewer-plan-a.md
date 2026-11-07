# DICOM Viewer (shared reader + sub-project A) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the shared fo-dicom reader (DICOM import plan phase 1) and the DICOM Viewer page: import, slices, window/level, header, measurements, profiles, 1/2/4 synchronised panes and PNG export. Nothing is saved to the database in this plan.

**Architecture:** `Services/Dicom/` wraps fo-dicom (headers, tags, pixel loading, series grouping). `Models/Imaging/` holds pure, unit-tested image maths (frames, window/level, geometry, ROI statistics, profiles, overlay layout). `Controls/DicomImageCanvas` draws a frame plus overlays and turns mouse input into view-model calls; `DicomViewerViewModel` (page) owns one `ViewerPaneViewModel` per pane. Decoding runs off the UI thread through a bounded per-pane `FrameCache`.

**Tech Stack:** .NET 10, Avalonia 12.1.1, ShadUI, CommunityToolkit.Mvvm, fo-dicom 5.2.6, fo-dicom.Codecs 5.16.7, SkiaSharp (already shipped via LiveCharts), xUnit v3 + Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-11-07-dicom-viewer-image-series-design.md` (§4, §9, §11, §12, §13 batches 0 and A1–A3). Also `claude/dicom-import-plan.md` (project doc) §2 for the shared reader.

## Global Constraints

- Packages: `fo-dicom` **5.2.6**, `fo-dicom.Codecs` **5.16.7** in `Olympus_2.csproj`; restore only on the Windows machine.
- Build: `dotnet build Olympus_2.sln -nologo -v q` (final check `--no-incremental`) at **0 warnings / 0 errors**; `dotnet test Olympus_2.sln --no-build -nologo` all green. Run from the repo root through Desktop Commander `start_process` (PowerShell). Close Olympus first (`Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`).
- Build and run the **full suite after every 2–3 tasks** (marked ⏹ below); commit on `master` after each green build. Commit only this plan's files (other chats may have uncommitted work).
- New files: CRLF in the working copy (`device_commit_files` strips CR — normalise).
- **No real patient DICOM** in the repo, data folder or cloud. Tests use synthetic datasets built with fo-dicom.
- Page label **"DICOM Viewer"**, sidebar icon Lucide `ScanLine`, access through `HomeViewModel.CanOpenPhysicistApplications` (Administrator, Physicist).
- Glossary terms used in code, comments and commits: *DICOM header*, *image series* (saved — not in this plan; imported ones are "imported series"), *window/level*, *annotation*, *scan setting* (not used yet). Never "study" for a series, never "protocol" alone.
- Decision rows in `architecture.md` take the **next free numbers** (D20 is the last used on 2026-11-07).
- Heavy work (file scanning, decoding) never on the UI thread; database untouched by this plan.
- CT window/level presets (centre/width): soft tissue 40/400, lung −600/1500, bone 400/2000, brain 40/80, ACR phantom 0/400, ACR low contrast 0/100.
- Cache budget: **40 MB per pane**.

## Review Focus

1. **Folders with junk** (DICOMDIR, `Thumbs.db`, `.txt`, truncated `.dcm`) — the rest loads; each bad file is listed as skipped with a reason. → Task 4 test `Folder_with_junk_files_loads_the_good_ones_and_lists_the_rest`.
2. **No Pixel Spacing** (ultrasound, secondary capture) — distances and areas shown in pixels, no crash, no "mm". → Task 6 test `Distance_without_spacing_is_in_pixels`, Task 7 `Area_is_null_without_spacing`.
3. **Compressed file when the native codec can't load** — that file skipped with "codec not available", logged, others load. → Task 5 test `Undecodable_transfer_syntax_is_reported_not_thrown`.
4. **Fast scrolling through a long series** — the pane never shows a frame other than the current index (late results of cancelled loads are discarded) and the cache stays within budget. → Task 9 tests `Stale_load_does_not_replace_current_frame`, `Cache_stays_within_budget`.
5. **MONOCHROME1, signed pixels, rescale slope ≠ 1, RGB** — values and display correct. → Task 5 tests.

---

## File Structure

| File | Responsibility |
|---|---|
| `Services/Dicom/DicomSetup.cs` | One-time fo-dicom initialisation with the native transcoder; `CodecsAvailable`. |
| `Services/Dicom/DicomHeader.cs` | Record of header values (import plan §2 fields + `DicomImageInfo`). |
| `Services/Dicom/DicomTagMap.cs` | Canonical quantities ↔ tags, unit conversions. |
| `Services/Dicom/DicomFileReader.cs` | Open without pixel data, classify, build `DicomHeader`; `ReadTags`. |
| `Services/Dicom/DicomSeriesLoader.cs` | Scan files/folders/ZIP, group by series, sort slices. |
| `Services/Dicom/DicomPixelLoader.cs` | Decode one frame → `ImageFrame`. |
| `Services/Imaging/SyntheticDicom.cs` | Builds synthetic DICOM files for tests (and later demo data / phantoms). |
| `Services/Imaging/ImageRenderer.cs` | Frame → BGRA bytes; frame + overlays → PNG (SkiaSharp). |
| `Models/Imaging/ImageFrame.cs` | Pixel buffer in modality units + geometry. |
| `Models/Imaging/WindowLevel.cs` | Window/level maths, presets, percentile default. |
| `Models/Imaging/ImageGeometry.cs` | Pixel ↔ patient mm, distances, angles, slice position. |
| `Models/Imaging/RoiStatistics.cs` | Ellipse/rectangle/freehand statistics. |
| `Models/Imaging/LineProfile.cs` | Sampling and FWHM. |
| `Models/Imaging/Annotation.cs` | Measurement model (kind, points, label) + `OverlayLayout` primitives. |
| `Models/Imaging/FrameCache.cs` | Bounded, cancellable frame cache around the current index. |
| `Controls/DicomImageCanvas.cs` | Drawing + input for one pane. |
| `ViewModels/DicomViewerViewModel.cs` | Page: imported series, layout, tool, sync, import commands. |
| `ViewModels/ViewerPaneViewModel.cs` | One pane: series, slice, W/L, zoom/pan, annotations, cine. |
| `Views/DicomViewerView.axaml(.cs)` | Page layout and keyboard handling. |
| Modified: `Data/ApplicationPageNames.cs`, `App.axaml.cs`, `ViewModels/HomeViewModel.cs`, `Views/HomeView.axaml`, `Olympus_2.csproj`, `Tests/.../ViewModels/PageOpeningTests.cs`, `glossary.md`, `architecture.md`, `CODEBASE.md`, `CROSS_PLATFORM.md` | Wiring and documentation. |
| Tests: `Tests/Olympus_2.Tests/Imaging/*.cs` | New folder for this feature's tests. |

---

### Task 0: Check for the shared reader

The other chat's DICOM import plan has the same phase 1. Before anything else:

- [ ] Run (device shell): `ls Services/Dicom 2>/dev/null; git log --oneline -15 | grep -i dicom`.
- [ ] If `DicomFileReader`/`DicomHeader`/`DicomTagMap` already exist: skip Tasks 1–2, read them, and adapt the **Interfaces** below to the names they use (add `DicomImageInfo`, `ReadTags` and `DicomSetup` if missing). Tell the user which parts were already there.

### Task 1: fo-dicom setup, `DicomHeader`, `DicomTagMap`

**Files:**
- Modify: `Olympus_2.csproj` (add `fo-dicom` 5.2.6, `fo-dicom.Codecs` 5.16.7)
- Create: `Services/Dicom/DicomSetup.cs`, `Services/Dicom/DicomHeader.cs`, `Services/Dicom/DicomTagMap.cs`
- Test: `Tests/Olympus_2.Tests/Imaging/DicomTagMapTests.cs`

**Interfaces:**
- Produces:
  - `static class DicomSetup { static void EnsureInitialised(); static bool CodecsAvailable { get; } }` — builds fo-dicom with `AddFellowOakDicom().AddTranscoderManager<FellowOakDicom.Imaging.NativeCodec.NativeTranscoderManager>()`; if loading the native library throws, log `LogService.Warn` once, fall back to the default transcoder, `CodecsAvailable = false`. Idempotent and thread-safe.
  - `sealed record DicomHeader` with the import plan's fields (`StudyUid, SeriesUid, SopUid, Modality, Manufacturer, Model, StationName, DeviceSerial, SeriesDescription, StudyDate (DateTime?), Kvp, Mas, ExposureTimeMs, Ctdivol, Dlp, Kap, Kar, OrganDose, EntranceDose, CompressionForce, BodyPartThickness (double?), Radionuclide (string?), AdministeredActivity (double?), PatientId, FilePath, FrameCount (int)`) plus `string Kind` (`"Image" | "Rdsr" | "Other"`), `string? PatientName`, `string? StudyDescription`, `int? SeriesNumber`, `int? InstanceNumber`, `string SopClassUid`, `string TransferSyntaxUid`, `DicomImageInfo? Image`.
  - `sealed record DicomImageInfo(int Rows, int Columns, double? RowSpacingMm, double? ColumnSpacingMm, double[]? Position, double[]? Orientation, double? SliceThicknessMm, double? SliceLocation, string Photometric, int BitsStored, bool Signed, double RescaleSlope, double RescaleIntercept, string? RescaleType, double? WindowCentre, double? WindowWidth, string? BurnedInAnnotation, IReadOnlyDictionary<string, string> Technique)` — `Technique` keys: `kVp, mA, Exposure (mAs), CTDIvol, Kernel, Slice thickness, Pitch, FOV, TR, TE, TI, Flip angle, Sequence, Coil, Field strength` (only those present).
  - `static class DicomTagMap { static IReadOnlyList<string> Quantities; static double? Read(DicomDataset ds, string quantity); static double Convert(double value, string fromUnit, string toUnit); }` with quantities `"kVp", "mAs", "Exposure time", "CTDIvol", "DLP", "Ka,r", "KAP", "Organ dose", "Entrance dose", "Administered activity"`.

- [ ] **Step 1: Write the failing tests**

```csharp
public class DicomTagMapTests
{
    [Theory]
    [InlineData(25.0, "dGy·cm²", "Gy·cm²", 2.5)]
    [InlineData(1500.0, "µAs", "mAs", 1.5)]
    [InlineData(12.0, "dGy", "mGy", 1200.0)]
    [InlineData(10.5, "mGy", "mGy", 10.5)]
    public void Conversions_match_hand_values(double v, string from, string to, double expected)
        => Assert.Equal(expected, DicomTagMap.Convert(v, from, to), 6);

    [Fact] public void Unknown_conversion_throws() =>
        Assert.Throws<ArgumentException>(() => DicomTagMap.Convert(1, "furlong", "mGy"));

    [Fact] public void Reads_kvp_and_kap_from_a_hand_built_dataset()
    {
        var ds = new DicomDataset { { DicomTag.KVP, "120" }, { DicomTag.ImageAndFluoroscopyAreaDoseProduct, "25" } };
        Assert.Equal(120, DicomTagMap.Read(ds, "kVp"));
        Assert.Equal(2.5, DicomTagMap.Read(ds, "KAP")!.Value, 6);
        Assert.Null(DicomTagMap.Read(ds, "CTDIvol"));
    }

    [Fact] public void Setup_is_idempotent() { DicomSetup.EnsureInitialised(); DicomSetup.EnsureInitialised(); }
}
```

- [ ] **Step 2:** Run `dotnet build Olympus_2.sln -nologo -v q; dotnet test Olympus_2.sln --no-build --filter "FullyQualifiedName~DicomTagMapTests"` → FAIL (types missing).
- [ ] **Step 3:** Implement the three files. `DicomTagMap.Read`: kVp ← (0018,0060); mAs ← (0018,1152) Exposure, else (0018,1153) µAs ÷ 1000; Exposure time ← (0018,1150) ms; CTDIvol ← (0018,9345); KAP ← (0018,115E) dGy·cm² → Gy·cm²; Organ dose ← (0040,0316) dGy → mGy; Entrance dose ← (0040,0302) dGy → mGy; Administered activity ← Radiopharmaceutical Information Sequence (0054,0016)/(0018,1074) Bq → MBq. Missing → null.
- [ ] **Step 4:** Run the filter → PASS.

### Task 2: `DicomFileReader`

**Files:** Create `Services/Dicom/DicomFileReader.cs`; Test `Tests/Olympus_2.Tests/Imaging/DicomFileReaderTests.cs`

**Interfaces:**
- Consumes: Task 1 types; Task 3 `SyntheticDicom`.
- Produces:
  - `static class DicomFileReader { static DicomReadResult Read(string path); static IReadOnlyList<DicomTagRow> ReadTags(string path); }`
  - `sealed record DicomReadResult(DicomHeader? Header, string? SkipReason)` — exactly one is non-null.
  - `sealed record DicomTagRow(string Tag, string Name, string Vr, string Value)` — `Tag` as `"(0018,0060)"`; sequences flattened with `"> "` per depth; binary/pixel data shown as `"<n bytes>"`.
- Read opens with `FileReadOption.SkipLargeTags` (no pixel data). Kind: SOP class Enhanced/X-Ray/Comprehensive SR with a dose template → `"Rdsr"`; has Pixel Data tag or Rows → `"Image"`; else `"Other"`. Skip reasons (exact text): `"Not a DICOM file"`, `"File is truncated or unreadable"`, `"DICOMDIR index (its folder is scanned instead)"`.

- [ ] **Step 1: Failing tests:** `Reads_ct_image_header_geometry_and_technique` (synthetic CT: Rows 64, spacing 0.5/0.5, position [−16,−16,10], Technique["kVp"]=="120", Kind "Image", FrameCount 1); `Text_file_is_skipped_as_not_dicom`; `Truncated_file_is_skipped`; `ReadTags_lists_kvp_row` (`Tag=="(0018,0060)"`, `Value=="120"`); `Patient_name_is_read` (`"TEST^PHANTOM"`).
- [ ] **Step 2:** Run filter → FAIL.
- [ ] **Step 3:** Implement. Never throws for file content problems; I/O errors (locked file) → skip reason `"Could not open: <message>"`.
- [ ] **Step 4:** Run filter → PASS.

### Task 3: `SyntheticDicom` builder

**Files:** Create `Services/Imaging/SyntheticDicom.cs`; Test `Tests/Olympus_2.Tests/Imaging/SyntheticDicomTests.cs`

**Interfaces:**
- Produces:
  - `static DicomDataset CtSlice(int size = 64, double spacing = 0.5, double z = 0, double kvp = 120, double mas = 250, double ctdivol = 12.3, Func<double,double,double>? hu = null, double slope = 1, double intercept = -1024, string seriesUid = <new>, int instance = 1, string transferSyntax = ExplicitVRLittleEndian)` — `hu(xMm, yMm)` defaults to a 100 HU disc (radius 10 mm) in 0 HU water inside −1000 HU air; stored values = (hu − intercept)/slope as 16-bit unsigned.
  - `static IReadOnlyList<string> WriteCtSeries(string folder, int slices, double sliceSpacing = 5, bool shuffleFileOrder = true, …same options)` — files named randomly so sorting is exercised.
  - `static DicomDataset MonoSlice(string photometric = "MONOCHROME2", bool signed = false, ushort[]? pixels = null, int rows = 4, int cols = 4, bool withSpacing = true, string modality = "MR")`, `static DicomDataset RgbSlice(int rows = 4, int cols = 4)`, `static DicomDataset MultiFrame(int frames, string modality = "US")`.
  - Patient name `TEST^PHANTOM`, ID `SYN-0001`, institution `Synthetic Hospital` on every dataset (for later anonymisation tests).

- [ ] **Step 1:** Failing tests: `Ct_slice_round_trips_through_a_file` (save to temp, `DicomFile.Open`, Rows 64); `Ct_series_has_distinct_positions` (5 files, z = 0,5,10,15,20 in some order).
  Also `Ct_slice_header_reads_kvp_mas_ctdivol` (`DicomTagMap.Read` on `CtSlice(kvp:120, mas:250, ctdivol:12.3)` → 120, 250, 12.3).
- [ ] **Step 2–4:** FAIL → implement → PASS; run `--filter "FullyQualifiedName~Imaging"` → PASS.

⏹ **Build and full suite. Commit:** `Add fo-dicom reader, tag map and synthetic DICOM builder` — plus glossary rows (*DICOM header*, *quantity (DICOM)*, *window/level*) and `architecture.md` decision row (next free number): *fo-dicom (MS-PL) for DICOM reading; fo-dicom.Codecs (native) for compressed pixels* and module row *Imaging (viewer)*; `CROSS_PLATFORM.md`: Codecs native libraries, VC++ v14 runtime on Windows, glibc ≥ 2.27 on Linux.

### Task 4: `DicomSeriesLoader`

**Files:** Create `Services/Dicom/DicomSeriesLoader.cs`; Test `Tests/Olympus_2.Tests/Imaging/DicomSeriesLoaderTests.cs`

**Interfaces:**
- Consumes: `DicomFileReader.Read`.
- Produces:
  - `static Task<SeriesScanResult> ScanAsync(IReadOnlyList<string> paths, IProgress<int>? filesRead, CancellationToken ct)` — each path a file, folder (recursive), a `DICOMDIR` file (its folder is scanned) or `.zip` (extracted to `Path.Combine(Path.GetTempPath(), "Olympus", "ViewerImport", <guid>)`; that folder is returned in `TempFolders` for the caller to delete).
  - `sealed record SeriesScanResult(IReadOnlyList<ImportedSeries> Series, IReadOnlyList<SkippedFile> Skipped, IReadOnlyList<string> TempFolders)`
  - `sealed record SkippedFile(string Path, string Reason)`
  - `sealed record ImportedSeries(string SeriesUid, string Modality, string Description, string? PatientName, string? StudyDescription, DateTime? StudyDate, IReadOnlyList<DicomHeader> Slices, int FrameCount, IReadOnlyList<string> Warnings)` with `Description` = SeriesDescription, else `"Series <number>"`.
- Only `Kind == "Image"` headers form series; RDSR/Other are skipped with reason `"Not an image (<kind>)"`.
- Sort: project `Position` onto the normal (cross product of `Orientation` row and column vectors); if any slice lacks position/orientation or orientations differ by > 0.01 → sort by `InstanceNumber` and add warning `"Slices sorted by instance number (positions missing or inconsistent)"`. Single multi-frame object → one series, `FrameCount` = its frames.

- [ ] **Step 1: Failing tests:**
  - `Groups_two_series_and_sorts_by_position` (two `WriteCtSeries` in one folder, shuffled → 2 series, z ascending).
  - `Folder_with_junk_files_loads_the_good_ones_and_lists_the_rest` (adds `Thumbs.db`, `notes.txt`, a 10-byte `bad.dcm` → 1 series, 3 skipped, each reason non-empty).
  - `Zip_is_extracted_and_its_temp_folder_reported`.
  - `Missing_positions_fall_back_to_instance_number_with_warning`.
  - `Cancellation_stops_the_scan` (`OperationCanceledException`).
- [ ] **Step 2–4:** FAIL → implement (`Task.Run`, report progress every file) → PASS.

### Task 5: `ImageFrame` and `DicomPixelLoader`

**Files:** Create `Models/Imaging/ImageFrame.cs`, `Services/Dicom/DicomPixelLoader.cs`; Test `Tests/Olympus_2.Tests/Imaging/PixelLoaderTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ImageFrame { int Width; int Height; float[] Values /* modality units, row-major, length W×H */; uint[]? Rgb /* 0xRRGGBB per pixel for colour images, else null */; double? RowSpacingMm; double? ColumnSpacingMm; double[]? Position; double[]? Orientation; string Units /* "HU" for CT, else "" */; double? HeaderWindowCentre; double? HeaderWindowWidth; bool IsColour => Rgb != null; long SizeBytes; float ValueAt(int x, int y); }` — for colour frames `Values` holds luminance (0.299R+0.587G+0.114B).
  - `static class DicomPixelLoader { static ImageFrame Load(DicomHeader header, int frameIndex); }` — calls `DicomSetup.EnsureInitialised()`; transcodes compressed data to Explicit VR Little Endian; applies Rescale Slope/Intercept; MONOCHROME1 is inverted (`value = max + min − value` before rescale) so that display is never inverted twice; throws `DicomPixelException(string reason)` with `"Codec not available for <transfer syntax name>"` when transcoding fails.

- [ ] **Step 1: Failing tests:**
  - `Ct_values_are_in_hu` (synthetic CT centre pixel = 100, corner = −1000, `Units=="HU"`).
  - `Rescale_slope_is_applied` (slope 2, intercept −1024: stored 562 → 100).
  - `Signed_pixels_read_negative` (MR signed, stored −5 → −5).
  - `Monochrome1_is_flipped` (pixels [0, 100] with BitsStored 8 → values [100, 0]).
  - `Rgb_frame_keeps_colour_and_luminance`.
  - `Multiframe_loads_requested_frame`.
  - `Undecodable_transfer_syntax_is_reported_not_thrown` — a dataset declaring JPEG 2000 with garbage fragment bytes → `DicomPixelException` whose message starts `"Codec not available"` or `"Could not decode"`; the caller (Task 9) turns it into a skipped-slice notice.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task 6: `WindowLevel` and `ImageGeometry`

**Files:** Create `Models/Imaging/WindowLevel.cs`, `Models/Imaging/ImageGeometry.cs`; Test `Tests/Olympus_2.Tests/Imaging/WindowLevelAndGeometryTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct WindowLevel(double Centre, double Width) { byte Map(float value); static WindowLevel Default(ImageFrame f); }` — `Map` uses DICOM PS3.3 C.11.2.1.2.1 linear: `x ≤ c−0.5−(w−1)/2 → 0`, `x > c−0.5+(w−1)/2 → 255`, else `((x−(c−0.5))/(w−1)+0.5)×255`; `Width` clamped to ≥ 1. `Default`: header window if present, else 1st–99th percentile of `Values` (centre = mid, width = range, min 1).
  - `sealed record WindowPreset(string Name, WindowLevel Value)`; `static class WindowPresets { static IReadOnlyList<WindowPreset> For(string modality); }` — CT values from Global Constraints in that order; other modalities: empty list (Default only).
  - `readonly record struct PixelPoint(double X, double Y)`.
  - `static class ImageGeometry { static double? DistanceMm(ImageFrame f, PixelPoint a, PixelPoint b); static double DistancePixels(PixelPoint a, PixelPoint b); static double AngleDegrees(PixelPoint a, PixelPoint vertex, PixelPoint b, ImageFrame f); static double[]? ToPatient(ImageFrame f, PixelPoint p); static PixelPoint? FromPatient(ImageFrame f, double[] patient); static double? SlicePosition(ImageFrame f); }` — distances respect anisotropic spacing (X uses column spacing, Y row spacing); angle computed in mm space when spacing exists.

- [ ] **Step 1: Failing tests:** `Map_matches_dicom_formula` (c 40, w 400: −161 → 0, 241 → 255, 40 → 128 ±1); `Width_below_one_is_clamped`; `Default_uses_header_window_when_present`; `Default_uses_percentiles_otherwise`; `Ct_presets_in_order` (names and values as Global Constraints); `Distance_respects_anisotropic_spacing` (row 0.5, col 1.0; (0,0)–(10,10) → √(10²+5²)); `Distance_without_spacing_is_in_pixels` (`DistanceMm` null, `DistancePixels` = 14.142…); `Angle_of_right_angle_is_90`; `Patient_round_trip` (`FromPatient(ToPatient(p)) ≈ p`); `Slice_position_is_along_normal`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite. Commit:** `Series loading, pixel decoding, window/level and geometry for the DICOM viewer`.

### Task 7: `RoiStatistics` and `LineProfile`

**Files:** Create `Models/Imaging/RoiStatistics.cs`, `Models/Imaging/LineProfile.cs`; Test `Tests/Olympus_2.Tests/Imaging/RoiAndProfileTests.cs`

**Interfaces:**
- Produces:
  - `enum RoiShape { Ellipse, Rectangle, Freehand }`
  - `sealed record RoiStats(double Mean, double StandardDeviation, double Min, double Max, int PixelCount, double? AreaMm2)`
  - `static RoiStats? RoiStatistics.Compute(ImageFrame f, RoiShape shape, IReadOnlyList<PixelPoint> points)` — Ellipse/Rectangle: two opposite bounding-box corners; Freehand: polygon vertices (≥ 3). A pixel is inside when its **centre** (x+0.5, y+0.5) is inside the shape. SD is the sample SD (n−1). `AreaMm2` = count × row × column spacing, null without spacing. Null when no pixel is inside.
  - `sealed record ProfileData(IReadOnlyList<double> Distances, IReadOnlyList<double> Values, bool DistancesInMm)`
  - `static ProfileData LineProfile.Sample(ImageFrame f, PixelPoint a, PixelPoint b)` — samples every 0.5 pixel along the line with bilinear interpolation; distances in mm when spacing exists.
  - `static double? LineProfile.Fwhm(ProfileData p)` — baseline = min, peak = max; half level = (max+min)/2; first and last crossings found by linear interpolation; null when the peak is at an end or fewer than 3 samples.

- [ ] **Step 1: Failing tests:** `Rectangle_stats_on_known_block` (4×4 block of 100 in 0 field, rectangle exactly over it → mean 100, SD 0, count 16, area 16×0.25); `Ellipse_includes_centre_pixels_only` (circle radius 5 px on a uniform field → count within ±2 of 78); `Freehand_triangle_counts_half_square`; `Sd_is_sample_sd` (values 1,2,3,4 → 1.2910); `Area_is_null_without_spacing`; `Fwhm_of_top_hat_equals_its_width` (top hat 10 px wide, spacing 0.5 → 5.0 ±0.5 mm); `Fwhm_null_when_peak_at_edge`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task 8: `Annotation`, `OverlayLayout` and `ImageRenderer`

**Files:** Create `Models/Imaging/Annotation.cs`, `Services/Imaging/ImageRenderer.cs`; Test `Tests/Olympus_2.Tests/Imaging/OverlayAndRendererTests.cs`

**Interfaces:**
- Consumes: Tasks 5–7.
- Produces:
  - `enum AnnotationKind { Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text }`
  - `sealed class Annotation : ObservableObject` — `Guid Id`, `AnnotationKind Kind`, `List<PixelPoint> Points`, `string Label`, `string ValueText` (computed by `Measure`), `bool IsSelected`; `void Measure(ImageFrame f)` fills `ValueText`: Distance `"12.3 mm"` (or `"24.6 px"`); Angle `"90.0°"`; ROIs `"Mean 100.0 HU  SD 0.0  Area 4.0 mm²"` (units from frame, area omitted without spacing); Profile `"Length 20.0 mm  FWHM 5.0 mm"`; Probe `"(12, 30): −998 HU"`; Text = label. Numbers formatted with current culture.
  - `abstract record OverlayPrimitive`; `OverlayLine(PixelPoint A, PixelPoint B)`, `OverlayEllipse(PixelPoint TopLeft, PixelPoint BottomRight)`, `OverlayPolygon(IReadOnlyList<PixelPoint> Points, bool Closed)`, `OverlayText(PixelPoint Anchor, string Text)`, each with `bool Highlighted`.
  - `static IReadOnlyList<OverlayPrimitive> OverlayLayout.Build(Annotation a)` — shape primitives plus one `OverlayText` at the shape's top-right holding `ValueText`. Used by both the canvas (Avalonia) and `ImageRenderer` (Skia), so overlays look the same on screen and in exports.
  - `static class ImageRenderer { static byte[] ToBgra(ImageFrame f, WindowLevel wl, bool invert); static byte[] RenderPng(ImageFrame f, WindowLevel wl, bool invert, IReadOnlyList<Annotation> annotations, IReadOnlyList<string> cornerText, int scale = 1); }` — `ToBgra`: grey via `wl.Map` (colour frames copy `Rgb`, ignoring W/L); `RenderPng` via SkiaSharp, overlay colour `#FFD400`, 1 px lines × scale.

- [ ] **Step 1: Failing tests:** `Distance_value_text_in_mm`; `Distance_value_text_in_px_without_spacing`; `Roi_value_text_has_mean_sd_area`; `Layout_for_ellipse_has_shape_and_label`; `ToBgra_maps_window_edges_to_black_and_white`; `Invert_flips_grey`; `Colour_frame_ignores_window`; `RenderPng_produces_png_of_expected_size` (decode with `SKBitmap.Decode`, 64×64 × scale 2 → 128×128).
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task 9: `FrameCache`

**Files:** Create `Models/Imaging/FrameCache.cs`; Test `Tests/Olympus_2.Tests/Imaging/FrameCacheTests.cs`

**Interfaces:**
- Produces: `sealed class FrameCache : IDisposable` — `FrameCache(int count, Func<int, CancellationToken, ImageFrame> load, long budgetBytes = 40 * 1024 * 1024, int prefetch = 3)`; `Task<ImageFrame?> GetAsync(int index, CancellationToken ct)` (null when the load failed; failures recorded in `IReadOnlyDictionary<int,string> Failures`); `void Prefetch(int around)`; `long CachedBytes`; evicts the entries farthest from the most recent index when over budget. Loads run on the thread pool; at most 2 concurrent.
- The pane (Task 11) tracks a request counter and drops a result whose index is no longer current — the test below pins that contract through a helper `LatestOnly` in the same file: `sealed class LatestOnly<T> { Task<(bool IsCurrent, T Value)> Run(Func<CancellationToken, Task<T>> work); }` which cancels the previous run and reports `IsCurrent = false` for superseded runs.

- [ ] **Step 1: Failing tests:** `Returns_loaded_frame_and_caches_it` (load called once for two gets); `Cache_stays_within_budget` (frames of 1 MB, budget 5 MB, read 20 indexes → `CachedBytes ≤ 5 MB`); `Evicts_farthest_from_current`; `Failed_load_returns_null_and_records_reason`; `Stale_load_does_not_replace_current_frame` (`LatestOnly`: start slow run for index 1, then fast run for index 2 → first reports `IsCurrent=false`).
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite. Commit:** `ROI statistics, profiles, overlays, renderer and frame cache for the DICOM viewer`.

### Task 10: Page wiring and `DicomViewerViewModel` (import, series list)

**Files:**
- Modify: `Data/ApplicationPageNames.cs` (add `DicomViewer`), `App.axaml.cs` (`AddTransient<DicomViewerViewModel>()` + factory case), `ViewModels/HomeViewModel.cs` (`GoToDicomViewer`, title "DICOM Viewer", guarded by `CanOpenPhysicistApplications`), `Views/HomeView.axaml` (sidebar item after "Dosimetry", icon `ScanLine`), `Tests/.../ViewModels/PageOpeningTests.cs` (add `DicomViewerViewModel`)
- Create: `ViewModels/DicomViewerViewModel.cs`, `Views/DicomViewerView.axaml(.cs)` (layout skeleton: left series list, centre pane grid, right tabs, toolbar)
- Test: `Tests/Olympus_2.Tests/Imaging/DicomViewerViewModelTests.cs`

**Interfaces:**
- Consumes: `DicomSeriesLoader.ScanAsync`.
- Produces:
  - `partial class DicomViewerViewModel : PageViewModel, IDisposable` — `ObservableCollection<ImportedSeriesItem> Series`; `ObservableCollection<SkippedFile> Skipped`; `bool IsImporting`; `int ImportProgress`; `string? StatusText`; `Task ImportPathsAsync(IReadOnlyList<string> paths)` (cancels a running import); `[RelayCommand] Task ImportFiles()`, `ImportFolder()` (pickers via `TopLevel`, as in `TaskEditorViewModel`); `[RelayCommand] void CancelImport()`; `ObservableCollection<ViewerPaneViewModel> Panes`; `ViewerPaneViewModel ActivePane`; `void OpenInPane(ImportedSeriesItem s, ViewerPaneViewModel? pane = null)`; `Dispose()` deletes `TempFolders`.
  - `sealed partial class ImportedSeriesItem : ObservableObject` — `ImportedSeries Series`, `string Title` (`"<Modality> · <Description>"`), `string Detail` (`"<n> images · <date>"`), `string Group` (`"<PatientName> · <StudyDescription>"`), `bool HasWarnings`, `Bitmap? Thumbnail` (middle slice, 64 px, default window, rendered with `ImageRenderer.ToBgra` off the UI thread after import; null on failure).
- `StatusText` after import: `"Imported 2 series (120 images). 3 files skipped."`

- [ ] **Step 1: Failing tests (`[AvaloniaFact]`, signed in as Admin as in `PageOpeningTests`):** `Import_adds_series_and_skipped_files` (folder with 2 synthetic series + junk); `Thumbnail_is_rendered_after_import`; `Dicomdir_file_imports_its_folder`; `Opening_a_series_fills_the_active_pane`; `Second_import_cancels_the_first`; `Dispose_deletes_zip_temp_folder`; page-opening test row for `DicomViewerViewModel`.
- [ ] **Step 2–4:** FAIL → implement (pane VM stubbed enough for `OpenInPane`, completed in Task 11) → PASS.

### Task 11: `ViewerPaneViewModel` (slices, W/L, zoom/pan, cine) and `DicomImageCanvas` (image only)

**Files:** Create `ViewModels/ViewerPaneViewModel.cs`, `Controls/DicomImageCanvas.cs`; Modify `Views/DicomViewerView.axaml(.cs)`; Test `Tests/Olympus_2.Tests/Imaging/ViewerPaneTests.cs`

**Interfaces:**
- Consumes: `FrameCache`, `LatestOnly`, `DicomPixelLoader`, `WindowLevel`, `WindowPresets`, `ImageRenderer.ToBgra`.
- Produces:
  - `partial class ViewerPaneViewModel : ObservableObject, IDisposable` — `ImportedSeries? Series`; `int SliceIndex` (clamped); `int SliceCount`; `ImageFrame? Frame`; `WindowLevel Window`; `bool Invert`; `double Zoom` (0.1–20, 1 = fit); `double PanX, PanY`; `bool IsPlaying`; `int CineFps = 10`; `string SliceText` (`"12 / 120"`); `string PositionText` (`"z = 45.0 mm"` or empty); `string WindowText` (`"W 400  L 40"`); `string TechniqueText`; `IReadOnlyList<WindowPreset> Presets`; `string? FrameError`; methods `Load(ImportedSeries s)`, `Step(int delta)`, `ApplyPreset(int number /*1-based*/)`, `AdjustWindow(double dx, double dy)` (dx → width, dy → centre; sensitivity = current width / 256 per pixel), `ResetView()`, `ToggleCine()`; event `FrameChanged`.
  - `class DicomImageCanvas : Control` — styled properties `Pane (ViewerPaneViewModel?)`, `Tool (ViewerTool)`; renders the frame BGRA into a `WriteableBitmap` (re-created only when size changes; rewritten on `FrameChanged` or W/L change) scaled by fit × `Zoom`, translated by pan; corner text from the pane; input: wheel → `Step(±1)`, Ctrl+wheel → zoom about the cursor, right-drag → `AdjustWindow`, middle-drag → pan.
  - `enum ViewerTool { Pointer, Pan, Zoom, Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text }` (in `ViewerPaneViewModel.cs`).
- View keyboard (in `DicomViewerView.axaml.cs`, forwarded to `ActivePane`): ↑/↓ and wheel step 1; PageUp/PageDown 10; Space cine; 1–5 presets; Esc → `Pointer`; Delete → delete selected annotation (Task 12).

- [ ] **Step 1: Failing tests:** `Step_clamps_at_ends`; `Preset_sets_window`; `Right_drag_changes_width_and_centre`; `Slice_text_and_position_text`; `Failed_slice_shows_error_and_keeps_scrolling` (series whose slice 2 has an undecodable dataset → `FrameError` set at index 2, index 3 loads); `Canvas_renders_a_frame_headless` (`[AvaloniaFact]`: window with the canvas, `CaptureRenderedFrame()` not null, centre pixel brighter than corner for the synthetic CT at preset soft tissue); `Wheel_on_canvas_steps_slice` (headless `MouseWheel`).
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite. Hand check only if a test can't reach it** (canvas look): launch from Rider, sign in as dev Admin, open DICOM Viewer, import a synthetic folder written by a temporary test, scroll and drag W/L; close the app; delete the temp folder. **Commit:** `DICOM Viewer page: import, slices, window/level`.

### Task 12: Measurement tools, Measurements and Profile tabs, Header tab

**Files:** Modify `ViewModels/ViewerPaneViewModel.cs`, `Controls/DicomImageCanvas.cs`, `ViewModels/DicomViewerViewModel.cs`, `Views/DicomViewerView.axaml`; Test `Tests/Olympus_2.Tests/Imaging/MeasurementToolTests.cs`

**Interfaces:**
- Consumes: `Annotation`, `OverlayLayout`, `RoiStatistics`, `LineProfile`, `DicomFileReader.ReadTags`.
- Produces:
  - Pane: `ObservableCollection<Annotation> Annotations` (per slice: `Dictionary<int, ObservableCollection<Annotation>>`, exposed for the current slice); `Annotation? Selected`; `void BeginShape(ViewerTool tool, PixelPoint p)`, `void UpdateShape(PixelPoint p)`, `void EndShape(PixelPoint p)` (Angle takes three clicks; Freehand collects points while dragging; Text asks for its label via an inline `TextBox` in the canvas overlay, default `"Note"`); `void DeleteSelected()`; `Annotation? HitTest(PixelPoint p, double tolerancePx)`; `ProfileData? SelectedProfile`; `double? SelectedFwhm`. Each slice keeps its own annotations; an annotation is measured against its own slice's frame.
  - Page: `ViewerTool Tool` (toolbar binding); `ObservableCollection<DicomTagRow> HeaderRows`; `string HeaderFilter` (case-insensitive match on tag, name or value); header refreshed on slice change by reading the current file **off the UI thread**.
  - Profile tab: LiveCharts line series of `SelectedProfile` with FWHM text (`ChartStyle` for colours).
  - Canvas: draws `OverlayLayout.Build` primitives for the current slice; converts screen → image pixel through the current fit/zoom/pan; Pointer tool selects and drags whole annotations (moving all points) and re-measures.

- [ ] **Step 1: Failing tests:** `Distance_tool_creates_measured_annotation` (pane API: Begin (10,10) End (30,10) on spacing 0.5 → `"10.0 mm"`); `Angle_needs_three_clicks`; `Ellipse_tool_stats_on_disc` (synthetic CT disc → mean ≈ 100 ±1 HU); `Annotations_are_per_slice`; `Delete_removes_selected`; `Moving_a_roi_remeasures`; `Profile_selection_exposes_fwhm`; `Header_filter_matches_tag_name_or_value`; `Canvas_drag_with_distance_tool_adds_annotation` (`[AvaloniaFact]`, harness as `FloorplanCanvasInteractionTests`).
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task 13: Layouts, synchronisation, mirrored ROIs, PNG export

**Files:** Modify `ViewModels/DicomViewerViewModel.cs`, `ViewModels/ViewerPaneViewModel.cs`, `Views/DicomViewerView.axaml`; Test `Tests/Olympus_2.Tests/Imaging/PaneSyncTests.cs`

**Interfaces:**
- Produces:
  - Page: `int Layout` (1, 2 or 4; changing it adds/removes panes, keeping existing series); `bool SyncSlices = true`, `bool SyncWindow`, `bool SyncZoom`; `[RelayCommand] Task ExportPng()` (active pane, current slice, its annotations, corner text; `ExportService.SaveAsync` with `PngFile`, suggested name `"<Modality>_<Description>_<slice>.png"`, scale 2).
  - Pane: `int NearestSliceTo(double positionMm)`; event `ViewChanged(ViewChangeKind kind)` with `enum ViewChangeKind { Slice, Window, Zoom }`; `Annotation? MirrorOf(Guid sourceId)`.
  - Sync rules: slice sync moves other panes to `NearestSliceTo(source SlicePosition)` (panes without positions sync by index offset from when sync was turned on); no feedback loops (a pane being synced doesn't re-broadcast). With slice sync on, a new ROI in one pane is mirrored to the others at the same patient position (`ImageGeometry.ToPatient`/`FromPatient`); mirrored annotations show `ValueText` plus `"  Δ <mean − source mean>"`; moving or deleting the source updates or removes mirrors.

- [ ] **Step 1: Failing tests:** `Layout_four_creates_four_panes_and_back_to_one_keeps_first`; `Slice_sync_uses_position_not_index` (series A spacing 5 mm, B spacing 2.5 mm; A to z=10 → B index of z=10); `Sync_does_not_loop`; `Window_sync_copies_window_only_when_on`; `Roi_is_mirrored_with_difference` (B = A + 10 HU → mirror text contains `"Δ 10.0"`); `Deleting_source_removes_mirror`; `Export_png_bytes_for_active_pane` (call the renderer path used by `ExportPng` through an internal `BuildPng()` → non-empty PNG).
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Final checks.**
- [ ] `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0 warnings, 0 errors; `dotnet test Olympus_2.sln --no-build -nologo` → all pass (529 + this plan's tests).
- [ ] Docs in the same commit: `CODEBASE.md` new §8.17 *DICOM Viewer* (files, flow, cache, pitfalls found) and §15 row; `architecture.md` §3 module row *Imaging (viewer)*, §6.8 threading note (decoding off the UI thread via `FrameCache`), §13 "where new code goes" row for imaging; `glossary.md` rows *imported series*, *annotation*, *window/level preset*, *pane*; `CROSS_PLATFORM.md` codec note (if not done in Task 3).
- [ ] Check `Logs/olympus-<today>.log` has no new `[ERROR]` after the hand check; delete any temp folders created.
- [ ] **Commit:** `DICOM Viewer: measurements, synchronised panes and PNG export`.
- [ ] Update `claude/dicom-import-plan.md` (project doc) phase 1 status → *done (shared, see image series plan A)*.

---

## Not in this plan (later plans)

Sub-project B: saving image series, anonymisation, black-out, Images tab, *Compare with baseline*, *Save to unit…*, *Mark as key image*, opening the viewer from a unit/test/follow-up/QC, client access, asset backup, demonstration data. Sub-projects C and D: analysis.
