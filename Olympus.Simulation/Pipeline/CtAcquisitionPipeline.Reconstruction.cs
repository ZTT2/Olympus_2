using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Pipeline;

/// <summary>The reconstruction method switch of the pipeline (FBP through the backprojector operator, OS-SART on the CPU; the iterative methods' final image is in the Iterative part).</summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>
    /// Reconstructs <paramref name="sinogram"/> (1/mm) with OS-SART for an OS-SART recipe, else FBP with the request's kernel (its window or
    /// calibration): the iterative methods use FBP for the HU calibration and the bone correction's first pass.
    /// </summary>
    private float[] ReconstructMu(RunContext run, Sinogram sinogram, ReconstructionGrid grid, IProgress<double>? progress)
    {
        CtAcquisitionRequest request = run.Request;
        return request.Recipe.Method == ReconstructionMethod.OsSart
            ? OsSart.ReconstructMu(sinogram, run.Geometry, grid, request.Recipe.OsSart, _maxThreads, progress, run.CancellationToken)
            : Fbp.ReconstructMu(sinogram, run.Geometry, KernelWindow(run), grid, _operators.Backprojector, _maxThreads, progress, run.CancellationToken);
    }
}
