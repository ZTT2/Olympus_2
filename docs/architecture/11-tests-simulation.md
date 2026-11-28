# Tests: Olympus.Simulation.Tests

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The simulation library test project.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Tests/Olympus.Simulation.Tests](#testsolympussimulationtests) (118 files)
- [Tests/Olympus.Simulation.Tests/TestSupport](#testsolympussimulationteststestsupport) (7 files)

## Tests/Olympus.Simulation.Tests

| File | Lines |
|---|---|
| [AcrCt464Tests.cs](#acrct464testscs) | 169 |
| [AdmireStyleIrTests.cs](#admirestyleirtestscs) | 144 |
| [AdmireStylePhysicsTests.cs](#admirestylephysicstestscs) | 137 |
| [AdmireStylePhysicsTests.Strength.cs](#admirestylephysicstestsstrengthcs) | 112 |
| [AnalyticProjectorGpuTests.cs](#analyticprojectorgputestscs) | 132 |
| [AnalyticProjectorMtfPhysicsTests.cs](#analyticprojectormtfphysicstestscs) | 84 |
| [AnalyticProjectorPhysicsTests.cs](#analyticprojectorphysicstestscs) | 32 |
| [AnalyticProjectorTests.cs](#analyticprojectortestscs) | 166 |
| [BackprojectorGpuTests.cs](#backprojectorgputestscs) | 153 |
| [BeamHardeningPhysicsTests.cs](#beamhardeningphysicstestscs) | 125 |
| [BlurPhysicsTests.cs](#blurphysicstestscs) | 138 |
| [BowtiePhysicsTests.cs](#bowtiephysicstestscs) | 22 |
| [BowtieTests.cs](#bowtietestscs) | 50 |
| [CoarseBinsTests.cs](#coarsebinstestscs) | 79 |
| [CpuScatterConcurrencyTests.cs](#cpuscatterconcurrencytestscs) | 56 |
| [CrossSectionTablesTests.cs](#crosssectiontablestestscs) | 207 |
| [CsgTests.cs](#csgtestscs) | 85 |
| [CtdiPhysicsTests.cs](#ctdiphysicstestscs) | 87 |
| [CtdiTests.cs](#ctditestscs) | 150 |
| [CtNumberFitTests.cs](#ctnumberfittestscs) | 51 |
| [CtNumberPhysicsTests.cs](#ctnumberphysicstestscs) | 61 |
| [CtPhantomMaterialsTests.cs](#ctphantommaterialstestscs) | 76 |
| [CtScatterPhysicsTests.cs](#ctscatterphysicstestscs) | 241 |
| [CtTestHelpers.cs](#cttesthelperscs) | 84 |
| [DetectabilityTests.cs](#detectabilitytestscs) | 58 |
| [DetectorApertureTests.cs](#detectoraperturetestscs) | 139 |
| [DetectorNoiseTests.cs](#detectornoisetestscs) | 164 |
| [DeviceGpuTests.cs](#devicegputestscs) | 131 |
| [DoseTallyTests.cs](#dosetallytestscs) | 143 |
| [EdgeMtf.cs](#edgemtfcs) | 108 |
| [EdgePreservingPriorTests.cs](#edgepreservingpriortestscs) | 144 |
| [FbpInterleavingPhysicsTests.cs](#fbpinterleavingphysicstestscs) | 137 |
| [FbpKernelCalibrationPhysicsTests.cs](#fbpkernelcalibrationphysicstestscs) | 93 |
| [FbpPhysicsTests.cs](#fbpphysicstestscs) | 54 |
| [FbpTests.cs](#fbptestscs) | 139 |
| [GeneratorParametersTests.cs](#generatorparameterstestscs) | 94 |
| [GpuAcquisitionGpuTests.cs](#gpuacquisitiongputestscs) | 64 |
| [GpuFallbackFingerprintTests.cs](#gpufallbackfingerprinttestscs) | 329 |
| [GpuScenes.cs](#gpuscenescs) | 43 |
| [GpuTestDevice.cs](#gputestdevicecs) | 29 |
| [GridPhysicsTests.cs](#gridphysicstestscs) | 97 |
| [GroundTruthTests.cs](#groundtruthtestscs) | 269 |
| [IrDetectabilityPhysicsTests.cs](#irdetectabilityphysicstestscs) | 150 |
| [IrEfficiencyGatePhysicsTests.cs](#irefficiencygatephysicstestscs) | 242 |
| [IrEfficiencyGatePhysicsTests.SubSlices.cs](#irefficiencygatephysicstestssubslicescs) | 129 |
| [IrIdentityPhysicsTests.cs](#iridentityphysicstestscs) | 174 |
| [IrNoiseMapBoneTests.cs](#irnoisemapbonetestscs) | 52 |
| [IrProfilePhysicsTests.cs](#irprofilephysicstestscs) | 194 |
| [IrStrengthCalibrationPhysicsTests.cs](#irstrengthcalibrationphysicstestscs) | 217 |
| [IrStrengthCalTests.cs](#irstrengthcaltestscs) | 58 |
| [IrStrengthTableTests.cs](#irstrengthtabletestscs) | 196 |
| [IrWaterCheckTests.cs](#irwaterchecktestscs) | 99 |
| [IterativeSliceIndependenceTests.cs](#iterativesliceindependencetestscs) | 64 |
| [KernelCalibratorPhysicsTests.cs](#kernelcalibratorphysicstestscs) | 219 |
| [KernelCalibratorTests.cs](#kernelcalibratortestscs) | 275 |
| [KernelCatalogueTests.cs](#kernelcataloguetestscs) | 79 |
| [KernelNameTests.cs](#kernelnametestscs) | 167 |
| [KernelScatterTests.cs](#kernelscattertestscs) | 94 |
| [MaterialsTests.cs](#materialstestscs) | 126 |
| [MonteCarloScatterPhysicsTests.cs](#montecarloscatterphysicstestscs) | 127 |
| [MonteCarloScatterTests.cs](#montecarloscattertestscs) | 148 |
| [MtfTests.cs](#mtftestscs) | 222 |
| [NoisePhysicsTests.cs](#noisephysicstestscs) | 123 |
| [NoiseVarianceMapPhysicsTests.cs](#noisevariancemapphysicstestscs) | 118 |
| [NoiseVarianceMapTests.cs](#noisevariancemaptestscs) | 165 |
| [NpsTests.cs](#npstestscs) | 122 |
| [NumericsTests.cs](#numericstestscs) | 145 |
| [OlderKernelMappingTests.cs](#olderkernelmappingtestscs) | 116 |
| [OsimTests.cs](#osimtestscs) | 180 |
| [OsSartGpuTests.cs](#ossartgputestscs) | 221 |
| [OsSartPhysicsTests.cs](#ossartphysicstestscs) | 140 |
| [OsSartTests.cs](#ossarttestscs) | 177 |
| [ParallelJosephProjectorPhysicsTests.cs](#paralleljosephprojectorphysicstestscs) | 98 |
| [PhantomModelTests.cs](#phantommodeltestscs) | 209 |
| [Phase5EfficiencyPhysicsTests.cs](#phase5efficiencyphysicstestscs) | 176 |
| [Phase5EfficiencyScatterTests.cs](#phase5efficiencyscattertestscs) | 139 |
| [Phase5NoiseDiagnosticTests.cs](#phase5noisediagnostictestscs) | 96 |
| [Phase5ScatterErrorPhysicsTests.cs](#phase5scattererrorphysicstestscs) | 55 |
| [Phase5ScatterNoiseProxyTests.cs](#phase5scatternoiseproxytestscs) | 65 |
| [Phase5ValidationHelpers.cs](#phase5validationhelperscs) | 137 |
| [Phase5ValidationPhysicsTests.cs](#phase5validationphysicstestscs) | 271 |
| [Phase5ValidationPhysicsTests.Gpu.cs](#phase5validationphysicstestsgpucs) | 42 |
| [PhiloxTests.cs](#philoxtestscs) | 120 |
| [PipelineCorrectionTests.cs](#pipelinecorrectiontestscs) | 123 |
| [PipelineIterativePhysicsTests.cs](#pipelineiterativephysicstestscs) | 101 |
| [PipelineIterativePhysicsTests.Review.cs](#pipelineiterativephysicstestsreviewcs) | 146 |
| [PipelineIterativeTests.cs](#pipelineiterativetestscs) | 168 |
| [PipelineReconstructKeyTests.cs](#pipelinereconstructkeytestscs) | 77 |
| [PipelinePreviewTests.cs](#pipelinepreviewtestscs) | 107 |
| [PipelineScatterTests.cs](#pipelinescattertestscs) | 247 |
| [PipelineTests.cs](#pipelinetestscs) | 369 |
| [RasterTests.cs](#rastertestscs) | 138 |
| [RayCastSceneTests.cs](#raycastscenetestscs) | 53 |
| [ReconKernelTests.cs](#reconkerneltestscs) | 124 |
| [ReferenceJobTimingPhysicsTests.cs](#referencejobtimingphysicstestscs) | 48 |
| [SafireStylePhysicsTests.cs](#safirestylephysicstestscs) | 178 |
| [ScatterTestProblems.cs](#scattertestproblemscs) | 64 |
| [SiemensKernelRealismPhysicsTests.cs](#siemenskernelrealismphysicstestscs) | 190 |
| [SiemensKernelRealismPhysicsTests.OldKernels.cs](#siemenskernelrealismphysicstestsoldkernelscs) | 95 |
| [SiemensStyleIrJobTests.cs](#siemensstyleirjobtestscs) | 191 |
| [SiemensStyleIrNamesTests.cs](#siemensstyleirnamestestscs) | 36 |
| [SiemensStyleIrPhysicsTests.cs](#siemensstyleirphysicstestscs) | 175 |
| [SiemensStyleIrTests.cs](#siemensstyleirtestscs) | 166 |
| [SiemensStyleKernelsTests.cs](#siemensstylekernelstestscs) | 103 |
| [SizeDoseTests.cs](#sizedosetestscs) | 92 |
| [SolidsTests.cs](#solidstestscs) | 209 |
| [SpectralQuadraturePhysicsTests.cs](#spectralquadraturephysicstestscs) | 149 |
| [SpectralQuadratureReconPhysicsTests.cs](#spectralquadraturereconphysicstestscs) | 70 |
| [StageBackendFingerprintTests.cs](#stagebackendfingerprinttestscs) | 218 |
| [StageFileCache.cs](#stagefilecachecs) | 47 |
| [SupportGridPhysicsTests.cs](#supportgridphysicstestscs) | 85 |
| [TestPatternGeneratorTests.cs](#testpatterngeneratortestscs) | 156 |
| [TransportGpuTests.cs](#transportgputestscs) | 273 |
| [UnitRetuneDiagnosticPhysicsTests.cs](#unitretunediagnosticphysicstestscs) | 56 |
| [XraySpectrumPhysicsTests.cs](#xrayspectrumphysicstestscs) | 63 |
| [XraySpectrumTests.cs](#xrayspectrumtestscs) | 63 |
| [XsecGenTests.cs](#xsecgentestscs) | 149 |
| [ZeroDirectionRayTests.cs](#zerodirectionraytestscs) | 22 |
| [ZInvariantRowsTests.cs](#zinvariantrowstestscs) | 48 |

### AcrCt464Tests.cs

`Tests/Olympus.Simulation.Tests/AcrCt464Tests.cs` · 169 lines

Covers the synthetic ACR-style CT 464 phantom (`AcrCt464.Build`, the committed `Resources/phantoms/acr-ct-464.json`, the phantom registry) and its registration to the user's measured scan centres. Pure geometry/data checks on `PhantomRegion` solids, no I/O except a regenerated-json temp file written only on failure.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `R(id)`, `Centre(region)` helpers | Look a region up by id in the ACR phantom; read its transform translation | Single region match; centre vector |
| `Committed_json_equals_a_fresh_generation` | Regenerates the phantom with `AcrCt464.Build()` and compares with the committed json / registry copy | Region lists equal; on mismatch writes the fresh json to `%TEMP%/acr-ct-464.generated.json` and fails |
| `Region_counts_per_module_are_as_listed` | The four modules | Module ids m1..m4; region counts 72/22/3/106; every region id prefixed by its module; 4 non-water inserts in m1 |
| `Outer_diameter_and_module_positions` | Module body bounds | Body 200 mm diameter, 40 mm thick modules at the expected z centres; m2 background and solid-water-ct material keys |
| `Module_1_inserts_bbs_and_ramps` | m1 inserts, water, BBs, ramp wires | 25 mm x 40 mm cylinder inserts at the listed x/y/material; water 50 mm and left of centre; 4 steel BBs 0.5 mm radius flush with the surface at the right z; 31 top and 31 bottom ramp wires |
| `Module_2_rods_module_3_beads_module_4_bars` | m2 rods, m3 beads, m4 squares and bars | 21 `acr-m2-rod` rods, 12 o'clock 25 mm rod, left/right layout; beads 0.28 mm tungsten-carbide 100 mm apart; polystyrene squares on the bar ring, z 100..138; min feature 0.417; aluminium-6061 bars |
| `Every_material_resolves` | Every region's material key | Each key resolves in the built-in materials |
| `Insert_centres_register_to_the_users_scans` | Measured centres json for the user's scans | 4 measured; raw error <= 1.5 mm, registered error <= 1.0 mm; insert diameter within 0.5 mm; outer diameter within 1 mm of measured |

### AdmireStyleIrTests.cs

`Tests/Olympus.Simulation.Tests/AdmireStyleIrTests.cs` · 144 lines

Fast-tier tests of the ADMIRE-style iterative-reconstruction helpers in `SiemensStyleIr`: the pixel-limited kernel window, refusal of unsupported kernels, count weights, the low-pass, settings keys and the `SupportGrid`. Pure arithmetic on `SiemensStyleKernel`, `KernelCalibrator.Analytic` and small arrays.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Analytic(name)` helper | Parses a kernel name, analytic calibration on the system MTF | `KernelCalibration` |
| `A_kernel_is_limited_only_above_rho50_times_pixel_0_3_and_its_window_tapers_from_0_75_to_1_of_the_pixel_nyquist_frequency` | Br40/Br64 at pixel sizes straddling rho50 x pixel = 0.3 by 0.1% | Unlimited kernel returned as-is (same instance, null note); limited is `PixelLimitedKernel`; Hann taper 1 up to 0.75 Nyquist, 0.5 at 0.875, 0 at/above Nyquist, monotone; reached rho50 below Nyquist; note/basis strings; distinct key |
| `The_prior_knee_is_on_the_gradient_1_5_noise_sds_per_0_45_mm` | `HuberDeltaFor` at 0.45/0.9/0.8 mm | Delta equals default at 0.45, doubles at 0.9; Volume26 neighbourhood at 0.8 |
| `A_kernel_the_loop_cannot_take_is_refused_with_its_name_and_pixel_size` | Bl69 at 0.6 mm | Exception carries kernel and pixel size, message start/end text, is an `InvalidOperationException` |
| `Count_weights_are_the_square_root_of_counts_over_the_object_median_clipped_to_0_1_and_1` | Rays with variances 0.25, 1, 4, 400 and a background ray | Weights 1, 1, 1, 0.1, 1; all in [0.1, 1] |
| `A_slice_with_no_object_ray_passes_through_with_weight_1_and_the_other_slices_keep_their_own_median` | Two one-row slices, slice 1 all air (A13-01) | Weights 1, 1, 0.5 then 1, 1, 1; slice 0 equals its own weights; no throw |
| `The_low_pass_halves_at_1_5_rho10_and_passes_rho10` | `AdmireLowPassGain` at 0.9, 0.6, 1.35 with rho10 6 | 0.5, >0.99, <0.01 |
| `Admire_settings_take_the_lower_kappa_bound_and_their_own_key` | Settings with `IrProfile.AdmireStyle` and default | Max kappa 1.6; kappa 1.7 throws `ArgumentOutOfRangeException`; key text starts `admire-style:` vs `safire-style:` |
| `The_support_grid_grows_the_field_symmetrically_to_cover_the_object_and_crops_back` | Sinogram data with 80 mm support radius, 64-ish field | Radius 80; support matrix 168 and centred; unchanged when field already big; crop keeps values (5 at index, sum 5); odd matrix throws `ArgumentException` |

### AdmireStylePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/AdmireStylePhysicsTests.cs` · 137 lines

Explicit physics tier for the ADMIRE-style profile on `generic-ct-64@1` (120 kV, four 1.25 mm sub-slices into 5 mm slices): beta = 0 noise ratio and ACR insert/bar checks. Appends numbers to `%TEMP%/olympus-admire-style-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Report`, `F`, `GridFor`, `Kernel`, `Admire`, `SubSliceZ`, `RoiSd`, `Ct` | Report appends a line; formatting; grid from pixel size; calibrated kernel; settings builder; sub-slice centres; ROI SD | Helper outputs (no assertions) |
| `No_prior_noise_ratio_is_at_least_0_91` | Water cylinder, beta 0 with count weights vs FBP at 0.45 and 0.8 mm, fresh seeds | Noise ratio >= 0.91 (failures empty) |
| `No_prior_keeps_acr_inserts_within_1_hu_and_bar_modulation_at_95_percent_of_fbp` | ACR module 1 inserts (70 keV) and module 4 bar groups, noise-free | Inserts within 1 HU of FBP; bar modulation >= 95% of FBP |

### AdmireStylePhysicsTests.Strength.cs

`Tests/Olympus.Simulation.Tests/AdmireStylePhysicsTests.Strength.cs` · 112 lines

Partial of the explicit physics class: ADMIRE-style strengths end to end (Br48, 0.7 mm, 50 mAs) and the noise texture against SAFIRE-style. All tests are `Explicit` (slow, full reconstructions on generic-ct-64).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `End_to_end_br48_at_0_7_mm_and_50_mas_meets_s1_s3_s5_within_0_05_in_three_seed_sets` | Solve table kappas, reconstruct water cylinder in 3 seed sets x 2 seeds | No strength outside the table target +-0.05 (failure list empty) |
| `S5_is_reached_at_most_80_percent_of_the_kappa_bound` (Theory: Br32/0.10, Br40/0.16, Br40/0.32) | Solves S5 at rho50 x pixel values | Kappa[4] <= 0.8 x 1.6; table ratio within +-0.05 of the S5 target |
| `S3_nps_mean_shift_is_at_least_3_points_smaller_than_safire_styles` | NPS of ADMIRE vs SAFIRE-style over 6 seeds, Br40 at two pixel sizes | No failures (ADMIRE shift >= 3 points smaller) |
| `MeanOfSlices` helper | Rows of slices | Per-pixel mean over slices |

### AnalyticProjectorGpuTests.cs

`Tests/Olympus.Simulation.Tests/AnalyticProjectorGpuTests.cs` · 132 lines

Explicit GPU-tier tests comparing the GPU analytic projector with its CPU twin (via `GpuTestDevice.Require`, skipped without a WebGPU adapter) and timing both.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Gpu_projection_matches_the_CPU_within_1e_4_of_the_largest_line_integral` | Water cylinder, ACR rows, CSG phantom; 1000 views, 5x5 sub-rays | GPU available (no fallback); every value within 1e-4 of max line integral |
| `Production_scene_over_several_slabs_matches_the_CPU_within_1e_4` | Production `RayCastScene.Of`, three ACR rows in three slabs | Scene not null; backend was GPU; max error <= 1e-4 x max |
| `Gpu_and_CPU_projection_speed_on_a_rotation_slab_of_the_reference_job` | ACR module 1 rows, third timed run | GPU available; reports timings |
| `Request`, `CsgPhantom`, `F` helpers | Forward-projection request; CSG phantom (all operations, tilted ellipsoid, rotated boxes) | Request / phantom definition (CsgPhantom internal, reused elsewhere) |

### AnalyticProjectorMtfPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/AnalyticProjectorMtfPhysicsTests.cs` · 84 lines

Fast physics test: the default sub-ray pattern reproduces the analytic system MTF sinc(a f) exp(-2 pi^2 sigma^2 f^2) from an edge stepped across a channel in 2 um steps.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `EdgeResponse`, `MaxMtfError` helpers | 1 x 40 mm 1% water sheet with +y face at a given y; projector sub-ray counts | Edge response; max MTF error up to 15 lp/cm (asserts total response nonzero) |
| `Default_sub_rays_match_the_analytic_system_mtf_to_15_lp_per_cm` | Default sub-rays | Error <= 0.03 |
| `Report_mtf_error_by_sub_ray_count` (Explicit) | Several sub-ray counts | Writes `%TEMP%/olympus-mtf-report.txt` |
| `A_single_nominal_ray_does_not` | 1 x 1 sub-rays | Error > 0.03 |

### AnalyticProjectorPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/AnalyticProjectorPhysicsTests.cs` · 32 lines

Explicit timing/sanity run of the analytic projector on ACR module 1 with bowtie spectra.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Acr_module_1_projects_with_bowtie_spectra` | Project ACR module 1; writes time per view to `%TEMP%/olympus-projector-report.txt` | All values finite and >= -1e-3; central value within 3..5 |

### AnalyticProjectorTests.cs

`Tests/Olympus.Simulation.Tests/AnalyticProjectorTests.cs` · 166 lines

Fast tests of `AnalyticProjector` (fan-beam ray projector) against closed-form chords on synthetic `PhantomDefinition`s of one module, plus determinism and the Gauss-Hermite rule. No I/O.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Views`, `Phantom`, `MuPerMm`, `Projector`, `EllipseChord`, `AssertClose` helpers | Geometry with n views, one-module phantom, mu from `MaterialMixing`, independent ellipse chord, relative 1e-6 comparer | Builders / values; `AssertClose` fails outside 1e-6 relative |
| `Centred_cylinder_projection_is_mu_times_the_analytic_chord` | Centred cylinder, monoenergetic 60 keV | Every nominal ray equals mu x chord; more than 3000 rays hit |
| `Off_centre_ellipsoid_with_a_placement_matches_the_analytic_chord` | Ellipsoid turned 25 deg, placement HFS rotated 10 deg and offset | Matches hand-transformed analytic chord; >1000 hits |
| `Higher_priority_insert_replaces_the_body_on_its_chord` | Water body with a higher-priority bone insert | Per-material chords: insert chord equals analytic, body chord = body minus insert (9 dp); >100 rays through |
| `Two_energy_spectrum_matches_the_hand_computed_log_of_the_weighted_transmission` | 40/80 keV spectrum weights 0.3/0.7 | Value equals -ln of weighted transmissions; below the mean-mu line integral (beam hardening) |
| `Output_is_bit_identical_for_one_thread_and_all_threads` | Same projection at 1 and max parallelism | Equal length, `SequenceEqual`, some value > 1 |
| `Gauss_hermite_rule_integrates_normal_moments` | Gauss-Hermite nodes/weights | Sum of weights 1; moments 0, 1, 3, 15 |

### BackprojectorGpuTests.cs

`Tests/Olympus.Simulation.Tests/BackprojectorGpuTests.cs` · 153 lines

Explicit GPU-tier tests: GPU backprojector vs CPU twin on filtered parallel sinograms (ACR, 200 mm water cylinder; 1000 views, 512 pixels over 250 mm) and speed on the reference job size.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Gpu_backprojection_matches_the_CPU_within_0_05_HU_in_every_ROI_and_0_2_HU_RMS` | `Filtered` sinogram of each phantom, both backends | GPU available; ROI mean difference <= 0.05 HU, RMS inside phantom <= 0.2 HU (failures empty) |
| `Gpu_backprojection_over_several_slabs_matches_the_CPU_slice_by_slice` | Three slices with different data in three slabs | GPU available; same limits per slice |
| `Gpu_and_CPU_backprojection_speed_on_the_reference_job_size` | 32 slices, third timed run | GPU available; timing logged |
| `Filtered`, `Difference`, `F` helpers | Monoenergetic 70 keV nominal-ray projection, rebin, Standard-kernel filter; RMS/max image difference inside the phantom radius | Sinogram; (Rms, Max) HU |

### BeamHardeningPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/BeamHardeningPhysicsTests.cs` · 125 lines

Explicit physics acceptance for the beam-hardening corrections (water, two-pass bone) on the pipeline, noise and scatter off. Report to `%TEMP%/olympus-bhc-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request` helper | `CtAcquisitionRequest` for phantom, kV, recipe | Request |
| `Water_correction_leaves_a_200_mm_water_cylinder_flat_to_1_hu` | 200 mm water cylinder, Realistic recipe | Centre-to-edge difference <= 1 HU |
| `Bone_correction_brings_the_acr_bone_mimic_to_its_reference_and_the_users_kv_trend` | ACR bone mimic at 80/100/120/140 kV with bone correction | 120 kV inside 850..970 HU, within 20 HU of reference spectrum value, kV trend within 3% of user's 1268.5/1065.3/947.1/867.3 |
| `Report_the_preview_cost_of_the_bone_correction` | Preview with/without correction | Report only (timing) |

### BlurPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/BlurPhysicsTests.cs` · 138 lines

Explicit physics test of aliasing/modulation in ACR module 4 bar patterns (4-12 lp/cm) reconstructed on a 20 mm grid with the Bone kernel; writes `%TEMP%/olympus-bars-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Geometry(offset)`, `Patterns`, `Bilinear`, `Amplitude`, `Measure`, `Pattern` record | Geometry with/without quarter-detector offset; bar patterns in scanner frame; Hann-windowed profile amplitude | Helper values |
| `Acr_bar_patterns_are_free_of_aliasing_to_12_lp_per_cm_with_the_bone_kernel` | Measure with and without offset | Alias <= 0.02 at 10 and 12 lp/cm; modulation falls monotonically; never above presampling MTF x kernel window (+0.02); >= no-offset modulation from 6 lp/cm |

### BowtiePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/BowtiePhysicsTests.cs` · 22 lines

Explicit physics acceptance of first HVL at isocentre for the generic unit vs ICRU 87 ranges.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Hvl_at_isocentre_is_inside_the_icru_87_range` (Theory: 80 kV 4.6-6.2, 120 kV 6.7-8.7, 140 kV 8.6-9.7 mm Al) | Isocentre beam of generic-ct-64@1 | HVL1 within range |

### BowtieTests.cs

`Tests/Olympus.Simulation.Tests/BowtieTests.cs` · 50 lines

Fast tests of the generic unit's bowtie profiles and per-channel spectra.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Profile_compensates_the_water_cylinder_up_to_the_cap` (Theory: body 320/3.5/14, head 160/2.0/4.5) | Bowtie profile of that name | Water chord at 0 = diameter; centre thickness; Al material; water-to-filter factor = mu_water/mu_Al at 60 keV; thickness within centre..cap and symmetric; edge at 26 deg equals cap |
| `Channel_spectra_harden_towards_the_fan_edge` | Body-bowtie beam, edge vs centre channels | Body bowtie name; edge mean energy higher, fluence lower; spectrum cached (same instance); isocentre beam equals before-bowtie filtered by 3.5 mm Al |

### CoarseBinsTests.cs

`Tests/Olympus.Simulation.Tests/CoarseBinsTests.cs` · 79 lines

Fast tests of `CoarseBins` partial edge bins (900 channels / bins of 8; 6 rows / bins of 4) and MC/kernel scatter running on such a unit.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Partial_edge_bins_have_their_own_width_centre_and_coordinate` | `CoarseBins` functions and a scatter detector with those dims | Count 113, last fraction 0.5, range (896,4), coordinate mapping incl. partial bin 112, whole bins unchanged; detector 113x2, partial bin areas 0.5x and 0.25x; ray to partial bin centre crosses it |
| `Monte_carlo_and_kernel_scatter_run_on_900_channels_and_6_rows` | MC scatter and kernel table on that unit | MC dims (113,2,6); scatter finite, >=0, max>0; kernel table dims and rows; kernel maps finite/non-negative; corrected and interpolated values finite |

### CpuScatterConcurrencyTests.cs

`Tests/Olympus.Simulation.Tests/CpuScatterConcurrencyTests.cs` · 56 lines

Fast test that the CPU Monte Carlo running views concurrently gives bit-identical results to one view at a time.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Concurrent_views_give_bit_identical_results_to_one_view_at_a_time` | Same MC problem with `CpuScatterBatchRunner` and the `OneViewAtATime` wrapper; stopping rule that ends views in different rounds | Concurrent runner has ConcurrentViews > 1 (or 1 core); histories, sigma bins, proxy HU, per-view scatter-to-blank and primary transmission equal |
| `OneViewAtATime` nested class | Wraps an `IScatterBatchRunner` | Forwards AddBatches serially; ConcurrentViews = 1 |

### CrossSectionTablesTests.cs

`Tests/Olympus.Simulation.Tests/CrossSectionTablesTests.cs` · 207 lines

Fast tests of the shipped XCOM cross-section tables (embedded `xcom.bin`, `CrossSectionTables`) against NIST, XCOM web, EPDL97 and the Radiological Health Handbook. Uses the embedded payload plus the sha256 file found via `RepoRoot()`; the damaged-payload test mutates an in-memory copy.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Shipped_tables_hold_z_1_to_100_and_match_their_sha256_file` | Load shipped tables | Z 1..100, source NIST XCOM, date 2026-11-14, payload SHA equals file; each element 1..1000 keV, mu_en present for Z <= 92 |
| `K_edge_is_where_expected_and_jumps_up` (Theory: Pb 82/88.0, W 74/69.5, I 53/33.2 keV) | K edge of element | Edge energy within 0.06 keV; photoelectric jumps > 3x; total jumps; incoherent continuous |
| `K_edge_total_attenuation_matches_nist_below_and_above` (Theory: Pb 88.0045/1.910/7.683, W 69.525/2.552/11.23) | Total mu/rho just below and at edge | Within tolerance of NIST values; single K edge at the listed energy |
| `Water_mass_energy_absorption_at_100_keV_matches_nistir_5632` | Water mu_en/rho at 100 keV | 0.02546 within 1% |
| `Between_grid_energies_agree_with_the_xcom_web_calculator` (Theory: Sn 35 keV photoelectric 27.50 and total 28.15; Pb 70 keV total 3.384; W 55 keV total 4.645) | Interpolated shipped value | Within 0.5% of the XCOM web value |
| `Interpolation_never_crosses_an_edge` | Points just either side of an edge | Below the edge curve stays within 10% above the below-edge value; above stays within 10% below |
| `Energies_outside_the_table_throw_instead_of_extrapolating` | 0.5, 1000.1, NaN keV; Z 101; mu_en for Z 93 | `ArgumentOutOfRangeException` x4, `InvalidOperationException` |
| `A_damaged_payload_fails_the_checksum_with_a_clear_message` | Payload with a flipped byte | Exception mentions SHA-256 and XsecGen |
| `Element_totals_agree_with_epdl97_within_2_percent` | 9 elements x 8 energies, 20-150 keV | 72 rows; all within 2% (Pb 80 keV within 2.5% and within 2% without coherent) |
| `Water_agrees_with_the_radiological_health_handbook` (Theory: 20 keV 0.775 tol 6%; 30 0.370, 40 0.267, 50 0.227, 60 0.206, 80 0.184, 100 0.171, 150 0.151 tol 3%) | Water mu/rho | Within tolerance |
| `Every_source_id_has_a_citation` | All `SourceId`s | Non-empty citation; Epdl97 and Handbook not shipped, NistXcom shipped |
| `RepoRoot` helper (internal static) | Walks up from the test assembly | Repository root path used by other tests |

### CsgTests.cs

`Tests/Olympus.Simulation.Tests/CsgTests.cs` · 85 lines

Fast tests of constructive solid geometry (`Chords`, `Interval` lists, difference/union/intersection solids). Pure geometry.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Difference_ConcentricSpheres_GiveShellChord` (Theory: b = 0, 10, 29.9, 30, 40, 49) | Ray at offset b through outer sphere minus inner sphere | Total chord equals analytic shell chord; 2 intervals when b < inner radius else 1 |
| `Union_OverlappingSpheres_DoesNotDoubleCount` | Two overlapping spheres | Single interval, length 3, enters at expected t |
| `Union_DisjointSolids_GiveTwoIntervals` | Two separate solids | 2 intervals, total length 4 |
| `Intersection_OfOverlappingSpheres_IsTheLens` | Overlapping spheres, and a far non-overlapping pair | Lens chord 1; contains/does not contain points; bounds non-empty, far pair has empty bounds and no chords |
| `Difference_BoxWithCylinderHole_SplitsTheChord` | Box minus cylinder | 2 intervals total 32; bounds min (-20,-20,-5) |
| `IntervalOps_HandleTouchingAndEmptyLists` | Interval union/intersection/difference with touching and empty lists | Union merges to [0,3]; touching intersection empty; difference returns input; empty results |

### CtdiPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/CtdiPhysicsTests.cs` · 87 lines

Explicit CTDI checks of the dose run on generic-ct-64 (120 kV) against ICRU 87 / AAPM 96 numbers; appends to `%TEMP%/olympus-ct-dose-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Log`, `Describe` helpers | Report line / measurement description | Text only |
| `Body_phantom_periphery_to_centre_and_normalised_ctdiw` | CTDI measurement on the 32 cm body phantom | Centre rel. error < 2%; periphery/centre within 1.99 +-15%; CTDIw 0.083x0.8..0.096x1.2 mGy/mAs |
| `Head_phantom_periphery_to_centre_and_normalised_ctdiw` | 16 cm head phantom | Centre error < 2%; ratio 1.08 +-15%; CTDIw 0.14x0.8..0.24x1.2 |
| `Diagnostic_periphery_to_centre_against_the_bowtie_cap` | Bowtie caps 6/12/18 mm | No assertion (report) |
| `Body_centre_ctdi100_is_about_0_6_of_equilibrium_on_the_450_mm_phantom` | 450 mm phantom, centre and periphery hole mean | CTDI100/equilibrium in 0.55..0.65 |

### CtdiTests.cs

`Tests/Olympus.Simulation.Tests/CtdiTests.cs` · 150 lines

Fast tests of CTDI phantoms, formulas and the cached normalised CTDI table. Uses a temp directory cache (`olympus-ctdi-cache-test-<guid>`) and a temp json on mismatch.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Committed_phantom_json_is_the_builder_output` (Theory: ctdi-16, ctdi-32) | Rebuild phantom and compare with committed json | Region lists equal; fails with a path to the fresh json otherwise |
| `Phantoms_have_the_standard_geometry_and_air_holes` | Material lookup at points in each phantom | PMMA inside, air-dry beyond radius and z-length; air holes of 6.3 mm radius at the hole centres; hole centres (0,-150) and (70,0) |
| `Ctdi_formulas_and_labels` | `Ctdi.Weighted/Volume/AxialPitch/AxialScanLengthMm/Dlp`, labels | 1/3 centre + 2/3 mean periphery; volume 10; pitch 1 and 0.8; length 200; DLP 200; labels `CTDIvol,32/16`; zero pitch throws; periphery/centre 2; `Volume` matches formula |
| `Free_in_air_ctdi_equals_the_spectrum_air_kerma_at_the_isocentre` | No phantom, ideal collimation | MGy/mAs within 1% of spectrum air kerma; relative error < 0.5% |
| `Normalised_table_interpolates_in_kv_and_estimates_ctdivol` | Hand-built table at 80/140 kV | 110 kV 0.075, 80 kV 0.06, 140 kV 0.09; CTDIvol 60 mGy with label; missing head/Body32 throws `KeyNotFoundException` |
| `Table_is_computed_once_and_read_back_from_the_memory_and_directory_caches` | `CtdiTables.GetOrCompute` with memory + directory caches | 4 entries, all positive; second call same instance; disk read-back equal; wrong key null; key changes with seed |
| `Table_key_follows_the_units_content_not_only_its_key_at_version` | Edited unit with same key@version | Same KeyAtVersion, different table keys; same unit same key |

### CtNumberFitTests.cs

`Tests/Olympus.Simulation.Tests/CtNumberFitTests.cs` · 51 lines

Fast tests that fitted ACR material densities meet their reference-spectrum CT-number targets (`CtNumberReference`, `CtPhantomMaterials`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Fitted_densities_meet_their_120_kV_targets` | Reference HU of solid water, module-2 background and rod, bone mimic | Solid water within +-1 HU; background 90 HU; rod 5.9..6.1 HU above; bone 945..965 HU; 80/140 ratio within 0.005 of the fit; HA fraction 0.30..0.50; density 1.5..1.6 |
| `The_fit_reproduces_the_committed_constants` | Re-run the fit | Fit result non-null; HA fraction (1e-9), bone density (1e-4), solid-water density match committed constants |
| `Reference_spectrum_is_the_unit_beam_hardened_by_100_mm_of_water` | Reference spectrum at 120 kV | Fluence equals unit beam filtered by 100 mm water; air -1000 HU (tol 2), water at 80 kV 0 HU |

### CtNumberPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/CtNumberPhysicsTests.cs` · 61 lines

Explicit informational report of reference-spectrum CT numbers per ACR insert at 80-140 kV beside the user's sweep; writes `%TEMP%/olympus-ct-number-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Report_fit_and_ct_numbers_against_the_users_kv_sweep` | Fit and per-insert HU table | Bone fit result not null (otherwise report only) |
| `XrayReport` helper | StringBuilder and culture | Appends X-ray spectrum lines |

### CtPhantomMaterialsTests.cs

`Tests/Olympus.Simulation.Tests/CtPhantomMaterialsTests.cs` · 76 lines

Fast tests of the CT phantom materials in `CtPhantomMaterials` (composition sums, citations, fit flags, stoichiometry).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Every_material_sums_to_one_and_has_a_cited_source` | All 9 materials | Mass fractions sum 1 (1e-9); composition and density sources have citations; positive attenuation at 60 keV; in built-in library; unique keys |
| `Vendor_materials_are_fitted_at_120_kV_and_say_so` | Materials with fit info | Not NeedsFit; fitted; fit target mentions 120 kV and reference spectrum; density source FittedCtNumber; fitted set equals those with Fit; water, PMMA, LDPE have no fit |
| `Bone_mimic_is_hydroxyapatite_in_epoxy_not_ptfe` | Bone mimic | Density 1.5..1.6; no fluorine; Ca fraction 0.159175; P > 0.07 |
| `Stoichiometric_materials_match_hand_calculations` | WC, LDPE, Al 6061 | W fraction 0.938676, density 15.6; LDPE C fraction 0.856285 and near polyethylene; Al density 2.70, Al fraction 0.9793 |
| `Module_2_rods_are_six_hu_above_the_background` | Module-2 materials | Densities 1.090 and 1.096; rod composition equals water |

### CtScatterPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/CtScatterPhysicsTests.cs` · 241 lines

Explicit physics checks of CT scatter on the generic 64-slice unit: kernel vs Monte Carlo SPR, smoothing bias and the end-to-end kernel correction. Uses a disk-backed `DirectoryScatterKernelCache` under `%TEMP%/olympus-scatter-kernels` and appends to `%TEMP%/olympus-ct-scatter-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Log`, `TableFor`, `Spec`, `Grid`, `Mc`, `Bins`, `CentralRow`, `RingMean` helpers | Kernel table (generated once, cached), spec, transport grid, MC run, coarse-bin selection, ring ROI mean | Tables/values (no assertions) |
| `Kernel_spr_is_within_15_percent_of_monte_carlo_on_water_200` | Kernel and MC SPR on the water cylinder | Max deviation <= 15% |
| `Smoothing_bias_is_below_quarter_hu_centrally_and_one_hu_at_the_edge` | Smoothed vs reference scatter ratio at the Realistic recipe's largest sigma | No failures (<= 0.25 HU central, <= 1 HU edge) |
| `Kernel_correction_removes_monte_carlo_scatter_cupping` | Corrected vs uncorrected cupping and ACR inserts with water and bone corrections | Corrected inserts inside ACR 2017 range and within 10 HU of primary-only (no failures) |

### CtTestHelpers.cs

`Tests/Olympus.Simulation.Tests/CtTestHelpers.cs` · 84 lines

Shared infrastructure for the CT tests: a generic test unit, analytic fan-beam sinogram builders and ROI helpers. No test methods.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Disc` (record struct) | Centre, radius and mu of one analytic disc | Data holder only |
| `CtTestHelpers.Unit` | A generic scanner unit definition used by most tests | Not asserted; provides the fixed geometry and spectrum |
| `UnitGeometry(views)` | View count | Returns the unit's geometry for that many views |
| `Chord` | Ray and disc | Returns the analytic chord length |
| `FanSinogram` | Discs, geometry | Builds an analytic fan-beam sinogram of the discs |
| `ParallelValue` | Discs, angle, offset | Analytic parallel-beam line integral |
| `DistanceToEdges` | Point and discs | Distance to the nearest disc edge, used to mask edge pixels |
| `RoiMean` | Image, centre, radius | Mean value in a circular ROI |
| `SyncProgress<T>` | Progress callback | Synchronous IProgress that records reports in order |

### DetectabilityTests.cs

`Tests/Olympus.Simulation.Tests/DetectabilityTests.cs` · 58 lines

Fast tests of the NPW observer d' (`Detectability.NpwDisc`) against the closed form for a disc in white noise.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `ClosedForm`, `Flat` helpers | Closed-form d'; exact flat NPS of white noise | Values |
| `Npw_d_prime_of_a_disc_in_white_noise_is_within_3_percent_of_the_closed_form` (Theory: 6 mm/0.25/64, 25 mm/0.5/256) | Measured NPS from 32 noise images | d' within 3% |
| `Npw_d_prime_from_the_exact_flat_nps_is_within_1_percent_of_the_closed_form` (same data) | Exact flat NPS | within 1% |
| `Blur_lowers_d_prime_and_d_prime_scales_with_contrast_and_noise` | Sharp vs blurred, double contrast, double noise | Blurred < sharp; d' doubles with contrast, halves with noise (9 dp) |

### DetectorApertureTests.cs

`Tests/Olympus.Simulation.Tests/DetectorApertureTests.cs` · 139 lines

Fast tests of the optional detector `apertureMm` on `CtDetectorLayout` / `SimulatedUnitJson`: defaults, round-trip, hashing, validation, projector and scatter-geometry propagation.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `WithAperture`, `UnitHash` helpers | Generic unit with aperture; SHA-256 of unit json | Unit / hash |
| `Left_out_the_aperture_is_the_pitch_and_the_unit_text_is_unchanged` | Generic unit | Aperture null, json has no `apertureMm`; geometry aperture = pitch; 0.57..0.58 mm at isocentre |
| `A_set_aperture_round_trips_with_schema_version_one_and_changes_the_unit_hash` | Aperture 1.2 | json contains `"apertureMm": 1.2` and schema 1; read-back equal and rewrite identical; hash differs, null-aperture hash equals generic |
| `A_set_aperture_feeds_the_blur_and_the_projector_sub_rays` | Geometry from edited unit | Aperture 1.2 mm; presampling MTF zero at 1/a; sub-ray span equals aperture / SID |
| `A_non_positive_aperture_is_refused_naming_the_field` (Theory: 0.0, -0.5) | Unit json / geometry with bad aperture | Message names `apertureMm`; `ArgumentOutOfRangeException` from `FanBeamGeometry` |
| `An_aperture_outside_0_1_mm_to_2_5_pitches_is_refused_with_the_range` (Theory: 0.05, 0.099, 1.5) | Out-of-range aperture | Message with range text (1.443 mm) |
| `An_aperture_inside_the_range_is_read` (Theory: 0.1, 0.25, 1.44) | In-range aperture | Round-trips through read |
| `The_scatter_detectors_take_the_units_aperture_as_their_cell_width` | MC and kernel scatter geometry copies | With aperture 1.2: copies keep it; geometry otherwise equal; without: null aperture = pitch, 0.57..0.58 mm |

### DetectorNoiseTests.cs

`Tests/Olympus.Simulation.Tests/DetectorNoiseTests.cs` · 164 lines

Fast tests of the GOS detector response, Swank factor, quanta tables, noise operator determinism, anti-scatter grid and bone correction fit.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Exponential_integrals_match_reference_values` (Theory: x = 0.01, 0.5, 1, 2, 5) | `ExponentialIntegral.E1/E2` | Match scipy values to 1e-9; E2(0) = 1 |
| `Gos_absorbs_nearly_every_photon_and_k_escape_lowers_the_swank_factor_above_the_gd_edge` | GOS detector at 45, 60, higher keV | Mass fractions sum 1; A_Q(45) > 0.98, no K escape, Swank 1; above edge K-escape 0.01..0.5, Swank 0.7..0.999; efficiency falls at higher energy |
| `Quanta_fall_with_attenuation_and_the_bowtie_lowers_edge_fluence` | Quanta tables | q0 in 0.5..1; attenuation 4 reduces by e^-4 (0.8..1.5); edge fluence > 1.5x?? (centre vs edge ratio); finite non-negative |
| `Uniform` helper | Uniform sinogram value p | Sinogram |
| `Same_seed_gives_bit_identical_noise_for_any_thread_count` | Noise at 1 and many threads, operator vs direct | Equal values; different seed or rotation differ |
| `Photon_starved_rays_never_give_nan_or_infinity` | Very large p and sigma | All values finite |
| `Exact_poisson_draws_have_the_right_mean_and_variance` | Poisson draws at several lambdas | Mean within 2%, variance within 3% (plus absolute slack) |
| `Gaussian_regime_sd_is_one_over_root_quanta_and_halves_with_four_times_the_mas` | 400 samples at 100 and 400 mAs | SD/expected 0.9..1.1; SD ratio 0.425..0.575 |
| `Grid_transmits_its_open_fraction_and_blocks_oblique_scatter` | Anti-scatter grid | Primary transmission = open fraction; ratio 15..30; scatter blocked beyond acceptance; half open fraction at half angle; septum penetration rises with energy |
| `Bone_correction_fits_the_spectrum_and_reads_bone_low_before_it` | Bone correction fit | Max fit error < 1%; first-pass bone mu between water-ref and bone; correction positive/zero |

### DeviceGpuTests.cs

`Tests/Olympus.Simulation.Tests/DeviceGpuTests.cs` · 131 lines

Explicit GPU-tier tests of the Dawn WebGPU device wrapper (limits, buffers, thread-pool starvation, capacity refusal, dispose).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `The_device_opens_names_its_adapter_and_round_trips_a_buffer` | Open device, write/read a buffer | Data round-trips; adapter name non-empty; max storage binding >= WebGPU default |
| `Waits_and_read_backs_survive_a_busy_thread_pool_and_garbage_collections` | Saturated thread pool and GC threads while dispatching/reading | Each read-back returns its index; device not lost |
| `A_buffer_or_binding_over_the_limits_is_refused_and_the_device_stays_healthy` | Buffer over MaxBufferSize, binding over limit | `GpuCapacityException` for both; device not lost |
| `Disposing_a_device_destroys_it_without_a_loss` | Dispose twice | Not lost; creating a buffer afterwards throws `ObjectDisposedException` |

### DoseTallyTests.cs

`Tests/Olympus.Simulation.Tests/DoseTallyTests.cs` · 143 lines

Fast tests of the Monte Carlo dose tally and dose run: track-length geometry, closed-form primary air kerma behind a PMMA slab, energy balance, determinism/cancellation.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `PointSource`, `Slab`, `Vacuum`, `AnalyticKerma` helpers | Point source at SID 500 mm, 60 keV; 20 mm PMMA slab at x = 20; vacuum grid; closed-form kerma | Source / grids / value |
| `Track_length_in_a_cavity_follows_its_geometry_and_z_bins` | Rays through a cavity with z bins | Bins {0,0,6,0}; equal 5.0 for the aligned case; sums 6 and 6 sqrt 2 for oblique; symmetric bins; `AirKermaFactors.At` = E x mu_en/rho |
| `Primary_air_kerma_behind_a_pmma_slab_matches_the_closed_form` | MC without scatter, then with scatter | MC/analytic 0.99..1.01; SE < 0.5%; within 4 SE; with scatter kerma is larger |
| `A_centred_cavity_free_in_air_reads_the_same_with_and_without_rotation` | Cavity in vacuum, rotated source | MC/analytic 0.99..1.01 for both |
| `EnergyBalance` nested `IDoseTally` | Sums deposited and escaped energy | Accumulators (Flight no-op) |
| `Deposited_plus_escaping_energy_equals_the_emitted_energy` | 100 mm water, 60 keV | Balance/emitted 0.99..1.01; deposited share 0.2..0.8; voxel-energy tally sum equals deposited (1e-9 relative) |
| `Result_does_not_depend_on_threads_or_wave_size_and_cancellation_stops_the_run` | Runs with different threads/wave size, then cancelled token | Equal cavity kerma and squares, 10 batches; cancelled run throws `OperationCanceledException` |

### EdgeMtf.cs

`Tests/Olympus.Simulation.Tests/EdgeMtf.cs` · 108 lines

Infrastructure (no tests): `internal sealed class EdgeMtf` measures a reconstructed image's system MTF from a centred 40 mm radius water cylinder edge (binned ESF, derivative LSF, Hann window, FFT). Used by the FBP, kernel, IR and pipeline physics tests.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| constants `RadiusMm` 40, `HalfRangeMm` 8, `BinMm` 0.08, `MaxLpPerCm` 14 | Shared constants | n/a |
| `Phantom(densityScale)` | Water cylinder in air, 20 mm long | `PhantomDefinition` "edge-cylinder" |
| `Measure(image, grid, centreX, centreY)` | Image slice 0, grid, cylinder centre | `EdgeMtf` (internal `Assert.True` that the ESF range edges are non-empty) |
| `At(lpPerCm)` | Frequency | MTF value, 1 at 0 |
| `FrequencyAt(level)` | MTF level | Lowest frequency (0.01 steps, interpolated) at which MTF falls to level; NaN if never below 14 lp/cm |
| `Sinogram(g, ct, options, densityScale, offsets)` | Geometry, optional projector options | Fan sinogram of the cylinder (70 keV, default sub-rays) |

### EdgePreservingPriorTests.cs

`Tests/Olympus.Simulation.Tests/EdgePreservingPriorTests.cs` · 144 lines

Fast tests of the Huber edge-preserving prior (`EdgePreservingPrior`, N8 / N26 neighbourhoods).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Volume(nx,ny,nz,seed,spread)` helpers | Cancellation token; random image and variance volume | Arrays |
| `An_impulse_has_its_neighbours_each_weighted_one_over_distance` (Theory: InPlane8/8, Volume26/26) | Single impulse volume | Gradient at each neighbour = -2 amp / distance; 8 or 26 touched neighbours; weight sum; centre gradient = 2 amp sum; distinct weights as expected |
| `The_gradient_sums_to_zero` (Theory: InPlane8, Volume26) | Random volume with large differences | Sum of gradient < 1e-12 x sum of absolute gradients (scale > 1) |
| `The_gradient_is_the_derivative_of_the_prior` (Theory: InPlane8, Volume26) | Finite difference of `Value` | Numeric vs analytic within 5e-3 (1+abs) per voxel |
| `An_edge_beyond_delta_noise_sds_is_pulled_with_a_capped_force` | Two-voxel steps of various sizes and sigma | Force proportional below delta, capped above; noise-normalised; negative sign for large step |
| `The_result_is_the_same_for_any_thread_count` | Gradient and value at 1 and 8 threads | Bit-identical |
| `Huber_is_quadratic_then_linear_and_bad_input_is_refused` | Huber and derivative at points; invalid variance / sizes / delta | Values 0.5, linear branch, derivative clipped; `ArgumentException` for zero variance and wrong size; `ArgumentOutOfRangeException` for delta 0 |

### FbpInterleavingPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/FbpInterleavingPhysicsTests.cs` · 137 lines

Fast (and one explicit) physics tests of quarter-detector-offset interleaving in fan-to-parallel rebinning, using PMMA bar phantoms and the Ram-Lak kernel on a 20 mm FOV.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Geometry`, `BarPhantom`, `Modulation` (internal) helpers | Geometry with/without offset; 12 PMMA bars with width = gap = 1/(2f); reconstructed modulation of fundamental vs ideal square wave | Geometry / phantom / modulation value (reused by other tests) |
| `Interleaved_rebinning_uses_half_the_channel_pitch_over_a_half_turn` | Rebin with and without offset | Bin spacing half pitch vs full; 180 views; angle(179); Nyquist 17.0..17.6 vs 8.5..8.8 lp/cm |
| `An_odd_view_count_rebins_onto_a_full_set_of_half_turn_views` | Odd view count | 361 views; worst error away from edges < 1e-2 |
| `Quarter_offset_resolves_12_lp_per_cm_and_without_it_the_pattern_aliases` | 12 lp/cm, nominal rays | Modulation with offset > 0.2; without < 0.1 |
| `Report_reconstructed_modulation_by_frequency` (Explicit) | Frequencies with nominal and default sub-rays; writes `%TEMP%/olympus-interleave-mtf-report.txt` | Resolved limit >= 12 lp/cm |

### FbpKernelCalibrationPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/FbpKernelCalibrationPhysicsTests.cs` · 93 lines

Explicit calibration of the Standard FBP kernel's system MTF to the user's Siemens Br38f constancy values (50% at 3.3 lp/cm, 10% at 5.7 lp/cm, +-15%), using `EdgeMtf`. Writes `%TEMP%/olympus-standard-kernel-check.txt` and `-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Sino`, `Mtf`, `F` helpers | Realistic-geometry edge-cylinder sinogram; MTF with a kernel | Sinogram / MTF / string |
| `Standard_kernel_system_mtf_matches_the_br38f_constancy_values` | Standard kernel reconstruction | f50 within 3.3 +-15%; f10 within 5.7 +-15% |
| `Report_unwindowed_mtf_the_fitted_standard_window_and_hann_and_shepp_logan_50_percent_points` | Ram-Lak MTF, window fit (iterated refinement), Hann/Shepp-Logan 50% points with/without offset | Fitted half-frequency and exponent finite |

### FbpPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/FbpPhysicsTests.cs` · 54 lines

Explicit Phase 3 acceptance: ACR phantom projected monoenergetically (70 keV, 1000 views), FBP on 512 pixels over 250 mm, HU-calibrated on a water cylinder.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Acr_inserts_reconstruct_to_their_monoenergetic_hu` | Each ACR insert ROI (6 mm) in scanner frame (y flipped) | Each within +-1 HU of 1000(mu - mu_w)/(mu_w - mu_air); writes `%TEMP%/olympus-fbp-acr-report.txt` |

### FbpTests.cs

`Tests/Olympus.Simulation.Tests/FbpTests.cs` · 139 lines

Fast tests of fan-to-parallel rebinning, ramp filter, window gains and FBP backprojection against closed-form disc sinograms (uses `CtTestHelpers`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Rebinning_matches_the_analytic_parallel_sinogram` | Quarter-offset fan sinogram of discs, rebinned | Bin spacing half the channel pitch; views = half; worst error away from edges < 3e-3; rms < 4e-3 |
| `Ramp_filter_has_the_exact_band_limited_response` | Sampled band-limited kernel DFT | Length 1024; DC gain positive and < 1/(N ds); |H(k) - f| within 1e-3 x 0.5/ds |
| `Windows_have_their_defined_gains` | `FbpKernel` windows | RamLak 1, Hann 0.5, SheppLogan 2/pi, Standard 0.5 at its half-amplitude frequency, Bone > Standard, calibrated kernel 0.5 at 0.33, `ByName("bone")` same instance |
| `Centred_water_cylinder_reconstructs_to_mu_and_is_flat` | Centred 60 keV water cylinder | Centre within 0.5% of mu_water; ROI means spread <= 1 HU; air within 0.2% of mu |
| `Off_centre_insert_lands_at_its_scanner_position` | Off-centre disc | Image centroid within 0.5 pixel of expected |
| `Acr_bone_insert_is_at_plus_x_minus_y_for_head_first_supine` | ACR sinogram with HFS placement | Bone ROI brighter than other insert positions; row 0 at -y, column 0 at -x |
| `Backprojection_is_independent_of_the_thread_count` | Same backprojection at 1 and many threads | Bit-identical arrays |

### GeneratorParametersTests.cs

`Tests/Olympus.Simulation.Tests/GeneratorParametersTests.cs` · 94 lines

Fast tests of the generator parameters of the built-in synthetic phantoms (`ParametricPhantoms`, `ParametricPhantom`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Every_built_in_phantom_has_parameters_and_their_defaults_rebuild_its_regions` | All built-ins with default values | Keys match; module counts, world material and copy key/suffix; description notes no change; no problems |
| `Changed_ACR_parameters_change_the_regions_and_the_copy_keeps_its_recipe_through_JSON` | Insert diameter 30, rod density, bar frequency 13 | Bone insert material/min-feature; rod density 1.02; bars 13 present, 12 absent; description text; JSON round trip keeps BasedOn, values and resolves the same model |
| `A_bad_value_is_refused_with_a_sentence_that_names_the_field_and_its_range` (Theory: insertDiameterMm abc/41; rodDiametersMm "2, 3, 4" and "2, 2, 4, 5, 6"; barFrequencies with 40; airInsert unknown material) | Bad parameter value | `Problems` equals the one expected sentence; exception message starts with it |
| `A_built_in_phantom_JSON_does_not_change_because_of_the_recipe_property` | Every built-in | `Generator` null; json has no `"generator"` |
| `The_water_cylinder_takes_its_diameter_length_and_material` | Water cylinder with diameter 320, length 150, PMMA | Body radius 160, length 150, single region PMMA |

### GpuAcquisitionGpuTests.cs

`Tests/Olympus.Simulation.Tests/GpuAcquisitionGpuTests.cs` · 64 lines

Explicit GPU-tier wiring test: an ACR acquisition through GPU operators matches the CPU acquisition.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Gpu_acquisition_of_the_acr_phantom_matches_the_cpu_insert_means_within_0_1_HU` (Theory: Preview, Realistic) | One slice at z = 0, same seed, CPU scatter/noise both sides | GPU still available; "primary" and "reconstruct" stages report Gpu; worst module-1 insert mean difference <= 0.1 HU |
| `Backend` helper, `Inserts` table | Stage backend lookup; insert names and centres | n/a |

### GpuFallbackFingerprintTests.cs

`Tests/Olympus.Simulation.Tests/GpuFallbackFingerprintTests.cs` · 329 lines

Fast tests (no real GPU: fake `LosingDevice`, fake transport and projector) of GPU-to-CPU fallback and the fingerprint recorded per stage, crash sentinel and disposal behaviour of `GpuDeviceFactory`. Uses a GUID temp folder removed in `finally` for the sentinel test.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `A_device_lost_mid_job_is_fingerprinted_as_CPU_for_the_stage_that_fell_back_and_the_ones_after` | Water cylinder job, device lost at first dispatch | Device dispatched; CPU twin called once; GPU unavailable with reason; scatter and reconstruct stages fingerprinted Cpu with CPU api; operator identity still Gpu, last call Cpu |
| `Any_GPU_error_falls_back_to_the_CPU_turns_the_GPU_off_and_is_fingerprinted_as_CPU` | Twin throws `InvalidOperationException` | CPU called once; 1 discard; GPU off with reason; scatter stage Cpu |
| `A_cancelled_GPU_call_drops_its_recorded_work_and_leaves_the_GPU_on` | Twin throws `OperationCanceledException` | Cancellation propagates; 1 discard; no CPU call; GPU stays available |
| `A_kernel_table_made_on_the_CPU_by_design_does_not_make_a_GPU_scatter_stage_read_CPU` | Two runs with smoothing, second seed | Calibration stage cache hit; kernel-table call made; scatter stage not cached and fingerprinted Gpu |
| `A_job_too_big_for_the_GPU_runs_on_the_CPU_and_leaves_the_GPU_on` | Twin throws `GpuCapacityException` | CPU once; 1 discard; GPU still available; scatter Cpu |
| `An_operators_first_GPU_run_of_the_session_is_guarded_by_the_crash_sentinel` | Sentinel file path in temp folder; two runs; probes | Sentinel seen only during first run and removed after; probe with running sentinel leaves it (NoAdapter); foreign sentinel gives `CrashedBefore` with explanation; `ClearSentinel` true |
| `Closing_the_GPU_during_a_call_waits_for_the_call_and_sends_later_calls_to_the_CPU` | Dispose from another thread inside a call | No disposal during call; 1 after; GPU unavailable, no off reason; next call on CPU; double dispose still 1 |
| `Closing_an_idle_GPU_disposes_its_device_at_once` | Dispose twice | 1 disposal; unavailable |
| `CpuSet`, `SmallJob` helpers | CPU-only `OperatorSet` with fake projector and given transport; small water-200 job | Set / request |
| `TwinTransport`, `LosingDevice`, `FakeBuffer`, `FakePipeline`, `FakeTransport`, `FakeProjector` nested fakes | GPU twin of the fake transport (optional failure/hook, counts kernel tables); device lost at first dispatch counting Dispatches/Discards/Disposals; counting CPU transport; projector that repeats a 100 mm disc sinogram per row | Behaviour fakes (no assertions) |

### GpuScenes.cs

`Tests/Olympus.Simulation.Tests/GpuScenes.cs` · 43 lines

Infrastructure (no tests): `GpuScenes.Of(phantom, placement)` builds a `RayCastScene` from a synthetic phantom's solid specs (regions ordered by priority then declaration); `For(compiled, scene)` returns a scene-source delegate that knows one compiled phantom; private `Solid` maps box/cylinder/ellipsoid/sphere and union/intersection/difference specs.

### GpuTestDevice.cs

`Tests/Olympus.Simulation.Tests/GpuTestDevice.cs` · 29 lines

Infrastructure: static class holding the lazily opened shared WebGPU device for the explicit GPU tier. `Require()` returns the `GpuDeviceFactory` or calls `Assert.Skip` with a message when no adapter exists; `Report(gpu, line)` appends a timestamped line with the adapter name to `%TEMP%/olympus-gpu-report.txt`; `ReportPath` is that path.

### GridPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/GridPhysicsTests.cs` · 97 lines

Explicit physics test of the anti-scatter grid model against IAEA DRP (2014) Table 6.3 (SPR behind the grid and Bucky factor, 6:1 to 16:1), with a fitted cos^n scatter radiance per phantom. Report in `%TEMP%/olympus-grid-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Phantom` record, `TransmissionTable`, `Theta`, `ScatterTransmission`, `Fit` helpers | 40/cm lead-strip grid with PMMA interspace; quadrature over theta/phi; per-phantom exponent fit | Tables / fit result (worst relative error, lines) |
| `Grid_reproduces_the_iaea_table_6_3_spr_and_bucky_trend_for_the_abdomen` (Explicit) | Abdomen rows at each grid ratio (chest reported only) | Worst SPR/Bucky deviation <= 10% |

### GroundTruthTests.cs

`Tests/Olympus.Simulation.Tests/GroundTruthTests.cs` · 269 lines

Fast tests of ground-truth ROI presets, expected values, ACR-style metrics with true values and the ACR 2017/2004 criteria tables, on a painted 512 x 512 x 3-slice volume (`Paint(noise)`, seeded `Random(7)`); no pipeline run.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Paint(noise)`, `Gaussian(random)` helpers | 512 px over 250 mm, slices z 0/40/80: inserts, wires, rod, edge ring plus Gaussian noise | `CtImageVolume` (called twice per test with noise 0 and 5) |
| `The_ACR_2017_preset_uses_80_percent_inserts_100_mm2_low_contrast_and_400_mm2_uniformity_one_diameter_in` | ROI preset ACR 2017 | Bone r 10, water r 20 mm; rod ROI area 100 mm2; edge ROIs at 3u in (12 o'clock at -y); centre ROI z = 80; background ROI on rod ring |
| `The_70_percent_preset_takes_70_percent_of_each_diameter` | 70% preset | Acrylic r 8.75, water 17.5, rod 8.75; edge ROI centre 2u in |
| `True_values_come_from_a_reference_whose_spacing_was_rounded_through_DICOM` | Reference vs measured with different pixel spacing | Spacings differ; true values non-null for water/noise/uniformity/ct-number:bone |
| `A_noise_free_image_has_no_CNR_and_no_verdict` | Noise-free image | CNR measured/judged null; missing = `NotMeasurableNoNoise` |
| `The_water_CT_number_is_one_row_per_measurement` | With and without module-3 slice | Water row from uniformity centre; insert row `ct-number:water`; no duplicate water row without module 3 |
| `The_spectrum_estimate_orders_the_inserts_and_puts_water_at_0_HU` | Estimated HU per insert | Water within +-2; air < polyethylene < water < acrylic < bone |
| `Expected_values_come_from_the_reference_and_measured_ones_from_the_image` | With reference and without | Bone expected 955 from reference, measured 953..957, SD 4..6, diff within +-2; estimate path: water 0.5, bone null, not flagged from reference |
| `The_ACR_metrics_report_measured_and_true_values` | Full ACR metrics | Water, uniformity (3), noise (5), CNR true/measured ranges; slice width true 5, measured 4.5, judged 0.5; windows; resolution missing text mentions z 120 |
| `Low_contrast_d_prime_of_the_6_and_25_mm_rods_matches_the_white_noise_closed_form` | d' rows of 6 and 25 mm rods | Group LowContrast; true within 10% and measured within 20% of closed form; detail mentions px (128 px for 25 mm); no criteria limit |
| `Low_contrast_d_prime_needs_noise_and_the_noise_free_reference` | Noise-free image; no reference | Missing = no-noise message / `NeedsReference`; measured null |
| `The_two_ACR_editions_differ_where_the_documents_do` | `CriteriaTables` 2017 vs 2004 | Edition names/order; polyethylene, resolution, uniformity, CNR, slice width, noise outcomes differ as documented; every limit has a source |
| `The_reference_recipe_turns_off_scatter_and_noise_only` | Reference recipe | Scatter Off, no quantum noise, otherwise equal to Realistic |

### IrDetectabilityPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/IrDetectabilityPhysicsTests.cs` · 150 lines

Explicit physics tier: low-contrast detectability (NPW d') of SAFIRE-style S3 at 45% dose and ADMIRE-style S3 at 49% dose against FBP at full dose, ACR module 2 rods, Br40 and Hr56, 3 seed sets x 16 realisations. Writes `%TEMP%/olympus-ir-detectability-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Setup`/`Measures` records, `Report`, `F`, `Noise`, `ReportLine`, `Measure` helpers | Geometry, MTF, quanta, thick and stack sinograms; realisations -> contrast, noise SD, d' of 6 and 25 mm rods, rho50 | Measures (no assertions) |
| `Safire_style_s3_at_45_percent_and_admire_style_s3_at_49_percent_keep_their_detectability_against_fbp_at_full_dose` (Theory Explicit: Br40, Hr56) | Per seed set, FBP 200 mAs vs IR at reduced dose | SAFIRE noise SD and CNR within 10% of FBP, 6 mm d' ratio 0.70 +-0.05; ADMIRE 6 mm d' ratio 0.73 +-0.05; no failures |

### IrEfficiencyGatePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/IrEfficiencyGatePhysicsTests.cs` · 242 lines

Explicit physics tier for the iterative engine's efficiency measures (reuse of the seed/raw-data loops, coarse noise map) on generic-ct-64 Realistic geometry, Br40, 5 mm slices. Writes `%TEMP%/olympus-ir-efficiency-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Setup` record, `Ct`, `Report`, `F`, `Noise`, `GridFor`, `Admire`, `Stack`, `Merge`, `NoiseSd`, `MapDifference`, `MeanOfSlices` helpers | Water cylinder setup, noise settings, row stacking/merging, ROI RMS, map difference | Values / report lines |
| `Reusing_the_start_across_strengths_is_bit_identical_to_full_runs` (Explicit) | Full run per strength vs copy of the reusable start, S1-S5, SAFIRE and ADMIRE | Bit-identical images (no failures) |
| `The_coarse_noise_map_keeps_the_s3_noise_ratio_within_0_01` (Explicit) | 4x coarser noise map vs full map | S3 noise ratio moves by < 0.01 (no failures) |

### IrEfficiencyGatePhysicsTests.SubSlices.cs

`Tests/Olympus.Simulation.Tests/IrEfficiencyGatePhysicsTests.SubSlices.cs` · 129 lines

Partial of the explicit efficiency-gate class: measure 3, ADMIRE-style on 1.25 mm sub-slices against 0.625 mm native rows (ACR module 1 bone insert edge band; slice-profile FWHM with a +20 HU disc).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `AdmireS3Kappa`, `RunBoth`, `SliceProfileFwhm` helpers | S3 kappa from table; native and sub-slice ADMIRE runs with same noise plus FBP of the rows' mean; slice profile FWHM from a disc in one native row | Values (timings, image lists, FWHM) |
| `Sub_slices_keep_the_s3_ratio_edge_band_noise_and_slice_profile_of_native_rows` (Explicit) | Native vs sub-slice runs | S3 noise ratio within 0.02, edge-band/central SD within 3%, FWHM within 0.1 mm (no failures) |

### IrIdentityPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/IrIdentityPhysicsTests.cs` · 174 lines

Explicit physics tier: SAFIRE-style engine's beta = 0 identity with FBP (wire MTF rho50/rho10 and noise SD within 2%) for every strength-calibration grid kernel at 0.4-1.0 mm pixels and for the preset kernels (Br40, Hr40, Hr56, Hr60, Bl60) at 0.45-0.98 mm. A `KnownDeviations` table of eight documented grid points is held to its recorded values. Writes `%TEMP%/olympus-ir-identity-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `GridKernels`, `Check`, `WireSinogram`, `Fbp`, `WireMtf`, `KnownDeviations`, `Run` helpers | Kernel lists, pixel sizes, wire phantom, FBP with the engine's kernel, tolerance check | Helper outputs; `Run` collects failures and asserts none |
| `No_prior_identity_holds_for_every_grid_kernel_at_every_grid_pixel_size` (Explicit) | 8 rho50 x 4 shape-group kernels at 0.4/0.6/0.8/1.0 mm, deviations allowed | Ratios within 2% except documented deviations (held to recorded value + 0.005) |
| `No_prior_identity_holds_for_the_preset_kernels_at_realistic_pixel_sizes` (Explicit) | Presets at 0.45/0.6/0.7/0.8/0.98 mm, no deviations allowed | All within 2%; kernels the loop cannot take refused with a reason |

### IrNoiseMapBoneTests.cs

`Tests/Olympus.Simulation.Tests/IrNoiseMapBoneTests.cs` · 52 lines

Fast test of the bone correction's variance gain folded into the iterative noise map (`BoneBeamHardeningCorrection.CorrectionSlope`, `FoldVariance`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Correction` helper | Fitted bone correction, mu values, channel count | Tuple |
| `The_bone_corrections_variance_gain_is_its_slope_squared_and_is_folded_on_bone_rays` | Finite-difference slope; variance map with bone and non-bone rays | Analytic slope equals numeric (6 dp); largest gain 0.02..0.2; folded variance = 2 x (1 + slope)^2 on bone ray; non-bone ray unchanged (2) |

### IrProfilePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/IrProfilePhysicsTests.cs` · 194 lines

Explicit physics tier comparing ADMIRE-style and SAFIRE-style on the same noise (generic-ct-64 Realistic, 50 mAs, Br40; four 1.25 mm sub-slices per realisation, 4 noise pairs): ACR module 1 edge-band noise and a streak index on a 350 x 200 mm water ellipse. Writes `%TEMP%/olympus-ir-profile-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Setup` record, `Ct`, `Report`, `F`, `Noise`, `GridFor`, `NoiseImages`, `MeanRow`, `EllipseSinogram`, `Rms`, `StreakIndex`, `Hypot`, `Pixels` helpers | Noise-only difference images per profile/strength; ellipse chords; ROI pixel sets | Values (no assertions) |
| `Admire_style_has_less_noise_next_to_the_bone_insert_than_safire_style` (Explicit) | Edge-band SD over central SD, S3 and S5 | ADMIRE ratio at least 5% (S3) and 10% (S5) below SAFIRE (no failures) |
| `The_streak_index_of_both_profiles_on_a_350_by_200_mm_ellipse_is_reported` (Explicit) | Streak index at S3 for both profiles | Reported only; asserts the drop is finite and both indices > 0 |

### IrStrengthCalibrationPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/IrStrengthCalibrationPhysicsTests.cs` · 217 lines

Explicit physics acceptance of the built-in SAFIRE-style strength table (`ir-strength.json`) on the 200 mm water cylinder: held-out points, end-to-end at unseen settings, edited-unit water check, S5 headroom, generator determinism. Writes `%TEMP%/olympus-ir-strength-report.txt`; generator test uses a temp subdirectory.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `List`, `Kernel`, `Fbp`, `SumSquares` helpers | Report/format/calibrate/FBP/ROI error | Values |
| `Held_out_grid_points_reach_every_target_within_0_02_with_the_fit_of_the_other_points` | Two held-out points per shape group predicted from the others | Noise ratio within +-0.02 of each target |
| `End_to_end_br48_at_0_7_mm_and_50_mas_meets_s1_s3_s5_within_0_05_in_three_seed_sets` | Br48 at 0.7 mm 50 mAs, 3 seed sets | S1/S3/S5 within +-0.05 of 0.89/0.67/0.46 |
| `An_edited_unit_without_a_table_gets_s3_within_0_05_after_the_one_point_water_check` | Unit with 1.2 mm aperture | Table not calibrated for it; S3 with the check within 0.67 +-0.05 |
| `S5_is_reached_at_most_80_percent_of_the_kappa_bound` (Theory Explicit: Br32/0.10, Br40/0.16, Br40/0.32) | Solve S5 kappa | Solved and table kappa <= 0.8 x max; table ratio within +-0.05 of S5 target |
| `The_generator_writes_byte_identical_tables_at_any_thread_count` | Small grid (60 mm cylinder, 360 views) at 1 and 3 threads | Identical output; 12 points in the single group |

### IrStrengthCalTests.cs

`Tests/Olympus.Simulation.Tests/IrStrengthCalTests.cs` · 58 lines

Fast tests of the `tools/IrStrengthCal` command line (`Cli.Run`) and the refit mode. Refit test uses a temp subdirectory.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Bad_arguments_print_the_usage_and_fail` | Missing `--out`, `--out` with no value, negative threads, unknown profile | Exit code 1 each; error contains "Missing --out", "Usage:", "Unknown --profile 'iterative'" |
| `The_profile_and_merge_options_select_the_admire_style_calibration` | Parse args for admire+merge and default | Admire profile with merge file; default SafireStyle, no merge; `ProfileSpec.Admire` targets 0.90/0.80/0.70/0.58/0.47 |
| `The_refit_mode_rewrites_the_built_in_table_unchanged_and_logs_to_the_injected_writer` | `--refit` the built-in table file to a temp output | Exit 0; output text identical to input; log contains "Leave-one-out regular" and "Not fitted:" |

### IrStrengthTableTests.cs

`Tests/Olympus.Simulation.Tests/IrStrengthTableTests.cs` · 196 lines

Default-tier tests of the built-in `ir-strength.json` table (`IrStrengthTable.BuiltIn`): identity, targets, calibration unit key, refit, lookup, clamping, check flags, limited fits and `SiemensStyleIrSettings.EffectiveKappa`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Table`, `Analytic` helpers | Built-in table; analytic kernel on Realistic system | n/a |
| `The_built_in_table_is_versioned_and_holds_the_safire_style_targets` | SAFIRE profile | Key `ir-strength@1`, targets 0.89/0.78/0.67/0.56/0.46, quadratic fit form, five shape groups, calibration settings equal defaults |
| `The_table_was_calibrated_on_the_generic_units_realistic_blur_and_an_edited_unit_needs_the_water_check` | Realistic system and an edited unit | Unit key equal; calibrated for generic, not for edited |
| `Refitting_the_stored_grid_points_regenerates_the_stored_fit_and_its_check` | Refit from stored points | JSON equal to the stored table |
| `The_grid_has_128_points_and_every_stored_point_is_one_of_them` | Calibration plan | 4 x 8 x 4 points; every stored point in the plan |
| `Kappa_rises_with_strength_and_stays_below_80_percent_of_the_bound` (Theory: Br32, Br40, Br64, Hr56, Bf40, Hf38, Bv40, Hv56, Bl60, Qr40, Qr69) | Kappas S1..S5 across pixel sizes | In 1e-3..0.8 x max kappa; strictly increasing |
| `The_lookup_is_clamped_to_the_fitted_span_and_scales_with_the_image_loops` | Group kappa beyond span; loop counts; invalid args | Held outside span; halves with double loops; out-of-range args throw `ArgumentOutOfRangeException`; excluded points have a reason |
| `Outside_the_calibrated_pixels_the_fits_pixel_term_is_held_at_the_span` (Theory: Br40 0.25->0.4, Br64 0.25->0.4, Br32 1.02->1.0) | Pixel outside 0.4..1.0 | Table kappa equals fit at held pixel and differs from unheld; no limited note; PixelSize check flagged |
| `The_water_check_is_needed_outside_the_pixels_for_documented_kernel_deviations_and_other_admire_slices` | `CheckNeeded` for Br40/Br64/Br69/Bf59/Br59/Bl64 at various pixels and slice counts | None / KernelAndPixel / PixelSize / SubSlices flags as listed |
| `A_pixel_limited_kernel_takes_kappa_from_its_groups_limited_fit` | Br64 at 0.9 mm | Limited fit exists with Br64 1.0 point; table kappa equals limited-fit kappa; clamps to pixel and aim spans |
| `The_fit_recovers_a_function_in_its_basis` | Synthetic rows in the basis | Fit reproduces function; too few rows `ArgumentException`; bad form `InvalidDataException`; basis size 8 |
| `A_table_with_rising_targets_or_missing_coefficients_is_refused` | Corrupted tables | `InvalidDataException` for rising targets and short fit |
| `The_settings_take_kappa_from_the_table_times_the_water_check_scale` | Settings with scale/explicit kappa | Table kappa; x1.2; explicit kappa wins; clamped at max; plan prior weight formula |

### IrWaterCheckTests.cs

`Tests/Olympus.Simulation.Tests/IrWaterCheckTests.cs` · 99 lines

Default-tier tests of the iterative water check (`IrStrengthCalibration.WaterCheck`), its notes, stage-file round trip and per-slice count medians.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `StandInProbe` (nested `IIrNoiseProbe`) | Noise ratio 1/(1 + kappa/kappa0), counts trials | Asserts kappa in range; ratio value |
| `The_water_check_grows_its_bracket_until_it_holds_the_target_and_solves_twice_the_tables_kappa` | Probe needing twice the table kappa | Scale 2.0, solved kappa as needed, ratio within 0.002 of S3 target, table ratio above target, trials counted |
| `The_water_check_fails_only_at_the_kappa_bound_and_names_the_ratio_it_reached` | Bound 0.02, target 0.3 | Exception text "at the kappa bound 0.02 the ratio is still" and "S3's noise ratio 0.30"; a larger bound solves within 0.29..0.31 |
| `An_automatic_water_check_on_the_calibrated_unit_leaves_a_note_for_details` | `CheckNote` per flag combination | Null for None/Unit; the kernel and pixel / pixel size / slice thickness note strings |
| `The_water_checks_result_round_trips_through_the_stage_file_bit_exactly` | `StageResultFormat` write/read | Supported; read result equals original |
| `The_count_median_is_taken_per_output_slice` | Two slices of one sub-slice, variances 1 and 4 | Per-slice weights {1,1,0.5,1,1,0.5}; equals single-slice call; whole-stack differs (1); bad slice count throws |

### IterativeSliceIndependenceTests.cs

`Tests/Olympus.Simulation.Tests/IterativeSliceIndependenceTests.cs` · 64 lines

Default-tier test that each output slice of an iterative run is independent of other slices in the run.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `Run`, `MaxDifference` helpers | Acquisition request for method/slices/noise; max abs HU difference between two slices | Request / volume / double |
| `Each_slice_of_a_multi_slice_run_equals_that_slice_run_alone` (Theory: SafireStyle, AdmireStyle) | Run [0, 5] vs [0] and [5] alone, noisy (slice 0) and noise-free (slice 5) | Two slices; differences within 1e-6 HU |

### KernelCalibratorPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/KernelCalibratorPhysicsTests.cs` · 219 lines

Explicit physics tier for per-unit Siemens-style kernel calibration (`KernelCalibrator`): wire rho50, limited kernels, noise variance above 13.9 lp/cm, an independent edge measurement (`EdgeMtf`) and fine-noise NPS shift. Report to `%TEMP%/olympus-kernel-calibration-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `RecipeNamed`, `WithAperture`, `GeometryOf`, `SystemOf`, `EdgeSinogram`, `EdgeRho`, `Calibrated`, `WhiteNoiseNps` helpers | Recipe by name; unit with aperture; system MTF; projected edge; rho50/rho10 of an edge reconstruction; white-noise NPS of a window | Values (no assertions) |
| `Wire_rho50_is_within_one_percent_of_the_target_on_the_generic_unit` (Theory Explicit: Preview, Realistic) | Calibrated kernels on the generic unit | Wire rho50 within 1% of target (no failures) |
| `Limited_kernels_run_at_the_reached_target_on_the_generic_unit_and_a_1_2_mm_aperture` (Theory Explicit: Preview, Realistic) | Limited kernels, generic and 1.2 mm aperture | Run at reached target (no failures) |
| `Shipped_kernels_keep_at_most_5_percent_of_noise_variance_above_13_9_lp_per_cm_and_rho10_under_the_cap` (Explicit) | Family range ends, mid index, highest unlimited and next | Noise fraction above 13.9 lp/cm <= 5%; rho10 under cap (+1e-3 slack) |
| `Independent_projected_edge_of_sharp_kernels_is_within_3_percent_of_the_target` (Explicit) | Off-axis edge cylinder, calibrated filter | Edge rho50 within 3% of target |
| `Fine_noise_kernels_have_an_nps_mean_frequency_at_least_5_percent_above_regular_ones` (Explicit) | White-noise NPS per kernel | Fine-noise mean frequency >= 1.05 x regular |

### KernelCalibratorTests.cs

`Tests/Olympus.Simulation.Tests/KernelCalibratorTests.cs` · 275 lines

Default-tier tests of `KernelCalibrator` (analytic step, reachability, wire correction), the calibration cache key and the "calibrate kernel" pipeline stage, with an in-memory stage cache and tiny recipes.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Edit`, `WithAperture`, `Realistic`, `Request`, `Pipeline` helpers | Edited unit, system MTF, acquisition request, CPU-only pipeline with `InMemoryStageCache` | Values |
| `An_unlimited_kernel_reaches_its_target_analytically_with_a_modest_gain` | Analytic calibration of an unlimited kernel | Not limited, scale 1, reached rho50/rho10 = targets, peak gain 1..1.1, no notes; window 1 at DC, continuous at f_s, zero past the taper end |
| `Br69_is_limited_by_its_rho10_on_the_generic_unit_and_says_so_in_ascii` | Br69 on generic unit | Limited, scale < 1, reached = aim, scaled rho10 at the cap, exact note and sentence strings; Br64 unlimited |
| `A_1_2_mm_aperture_limits_sharp_kernels_by_the_gain_limit` | Br60 and Br40 on 1.2 mm aperture | Br60 limited with peak gain at the max, aim below target; Br40 unlimited |
| `The_calibration_key_follows_every_m_sys_parameter_and_not_mas_seed_or_reconstruction_settings` | Requests varying mAs, seed, matrix, FOV, kV, scan-mode letter, unit parameters | Key unchanged for mAs/seed/recon settings/scan letter; changes for every M_sys edit; null for FBP and OS-SART |
| `A_siemens_style_run_names_its_kernel_with_style_and_fingerprints_the_calibration` | Small Br40f run, Br69 run, generic kernel run | Names `Br40f-style`; fingerprint family, table version, calibrator version, key, wire rho50 within 10% of target, cutoff/gain; JSON has `reconKernel` and `calibrationKey`; limited image comment starts "Br69 limited to MTF50 "; generic family has no key |
| `The_calibrate_kernel_stage_shows_only_when_the_calibration_is_slow_and_a_cached_one_never` | Stage-name progress for slow vs cached | Stage absent for fast/cached; present before reconstruct when slow; other stages equal the standard list |
| `A_calibration_cached_for_another_scan_mode_fingerprints_the_requested_kernel` | Br40f cached then Br40s | Same calibration key; second names `Br40s-style` with its key text |
| `The_calibration_survives_the_stage_files_and_a_cached_reconstruction_does_not_redo_it` | Run through stage files; restored copy | Calibration stage present first, absent after; reconstruct cache hit; fingerprints equal; stage-file round trip equals state and window gain |
| `StretchedWire` helper | Stand-in wire reading analytic MTF stretched by a factor | Func producing `MtfCurve` |
| `A_correction_that_would_pass_a_limit_stops_at_it_and_makes_the_kernel_limited_everywhere` | Br64 with wire reading 5% low; Qr69; Br40 | Br64 limited with scale 1..1.01, rho10 and gain at limits, 2 wire measurements, note text; Qr69 keeps analytic scale/gain with 1 measurement; Br40 unlimited with scale 1.01..1.03 and wire within tolerance |
| `Small_apertures_calibrate_on_the_wire` (Theory: 0.1, 0.25) | Small aperture unit | Not limited; wire rho50 within tolerance of aim |
| `A_kernel_whose_target_rho10_lies_beyond_a_coarse_units_nyquist_is_limited_with_the_reached_value` | 449 channels, no quarter offset, 0.3 mm aperture | Nyquist 4.3..4.4; limited; aim below target; scaled target at Nyquist <= stop level; note "Br40 limited to MTF50 x of 3.6 lp/cm" |

### KernelCatalogueTests.cs

`Tests/Olympus.Simulation.Tests/KernelCatalogueTests.cs` · 79 lines

Fast tests of the unit's kernel family lists (`CtKernelFamilies`) and `KernelCatalogue` name resolution.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `WithKernels` helper | Generic unit with a kernel list | Unit |
| `The_generic_unit_lists_its_generic_kernels_and_siemens_style_families` | Generic unit's catalogue | Generic list Standard/Bone/Hann/SheppLogan/RamLak; families Br/Bf/Bv/Bl/Hr/Hf/Hv/Qr equal the offered ones; JSON round trip identical |
| `Names_resolve_to_the_kernel_a_request_takes` (Theory: Standard, bone, Br40f, Br40f-style, Hr56, B30f -> Br38f-style) | Name -> stored name | Stored name equals; catalogue offers it |
| `Kernels_olympus_cannot_make_are_refused_with_the_reason` (Theory: Hc40 "not modelled yet", Tr20f "topogram", Xr40 "position 1") | Unsupported name | `TryResolve` null with reason; `Resolve` throws `ArgumentException` |
| `A_unit_offers_only_what_it_lists_and_a_unit_without_lists_offers_everything` | Unit listing only Br/Bl | Hr40 and Bone refused with message; Bl60 offered; unlisted unit offers all; JSON omits `kernels` |
| `Lists_naming_unknown_kernels_or_repeating_one_are_invalid` | Bad lists (unknown, duplicate, empty) | `InvalidDataException` each |

### KernelNameTests.cs

`Tests/Olympus.Simulation.Tests/KernelNameTests.cs` · 167 lines

Fast tests of Siemens-style kernel names, decode fixtures (`Fixtures/kernel-names.json`) and the resolution index to rho50 mapping.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Fixture`, `Text`, `AssertClose` helpers | Load fixture json; nullable string property; 0.5% relative comparer | Values |
| `Fixture_names_give_their_pinned_kernel_and_decode_line` | Every fixture name | At least 30 names; all decode lines/kernels match (no failures) |
| `Bad_names_fail_at_their_pinned_position_with_a_message` | Bad-name fixtures | At least 10; error position and message match; not offered |
| `The_users_ten_names_parse_and_all_but_Hp38s_and_Tr20f_are_offered` | Ten user names | All in fixture, valid, text round-trips; offered unless Hp38s/Tr20f |
| `Index_to_rho50_reproduces_the_VB20_table_at_its_entries` | Resolution index table | 23 entries; index 40 = 4.0 lp/cm exactly; entries match |
| `Index_to_nominal_rho50_matches_the_addendum` (Theory: 32/2.89, 36/3.37, 38/3.66, 40/4.00, 44/4.66, 48/5.50, 56/7.50, 60/8.50, 64/10.0, 69/12.3) | Nominal rho50 by index | Within 0.5% |
| `Target_rho50_is_eta_times_the_table_as_in_the_addendum` (Theory: Br38 3.31, Br40 3.57, Br48 4.63, Br56 5.93, Br60 6.50, Br64 7.40, Br69 8.68) | Target rho50 | Within 0.5% |
| `Head_vascular_and_low_index_targets_follow_their_factors` | Br40/Qr40/Hr60/Br60/Hr38/Br38, index 10 | Qr uses body eta; Hr60 > Br60; Hr38 = Br38; eta capped at 1 so low index target = table |
| `The_built_in_table_loads_with_thirteen_older_names_that_map_to_offered_kernels` | Built-in table | Key `siemens-style@1`; 13 older names all offered; B30 -> Br38, B60 -> Br56, B70 -> null |
| `Names_are_normalised_and_round_trip_through_their_text` | " bR40F-Style ", Hv36s | Normalised text; parsed fields; round trip equals; scan-mode meaning "fast: no flying focal spot"; unknown letter null |
| `Of_and_the_constructor_refuse_bad_names_naming_the_problem` | Bad names | Message names "position 2"; `FormatException` for unmapped B70f; constructor `ArgumentOutOfRangeException` for Qf40, index 100, scan mode 'F' |

### KernelScatterTests.cs

`Tests/Olympus.Simulation.Tests/KernelScatterTests.cs` · 94 lines

Fast tests of the kernel scatter table (tiny: 4 rows, 16 channel bins), its directory cache (GUID temp folder) and scatter correction.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Kernel_table_round_trips_through_the_directory_cache` | Generate table, store in `olympus-kernel-test-<guid>` directory | Missing key null; read-back bins, kernel values and water-equivalent thickness equal |
| `Kernels_are_positive_and_grow_with_thickness_and_air_gives_no_scatter` | Table kernels at various thickness/offsets; air view | Zero for zero thickness; positive and growing with thickness; falls off axis; air view estimate zero; water-equivalent thickness 0 and 100..250 mm |
| `Correction_off_is_identity_and_on_stays_finite` | Sinogram corrected with scatter off/on, huge estimate | Off identical; on finite and raises the projection; clamp keeps intensity >= 1% (added < 1, log 2 bound) |
| `Kernel_key_holds_every_setting_that_changes_the_table` | Spec variations incl. thread count | All changed settings give distinct keys; thread count does not change key |

### MaterialsTests.cs

`Tests/Olympus.Simulation.Tests/MaterialsTests.cs` · 126 lines

Fast tests of phantom materials and `MaterialMixing` rules against hand calculations from XCOM tables.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Water_linear_attenuation_at_60_keV_matches_xcom` | Water at 60 keV | 0.2059 /cm within 1% |
| `Mixture_mass_attenuation_is_the_mass_weighted_sum` | Pure O, water, 50/50 H-O | 0.190732, 0.205872, 0.258383 cm2/g (2e-6) |
| `Linear_attenuation_is_mass_attenuation_times_density` | mu/rho 0.2 x 1.19; PMMA | 0.2380; PMMA linear = mass x 1.19 |
| `Electron_density_of_water_and_pmma` | Water and PMMA | 3.343e23 and 3.8653e23 e/cm3; relative 1.0 and 1.15631 |
| `Mr_partial_volume_sums_signals` | Fractions with signals | 170 and 2.0; fractions not summing to 1 throw `ArgumentException` |
| `Mixture_relaxation_averages_rates_not_times` | Mixed T1/T2 | 181.818 ms and 800 ms; zero time throws `ArgumentOutOfRangeException` |
| `Speed_of_sound_along_a_path_adds_travel_times` | Two mixes | 1493.6455 and 1759.0146 m/s |
| `Missing_properties_are_listed_never_guessed` | Water and partial materials per modality | X-ray none missing; MR T1/T2; ultrasound three props; partial T2 only |
| `Built_in_materials_are_complete_and_cited` | All built-ins | 11 materials, unique keys; fractions sum to 1; density source = composition source; shipped source; positive attenuation; polyethylene 0.94 with ESTAR source; find by key; cortical bone relative density > 1.6 |
| `A_composition_that_does_not_sum_to_one_is_rejected` | Bad fractions | `ArgumentException` x2, `ArgumentOutOfRangeException` |

### MonteCarloScatterPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/MonteCarloScatterPhysicsTests.cs` · 127 lines

Explicit physics checks of the Monte Carlo scatter (IAEA Table 6.1 SPR, thin-slab single scatter integral, uncollided tally). Appends to `%TEMP%/olympus-mc-scatter-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Log`, `SingleScatterIntegral` helpers | Report line; midpoint-rule single-scatter integral | Value |
| `Iaea_table_6_1_spr_matches_within_15_percent` | `ScatterTestProblems.Iaea` rings 0/5/10 cm | SPR within 15% of table (no failures) |
| `Uncollided_tally_matches_analytic_primary_within_1_percent` | Uncollided tally | Ratio 0.99..1.01 |
| `Thin_slab_single_scatter_matches_numerical_integral_within_1_percent` | 10 mm water slab, points x = 0, 10, 20, 40, 80 mm | Within 1% (no failures) |

### MonteCarloScatterTests.cs

`Tests/Olympus.Simulation.Tests/MonteCarloScatterTests.cs` · 148 lines

Fast tests of scattering-factor tables, transport samplers and the Monte Carlo scatter engine (uses `ScatterTestProblems.Iaea`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Scattering_factor_tables_load_with_hubbell_limits` | Shipped tables | 98 elements, Hubbell/xraylib source; F(Z, 0) = Z, S(Z, large) = Z; decreasing; source shipped |
| `Samplers_reproduce_the_angular_densities` (Theory: 30, 70 keV) | Coherent and incoherent angle samplers | Normalisations 1 (3 dp); sampled means match densities (2 dp) |
| `Tallies_are_bit_identical_across_thread_counts` | 1 vs many threads | Scatter, uncollided and collisions equal; different seed differs |
| `Random_bin_subset_is_unbiased` | All bins vs k = 4 forced bins | Means within 4 sigma |
| `Cancellation_stops_a_run_within_two_seconds` | Cancel from a dedicated thread after `Thread.Sleep(300)` | `OperationCanceledException`; stops < 2 s after cancel |
| `Adaptive_sigma_follows_the_history_rule` | `AdaptiveSigmaBins` at 6e5, 1e7, 1e8 | 2.0, 0, 0; monotone intermediate; Gaussian of flat map stays flat |
| `Transport_grid_from_phantom_keeps_material_mass` | Phantom -> grid | Material mass within 0.2% |
| `Ratio_smoothing_keeps_the_shape_and_each_axis_has_its_own_sigma` | Ratio Gaussian vs plain, per-axis sigmas | Ratio smoothing keeps shape ratio; constant shape equals plain; plain fills dip; sigma along channels only leaves row profile; across rows smooths; equal sigmas equal single sigma |

### MtfTests.cs

`Tests/Olympus.Simulation.Tests/MtfTests.cs` · 222 lines

Fast tests of the wire MTF, rod circular-edge TTF (`Mtf`), Bessel J1 and `MtfCurve` on analytic Gaussian-blurred images. Also hosts `GaussianSpot`, `RodImage` helpers (internal, used elsewhere) and the `WhiteNoise` class.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `GaussianMtf`, `GaussianSpot`, `RodImage`, `BlurredDisc`, `I0e`, `Phi` helpers | Analytic MTF; sampled Gaussian PSF; exact blurred-rod image; special functions | Values |
| `Wire_mtf_of_a_gaussian_psf_is_within_0_01_to_15_lp_per_cm` (Theory: sigma 0.2/bg 0, 0.35/40, 0.5/-1000) | Wire image | Worst |MTF - analytic| <= tolerance; MTF(0) = 1; rho50 within 1% |
| `Wire_size_correction_divides_by_the_wire_disc_transfer` | Raw vs corrected MTF | Corrected = raw / jinc(pi d f) (9 dp) |
| `Bessel_j1_matches_tabulated_values` (Theory: 1, 2, 3, 5, 10, -2) | `BesselJ1.Of` | Tabulated values (6 dp) |
| `Rod_edge_ttf_matches_the_wire_mtf_within_3_percent_on_noise_free_data` (Theory: 0.35/25, 0.5/25, 0.5/6) | Blurred rod | TTF within 3% of wire and analytic; overshoot/undershoot <= 0.002 |
| `Rod_edge_overshoot_matches_a_sharpening_psf` | Edge-enhancing PSF with analytic edge response | Oracle overshoot 0.05..0.5; measured over/undershoot within 0.01 of oracle |
| `Rod_edge_ensemble_of_noisy_images_approaches_the_noise_free_ttf` | 16 noisy realisations (SD 10) via `WhiteNoise.Image` | Ensemble TTF within 0.03 of noise-free up to 6 lp/cm |
| `Mtf_curve_interpolates_and_finds_levels` | Piecewise curve | Interpolated values; `FrequencyAt(0.5)` 3.5; NaN if never reached; duplicate frequencies throw |
| `WhiteNoise.Image(seed, stream, count, sd)` | Box-Muller on Philox streams | N(0, sd^2) samples |

### NoisePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/NoisePhysicsTests.cs` · 123 lines

Explicit physics test of image noise on ACR module 3 through the full pipeline (Realistic geometry, quadrature spectrum, scatter off). Report `%TEMP%/olympus-noise-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `NoiseImage`, `Sd` helpers | Acquisition request; noisy minus noise-free image; lattice-ROI SD | Request / image / (SD, pixels per slice) |
| `Noise_scales_with_mas_and_slice_thickness_and_is_reported_against_the_users_scans` | SD at 50-400 mAs and 1.25-10 mm (electronic noise off); absolute SD and kV ratios (electronic noise on, reported) | SD scales as 1/sqrt(mAs) and 1/sqrt(slice) within 3%; at least 2200 lattice pixels (no failures) |

### NoiseVarianceMapPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/NoiseVarianceMapPhysicsTests.cs` · 118 lines

Explicit physics test of the noise variance map against 64 seeded realisations of the generic unit (FBP Standard, 256 pixels).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Hu`, `RoiPixels`, `MapSd`, `EmpiricalSd` helpers | mu SD to HU; ROI pixel indices; SD from map; empirical SD and SE | Values |
| `Map_sd_is_within_four_standard_errors_of_64_realisations` | ROIs: centre, off-centre, insert, air on a 200 mm cylinder with a 30 mm insert | Each ROI >= 300 pixels; map SD within 4 SE of empirical SD; covariance-off SDs reported |

### NoiseVarianceMapTests.cs

`Tests/Olympus.Simulation.Tests/NoiseVarianceMapTests.cs` · 165 lines

Fast tests that the noise variance map equals the exact per-ray propagation through rebinning, filter and backprojection, on a coarse 128-channel fan.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Coarse`, `RandomSinogram`, `ExactVariance` helpers; `RebinCases`, `ExactCases` member data | Coarse geometry; random sinogram; per-pixel oracle sum over fan rays | Geometry / data / value |
| `Rebin_weights_reproduce_the_rebinner` (Theory MemberData `RebinCases`: views, quarterOffset, unit) | `RebinWeights` vs rebinner on unit-weight data | Bins, views, bin spacing, first angle equal; max weight difference < 2e-6 |
| `Map_equals_the_exact_sum_over_fan_rays` (Theory MemberData `ExactCases`: views, quarterOffset, centre) | Map vs oracle per pixel | Within 1e-5 relative |
| `Dropping_the_covariances_moves_the_map` | Maps with rebinning/interpolation covariance off | Means differ by > 5% (no rebin covariance) and > 1% (no interpolation covariance) |
| `Map_is_the_same_for_any_thread_count_and_per_slice` | Maps at 1 and many threads, two slices | Equal; slices differ; all values > 0 |
| `Fan_variance_is_one_over_quanta_plus_the_electronic_term` | Fan variance formula; 4000-seed Monte Carlo | Equals 1/quanta + 16/signal^2; empirical/formula 0.92..1.08 |

### NpsTests.cs

`Tests/Olympus.Simulation.Tests/NpsTests.cs` · 122 lines

Fast tests of the 2D NPS tools (`Nps`) on seeded white noise (256 px, 64 px ROIs, 8 images, 0.5 mm, SD 10).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `WhiteNps`, `PixelVariance`, `RingFilter` helpers; shared `Noise` lazy images | NPS of white noise; sample variance; ring-filtered noise | Values |
| `Integral_of_the_nps_is_the_pixel_variance_within_1_percent` | White NPS | 128 ROIs; integral within 1% of pixel variance |
| `Every_radial_bin_of_white_noise_is_flat_within_4_over_root_n` | Radial average | N/2 rings; each ring within 4/sqrt(n) of flat |
| `Integral_to_the_nyquist_circle_is_pi_over_4_and_the_mean_frequency_is_half_the_nyquist` | Nyquist 10 lp/cm | Nyquist 10; integral ratio pi/4 (0.01); fraction above 1 - pi/4; mean = Nyquist/2 (0.1) |
| `Peak_of_ring_filtered_noise_is_at_the_ring` | Ring filter at rho0 | Peak within half a step; mean within 0.5 lp/cm |
| `Noise_only_difference_removes_the_structure_and_keeps_the_variance` | Image minus structure | Variance SD^2 (2%), mean 0 (0.2) |
| `Rois_that_do_not_fit_are_rejected` | Tiles; ROI at edge; non-dividing size | 16 tiles; `ArgumentException`; `ArgumentOutOfRangeException` |

### NumericsTests.cs

`Tests/Olympus.Simulation.Tests/NumericsTests.cs` · 145 lines

Fast tests of the FFT and interpolation utilities. The file defines two classes, `FftTests` and `InterpTests` (no `NumericsTests` class).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `NaiveDft` helper (FftTests) | O(n^2) reference DFT | Re/Im arrays |
| `Transform_MatchesNaiveDft` (Theory: n = 8, 16, 64, 256, 1024, 4096) | Random complex input, forward and inverse | Max error <= 1e-9 |
| `Transform_RoundTripRestoresInput` | Forward then inverse | Input restored (12 dp), imaginary 0 |
| `RealHelpers_GiveConjugateSymmetricSpectrumAndRoundTrip` | Real FFT of 64 samples | Conjugate symmetry; round trip |
| `Transform_RejectsNonPowerOfTwo` (Theory: 0, 3, 12, 1000) | Bad length | Exception message contains "power of two" |
| `Linear_HandValues` (InterpTests Theory: 0.5->5, 2->20, 1->10, -4->0, 9->30) | Linear interpolation incl. clamping | Expected values |
| `Linear_SinglePointAndBadInput` | Single point; empty; mismatched; NaN | 7.0; `ArgumentException` x2; `ArgumentOutOfRangeException` |
| `LogLog_ReproducesPowerLawExactly` | Power-law data | Exact values at 3, 30, 10 |
| `LogLog_ClampsAndFallsBackToLinearForNonPositiveValues` | Out-of-range x; zero y; zero x | Clamped ends 1 and 10; linear segment 0.5; zero x throws `ArgumentException` |

### OlderKernelMappingTests.cs

`Tests/Olympus.Simulation.Tests/OlderKernelMappingTests.cs` · 116 lines

Fast tests of the older-name to Siemens-style kernel mapping in `siemens-style.json`, driven by `Fixtures/simulation/real-kernel-targets.json`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Targets`, `Va40Rho10Bands`, `NominalRho10`, `Mapped` helpers (internal, reused by other tests) | Fixture json; VA40 bands; nominal rho10 of a kernel; older name -> `KernelName` | Documents / dictionary / value |
| `Older_kernels_with_a_va40_band_map_to_the_index_closest_to_the_band_centre` | Rule-picked kernels B20, B30, B40, B50, H30, H40 | Mapped index is closest to band centre (no failures) |
| `Every_rule_mapped_older_kernel_with_a_band_has_its_nominal_rho10_inside_it` | Mapped kernels with bands | Nominal rho10 inside band (no failures) |
| `Finer_noise_dual_energy_and_high_contrast_kernels_take_their_twins_index_clamped_into_the_family_range` | B41, H31, H41, D30, B80 | Family and clamped twin index; offered; 5 kernels; H41 -> Hf40, B80 -> Bv41 |
| `B60_is_mapped_by_measurement_to_the_index_the_dkfz_check_was_swept_for` | B60 | Maps to Br56 |
| `Every_older_name_maps_inside_its_family_range_so_the_decode_line_shows_no_range_warning` | All older names | No parse warning |

### OsimTests.cs

`Tests/Olympus.Simulation.Tests/OsimTests.cs` · 180 lines

Fast tests of the `.osim` sinogram file format (`OsimFormat`, `OsimData`, CRC32, caps and refusals) using in-memory streams.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Sample`, `Bytes`, `Refused`, `Craft`, `NonSeekable` helpers | Sample data; serialise; expected `OsimFormatException`; handcrafted header with checksums; non-seekable stream | Values |
| `A_sinogram_round_trips_through_a_file_in_its_own_row_view_channel_order` | 4 x 3 x 5 sinogram | Dimensions, flat order preserved (copy not same instance), row z, element [2,1,3] = 213; wrong row count throws |
| `Crc32_matches_the_standard_check_value` | "123456789" | 0xCBF43926 |
| `Round_trip_keeps_dimensions_metadata_and_every_sample` | 3 x 2 x 4 with metadata | All equal |
| `Round_trip_works_on_a_stream_that_cannot_seek_and_across_chunks` | Big sinogram, non-seekable | Equal |
| `Truncated_file_is_refused` | File cut by 5 bytes / to 20 bytes, seekable and not | Message contains "truncated" |
| `Wrong_magic_is_refused` | Altered magic | "not a .osim" |
| `Newer_version_is_refused_with_an_update_hint` | Version 2 | Message has "version 2" and "Update" |
| `Bad_header_crc_is_refused` / `Bad_metadata_crc_is_refused` | Corrupted CRC | "header checksum" / "metadata checksum" |
| `Dimensions_outside_the_caps_are_refused_before_any_allocation` (Theory: metadata 0 views 1.., 200001 views, 4097 rows, 16385 channels, all max) | Crafted headers | Message contains "outside" |
| `Payload_over_the_size_cap_is_refused_even_when_each_dimension_is_allowed` | 100000 x 1000 x 1000 | "limit" |
| `Metadata_over_the_cap_is_refused` | Huge metadata length | "metadata length" |
| `Declared_payload_that_disagrees_with_the_dimensions_is_refused` | Payload length mismatch | "does not match" |
| `Declared_length_that_the_file_does_not_hold_is_refused_for_both_directions` | 10-byte and 20-byte body for 16 declared | "truncated" / "longer" (seekable and non-seekable) |
| `Writer_refuses_a_sinogram_that_does_not_match_its_dimensions` | Mismatched data | Message contains "declared" |

### OsSartGpuTests.cs

`Tests/Olympus.Simulation.Tests/OsSartGpuTests.cs` · 221 lines

Explicit GPU-tier tests of the GPU Joseph projector pair and OS-SART against CPU twins, plus one default-tier pure test of the slab sizing rule. Appends to `%TEMP%/olympus-gpu-report.txt` through `GpuTestDevice`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Parallel`, `MaxDifference`, `HuDifference`, `F` helpers | One 70 keV slice rebinned to parallel; max abs difference; RMS/max HU inside 95 mm | Values |
| `Gpu_joseph_pair_matches_the_CPU_within_1e_4_of_the_largest_value` (Explicit) | Forward and transpose on GPU vs CPU | GPU available; forward and back errors <= 1e-4 of largest values |
| `Gpu_and_CPU_joseph_speed_on_8_slices` (Explicit) | 8 slices of reference geometry | GPU available (timing report) |
| `Gpu_os_sart_matches_the_CPU_within_1_HU_RMS_after_10_iterations` (Theory Explicit: tv false, true) | 10 iterations plain and with TV + clamp | GPU available; RMS <= 1 HU (no failures) |
| `Gpu_os_sart_on_several_slices_in_several_slabs_matches_the_CPU_slice_by_slice` (Explicit) | Several slices, slabs sized by time | GPU available; more than one slab; slab sizes sum to slices; per-slice match; longest submit < 50 ms x growth |
| `The_next_slab_fits_the_target_submit_time` (Theory: (1, 3 ms, 64)->4, (4, 60, 64)->2, (8, 500, 64)->1, (16, 1, 20)->20) | `OsSartGpu.NextSlab` | Expected slab size (fast, pure) |
| `Gpu_and_CPU_os_sart_speed_on_8_slices` (Explicit) | 8 slices | GPU available (timing report) |

### OsSartPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/OsSartPhysicsTests.cs` · 140 lines

Explicit acceptance of OS-SART: monoenergetic ACR inserts (within 1 HU, residual falling) and noise/resolution against FBP Standard. Reports `%TEMP%/olympus-ossart-acr-report.txt`, `-noise-report.txt`, `olympus-ossart-tv-vs-fbp.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `F`, `RoiSd`, `Method` record, `Evaluate`, `Setup` helpers | Formatting; ROI SD; method evaluation (noisy SD plus edge MTF at high and 30 HU contrast); shared pipeline and edge sinograms | Values |
| `Acr_inserts_reconstruct_to_their_monoenergetic_hu_and_the_residual_falls` | ACR 70 keV, OS-SART TV off | Insert ROIs within 1 HU; residual falls each iteration (no failures) |
| `Report_noise_and_resolution_by_method` | FBP, OS-SART with and without TV | Report only |
| `Os_sart_with_tv_has_lower_noise_than_fbp_standard_at_matched_resolution` | TV vs FBP, same noise | TV MTF50 >= 95% of FBP's; TV SD < FBP SD |

### OsSartTests.cs

`Tests/Olympus.Simulation.Tests/OsSartTests.cs` · 177 lines

Fast tests of the Joseph projector pair and OS-SART on a small closed-form disc, plus `StatsExtensions.Variance` (internal population-variance helper).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Layout`, `Analytic`, `SubsetOrderSorted`, `SmallDisc` helpers | Parallel layout; analytic disc sinogram; sorted subset order; small disc problem | Values |
| `Forward_and_back_projection_are_exact_transposes` (Theory: 48/64/1.0/0.7, 37/90/0.5/1.3) | Random x and y | <Ax,y> = <x,A'y> within 1e-6 relative; non-zero norms |
| `Forward_projection_of_a_uniform_image_is_the_chord_length` | Uniform image | Central bin 64 mm chord; edge 0 |
| `Subset_order_is_a_permutation_with_distant_neighbours` | `OsSart.SubsetOrder(n)` | Permutation of 0..n-1; consecutive entries differ by >= 3 |
| `A_disc_is_recovered_and_the_residual_falls_every_iteration` | Small disc, TV off | 9 residuals; final < 10% of first; disc ROI within 3% of mu; background ROI within 3% of 0 |
| `The_result_does_not_depend_on_the_thread_count` | 1 vs many threads | Bit-identical |
| `Total_variation_smooths_noise_but_keeps_a_step` | Noisy step image with TV | SD < 70% of before; step 0.0198..0.0202 |
| `Progress_never_decreases_and_cancellation_stops_the_run` | Progress sink, cancelled token | Progress reported ending at 1.0; cancellation throws |
| `Invalid_settings_are_rejected` | Bad settings values | `ArgumentOutOfRangeException` each |
| `The_pipeline_runs_os_sart_and_labels_the_volume` | Pipeline with FBP vs OS-SART | Methods "FBP" / "OS-SART"; kernel ""; last stage cache keys differ; water within 20 HU; acrylic within 20 HU of reference |

### ParallelJosephProjectorPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/ParallelJosephProjectorPhysicsTests.cs` · 98 lines

Explicit physics test: `ParallelJosephProjector` of a pixelated disc vs analytic chord sinogram. Appends to `%TEMP%/olympus-joseph-disc-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `PixelatedDisc` helpers | Area-fraction pixelated disc (16 x 16 sub-samples near the edge) | Pixel mu array |
| `Joseph_projection_of_a_pixelated_disc_matches_the_analytic_chord_sinogram` (Theory Explicit: 256/0.5/7.3/-4.1/45/180/400/0.35/0.0; 256/0.5/-12.5/9.1/38/97/260/0.6/0.37; 512/0.25/3.1/2.2/50/240/640/0.25/0.11) | Disc at offset, views, bins, bin spacing, phase | Many lines checked (> 10 x views); worst relative and near-edge errors <= 0.5%; outside lines exactly 0 |

### PhantomModelTests.cs

`Tests/Olympus.Simulation.Tests/PhantomModelTests.cs` · 209 lines

Fast tests of the synthetic phantom model: JSON round trip and schema guard, registries, material library resolution and placement transforms.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Json_round_trip_preserves_every_region_and_value` | Built-in phantom written and read | Key, version, name, description, world material, module names and regions equal; rewrite identical |
| `Json_uses_camel_case_and_an_explicit_solid_discriminator` | JSON text | Contains `schemaVersion` 1, `type` cylinder/box/sphere, `isGenerated`; no CR characters |
| `Csg_specs_round_trip_and_build` | Difference/union/rotated box specs | Region equal after round trip; solid contains shell and rotated-box points, not the hole |
| `A_newer_schema_version_is_refused_naming_both_versions` | Phantom and unit json with schema 7 / 2 | Messages name both versions |
| `Malformed_files_give_a_clear_error` | Missing fields, unknown solid, bad value | `InvalidDataException`; message names the offending field |
| `Registry_loads_the_built_ins_by_key` | water-200 phantom and generic unit | Cylinder dimensions, materials, world material, latest lookup; unit modality, technique, detector, geometry, filtration, source, bowties (body 3.5/14/320/60, head 2/4.5/160), unknown bowtie throws; scan field about 499.7 mm; unit JSON round trip |
| `Unknown_registry_keys_name_the_key` | Missing key, version, no version suffix | Message names `no-such-phantom@1`; `KeyNotFoundException` x2; `ArgumentException` |
| `Registry_keeps_several_versions_of_a_key` | Two versions, duplicate | Versions {1,2}; get/latest instances; duplicate registration throws `InvalidDataException` |
| `Material_keys_resolve_against_the_library` | Library lookup, override, unknown | Built-in and CT materials resolved; custom water overrides; messages name `unobtainium` and region `m/x` |
| `Placement_transform_offsets_rotates_and_flips` | HFS default and rotated/offset, FFS | HFS flips y; offset/rotation values; FFS same patient-frame coordinates |
| `Head_first_supine_puts_the_upper_inserts_anterior_in_the_scanner_frame` | ACR module 1 raster | Bone at (+x, -y), polyethylene at (-x, -y); label at (44.3, -44.3) is bone mimic |
| `Feet_first_supine_gives_the_same_patient_frame_image_as_head_first` | FFS placement | Bone still (+x, -y); label unchanged; module 4 stays +z (point (0,0,120) unchanged) |

### Phase5EfficiencyPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/Phase5EfficiencyPhysicsTests.cs` · 176 lines

Partial of the explicit `Phase5ValidationPhysicsTests`: Step 5.6 efficiency measures (spectral quadrature, basis lookup, z-invariant rows, coarse transport grid) with gates and timings, appended to `%TEMP%/olympus-phase5-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `UnitGrid`, `Seconds` helpers | Anti-scatter grid of the unit; stopwatch of an action | Grid / seconds |
| `Spectral_quadrature_in_realistic_meets_its_gate_and_the_basis_lookup_bound_is_measured` (Explicit) | Noise-free scatter-free reconstruction with quadrature vs 1 keV sum at 80/120/140 kV | ACR insert means within 0.5 HU (no failures); timings reported |
| `Basis_lookup_meets_its_gate_and_falls_back_for_k_edges` (Explicit) | Lookup vs exact sum; tungsten carbide and iodinated water | Within 1 HU (no failures); the lookup run is non-null |
| `Z_invariant_rows_save_primary_time` (Explicit) | 32 slices row by row vs distinct cross-sections | Distinct rows fewer than slices (timing reported) |
| `Coarse_transport_grid_spr_is_within_3_percent_of_a_fine_grid` (Explicit) | 2 mm vs 1 mm grid, 4 views x 1 M histories | Worst SPR difference <= 3% |

### Phase5EfficiencyScatterTests.cs

`Tests/Olympus.Simulation.Tests/Phase5EfficiencyScatterTests.cs` · 139 lines

Partial of `Phase5ValidationPhysicsTests`: scatter efficiency measures (sparse coarse detector; correlated sampling).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Timed` helper | Runs a request on the shared pipeline | Volume and per-stage seconds |
| `Sparse_coarse_scatter_error_is_within_1_hu_of_a_dense_run` (Explicit) | 36 sparse views on 8 x 4 bins vs 72 views on 4 x 2 bins, equal counts per bin | Worst scatter-induced error difference <= 1 HU |
| `Correlated_sampling_is_measured_for_the_phase_8_a_b_studies` (Explicit) | Same-seed A/B (bone 10% denser) vs independent at 4N | Measurement only; asserts both noise values finite |

### Phase5NoiseDiagnosticTests.cs

`Tests/Olympus.Simulation.Tests/Phase5NoiseDiagnosticTests.cs` · 96 lines

Partial of `Phase5ValidationPhysicsTests`: two explicit diagnostics with no assertions (noise ratio SD(80 kV)/SD(120 kV) variants; Monte Carlo scatter noise-free structure).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Noise_ratio_diagnostics` (Explicit) | Module-3 centre ROI at 110 mAs for variants (scatter off, MC without correction, full, electronic off, old bowtie) | None (appends to the Phase 5 report) |
| `Scatter_noise_structure_diagnostics` (Explicit) | Stopping rule vs 1 M and 4 M histories per view | None (report) |

### Phase5ScatterErrorPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/Phase5ScatterErrorPhysicsTests.cs` · 55 lines

Partial of `Phase5ValidationPhysicsTests`: Monte Carlo smoothing error on ACR module 1 inserts vs a dense unsmoothed reference.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Realistic_scatter_error_on_every_insert_is_within_1_hu_of_a_dense_unsmoothed_reference` (Explicit) | Realistic recipe vs 4 M histories/view dense run, correction on (and off reported) | Every insert within 1 HU (no failures) |

### Phase5ScatterNoiseProxyTests.cs

`Tests/Olympus.Simulation.Tests/Phase5ScatterNoiseProxyTests.cs` · 65 lines

Partial of `Phase5ValidationPhysicsTests`: the stopping rule's noise proxy vs measured reconstructed scatter noise.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Noise_proxy_predicts_the_reconstructed_scatter_noise` (Explicit) | Two independent-seed runs at z = 90, 2 seed pairs, central 50 mm disc | Proxy/measured ratio within 0.8..1.25; structure below 0.25 HU (no failures) |

### Phase5ValidationHelpers.cs

`Tests/Olympus.Simulation.Tests/Phase5ValidationHelpers.cs` · 137 lines

Infrastructure partial of `Phase5ValidationPhysicsTests`: shared set-up and measurement helpers (also used by `SiemensKernelRealismPhysicsTests`): disk kernel-table cache `%TEMP%/olympus-scatter-kernels-p5`, one shared pipeline and stage cache for the class, report log to `%TEMP%/olympus-phase5-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Log`, `F`, `ReferenceRecipe` | Appends a report line; formats; noise-free scatter-free Realistic recipe | n/a |
| `Request(kv, slices, recipe, mAs, kernel, seed, ...)` (internal) | Acquisition request on the ACR phantom | Request |
| `Run(request[, out fingerprint])` (internal) | Runs on the shared pipeline | `CtImageVolume` |
| `Roi`, `DifferenceSd`, `Sample`, `X`, `Y`, `SliceAt`, `Centre` | ROI mean/SD (asserts > 1 pixel), SD of image difference, bilinear sample, coordinates, region centre | Values |
| `Inserts`, `AcrOffset`, `InsertMeans`, `Describe` | Module-1 inserts with ACR 2017 ranges; mean per insert | Table / dictionary |
| `Uniformity`, `Bars`, `Limiting`, `SliceWidth`, `RoseFactor` | ACR uniformity, bar visibility, limiting resolution, wire-ramp slice width | Values |

### Phase5ValidationPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/Phase5ValidationPhysicsTests.cs` · 271 lines

Main explicit Phase 5 acceptance on the ACR phantom with the Realistic recipe on the CPU (slices at z = 0/40/80/119, kVs 80-140, Adult Abdomen preset 120 kV 200 mAs). Writes `%TEMP%/olympus-phase5-report.txt` and reads the kernel tables in `olympus-scatter-kernels-p5`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `RingMean`, `Background`, `ReferenceJob(label, tables)` (internal) | Ring ROI mean; CNR background ROI; one timed run of the reference job (32 slices on a fresh stage cache) | Values / seconds |
| `Ct_numbers_at_120_kV_match_the_reference_and_the_acr_ranges_and_cupping_is_at_most_5_hu` (Explicit) | Reference, Realistic and uncorrected runs; logs kernel tables on disk | Inserts within tolerance of reference and inside ACR ranges; cupping <= 5 HU (no failures) |
| `Ct_numbers_and_noise_follow_the_spectrum_from_80_to_140_kV` (Explicit) | 80/100/120/140 kV with and without noise | Bone/acrylic kV change within 3% of the reference's; noise ratios vs user's scans (no failures) |
| `Low_contrast_rod_contrast_is_6_hu_on_noise_free_data_at_80_120_and_140_kV` (Explicit) | Module-2 rods noise-free | Rod contrast about 6 HU (no failures) |
| `Adult_abdomen_preset_passes_the_acr_checks_a_good_scanner_passes` (Explicit) | Preset: CNR, uniformity, resolution (Rose criterion), BBs, slice width | All ACR checks pass (no failures) |

### Phase5ValidationPhysicsTests.Gpu.cs

`Tests/Olympus.Simulation.Tests/Phase5ValidationPhysicsTests.Gpu.cs` · 42 lines

Partial: the Realistic ACR study with GPU operators.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Realistic_acr_study_with_gpu_transport_meets_the_phase_5_targets` (Explicit) | GPU operators incl. MC transport vs CPU noise-free scatter-free reference | GPU available; scatter stage backend "Gpu"; inserts within +-3 HU (water-like) / +-15 HU (bone) and inside ACR 2017 ranges; cupping <= 5 HU (no failures) |

### PhiloxTests.cs

`Tests/Olympus.Simulation.Tests/PhiloxTests.cs` · 120 lines

Fast tests of the Philox4x32-10 counter-based generator (`Philox4x32`, `PhiloxStream`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Block_MatchesRandom123KnownAnswers` (Theory: three Random123 kat vectors: zeros, all ones, pi digits) | Counter and key | Block equals the known answer |
| `MulHiLo16_EqualsBigMul_ForEdgeCasesAndRandomValues` / `AssertMul` | Edge and random 32-bit pairs | Hi/lo halves equal the 64-bit product |
| `UnitConversions_StayInHalfOpenRangeZeroToOne` | `ToUnitFloat/ToUnitDouble` at 0 and max | > 0 at 0; exactly 1 at max (float, double, two-word double) |
| `Stream_IsDeterministicAndStreamsDiffer` | Two streams with the same and different ids | Same words repeat; different streams differ |
| `Stream_FirstWordsAreTheBlockWords` | Stream vs `Block` | First four words equal block words, then next block |
| `Purposes_with_the_same_seed_and_counters_draw_different_words` (Theory: seed 0, 7, 0x9E3779B97F4A7C15) | Each purpose domain | Distinct keys and words; transport stream equals its domain's stream and differs from dose; noise key differs from general key |
| `Stream_DoublesHaveUniformMean` | Many doubles | All in (epsilon, 1]; mean 0.495..0.505 |

### PipelineCorrectionTests.cs

`Tests/Olympus.Simulation.Tests/PipelineCorrectionTests.cs` · 123 lines

Fast tests of the production scatter correction (`CtAcquisitionPipeline.CorrectScatter`), the bone correction's full-object first pass and warm-run scatter fingerprints.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `ConstantKernels`, `TableOnlyTransport` helpers | Constant kernel table (value 1e-6, blank 1, amplitude 1.5); fake transport serving it | Table / transport |
| `Correct_scatter_subtracts_the_kernel_estimate_of_the_measured_transmission_per_row` | Per-view transmissions (0.95 edge + 0.1 scatter clamped; 0.5 elsewhere) | Corrected p = -ln(e^-p - s_v) for every row/view/channel (5 dp), clamped bins excluded |
| `Bone_insert_reads_within_2_hu_at_100_and_250_mm_display_fields` | Water cylinder with centre bone rod and two outside 100 mm field | Narrow minus wide field reading within +-2 HU |
| `A_warm_run_has_the_same_scatter_fingerprint_as_the_cold_run` | Cold then warm run on the same cache | Non-skipped warm stages all cache hits; kernel table key hash and amplitude (1.5) equal; rotation centres equal |

### PipelineIterativePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/PipelineIterativePhysicsTests.cs` · 101 lines

Explicit physics: S3 through the full pipeline on a 200 mm water cylinder (Br40, 0.7 mm pixels), with and without a table. Writes `%TEMP%/olympus-ir-pipeline-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `Variant` record, `Request`, `Ratio` helpers | Variant kernel/slice/field/recipe; noise ratio over two seeds (noisy minus noise-free) | Request / (ratio, plan) |
| `S3_through_the_pipeline_meets_its_target_with_the_water_check_on_a_unit_without_a_table` (Theory Explicit: Safire/unedited, Admire/unedited, Safire/edited 1.2 mm aperture) | Unit with or without table | Table calibrated only when unedited; ratio within S3 target +-0.05 |

### PipelineIterativePhysicsTests.Review.cs

`Tests/Olympus.Simulation.Tests/PipelineIterativePhysicsTests.Review.cs` · 146 lines

Partial of the explicit class: the 5B review checks through the pipeline. Defines `PipelineIterativeMemoryCollection` (non-parallel xUnit collection) so the memory test sees no other class's arrays.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `PipelineIterativeMemoryCollection` (collection definition, `Name`) | `[CollectionDefinition(DisableParallelization = true)]` | n/a |
| `AssertS3`, `Repeat` helpers | S3 target check +-tolerance; replicate a sinogram row | Assertion / sinogram |
| `Admire_style_at_another_slice_thickness_meets_s3_through_the_water_check` (Theory Explicit: 2.5 mm/2 sub-slices, 10 mm/8) | ADMIRE at other thickness | Sub-slice count; table calibrated; note "...for this slice thickness"; S3 within tolerance |
| `Safire_style_outside_the_tables_pixels_or_on_a_known_deviation_meets_s3_through_the_water_check` (Theory Explicit: Br40 64 mm, Br64 64 mm, Br64 102.4 mm) | Pixel/kernel outside table | Expected note; kappa scale != 1; S3 within tolerance |
| `With_monte_carlo_scatter_and_its_correction_safire_style_meets_s3` (Explicit) | Realistic scatter + correction | S3 within tolerance |
| `The_water_check_survives_the_stage_files_so_a_restart_does_not_repeat_it` (Explicit) | Stage-file-only cache, new seed | Check stage first run present, then absent; kappa scale and kappa equal |
| `A_40_slice_5_mm_admire_style_series_reconstructs_one_slice_at_a_time_in_bounded_memory` (Explicit, async) | 40 x 5 mm ADMIRE series with a 250 ms heap sampler (`Task.Delay`) | Output has slices x matrix^2 values; peak live heap <= 1.5 GB |

### PipelineIterativeTests.cs

`Tests/Olympus.Simulation.Tests/PipelineIterativeTests.cs` · 168 lines

Fast tests of the iterative methods in the pipeline on real CPU operators with a small recipe (200 mm water cylinder).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `Pipeline`, `Ct`, `Centre` helpers | Request per method; CPU-only pipeline with in-memory cache; central 60 mm mean/SD | Values |
| `Safire_style_names_its_method_kernel_and_plan_keeps_water_hu_and_lowers_the_noise` | SAFIRE-style vs FBP | Method "SAFIRE-style", kernel "Br40-style"; fingerprint plan fields (family, profile, strength 3, series description, table key, calibrated, kappa scale 1, loops, 64-char I-kernel key, pixel, noise basis); FBP has no iterative plan; mean within 1 HU; SD ratio 0.4..0.95 |
| `Admire_style_projects_sub_slices_and_returns_the_requested_slices` | ADMIRE-style | Method, 1 slice of 5 mm; 4 sub-slices, not preview 2D; 4 noise-free rows; one requested slice; mean within +-5 HU |
| `Admire_style_reconstructs_a_slice_beyond_the_phantom_as_air_instead_of_failing_the_run` | ADMIRE-style, every slice, slices at z 0 and 150 mm (the cylinder ends at 100 mm; A13-01) | 2 slices; water within +-5 HU; the air slice's mean -1010..-990 HU |
| `A_2d_recipe_runs_admire_style_on_the_safire_style_path_and_says_so` | 2D recipe with ADMIRE | Profile ADMIRE-style with 1 sub-slice and Preview2D true; one row |
| `A_generic_kernel_or_a_slice_that_is_not_whole_sub_slices_is_refused_with_the_reason` | Generic kernel; 1.3 mm slice | Messages "Siemens-style kernel" and "1.25 mm sub-slices" |
| `Progress_runs_per_loop_through_the_reconstruct_stage_and_cancel_stops_the_loops` | Progress fractions; cancel at 90% | Cancel throws; >= base image loops reports in (0.5, 1); no 1.0 report |
| `The_reconstruct_stage_says_which_loop_of_n_runs` (Theory: SafireStyle, AdmireStyle) | Loop reports | Non-empty; all loops report N; loop in 1..N, ends at N, all values seen, non-decreasing; FBP reports none |

### PipelineReconstructKeyTests.cs

`Tests/Olympus.Simulation.Tests/PipelineReconstructKeyTests.cs` · 77 lines

WP-11a (A11-01) on real CPU operators (200 mm water cylinder, small recipe, Br40, 5 mm): the reconstruct key of an iterative run with noise off holds the noise map's inputs, and every other reconstruct key is pinned to its pre-fix hash (re-pin only on a deliberate simulation-version bump).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `Pipeline`, `Ct`, `Reconstruct` helpers | Request per method, noise, mAs, seed and electronic noise; CPU-only pipeline with in-memory cache; stage 6 fingerprint | Values |
| `Every_reconstruct_key_outside_iterative_with_noise_off_is_unchanged` (Theory: FBP noise on/off, SAFIRE-style and ADMIRE-style noise on) | One run each | Stage 6 is "reconstruct"; its cache key equals the pinned hash |
| `An_iterative_run_with_noise_off_keys_its_reconstruction_on_mAs_and_electronic_noise_but_not_the_seed` (Theory: SafireStyle, AdmireStyle) | Noise off at 200 then 400 mAs, doubled electronic noise, another seed | mAs and electronic noise change the reconstruct key (no cache hit, different pixels; the noise key unchanged); the seed keeps it (hit, same volume) |

### PipelinePreviewTests.cs

`Tests/Olympus.Simulation.Tests/PipelinePreviewTests.cs` · 107 lines

Fast end-to-end test: a real Preview run (256 pixels) of the ACR phantom at 120 kV against reference-spectrum HU. Writes timings to `%TEMP%/olympus-preview-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Breakdown(ct)` helper | Second, JIT-warm pass of each primary-stage piece | Text for the report |
| `Preview_of_the_acr_phantom_gives_reference_spectrum_hu` | Cold run, then warm run with only mAs changed; module-1 inserts | Matrix 256 columns; each insert within +-15 HU of `CtNumberReference` (bone within 20 HU) (no failures) |

### PipelineScatterTests.cs

`Tests/Olympus.Simulation.Tests/PipelineScatterTests.cs` · 247 lines

Fast tests of the scatter stage wiring with fake operators: model switching, stage keys, fingerprint sigma/histories, intensity addition, correction toggle, rotation grouping, grid on/off and acceptance function, interpolation.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `FakeEstimate` (internal), `ZeroKernels` (internal), `FakeTransport`, `FakeProjector`, `Pipeline`, `Request`, `Run` helpers | Constant scatter-to-blank result (transmission 0.5, sigma 0.75, 12 345 histories); all-zero kernel table; recording fakes | Reused by `PipelineTests`, `PipelineCorrectionTests`, `GpuFallbackFingerprintTests` |
| `Preview_has_no_scatter_and_realistic_runs_monte_carlo_with_the_correction` | Recipe presets | Preview Off; Realistic MonteCarlo with correction enabled |
| `Off_skips_the_stage_and_kernel_and_monte_carlo_run_it_with_the_grid` | Runs with Off, Kernel, MonteCarlo | Off: stage skipped, no requests/tables; Kernel request has a table; MC request has no table but an acceptance and grid name; stage list; cache keys differ per model; primary key same |
| `Scatter_key_excludes_mAs_noise_kernel_and_reconstruction_and_the_seed_matters_only_for_monte_carlo` | Keys under varied requests | Unchanged by mAs/kernel/matrix/noise/correction; changes with seed (MC) and sparse views; kernel key ignores seed; correction toggle changes only the reconstruction key |
| `Grid_off_changes_the_primary_and_scatter_keys_and_passes_no_acceptance` | Unit without grid | No acceptance; grid "none"; primary and scatter keys differ |
| `Scatter_is_added_in_intensity_and_the_sigma_and_histories_reach_the_fingerprint` | Run with fake MC | measured = -ln(e^-p + 0.1); rotation centre 0, 4 views, sigma 0.75, histories 12 345; kernel table hash present; JSON has model and arrays |
| `Slices_are_grouped_into_rotations_that_fit_the_field` | Slice positions | Groups centred 0/40/80/120 with 8 rows each within +-17.5 mm; single slice one group |
| `Each_rotation_gets_its_own_phantom_placement_and_seed` | Two rotations | Two requests with different seeds, centres 0 and 60, 64 rows, 0.625 mm |
| `Grid_acceptance_passes_primary_at_the_open_fraction_and_stops_oblique_scatter` | Acceptance function by direction | Open fraction on focal ray; scatter transmission at 1 deg; zero at 5 deg; open fraction along septa; zero behind |
| `Interpolation_at_slice_positions_follows_the_coarse_rows` | Coarse rows centred at -20 + 2.5 (j + 1/2) | Values 0, 7.5, 15 at the expected rows, held beyond the field |

### PipelineTests.cs

`Tests/Olympus.Simulation.Tests/PipelineTests.cs` · 369 lines

Fast tests of the acquisition pipeline with fake operators: stage order, cache reuse, keys, fingerprint, progress and cancellation.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `Denser`, `Fakes` (nested `Fake`, `Projector`, `Transport`, `Detector`, `Noise`, `Backprojector`) | Logging fake operators; projector returns a closed-form 200 mm water-like disc; noise fake asserts consistent channels and positive mAs | Fakes (log call order) |
| `Stages_run_in_order_and_the_calibration_runs_once` | One run | Log order; stage names; 64 columns, 1 slice; centre value within +-5 HU |
| `The_result_carries_the_noise_free_projections_of_the_detector_stage` | Run, cache read | Result projections are the detector stage's mean signal; views equal |
| `The_result_carries_the_projections_of_the_stages_that_keep_nothing_on_disk_for_their_previews` | Stage projections dictionary | Keys noise/primary/scatter; same instances as cache; views equal |
| `Changing_only_mAs_reuses_the_primary_and_changing_only_the_kernel_reuses_everything_before_reconstruction` | Three runs | Log {noise, backproject}; cache hit flags per stage; kernel change only re-projects calibration; identical request returns same volume with no log |
| `Primary_key_ignores_mAs_noise_and_kernel_but_not_kV_or_placement` | Keys | Equal across mAs/kernel/seed; differ for kV and placement; 64 hex chars |
| `Slice_profile_defaults_to_the_detector_rows_the_slice_covers` | Thick slice, profile samples 1/8/auto | Projected rows 2..8; same key as 8 samples; 1 sample differs; preview 1, realistic null |
| `Calibration_and_bhc_keys_follow_the_resolved_materials` | Material library variants | Equal for fresh library; calibration key changes with water, bhc not; both change with world material |
| `Every_stage_key_carries_the_physics_data_version` | `PhysicsDataVersion` | Starts with physics version + ";xcom="; 64-hex xcom hash; contains "w-th12.csv="; computed once; stage key text includes it |
| `Changing_only_mAs_with_noise_off_reuses_the_reconstruction` | Noise off, kernel scatter | No calls; same reconstruct key; cache hit; same volume |
| `A_cached_reconstruction_reused_at_another_slice_thickness_carries_the_run_s_thickness` | Centre-row profile, scatter and noise off, 5 mm then 3 mm then 5 mm (A11-02) | Second run is a reconstruct cache hit with the same pixels and thickness 3; first and third say 5 |
| `Fingerprint_records_every_input_and_the_platform` | Fingerprint JSON | Stage 0 skipped; operator and placeholder flags; vector width; JSON fields seed, recipe, phantom, unit, bowtie, kv, mAs, orientation, matrix, os, architecture, library version; stage fields |
| `Progress_reports_each_stage_from_0_to_1_in_order` | Progress reports | Stage order, fraction 0..1 ending 1.0, primary at 0.5, non-decreasing |
| `Parallel_chunk_progress_never_steps_back` | Parallel chunk progress | 2000 reports, strictly increasing, last 1.0 |
| `Cancellation_stops_between_stages_and_inside_the_projector` | Cancel at stage; cancel after first chunk of `CpuForwardProjector` | Throws; "noise" not logged; reported fraction in (1e-6, 0.5) |
| `Compute_resolves_to_cpu_operators_without_a_gpu` | `ComputeResolver` CpuOnly and GpuRequired | CPU backends; real photon transport; GpuRequired throws `InvalidOperationException` |

### RasterTests.cs

`Tests/Olympus.Simulation.Tests/RasterTests.cs` · 138 lines

Fast tests of rasterising a synthetic phantom to a `VoxelGrid` with boundary fractions (mixed voxels, lazy slabs, density scale).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Single`, `Rasterise` helpers | One-region phantom; raster at spacing and half width | Phantom / grid |
| `Sphere_volume_is_within_half_a_percent` (Theory: spacing 2.0, 1.0, 0.5 mm) | Sphere | Label volume / exact in 0.995..1.005 |
| `Rotated_ellipsoid_volume_is_within_half_a_percent` (Theory: 2.0, 1.0, 0.5 mm) | Rotated ellipsoid | Volume ratio in range; world + ellipsoid volumes = grid volume |
| `Mixed_voxels_keep_at_most_four_pairs_that_sum_to_one` | Seven 0.25 mm slabs in one voxel column | Mixed voxels exist; label count 2..4; fractions sum to 1; some voxel keeps four |
| `Output_is_identical_across_runs_and_thread_counts` | Runs at different thread counts; lazy slab | Equal grids; slab labels equal the joined grid slice; same slab instance returned again |
| `Higher_priority_wins_and_ties_go_to_the_later_region` | Overlapping regions | "m/high" at origin; "m/tie" at x = 7; world label at x = 11 |
| `Density_scale_volume_follows_the_regions` | Region with density 2 | Has density scale; centre 2.0, corner 1.0; mass-like sum within 1e-6 |
| `Cancellation_stops_promptly` | Pre-cancelled token; cancel during a build | `OperationCanceledException` for Build/GetSlab; mid-build cancel returns within 3 s wall clock |

### RayCastSceneTests.cs

`Tests/Olympus.Simulation.Tests/RayCastSceneTests.cs` · 53 lines

Fast test that `RayCastScene.Of(compiled)` equals the test-side `GpuScenes` scene; one explicit SHA-256 probe of the CPU projector output.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `The_scene_of_a_compiled_phantom_equals_the_scene_built_from_its_definition` (Theory: water-200@1, acr-ct-464@1, ctdi-32@1, csg) | Compiled phantom scene vs `GpuScenes.Of` | Scene non-null; region counts equal; no first differing region; `SameAs` true |
| `Cpu_projector_output_hash_probe` (Explicit) | ACR 2 rows, 100 views, 3 x 3 sub-rays, 70 keV | Appends a timestamped SHA-256 line to `%TEMP%/olympus-projector-hash.txt` (no assertion) |
| `ProjectorHash(phantom)` helper | Projection hash | Hex string |

### ReconKernelTests.cs

`Tests/Olympus.Simulation.Tests/ReconKernelTests.cs` · 124 lines

Fast tests of the generic `IReconKernel` kernels, rebinner taps and aperture wiring.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `GenericNames` member data, `Ct` | Names of the five generic kernels | n/a |
| `The_five_generic_kernels_are_recon_kernels_with_their_window_and_their_old_key_text` | `FbpKernel.All` | Names order; each is a recon kernel and window; case-insensitive `ByName`; key texts "Standard:GeneralisedGaussian:3.642:2.322", "Bone:GeneralisedGaussian:8:4", "RamLak:RamLak:0:0"; `TryByName("Br40")` null |
| `Each_generic_kernel_as_a_recon_kernel_reconstructs_a_water_cylinder_to_mu_and_flat` (Theory MemberData: five names) | Water cylinder FBP | Centre within 0.5% of mu; ROI means spread <= 1 HU |
| `The_rebinner_reads_its_weights_from_the_exposed_taps` | `FanToParallelRebinning.Taps` | Bin spacing half pitch; 30 views; tap starts length bins + 1; weights per bin sum to 1; taps reproduce rebinned data (float exact) |
| `Quanta_scale_with_the_aperture_fill_factor_and_never_above_the_pitch` | Aperture 0.5 / 2.0 x pitch | Incident photons ratio 0.5 and 1.0 |
| `The_pipeline_passes_the_units_aperture_to_the_projector` | Pipeline with wide aperture vs pitch | Reached rho50 lower with aperture; projections differ by > 1e-3 somewhere |

### ReferenceJobTimingPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/ReferenceJobTimingPhysicsTests.cs` · 48 lines

Explicit timing test of the reference job (cold and warm kernel tables), in a non-parallel collection; skipped in Debug builds.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `ReferenceJobTimingCollection` | `[CollectionDefinition(DisableParallelization = true)]` | n/a |
| `Reference_job_time_cold_and_warm_is_within_the_budget` (Explicit) | `Phase5ValidationPhysicsTests.ReferenceJob` cold with an empty GUID temp kernel folder, then warm | Skips unless Release (JIT optimiser on); cold and warm <= 6 minutes |
| `IsOptimised(assembly)` (internal) | `DebuggableAttribute` | True when JIT optimiser not disabled |

### SafireStylePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SafireStylePhysicsTests.cs` · 178 lines

Explicit physics tier: SAFIRE-style engine at calibrated strengths vs FBP (Br40, 0.45 and 0.8 mm pixels). Writes `%TEMP%/olympus-safire-style-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Setup` record, `Ct`, `Report`, `F`, `GridFor`, `Reconstruct`, `InsideWater` helpers | FBP plus engine at S3/S5 on the same data; NPS ROI inside the water region | Values |
| `Acr_module_1_inserts_stay_within_1_hu_of_fbp_at_s3_and_s5` (Explicit) | ACR module 1, 70 keV noise-free | Every insert mean within 1 HU of FBP (no failures) |
| `The_bone_edge_keeps_its_rho50_while_the_20_hu_rod_edge_softens` (Explicit) | Water cylinder with 25 mm bone rod and +20 HU rod | Bone rho50 within 5% of FBP; low-contrast rod rho50 falls by >= 10% (no failures) |
| `S3_noise_grain_is_coarser_nps_mean_frequency_12_to_25_percent_below_fbp` (Explicit) | 3 seed pairs, 2 x 2 NPS ROIs | ROIs inside water; S3 NPS mean 12-25% below FBP (no failures) |

### ScatterTestProblems.cs

`Tests/Olympus.Simulation.Tests/ScatterTestProblems.cs` · 64 lines

Shared scatter problem definitions for the Monte Carlo and kernel scatter tests. No test methods.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Iaea80kV` | The 80 kV beam used for the IAEA reference | Fixed spectrum constant |
| `Ring0` / `Ring5` / `Ring10` | Ring phantoms with 0, 5 and 10 inserts | Fixed problem definitions |
| `Iaea(...)` | Phantom and settings | Builds the IAEA-style scatter problem |
| `Ring` | Ring size | Builds a ring problem |
| `Batched` | Problem and batch size | Runs a problem in batches |
| `Sum` | Scatter map | Total of the map, used by callers for comparisons |

### SiemensKernelRealismPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SiemensKernelRealismPhysicsTests.cs` · 190 lines

Explicit physics tier: Siemens-style kernels against the user's scanners (`Fixtures/simulation/real-kernel-targets.json`): constancy band, head noise ratios, limiting resolution. Appends to `%TEMP%/olympus-kernel-realism-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `Pct`, `Pair`, `RealisticSystem`, `Measured`, `NoiseSd`, `Within` helpers | Report/format; json pair; unit blur; calibrated kernel with projected-edge rho50/10; noise SD per kernel on a shared acquisition | Values |
| `Br38_is_inside_the_siemens_constancy_band_and_its_rho10_matches_the_definition_as` (Explicit) | Br38 wire and independent edge | rho10 within 3% of 5.71 (definition AS); inside constancy band (no failures) |
| `Br38_rho50_replays_the_definition_as_point_eta_was_fitted_through` (Explicit) | Br38 rho50 | 3.31 lp/cm +-3% (replay, drift guard) |
| `Head_kernel_noise_ratios_replay_the_go_top_within_25_percent` (Explicit) | Hr60/Hr40 and Hr56/Hr40 at 100 kV 196 mAs 3 mm | Ratios 3.9 and 2.58 within 25%; same-strength factors equal |
| `Br40_on_adult_abdomen_and_Bl60_on_hr_chest_reach_the_acr_limiting_resolution` (Explicit) | Rose-criterion bars with Realistic MC scatter | >= 6 lp/cm (Br40) and >= 8 lp/cm (Bl60) (no failures) |

### SiemensKernelRealismPhysicsTests.OldKernels.cs

`Tests/Olympus.Simulation.Tests/SiemensKernelRealismPhysicsTests.OldKernels.cs` · 95 lines

Partial of the explicit class: older Siemens kernel names (VA40 scheme) through the mapping; DKFZ MTF10 comparisons and noise ratios.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `CheckDkfzMtf10(older)` helper | Calibrated mapped kernel's wire rho10 vs DKFZ MTF10 | Within 10% |
| `Older_kernels_nominal_rho10_lie_inside_their_va40_bands` (Explicit) | Nominal rho10 of mapped kernels (B60 reported only) | Inside bands (no failures) |
| `Older_kernels_reached_rho10_is_within_10_percent_of_the_dkfz_mtf10` (Theory Explicit: B30f, B40f, B50f) | Reached rho10 | Within 10% of DKFZ MTF10 |
| `B60_reached_rho10_replays_the_dkfz_mtf10_it_was_mapped_by` (Explicit) | B60f replay | Within 10% (drift guard) |
| `Older_kernel_noise_ratios_are_reported_against_va40_sigma_bands` (Explicit) | B20, B40, H40 at 120 kV 200 mAs 5 mm | Ratios finite and > 0 (bands reported only) |

### SiemensStyleIrJobTests.cs

`Tests/Olympus.Simulation.Tests/SiemensStyleIrJobTests.cs` · 191 lines

Fast tests of the iterative engine as a job (progress, cancellation, operator call counts) using fake and counting `IIrOperators`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `TinyProblem(slices)` (internal) | Disc on a 256-channel, 48-view unit rebinned to a 40 x 40 grid of 2 mm; Br40 calibrated analytically; flat noise map | Data, grid, kernel, variance |
| `CountingIrOperators` (internal) | Wraps real operators and counts Seed/Residual/AddFiltered/PriorGradient calls | Counts |
| `FakeIrOperators` (internal) | Logs calls; optional gate at call N that signals and blocks until released | Log / `Entered` event |
| `Progress_is_reported_once_after_every_loop` | Fake operators | Loop count = plan loops; operator order (seed, raw, 4 image loops, raw, 4 image loops); first three reports after 1, 3, 4 calls |
| `Cancelling_inside_a_raw_data_loop_finishes_that_loop_and_starts_no_other` (async) | Gate in the first raw-data call | Gate reached; 1 loop at cancel; log {Seed, Residual, AddFiltered}; 2 loops reported |
| `Cancelling_inside_an_image_loop_starts_no_other_loop` (async) | Gate in an image loop | 5 calls; 4 loops (seed, raw, two image loops) |
| `A_cancelled_token_calls_no_operator` | Pre-cancelled token | `OperationCanceledException`; empty log |
| `The_public_entry_reports_every_loop_of_every_slice_and_ends_at_one` | Two slices, real operators | 2 x loops reports, strictly increasing, last 1.0 |
| `Operator_calls_per_slice_do_not_depend_on_strength` | S1 vs S5 counts | (raw loops, raw loops + 1, image loops); S1 = S5 |

### SiemensStyleIrNamesTests.cs

`Tests/Olympus.Simulation.Tests/SiemensStyleIrNamesTests.cs` · 36 lines

Fast tests of names carried by an iterative image (`SiemensStyleIrNames`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `The_convolution_kernel_keeps_a_current_name_and_turns_an_older_one_into_its_iterative_twin` (Theory: Br40f-style, Br40f, Hr56, B30f -> I30f-style, H40s -> J40s-style, I30f) | Kernel name | Expected stored value; length <= 16; printable ASCII |
| `A_name_that_is_not_a_kernel_is_refused` | "Xx99" | `ArgumentException` |
| `The_series_suffix_and_profile_names_are_ascii` | `SeriesSuffix` and profile names | "Br40 S3 SAFIRE-style", "Hr56 S5 ADMIRE-style"; strength 6 throws `ArgumentOutOfRangeException`; ASCII |

### SiemensStyleIrPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SiemensStyleIrPhysicsTests.cs` · 175 lines

Explicit physics tier: the iterative engine's no-prior identity with FBP on the generic unit at 0.5/0.8/1.2 mm pixels (wire MTF, noise SD, operator call counts). Writes `%TEMP%/olympus-siemens-ir-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Setup` record, `Build`, `GridFor`, `Report`, `F`, `WireMtf`, `Roi` helpers | Water cylinder with 0.1 mm wire; noise map from 200 mAs counts | Values |
| `No_prior_wire_mtf_equals_fbp_with_kernel_a_at_three_pixel_sizes` (Explicit) | Engine vs FBP wire rho50/rho10, noise-free | Within 2% (no failures) |
| `No_prior_noise_sd_equals_fbp_with_kernel_a_at_three_pixel_sizes` (Explicit) | Two seeds, 60 mm ROI | Noise SD within 2% of FBP (no failures) |
| `Projector_backprojector_and_prior_calls_are_the_same_at_s1_and_s5` (Explicit) | `CountingIrOperators` at S1 and S5 | Counts equal, = (raw loops, raw loops + 1, image loops) |

### SiemensStyleIrTests.cs

`Tests/Olympus.Simulation.Tests/SiemensStyleIrTests.cs` · 166 lines

Fast tests of the iterative engine's pieces: Joseph response, I-kernel (`IterativeKernel`), loop count rule, settings, noise-map floor, water-correction fold, thread independence.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Sinc2`, `FlatWindow` helpers | sinc squared; constant-gain `IKernelWindow` | Values |
| `Joseph_response_is_the_triangle_transform_along_each_direction_and_on_average` (Theory: 0.5, 1.2 mm) | Measured Joseph response | R(0) = 1; matches sinc^2 along axes and diagonal and angle average (1e-3); average wider than isotropic sinc^2 at Nyquist |
| `Seed_and_raw_loops_reach_q_through_the_loop_transfer` (Theory: 2, 4 raw loops) | I-kernel loop transfer g | q = 1 - (1 - g)^(n + 1); g in [0, 2]; formula gain = 0.5 g / q |
| `Below_the_alias_band_the_i_kernel_is_the_addendum_formula` | I-kernel at frequencies below alias band | Window gain equals formula (12 dp); DC identity; largest loop transfer < max q |
| `The_i_kernel_refuses_q_of_two_odd_loop_counts_and_other_bins` | Flat window gain 2.5; odd/zero raw loops; different bin size | `InvalidOperationException`; `ArgumentOutOfRangeException` x2; `ArgumentException` |
| `Image_loops_follow_the_rule_and_never_the_strength` (Theory: (4.0, 0.8, 2)->8, (4.0, 1.2, 2)->8, (3.569, 0.8, 2)->12, (4.0, 0.5, 2)->22, (4.0, 0.5, 4)->24) | `ImageLoopsFor` | Expected loop count |
| `Settings_are_validated_and_keyed` | Invalid strength/loops/kappa/scale; key texts | `ArgumentOutOfRangeException` each; keys differ by strength, kappa, kappa scale; contains table key |
| `The_noise_map_floor_lifts_unmeasured_pixels_per_slice_and_refuses_an_empty_slice` | Two slices with zero/tiny variances | Floor from per-slice median of positives; empty slice throws `ArgumentException` |
| `Folding_the_water_correction_scales_each_ray_by_its_slope_squared` | Water correction fold | Variance = 1e-4 x slope^2 (2%) |
| `The_engine_gives_the_same_image_on_any_thread_count` | 1 vs many threads; no-prior variant | Equal; no-prior result differs |

### SiemensStyleKernelsTests.cs

`Tests/Olympus.Simulation.Tests/SiemensStyleKernelsTests.cs` · 103 lines

Fast tests of the target MTF shapes of Siemens-style kernels (`SiemensStyleKernels.Target`).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `RangeEndsAndInside`, `Target` helpers | Family range ends plus indices 40/48/56 | Kernel names / target |
| `Offered_families_are_the_eight_of_version_one` | Families | Br Bf Bv Bl Hr Hf Hv Qr; Hp38s not offered; Hc40 and Tr20f targets throw `ArgumentException` |
| `T_is_one_at_zero_and_one_half_at_the_target_rho50` | Every checked kernel | T(0) = 1; T(rho50) = 0.5 +-0.1%; first crossing; >= 30 kernels checked |
| `Regular_kernels_have_the_measured_mtf10_to_mtf50_ratio` | Br/Hr ratios | 1.71 +-0.05 up to index 40; 1.60..1.72 above; Br38 rho10 5.60..5.75 |
| `Fine_noise_kernels_keep_rho50_and_have_rho10_within_ten_percent_of_regular` | Fine vs regular | Same rho50; rho10 excess 0..10% |
| `Edge_overshoot_rises_from_quantitative_through_regular_and_vascular_to_lung` | ESF overshoot | Qr <= 0.5% < Br < Bv < Bl; Bl57/Bl64 >= 10%; Br57 < Bv57 < Bl57 |

### SizeDoseTests.cs

`Tests/Olympus.Simulation.Tests/SizeDoseTests.cs` · 92 lines

Fast tests of water-equivalent diameter and SSDE (`SsdeConversion`, `SizeDose`) against AAPM 204/293.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Table1D`, `Table2D` member data; `Disc` helper | Sample rows of AAPM 204 tables; disc image | Rows / image |
| `Body32_fit_reproduces_aapm_204_table_1d` (Theory MemberData) | Dw cm per row | Fit within +-0.02 of table factor |
| `Body16_fit_reproduces_aapm_204_table_2d` (Theory MemberData) | Dw cm per row | Fit within +-0.02 |
| `Head16_fit_is_aapm_293_eq_1_and_the_conversion_follows_the_ctdi_phantom` | Head16 fit and `For` | Factor(16) = 0.91; equals 1.9852 exp(-0.0486 Dw); phantom/region mapping instances; Body32+Head throws; SSDE = CTDIvol x factor(25) |
| `Dw_of_a_water_disc_is_its_diameter_and_scales_with_the_attenuation` | 300 mm disc at 0, +120 HU, air -950/-850 HU; two-slice volume | 300 (+-0.5); x sqrt(1.12); -950 HU air ignored; -850 HU counts (> 310); slices 200 and 300 mm |
| `Expected_dw_of_the_phantoms_follows_their_materials` | Water-200 and CTDI body phantoms | 200 mm at z 0; 0 past the end; CTDI 32 cm PMMA = 330..345 mm |

### SolidsTests.cs

`Tests/Olympus.Simulation.Tests/SolidsTests.cs` · 209 lines

Fast tests of the geometric solids (`ISolid`: sphere, ellipsoid, cylinders, box, CSG). Also defines the `Chords` helper (`Of`, `Length`, `MakeRay`) used by `CsgTests` and others.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Chords.Of`, `Chords.Length`, `Chords.MakeRay` (internal) | Intervals of a ray through a solid; total length (asserts no NaN, exit > enter); normalised ray | Intervals / length / ray |
| `Sphere_ChordMatchesImpactParameter` (Theory: 0, 0.3, 0.5, 0.9, 1.0 of radius) | Offset rays | Chord = 2 sqrt(R^2 - b^2) (6 dp) |
| `Ellipsoid_AxisChordsAreTwiceTheSemiAxes` | Axis rays | 20, 12, 8 |
| `RotatedTranslatedEllipsoid_MatchesUntransformedAnalyticChord` | Transformed ellipsoid | Analytic local chord; contains transformed centre; excludes a far point |
| `Cylinder_SideOnEndOnAndOblique` | Side-on, end-on, outside, oblique | 2 sqrt(R^2 - 25); 2h; empty; min(2h/cos, 2R/sin) |
| `EllipticCylinder_SideOnChordUsesBothSemiAxes` | Side-on at y0 | 2a sqrt(1 - (y0/b)^2) |
| `Box_AxisAndDiagonalChords` | Axis, space and face diagonals | 20, 60, 2 sqrt 3 x 5, 2 sqrt 2 x 5 |
| `RotatedBox_ChordMatchesLocalAnalytic` | 45 degree rotated box | Chord 10; bounds contain centre; min X = 10 - 5 sqrt 2 |
| `DegenerateSolids_GiveEmptyIntervalsNeverNaN` | Zero-size solids | Bounds empty; contains nothing; no chords |
| `TangentRays_NeverProduceNaNOrPositiveChordForExactTangent` | Tangent rays to sphere, cylinder, box | Exact tangent empty; near tangents chord in [0, 1e-3) |
| `Contains_AgreesWithIntersect_OnRandomPoints` | Seeded (20250101) random points and directions over 7 solids incl. CSG | `Contains` equals interval test; > 3500 points checked; > 20 inside points per solid |

### SpectralQuadraturePhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SpectralQuadraturePhysicsTests.cs` · 149 lines

Fast physics tests (plus one explicit) of the reduced-spectrum Gauss quadrature (`SpectralQuadrature`) against the full 1 keV sum, with a gate equivalent to 0.5 HU on a 25 mm ACR insert. Explicit variant appends to `%TEMP%/olympus-quadrature-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Tolerance(kv)` (internal), `DeltaMu`, `P`, `GateErrors` (internal), `TimePerView` helpers | Gate line-integral tolerance; mu differences; water-path (0-400 mm) and insert-change (25 mm in 100-300 mm solid water) worst errors; projector time | Values (`Tolerance` and `GateErrors` are reused by other tests) |
| `Gauss_rule_is_exact_for_polynomials_up_to_degree_2n_minus_1` | 6-node rule, moments | 6 nodes; weights sum 1; moments exact within 1e-10 |
| `Reduced_spectrum_meets_the_half_HU_gate_at_120_kV` | Reduced vs full spectrum at 120 kV | Node count within min..max; water and insert errors < gate |
| `Projector_accepts_the_reduced_spectrum_and_matches_the_full_one_on_the_acr_phantom` | Projector with reduced vs full spectrum | Worst |dp| < gate |
| `Reduced_spectrum_meets_the_gate_from_80_to_140_kV_and_speeds_up_the_projector` (Explicit) | 80-140 kV on every channel | Each kV within gate; speed-up reported |

### SpectralQuadratureReconPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SpectralQuadratureReconPhysicsTests.cs` · 70 lines

Explicit physics test of the quadrature gate in the reconstructed image. Writes `%TEMP%/olympus-quadrature-recon-report.txt`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Inserts`, `Run`, `RoiMean` helpers | Insert centres (scanner frame); noise-free pipeline run with/without quadrature; ROI mean (asserts non-empty) | Values |
| `Acr_inserts_reconstruct_to_the_same_hu_with_quadrature_and_the_1_keV_sum_at_80_and_140_kV` (Explicit) | ACR module 1 inserts | Quadrature vs 1 keV within 0.5 HU (no failures) |

### StageBackendFingerprintTests.cs

`Tests/Olympus.Simulation.Tests/StageBackendFingerprintTests.cs` · 218 lines

Fast tests (fake GPU twins `FakeGpuBackprojector` / `FakeGpuOsSart`, no real GPU) that each stage fingerprint records the back end and API of the work that actually ran, via `ComputeCallLog`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Request`, `Reconstruct`, `Ct` helpers; `FakeGpuApi` | Request per method; the reconstruct stage fingerprint | Values |
| `An_iterative_job_with_a_gpu_backprojector_is_fingerprinted_as_CPU_for_reconstruct` (Theory: SafireStyle, AdmireStyle) | Iterative job with a GPU-labelled backprojector | Backprojector called (HU calibration); reconstruct Backend Cpu, API managed .NET; operator name unchanged |
| `An_fbp_job_records_where_its_backprojector_calls_ran` | FBP with GPU-recorded and fallback backprojector | Gpu + fake API vs Cpu + managed API |
| `A_reconstruct_stage_that_makes_no_backprojector_call_does_not_inherit_the_operators_previous_call` | Second run with new seed, HU calibration cached | No new calls; stale `LastCallBackend` still Gpu; stage not cached, fingerprinted Cpu managed |
| `Where_a_call_ran_changes_the_fingerprint_and_never_a_stage_key` (Theory: Fbp->Gpu, OsSart->Gpu, SafireStyle->Cpu) | GPU vs fallback operator | Stage keys equal; last stage backend per case; Cpu when fell back |
| `The_call_log_sees_only_calls_made_inside_it_and_a_cpu_call_wins` | `ComputeCallLog` scopes | Null outside; GPU inside; CPU wins when mixed |
| `A_cpu_call_by_design_never_overrides_the_stages_gpu_calls_and_a_fallback_still_wins` | CPU-by-design, GPU, fallback calls | Alone Cpu; with GPU calls Gpu; fallback Cpu "fallback" wins |
| `A_cache_hit_reports_the_results_producer_not_the_operator_that_asks_for_it` | Result made on CPU fallback, then GPU job hit; GPU-made hit; cache without producers | Hit reports producer (Cpu managed / Gpu fake API); older entry reads as the key's operator |
| `NoProducerCache`, `FakeGpuBackprojector`, `FakeGpuOsSart` nested classes | Cache that drops producers; GPU twins computing on CPU twin and recording as GPU or fallback | Fakes |

### StageFileCache.cs

`Tests/Olympus.Simulation.Tests/StageFileCache.cs` · 47 lines

Test-only `IStageCache` that stores stage results as `StageResultFormat` bytes, so tests can check that a restart reads stage results back from files.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `StageFileCache` | An in-memory byte store keyed by stage file keys | Implements `TryGet` and `Set` through the file format; not asserted itself |
| `StageFileKeys` | Stage key | Maps a key to the stored file name |
| `TryGet` / `Set` | Key and result | Round-trips a result through the stage file format |
| `StageFilesOnly()` | None | Returns the cache restricted to stage files only (no memory layer) |

### SupportGridPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/SupportGridPhysicsTests.cs` · 85 lines

Explicit physics test of the ADMIRE-style support grid: 350 x 200 mm water ellipse in a 250 mm field vs a 360 mm full field. Appends to `%TEMP%/olympus-admire-style-report.txt` (the same file `AdmireStylePhysicsTests` appends to).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Ct`, `Report`, `F`, `EllipseChord`, `Grid` helpers | Report; ellipse chord; grid for a field | Values |
| `A_350_mm_ellipse_in_a_250_mm_field_matches_a_full_field_run_within_1_hu_at_the_centre` (Explicit) | Support grid on vs off, noise-free, S3 Br40 0.8 mm | Central ROI difference supported vs whole within +-1 HU (unsupported reported only) |

### TestPatternGeneratorTests.cs

`Tests/Olympus.Simulation.Tests/TestPatternGeneratorTests.cs` · 156 lines

Checks the test pattern generators (inserts, rods, bars, wire ramp, beads) produce the stated geometry.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Insert_ring_places_one_cylinder_per_insert` | Insert ring parameters | One cylinder per insert at the ring radius |
| `Low_contrast_rods_have_four_rods_per_size_with_gap_equal_to_diameter` | Rod sizes | Four rods per size, gap equal to the diameter |
| `Bar_width_is_half_the_period_and_bars_fill_the_square` (Theory, 4/5/6/7/8/9/10/12 lp/cm) | Each frequency | Bar width is half the period and the bars fill the square |
| `Bar_patterns_put_bars_inside_turned_squares` | Turned squares | Bars lie inside the turned square |
| `Wire_ramp_steps_half_a_millimetre_in_z_per_wire` | Wire ramp | 0.5 mm z step per wire |
| `Beads_are_spheres_of_the_given_diameter` | Bead diameter | Spheres of that diameter |
| `Bad_parameters_are_refused` | Invalid parameters | Generators refuse them |
| `Centre` (helper) | Region | Returns its centre |
| `AssertGenerated` (helper) | Generator result | Common checks on generated regions |

### TransportGpuTests.cs

`Tests/Olympus.Simulation.Tests/TransportGpuTests.cs` · 273 lines

Explicit GPU tier for Monte Carlo transport: RNG parity, cancellation, voxel size handling, statistical match with the CPU and timing.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Shader_philox_blocks_equal_the_CPU_generator_bit_for_bit` | Philox counters and keys on GPU and CPU | Identical blocks |
| `A_cancelled_gpu_scatter_leaves_the_GPU_on_for_the_next_job` | Cancel mid-scatter, then run again | GPU stays enabled and the next job runs on it |
| `Gpu_transport_drops_no_photons_at_a_voxel_size_f32_cannot_represent` (2.2, 1.7 mm) | Voxel sizes not exact in f32 | No photons lost |
| `Gpu_scatter_map_matches_the_CPU_statistically` (water-200/2.0, acr/2.0, acr/2.2) | GPU and CPU maps | chi2/dof within 1 +- 0.05, total within 2 sigma, per-bin abs z < 4 in at least 99.9% |
| `Gpu_and_CPU_scatter_stage_speed_on_the_reference_job` | Reference job | Timing report only |
| `Gpu_scatter_stage_on_the_reference_job` | Reference job on GPU | Stage completes on the GPU within its budget |
| `ReferenceJob`, `Compare`, `MeanVariance`, `F`, `Scene` (helpers) | Scene record and statistics | Build the job and compute statistics |

### UnitRetuneDiagnosticPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/UnitRetuneDiagnosticPhysicsTests.cs` · 56 lines

Explicit diagnostic sweep of bowtie profiles; report only.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Sweep_bowtie_profiles` (explicit) | Candidate bowtie profiles | No assertion; prints a sweep |
| `With` (helper) | Unit and profile | Returns a unit with that profile |

### XraySpectrumPhysicsTests.cs

`Tests/Olympus.Simulation.Tests/XraySpectrumPhysicsTests.cs` · 63 lines

Physics tier fit of aluminium filtration to RQR qualities.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Fitted_rqr_filtration_reproduces_homogeneity_and_rqt` (Theory, explicit, MemberData Qualities) | Each RQR quality | Fitted filtration reproduces the homogeneity coefficient and RQT value |
| `FitAluminium` (internal helper) | Quality | Fits the aluminium thickness |

### XraySpectrumTests.cs

`Tests/Olympus.Simulation.Tests/XraySpectrumTests.cs` · 63 lines

Spectrum table loading, interpolation and filtering.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Tables_load_for_every_anode_angle_with_no_fluence_above_the_kvp` | Every anode angle | Loads and has no fluence above the kVp |
| `A_non_integer_kvp_interpolates_between_the_integer_rows` | Non-integer kVp | Interpolates between the neighbouring rows |
| `Filter_normalise_mean_and_hvl_match_hand_calculations_on_a_two_line_spectrum` | Two-line spectrum | Filter, normalise, mean energy and HVL match hand values |
| `A_filtered_120_kV_beam_hardens_and_meets_the_lead_spekpy_check` | 120 kV filtered beam | Mean energy rises and agrees with the SpekPy reference |

### XsecGenTests.cs

`Tests/Olympus.Simulation.Tests/XsecGenTests.cs` · 149 lines

Cross-section table generator tool: determinism, parsing and error reporting.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Two_runs_give_identical_bytes` | Two runs | Identical output bytes |
| `The_date_is_an_argument_and_does_not_change_the_payload` | Different dates | Same payload |
| `Logging_goes_to_the_injected_writer` | Injected writer | Log text lands there |
| `Generated_tables_reproduce_xcom_nodes` | XCOM fixture | Nodes reproduced |
| `Generated_tables_carry_mu_en_where_nist_has_it` | Fixture | mu_en present where NIST has it |
| `Mu_en_parser_reads_every_fixture_row_and_fails_loudly_when_rows_stop_matching` | Fixture and a broken one | All rows read; failure is loud |
| `Spline_passes_through_its_nodes_and_handles_both_grid_directions` | Ascending and descending grids | Spline hits its nodes |
| `Parser_ignores_a_dos_end_of_file_mark` | File ending in Ctrl-Z | Parsed normally |
| `Atomic_weights_parse_all_100_elements` | Weights table | 100 elements |
| `Bad_arguments_are_reported_on_the_error_writer` | Bad arguments | Error written to the error writer |
| `Generate` (helper) | Temp subdirectory | Runs the tool and cleans up in finally |

### ZeroDirectionRayTests.cs

`Tests/Olympus.Simulation.Tests/ZeroDirectionRayTests.cs` · 22 lines

Degenerate ray handling.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Zero_direction_from_an_interior_point_gives_no_interval` (Theory, MemberData InsideSolids) | Zero-direction ray from inside each solid | No interval returned |

### ZInvariantRowsTests.cs

`Tests/Olympus.Simulation.Tests/ZInvariantRowsTests.cs` · 48 lines

Checks z-invariant row sharing in the analytic projector.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Acr_rows_that_share_a_cross_section_project_bit_identically` | ACR rows in the same cross-section | Bit-identical projections |
| `A_row_on_a_prism_face_or_through_a_sphere_is_cast_on_its_own` | Rows on a prism face or through a sphere (representatives [0,1,2,2]) | Such rows are not shared |

## Tests/Olympus.Simulation.Tests/TestSupport

Measuring tools and helpers shared by the physics tests. Six of them were production members that only tests called; WP-61 moved them out of `Olympus.Simulation` unchanged, as extension members where they belong to a type that stays in the library, so call sites did not change (a test file may need a `using` for the namespace).

| File | Lines | What it holds |
|---|---|---|
| CtNumberFit.cs | 62 | `CtNumberFit` (closed-form density fits, bone-mimic fit) and the `BoneMimicFit` record. |
| MaterialMixingRules.cs | 76 | Static extension members of `MaterialMixing`: electron density, MR partial volume, relaxation time, path speed of sound, fraction check; `AvogadroPerMol` as a property. |
| PhiloxUnitFloat.cs | 16 | Static extension member `Philox4x32.ToUnitFloat`. |
| RepoRoot.cs | 12 | `RepoRoot.Find()`. |
| SizeDose.cs | 134 | `SsdeRegion`, `SsdeConversion` and `SizeDose` (water-equivalent diameter, SSDE). |
| TubeOutput.cs | 19 | `TubeOutput.AirKermaMilliGrayPerMasAt1m`. |
| XraySpectrumHvl.cs | 71 | Extension methods of `XraySpectrum`: `AirKermaPerBin`, `AirKerma`, `Hvl1Mm`, `Hvl2Mm`, `HomogeneityCoefficient`, `KermaFractionThicknessMm`. |
