using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Transport;

public sealed partial class MonteCarloScatter
{
    /// <summary>Start a tracked photon this far inside the grid surface, mm.</summary>
    private const double EntryNudgeMm = 1e-7;

    /// <summary>Per-batch scratch buffers (one batch = one thread at a time).</summary>
    private sealed class Scratch(int materials, int bins)
    {
        public readonly double[] MuPerDensity = new double[materials]; // (μ/ρ)·0.1 at the current energy, 1/mm per g/cm³
        public readonly double[] MassAtt = new double[materials]; // μ/ρ at the current energy, cm²/g
        public readonly double[] Area = new double[materials];
        public readonly int[] PairMaterial = new int[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairDensity = new double[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairCoh = new double[TransportGrid.SlotsPerVoxel];
        public readonly double[] PairInc = new double[TransportGrid.SlotsPerVoxel];
        /// <summary>The identity between scores: each score's partial shuffle is undone after it (see <see cref="Score"/>).</summary>
        public readonly int[] Permutation = Enumerable.Range(0, bins).ToArray();

        /// <summary>The swap partner of each step of the current score's partial shuffle.</summary>
        public readonly int[] Swaps = new int[bins];
    }

    private ScatterTally RunBatch(ulong seed, ulong stream, CancellationToken ct)
    {
        var rng = new TransportRandom(seed, stream, Options.RandomDomain);
        var t = new ScatterTally(_bins) { Histories = Options.HistoriesPerBatch };
        var s = new Scratch(Grid.Materials.Count, _bins);
        ScatterSource src = Source;
        double area = src.ApertureAreaMm2, d = src.ApertureDistanceMm;
        for (int h = 0; h < Options.HistoriesPerBatch; h++)
        {
            if (h % CancelCheckInterval == 0) ct.ThrowIfCancellationRequested();
            rng.StartHistory((uint)h); // one substream per history: correlated sampling for A/B
            double a = (2.0 * rng.Next() - 1.0) * src.HalfWidth1Mm, b = (2.0 * rng.Next() - 1.0) * src.HalfWidth2Mm;
            int sb = src.SpectrumBin(a);
            double e = src.Spectrum.Sample(sb, ref rng);
            Vec3 dir = src.Axis * d + src.Axis1 * a + src.Axis2 * b;
            double r = dir.Length;
            Vec3 u = dir * (1.0 / r);
            double cosT = d / r, w0 = area * cosT * cosT * cosT / (d * d) * src.Spectrum.Fluence(sb);
            Transport(ref rng, t, s, src.PositionMm, u, e, w0);
        }
        return t;
    }

    private void Transport(ref TransportRandom rng, ScatterTally t, Scratch s, Vec3 start, Vec3 u, double e, double w0)
    {
        if (!Grid.Clip(start, u, 0.0, double.PositiveInfinity, out double tIn, out _))
        {
            if (Options.TallyUncollided) TallyUncollided(t, start, u, e, w0);
            return;
        }
        Vec3 p = start + u * (tIn + EntryNudgeMm);
        double w = w0;
        int order = 0;
        SetEnergy(s, e);
        while (true)
        {
            if (!Grid.Track(ref p, u, s.MuPerDensity, ref rng, out int voxel))
            {
                if (order == 0 && Options.TallyUncollided) TallyUncollided(t, p, u, e, w0);
                return;
            }
            t.RealCollisions++;
            int n = Grid.VoxelPairs(voxel, s.PairMaterial, s.PairDensity);
            double coh = 0.0, inc = 0.0, tot = 0.0;
            for (int j = 0; j < n; j++)
            {
                TransportMaterial m = Grid.Materials[s.PairMaterial[j]];
                s.PairCoh[j] = s.PairDensity[j] * m.Coherent(e);
                s.PairInc[j] = s.PairDensity[j] * m.Incoherent(e);
                coh += s.PairCoh[j];
                inc += s.PairInc[j];
                tot += s.PairDensity[j] * s.MassAtt[s.PairMaterial[j]];
            }
            if (!(tot > 0)) return;
            Score(ref rng, t, s, p, u, e, w / tot, n, order + 1);
            w *= (coh + inc) / tot;
            // choose the process and the material it happens in, proportional to ρ_j·σ_j
            double pick = rng.Next() * (coh + inc), c;
            bool compton = pick < inc;
            double acc = 0.0;
            int jm = n - 1;
            for (int j = 0; j < n; j++)
            {
                acc += compton ? s.PairInc[j] : s.PairCoh[j];
                if ((compton ? pick : pick - inc) < acc) { jm = j; break; }
            }
            TransportMaterial mat = Grid.Materials[s.PairMaterial[jm]];
            if (compton)
            {
                c = mat.SampleCompton(e, ref rng, out double q);
                e *= q;
            }
            else c = mat.SampleRayleigh(e, ref rng);
            u = Rotate(u, c, 2.0 * Math.PI * rng.Next());
            order++;
            if (e < Options.CutoffKeV) return;
            if (compton) SetEnergy(s, e);
            if (w < Options.RouletteWeightFraction * w0)
            {
                if (rng.Next() < Options.RouletteSurvival) w /= Options.RouletteSurvival;
                else return;
            }
        }
    }

    private void SetEnergy(Scratch s, double e)
    {
        for (int m = 0; m < s.MassAtt.Length; m++)
        {
            s.MassAtt[m] = Grid.Materials[m].Total(e);
            s.MuPerDensity[m] = s.MassAtt[m] * TransportGrid.CmPerMm;
        }
    }

    /// <summary>
    /// Forced detection from a collision at <paramref name="p"/>; <paramref name="wOverTot"/> = weight / Σ ρ_j (μ/ρ)_j. The subset of k
    /// bins is a partial Fisher–Yates shuffle of the identity drawn from this history's substream; the swaps are undone afterwards, so
    /// every score starts from the identity and a history's bins depend only on its own numbers (not on the histories before it in
    /// the batch, which would break history-by-history correlated sampling).
    /// </summary>
    private void Score(ref TransportRandom rng, ScatterTally t, Scratch s, Vec3 p, Vec3 u, double e, double wOverTot, int pairs, int order)
    {
        int nb = _bins, k = Options.ForcedDetectionBins <= 0 || Options.ForcedDetectionBins >= nb ? nb : Options.ForcedDetectionBins;
        ScoreBins(ref rng, t, s, p, u, e, wOverTot, pairs, order, nb, k);
        if (k == nb) return;
        int[] perm = s.Permutation, swaps = s.Swaps;
        for (int n = k - 1; n >= 0; n--) (perm[n], perm[swaps[n]]) = (perm[swaps[n]], perm[n]);
    }

    private void ScoreBins(ref TransportRandom rng, ScatterTally t, Scratch s, Vec3 p, Vec3 u, double e, double wOverTot, int pairs, int order, int nb, int k)
    {
        double selection = (double)nb / k;
        double re = ResponseAt(e);
        int[] perm = s.Permutation;
        for (int n = 0; n < k; n++)
        {
            int bin;
            if (k == nb) bin = n;
            else
            {
                int r = n + (int)(rng.Next() * (nb - n));
                if (r >= nb) r = nb - 1;
                (perm[n], perm[r]) = (perm[r], perm[n]);
                s.Swaps[n] = r;
                bin = perm[n];
            }
            Vec3 d = Detector.Centre(bin), v = d - p;
            double r2 = v.Dot(v), rr = Math.Sqrt(r2);
            Vec3 om = v * (1.0 / rr);
            double cosDet = -om.Dot(Detector.FaceNormal(d));
            if (!(cosDet > 0)) continue;
            double acc = Acceptance?.Invoke(bin, om) ?? 1.0;
            if (!(acc > 0)) continue;
            double c = u.Dot(om);
            Array.Clear(s.Area);
            Grid.ArealDensity(p, d, s.Area);
            double sumC = 0.0, sumR = 0.0, q = 1.0;
            for (int j = 0; j < pairs; j++)
            {
                Grid.Materials[s.PairMaterial[j]].AngularDensities(e, c, out double pc, out double pr, out q);
                sumC += s.PairInc[j] * pc;
                sumR += s.PairCoh[j] * pr;
            }
            double e2 = e * q, muE = 0.0, muE2 = 0.0;
            for (int m = 0; m < s.Area.Length; m++)
            {
                if (s.Area[m] == 0.0) continue;
                muE += s.Area[m] * s.MassAtt[m];
                muE2 += s.Area[m] * Grid.Materials[m].Total(e2);
            }
            double g = wOverTot * cosDet / r2 * selection * acc;
            double score = g * (sumC * Math.Exp(-muE2) * ResponseAt(e2) + sumR * Math.Exp(-muE) * re);
            t.Scatter[bin] += score;
            if (order == 1) t.SingleScatter[bin] += score;
        }
    }

    private void TallyUncollided(ScatterTally t, Vec3 p, Vec3 u, double e, double w0)
    {
        if (!Detector.TryCross(p, u, out int bin)) return;
        double acc = Acceptance?.Invoke(bin, u) ?? 1.0;
        t.Uncollided[bin] += w0 * ResponseAt(e) * acc / Detector.BinAreaMm2(bin);
    }
}
