using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Pipeline;

/// <summary>The reconstruction method switch of the pipeline (FBP through the backprojector operator, OS-SART on the CPU).</summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Reconstructs <paramref name="sinogram"/> (1/mm) with the recipe's method: FBP with the request's kernel (its window or calibration), or <see cref="OsSart"/> with the recipe's settings.</summary>
    private float[] ReconstructMu(RunContext run, Sinogram sinogram, ReconstructionGrid grid, IProgress<double>? progress)
    {
        CtAcquisitionRequest request = run.Request;
        return request.Recipe.Method == ReconstructionMethod.OsSart
            ? OsSart.ReconstructMu(sinogram, run.Geometry, grid, request.Recipe.OsSart, _maxThreads, progress, run.CancellationToken)
            : Fbp.ReconstructMu(sinogram, run.Geometry, KernelWindow(run), grid, _operators.Backprojector, _maxThreads, progress, run.CancellationToken);
    }

    private static string MethodName(SimulationRecipe r) => r.Method == ReconstructionMethod.OsSart ? "OS-SART" : "FBP";

    private static string MethodText(SimulationRecipe r) => r.Method == ReconstructionMethod.OsSart ? r.OsSart.KeyText() : "fbp";
}
