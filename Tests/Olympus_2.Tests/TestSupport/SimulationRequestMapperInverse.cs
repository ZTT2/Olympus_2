using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using LibraryScatterModel = Olympus.Simulation.Compute.ScatterModel;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The reverse mapping of <see cref="SimulationRequestMapper"/> (a request back to the study's set-up), used by the round-trip tests, as
/// static extension members: tests still write <c>SimulationRequestMapper.FromRequest(...)</c>. Moved out of the application unchanged (WP-61).
/// </summary>
public static class SimulationRequestMapperInverse
{
    extension(SimulationRequestMapper)
    {
        /// <summary>
        /// The set-up a request was made from (the inverse of <see cref="SimulationRequestMapper.Request"/> for a non-preview request): technique, collimation,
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
                FieldOfViewMm = request.FieldOfViewMm, Kernel = SimulationRequestMapper.StoredName(request.Kernel), ElectronicNoiseCounts = request.Detector.ElectronicNoiseSigmaCounts,
                Physics = new StudyPhysics(SimulationRequestMapper.ToApp(recipe.Scatter), recipe.ScatterCorrection.Enabled, recipe.BoneBeamHardeningCorrection, recipe.QuantumNoise,
                    ct.AntiScatterGrid),
                Quality = quality, Placement = request.Placement, Method = recipe.Method, IrStrength = recipe.IrStrength,
            };
        }

        public static ScatterModel ToApp(LibraryScatterModel model) => model switch
        {
            LibraryScatterModel.Off => ScatterModel.Off,
            LibraryScatterModel.Kernel => ScatterModel.Kernel,
            _ => ScatterModel.MonteCarlo,
        };
    }
}
