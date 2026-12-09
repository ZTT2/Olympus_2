using System;
using System.Linq;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Services.Simulation;

/// <summary>The queue in the jobs flyout (SRD-08): each acquisition's set-up estimate, and Move to Top for a waiting job.</summary>
public static partial class SimulationJobs
{
    /// <summary>
    /// Moves a waiting acquisition or reconstruction ahead of every other waiting one of the heavy queue, so it runs next (the running
    /// job is not stopped). False when the job is not waiting there or is already first.
    /// </summary>
    public static bool MoveToTop(long jobId)
    {
        lock (Gate)
        {
            var job = Active.FirstOrDefault(j => j.Id == jobId);
            if (job is not { State: SimulationJobState.Queued } || !IsHeavy(job.Kind) || job.CancelRequested) return false;
            var first = Active.FindIndex(j => IsHeavy(j.Kind) && j.State == SimulationJobState.Queued);
            var at = Active.IndexOf(job);
            if (first < 0 || first == at) return false;
            Active.RemoveAt(at);
            Active.Insert(first, job);
        }

        RaiseChanged();
        return true;
    }

    /// <summary>The set-up estimate of <paramref name="request"/> on this computer, s; null when it can't be made.</summary>
    private static double? EstimateFor(CtAcquisitionRequest request)
    {
        try
        {
            return SimulationEstimates.TimeOnThisComputer(request).Seconds;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
