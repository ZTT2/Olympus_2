using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using LibraryScatterModel = Olympus.Simulation.Compute.ScatterModel;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The one translation between a simulated study's stored set-up (its snapshots, <c>ParametersJson</c>, <c>PhysicsJson</c>,
/// <c>PlacementJson</c> and <c>Quality</c>) and the library's <see cref="CtAcquisitionRequest"/> that the simulation jobs run. Pure
/// apart from reading the built-in registry: no database, no UI. <see cref="FromRequest"/> is the inverse used by the round-trip tests.
/// </summary>
public static class SimulationRequestMapper
{
    /// <summary>The generic kernels (the library's built-in FBP kernels), in menu order; the Siemens-style ones come from the unit's catalogue.</summary>
    public static IReadOnlyList<string> GenericKernels { get; } = FbpKernel.All.Select(k => k.Name).ToList();

    public const string UnreadableUnitMessage = "The study's saved copy of its simulated unit can't be read, so it can't be acquired. Make a new study.";
    public const string UnreadablePhantomMessage = "The study's saved copy of its synthetic phantom can't be read, so it can't be acquired. Make a new study.";

    /// <summary>
    /// The study's simulated unit: its snapshot, or, when the snapshot can't be read (a study made before snapshots were complete),
    /// the built-in unit it names. Throws <see cref="InvalidOperationException"/> with <see cref="UnreadableUnitMessage"/> otherwise.
    /// </summary>
    public static SimulatedUnitDefinition Unit(SimulatedStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        return ReadOrBuiltIn(study.UnitSnapshotJson, SimulatedUnitJson.Read, study.BuiltInUnitKey, k => BuiltInDefinitions.Units.Get(k))
               ?? throw new InvalidOperationException(UnreadableUnitMessage);
    }

    /// <summary>The study's synthetic phantom: its snapshot, or the built-in phantom it names (as <see cref="Unit"/>).</summary>
    public static PhantomDefinition Phantom(SimulatedStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        return ReadOrBuiltIn(study.PhantomSnapshotJson, PhantomJson.Read, study.BuiltInPhantomKey, k => BuiltInDefinitions.Phantoms.Get(k))
               ?? throw new InvalidOperationException(UnreadablePhantomMessage);
    }

    /// <summary>The study's set-up: what it stored, the rest from <see cref="StudySettings.Defaults"/> for its unit and the unit's physics defaults.</summary>
    public static StudySettings Settings(SimulatedStudy study, SimulatedUnitPhysics? unitPhysics = null)
    {
        ArgumentNullException.ThrowIfNull(study);
        // A new study's slices: one per module centre of its phantom (when the phantom can be read; Acquire says so when it can't).
        PhantomDefinition? phantom;
        try
        {
            phantom = Phantom(study);
        }
        catch (InvalidOperationException)
        {
            phantom = null;
        }
        var defaults = StudySettings.Defaults(Unit(study), unitPhysics, phantom);
        return StudySettings.Read(study.ParametersJson, study.PhysicsJson, study.PlacementJson, study.Quality, defaults);
    }

