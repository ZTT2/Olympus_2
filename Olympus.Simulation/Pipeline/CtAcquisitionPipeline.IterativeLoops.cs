using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// "Loop n of N" for the job strip (plan step 8.7): while SAFIRE-style or ADMIRE-style runs, the reconstruct stage's progress also carries
/// the loop of the current slice (<see cref="PipelineProgress.Loop"/> of <see cref="PipelineProgress.Loops"/>, N = raw-data loops + image
/// loops). The engine reports progress after every loop, each output slice taking an equal share (<see cref="SupportGrid"/>): SAFIRE-style
/// reports the seed and then each loop (<see cref="IrLoopPlan.LoopsPerSlice"/> reports a slice); ADMIRE-style reports the seed and the
/// raw-data loops of every sub-slice, then the image loops. The loop is read back from the reported fraction.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    private sealed class LoopProgress(RunContext run, int rawLoops, int imageLoops, int subSlices, int slices, IProgress<double> inner) : IProgress<double>
    {
        /// <summary>Rounding slack when a fraction is turned back into a whole number of reports.</summary>
        private const double Slack = 1e-9;

        /// <summary>Wraps <paramref name="inner"/> (the iterative part of the reconstruct stage) to tell <paramref name="run"/> the loop.</summary>
        public static IProgress<double> For(RunContext run, IterativeFingerprint plan, IrProfile engine, int rows, IProgress<double> inner)
        {
            int sub = engine == IrProfile.AdmireStyle ? Math.Max(1, run.SubSlicesPerSlice) : 1;
            int slices = Math.Max(1, rows / sub);
            run.IterativeLoop = (1, plan.RawLoops + plan.ImageLoops);
            return new LoopProgress(run, plan.RawLoops, plan.ImageLoops, sub, slices, inner);
        }

        /// <summary>Reports per output slice: the seed and Nr raw-data loops of each sub-slice, then Ni image loops.</summary>
        private int ReportsPerSlice => subSlices * (1 + rawLoops) + imageLoops;

        public void Report(double value)
        {
            run.IterativeLoop = (LoopOf(value), rawLoops + imageLoops);
            inner.Report(value);
        }

        /// <summary>The loop running after the reports up to <paramref name="value"/> (1-based, at most N).</summary>
        internal int LoopOf(double value)
        {
            int loops = rawLoops + imageLoops;
            double reports = Math.Clamp(value, 0.0, 1.0) * slices * ReportsPerSlice;
            int done = (int)Math.Floor(reports + Slack) % ReportsPerSlice;
            if (done == 0 && reports > Slack) return loops;   // a slice just finished
            int rawReports = subSlices * (1 + rawLoops);
            if (done < rawReports)
            {
                // SAFIRE-style: after the seed and k loops the (k + 1)-th runs; ADMIRE-style: the raw-data loops of all sub-slices together
                int raw = subSlices == 1 ? done : (int)Math.Ceiling((double)done / subSlices - Slack) - 1;
                return Math.Clamp(raw, 1, rawLoops);
            }
            return Math.Clamp(rawLoops + done - rawReports + 1, 1, loops);
        }
    }

    private sealed partial class RunContext
    {
        /// <summary>The iterative loop of the current slice and the loops per slice while SAFIRE-style or ADMIRE-style runs; null otherwise.</summary>
        public (int Loop, int Loops)? IterativeLoop { get; set; }
    }
}
