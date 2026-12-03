using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// The reconstruction method switch of the pipeline (FBP through the backprojector operator, OS-SART through the OS-SART operator; the
/// iterative methods' final image is in the Iterative part, on the CPU).
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Share of an OS-SART reconstruction's progress taken by the rebinning (as <see cref="OsSart"/> reports it).</summary>
    private const double OsSartRebinShare = 0.05;

    /// <summary>
    /// Reconstructs <paramref name="sinogram"/> (1/mm) with OS-SART for an OS-SART recipe, else FBP with the request's kernel (its window or
    /// calibration): the iterative methods use FBP for the HU calibration and the bone correction's first pass.
    /// </summary>
    private float[] ReconstructMu(RunContext run, Sinogram sinogram, ReconstructionGrid grid, IProgress<double>? progress)
    {
        CtAcquisitionRequest request = run.Request;
        if (request.Recipe.Method != ReconstructionMethod.OsSart)
            return Fbp.ReconstructMu(sinogram, run.Geometry, KernelWindow(run), grid, _operators.Backprojector, _maxThreads, progress, run.CancellationToken,
                request.Recipe.Rebinning, request.Recipe.FilteredUpsampling);
        // OsSart.ReconstructMu's fan overload: rebin, then reconstruct the parallel sinogram (here through the operator)
        ParallelSinogram parallel = FanToParallelRebinning.Rebin(sinogram, run.Geometry, _maxThreads, run.CancellationToken);
        progress?.Report(OsSartRebinShare);
        return _operators.OsSart.Reconstruct(parallel, grid, request.Recipe.OsSart,
            progress is null ? null : new ScaledProgress(progress, OsSartRebinShare, 1.0 - OsSartRebinShare), run.CancellationToken);
    }

    /// <summary>
    /// The operator of the reconstruct stage: the OS-SART operator for an OS-SART recipe, else the backprojector (FBP, and the iterative
    /// methods, whose FBP passes use it; their engine stays on the CPU, so their keys are unchanged and their stage is fingerprinted as
    /// CPU by the run's Stage).
    /// </summary>
    private IComputeOperator ReconstructionOperator(SimulationRecipe r) => r.Method == ReconstructionMethod.OsSart ? _operators.OsSart : _operators.Backprojector;

    /// <summary>True when the FBP passes rebin with Keys cubic (D185); every other recipe's keys stay as they were.</summary>
    private static bool UsesCubicRebinning(SimulationRecipe r) => r.Method != ReconstructionMethod.OsSart && r.Rebinning == RebinInterpolation.Cubic;

    /// <summary>True when the FBP passes upsample the filtered views before backprojection (D185); other recipes' keys stay as they were.</summary>
    private static bool UsesFilteredUpsampling(SimulationRecipe r) => r.Method != ReconstructionMethod.OsSart && r.FilteredUpsampling > 1;

    /// <summary>The key text of the D185 reconstruction options ("" when neither is on, so every older key is unchanged).</summary>
    private static string Fbp183Text(SimulationRecipe r) =>
        (UsesCubicRebinning(r) ? "/keys-cubic" : "") + (UsesFilteredUpsampling(r) ? FormattableString.Invariant($"/filtered-x{r.FilteredUpsampling}") : "");
}