    /// <summary>Writes <paramref name="settings"/> into the study's set-up columns (the caller saves it).</summary>
    public static void Apply(StudySettings settings, SimulatedStudy study)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(study);
        study.ParametersJson = settings.ParametersJson();
        study.PhysicsJson = settings.PhysicsJson();
        study.PlacementJson = settings.PlacementJson();
        study.Quality = settings.Quality;
    }

    /// <summary>
    /// The request for the study: its phantom and unit (the unit's rotation time, collimation and grid as set up), the technique, the
    /// slices, the kernel, the detector's electronic noise, the seed and the recipe of its quality with its physics toggles and the default
    /// reconstruction's method and IR strength (step 8.7; the Preview recipe runs an iterative method in 2D, "IR preview (2D)").
    /// <paramref name="preview"/> runs the Preview recipe whatever the quality (Preview Image: no scatter, central slice).
    /// </summary>
    /// <exception cref="InvalidOperationException">A snapshot can't be read, or the set-up is not physical (the message says why).</exception>
    public static CtAcquisitionRequest Request(SimulatedStudy study, StudySettings settings, bool preview = false)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(settings);
        if (IterativeMethods.Problem(settings.Method, settings.Kernel, settings.SliceThicknessMm) is { } problem) throw new InvalidOperationException(problem);
        // the slice cap of Set-up, checked again here for Acquire and Reconstruct… alike (M08-3)
        if (StudySettings.SliceCountProblem(settings.SliceCount) is { } tooMany) throw new InvalidOperationException(tooMany);
        var unit = WithSetup(Unit(study), settings);
        var physics = settings.Physics;
        var quality = preview ? SimulationQuality.Preview : settings.Quality;
        var recipe = RecipeFor(quality, physics, preview) with { Method = settings.Method, IrStrength = settings.IrStrength };
        return new CtAcquisitionRequest
        {
            Phantom = Phantom(study), Placement = settings.Placement, Unit = unit, Kv = settings.Kv, MAs = settings.MAs, Bowtie = settings.Bowtie,
            SliceZMm = settings.SliceCentresMm(), Recipe = recipe, Kernel = KernelOf(settings.Kernel, unit), FieldOfViewMm = settings.FieldOfViewMm,
            Seed = (ulong)Math.Max(1, study.Seed), SliceThicknessMm = settings.SliceThicknessMm,
            Detector = EnergyIntegratingDetector.GenericGos with { ElectronicNoiseSigmaCounts = settings.ElectronicNoiseCounts },
        };
    }

    /// <summary>
    /// The request of a new reconstruction (step 6.7): the study's request with <paramref name="reconstruction"/>'s method, kernel,
    /// OS-SART settings, matrix, field of view, slice thickness and increment. The slices keep the study's range (centre and extent)
    /// at the new increment. Everything upstream of the reconstruction is unchanged, so the stage cache serves it when it still holds the
    /// study's projections (a new thickness or increment changes the projected rows, which are then computed again).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A snapshot can't be read, the set-up is not physical, or the new increment makes more than <see cref="StudySettings.MaxSlices"/>
    /// slices (the message says why).
    /// </exception>
    public static CtAcquisitionRequest WithReconstruction(SimulatedStudy study, StudySettings settings, ReconstructionSettings reconstruction)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(reconstruction);
        var count = ReconstructionSettings.SliceCountOver(settings.SliceRangeMm(), reconstruction.SliceIncrementMm);
        var adjusted = settings with
        {
            Kernel = reconstruction.Kernel, FieldOfViewMm = reconstruction.FieldOfViewMm, SliceThicknessMm = reconstruction.SliceThicknessMm,
            SliceSpacingMm = reconstruction.SliceIncrementMm, SliceCount = count,
            // OS-SART is not a default-reconstruction method: the request takes it from the reconstruction below
            Method = reconstruction.Method == ReconstructionMethod.OsSart ? ReconstructionMethod.Fbp : reconstruction.Method, IrStrength = reconstruction.IrStrength,
        };
        var request = Request(study, adjusted);
        return request with { Recipe = request.Recipe with { Matrix = reconstruction.Matrix, Method = reconstruction.Method, OsSart = reconstruction.OsSart } };
    }

    /// <summary>
    /// The set-up a request was made from (the inverse of <see cref="Request"/> for a non-preview request): technique, collimation,
    /// slices, kernel, noise, physics toggles and placement.
    /// </summary>
    public static StudySettings FromRequest(CtAcquisitionRequest request, SimulationQuality quality)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ct = request.Unit.Ct ?? throw new ArgumentException("The request's unit is not a CT unit.", nameof(request));
        var slices = request.SliceZMm;
        var spacing = slices.Count > 1 ? slices[1] - slices[0] : request.SliceThicknessMm ?? ct.Detector.RowWidthAtIsocentreMm;
        var recipe = request.Recipe;
        return new StudySettings
        {
            Kv = request.Kv, MAs = request.MAs, RotationTimeS = ct.Technique.RotationTimeS, Bowtie = request.Bowtie ?? ct.DefaultBowtie, Rows = ct.Detector.Rows,
            RowWidthMm = ct.Detector.RowWidthAtIsocentreMm, SliceThicknessMm = request.SliceThicknessMm ?? ct.Detector.RowWidthAtIsocentreMm,
            SliceCount = slices.Count, SliceSpacingMm = spacing, SliceCentreZMm = slices.Count == 0 ? 0 : (slices[0] + slices[^1]) / 2,
            FieldOfViewMm = request.FieldOfViewMm, Kernel = StoredName(request.Kernel), ElectronicNoiseCounts = request.Detector.ElectronicNoiseSigmaCounts,
            Physics = new StudyPhysics(ToApp(recipe.Scatter), recipe.ScatterCorrection.Enabled, recipe.BoneBeamHardeningCorrection, recipe.QuantumNoise,
                ct.AntiScatterGrid),
            Quality = quality, Placement = request.Placement, Method = recipe.Method, IrStrength = recipe.IrStrength,
        };
    }

    /// <summary>The unit with the study's rotation time, rows, row width and grid (checked by the library's rules).</summary>
    public static SimulatedUnitDefinition WithSetup(SimulatedUnitDefinition unit, StudySettings settings)
    {
        var ct = unit.Ct ?? throw new InvalidOperationException($"Simulated unit '{unit.Name}' is not a CT unit.");
        var changed = unit with
        {
            Ct = ct with
            {
                Technique = ct.Technique with { RotationTimeS = settings.RotationTimeS },
                Detector = ct.Detector with { Rows = settings.Rows, RowWidthAtIsocentreMm = settings.RowWidthMm },
                AntiScatterGrid = settings.Physics.AntiScatterGrid,
            },
        };
        try
        {
            changed.Validate();
        }
        catch (InvalidDataException e)
        {
            throw new InvalidOperationException(e.Message, e);
        }
        return changed;
    }

    /// <summary>
    /// The recipe of a quality with the study's physics: Realistic takes the scatter model, scatter correction, bone correction and noise
    /// as set; Preview keeps its own fast choices (no scatter, central slice) and takes only bone correction and noise.
    /// </summary>
    public static SimulationRecipe RecipeFor(SimulationQuality quality, StudyPhysics physics, bool preview = false)
    {
        ArgumentNullException.ThrowIfNull(physics);
        if (preview || quality == SimulationQuality.Preview)
            return SimulationRecipe.Preview with { QuantumNoise = physics.Noise, BoneBeamHardeningCorrection = physics.BoneCorrection };
        return SimulationRecipe.Realistic with
        {
            Scatter = ToLibrary(physics.Scatter),
            ScatterCorrection = SimulationRecipe.Realistic.ScatterCorrection with { Enabled = physics.ScatterCorrection },
            BoneBeamHardeningCorrection = physics.BoneCorrection,
            QuantumNoise = physics.Noise,
        };
    }

    /// <summary>
    /// The kernel a stored name stands for on <paramref name="unit"/> (step 5.7e2): a generic kernel ("Standard", "Bone", …) or a
    /// Siemens-style one ("Br40f", "Br40f-style", an older name such as "B30f"), through the unit's <see cref="KernelCatalogue"/>. A name the
    /// unit can't use is refused with a plain message naming why (the parser's reason with its position for a bad name).
    /// </summary>
    public static IReconKernel KernelOf(string name, SimulatedUnitDefinition unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        KernelCatalogue catalogue = CatalogueOf(unit);
        return catalogue.TryResolve(name, out var reason) is { } kernel
            ? kernel
            : throw new InvalidOperationException($"The reconstruction kernel \"{name}\" can't be used: {reason}");
    }

    /// <summary>The kernels <paramref name="unit"/> offers; a unit whose kernel list can't be read is refused with the reason.</summary>
    public static KernelCatalogue CatalogueOf(SimulatedUnitDefinition unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        try
        {
            return KernelCatalogue.For(unit);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            throw new InvalidOperationException(e.Message, e);
        }
    }

    /// <summary>
    /// The name a study stores for <paramref name="kernel"/>: a generic kernel's own name, a Siemens-style kernel's name without "-style"
    /// ("Br40f"; an older name comes back as the current one it maps to).
    /// </summary>
    public static string StoredName(IReconKernel kernel)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        return kernel is SiemensStyleKernel s ? s.Kernel.Text : kernel.Name;
    }

    public static LibraryScatterModel ToLibrary(ScatterModel model) => model switch
    {
        ScatterModel.Off => LibraryScatterModel.Off,
        ScatterModel.Kernel => LibraryScatterModel.Kernel,
        _ => LibraryScatterModel.MonteCarlo,
    };

    public static ScatterModel ToApp(LibraryScatterModel model) => model switch
    {
        LibraryScatterModel.Off => ScatterModel.Off,
        LibraryScatterModel.Kernel => ScatterModel.Kernel,
        _ => ScatterModel.MonteCarlo,
    };

    private static T? ReadOrBuiltIn<T>(string? json, Func<string, T> read, string? builtInKey, Func<string, T> builtIn) where T : class
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                return read(json);
            }
            catch (Exception e) when (e is InvalidDataException or JsonException or SchemaVersionException)
            {
                // Fall back to the built-in definition the study names (below).
            }
        }
        if (string.IsNullOrWhiteSpace(builtInKey)) return null;
        try
        {
            return builtIn(builtInKey);
        }
        catch (Exception e) when (e is KeyNotFoundException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }
}
