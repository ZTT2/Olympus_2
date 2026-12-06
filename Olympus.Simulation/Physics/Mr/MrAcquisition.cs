using System.Numerics;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// One 2D slice acquired on a Cartesian k-space grid and reconstructed by the inverse Fourier transform, from a finer object.
/// Readout runs along x (columns), phase encoding along y (rows); the caller transposes for the other phase-encode direction.
/// Each phase-encode line p is acquired at its own time t_p, and every object voxel contributes
/// m · e^(−(t_p − t_decay)·R) · e^(−i2π·Δf·(t_p − t_phase)) to that line, with R its relaxation rate (1/T2* for gradient-echo and EPI
/// readouts, 1/T2 for spin-echo trains) and Δf its off-resonance. This reproduces k-space truncation (Gibbs ringing, partial
/// volume), the T2/T2* blur of long echo trains, and the phase-encode shift and blur of EPI (Haacke et al. 1999, ch. 12 and 20;
/// Jezzard and Balaban, Magn Reson Med 1995;34:65-73). The readout is taken as instantaneous (its bandwidth is high, so
/// off-resonance shifts along it are below a pixel; fat's chemical shift is applied separately).
/// Positions: object voxel n of N with spacing d sits at (n − N/2)·d, image pixel j of M at (j − M/2)·FOV/M, k line p at
/// (p − M/2)/FOV, so both are centred on 0. A uniform object of magnetisation 1 gives image values ≈ 1.
/// </summary>
public static class MrAcquisition
{
    /// <summary>
    /// The complex image (<paramref name="mx"/> × <paramref name="my"/>, x fastest) of the object <paramref name="magnetisation"/>
    /// (<paramref name="nx"/> × <paramref name="ny"/> with spacings in mm). <paramref name="lineTimesMs"/> gives each of the
    /// <paramref name="my"/> phase-encode lines its acquisition time after excitation, or NaN for a line not acquired (partial
    /// Fourier, zero-filled). <paramref name="decayReferenceMs"/> is the time at which the object's magnetisation is given (the
    /// effective TE, since the signal models include e^(−TE/T2)); <paramref name="phaseReferenceMs"/> is when off-resonance phase is
    /// zero (0 for a gradient echo, TE for a spin echo). <paramref name="decayPerMs"/> and <paramref name="offResonanceHz"/> may be
    /// empty for none. Motion (D267): with <paramref name="motionWeight"/> (per object voxel, 0–1) and <paramref name="lineShiftMm"/> (per
    /// phase-encode line), each voxel sits <c>weight × shift</c> further along the phase-encode axis while its line is acquired, so a
    /// periodic shift puts ghosts along that axis (Wood and Henkelman, Med Phys 1985;12:143-151). Weights are taken in eighths. With <paramref name="symmetricDecay"/> (spin-echo
    /// EPI, D268) a line's decay goes with |t − <paramref name="decayReferenceMs"/>|: the reversible T2′ dephasing is refocused at the spin echo
    /// and grows either side of it, so the lines before the echo are not brightened (which, for lung's T2* of about 2 ms, blew them up).
    /// </summary>
    public static Complex[] Acquire(
        ReadOnlySpan<Complex> magnetisation, ReadOnlySpan<float> decayPerMs, ReadOnlySpan<float> offResonanceHz,
        int nx, int ny, double dxMm, double dyMm,
        int mx, int my, double fovXMm, double fovYMm,
        ReadOnlySpan<double> lineTimesMs, double decayReferenceMs, double phaseReferenceMs,
        int maxDop = -1, CancellationToken cancellationToken = default,
        ReadOnlySpan<float> motionWeight = default, ReadOnlySpan<double> lineShiftMm = default, bool symmetricDecay = false)
    {
        int n = nx * ny;
        if (nx < 1 || ny < 1 || mx < 1 || my < 1) throw new ArgumentOutOfRangeException(nameof(nx), "Grid and matrix sizes must be positive.");
        if (magnetisation.Length != n) throw new ArgumentException("The object must hold nx·ny values.", nameof(magnetisation));
        if (decayPerMs.Length != 0 && decayPerMs.Length != n) throw new ArgumentException("The decay map must be empty or match the object.", nameof(decayPerMs));
        if (offResonanceHz.Length != 0 && offResonanceHz.Length != n) throw new ArgumentException("The off-resonance map must be empty or match the object.", nameof(offResonanceHz));
        if (lineTimesMs.Length != my) throw new ArgumentException("Give one time per phase-encode line.", nameof(lineTimesMs));
        if (!(dxMm > 0 && dyMm > 0 && fovXMm > 0 && fovYMm > 0)) throw new ArgumentOutOfRangeException(nameof(dxMm), "Spacings and FOVs must be positive.");

        bool moving = motionWeight.Length != 0 && lineShiftMm.Length != 0;
        if (moving && motionWeight.Length != n) throw new ArgumentException("The motion weights must match the object.", nameof(motionWeight));
        if (moving && lineShiftMm.Length != my) throw new ArgumentException("Give one shift per phase-encode line.", nameof(lineShiftMm));
        const int Levels = 8;
        byte[] level = [];
        Complex[] shiftFactor = [];
        if (moving)
        {
            level = new byte[n];
            for (int v = 0; v < n; v++) level[v] = (byte)Math.Clamp(Math.Round(motionWeight[v] * Levels), 0, Levels);
            shiftFactor = new Complex[my * (Levels + 1)];
            for (int p = 0; p < my; p++)
            {
                double k = (p - my / 2) / fovYMm;
                for (int l = 0; l <= Levels; l++)
                    shiftFactor[p * (Levels + 1) + l] = Complex.FromPolarCoordinates(1, -2 * Math.PI * k * lineShiftMm[p] * l / Levels);
            }
        }
        Complex[] m = magnetisation.ToArray();
        float[] r = decayPerMs.ToArray();
        float[] df = offResonanceHz.ToArray();
        double[] times = lineTimesMs.ToArray();
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxDop, CancellationToken = cancellationToken };

        // Encoding tables: e^(−i2π k y) for the phase-encode lines and e^(+i2π k y_j) for the reconstruction (DFT pairs).
        Complex[] peEncode = Table(my, fovYMm, ny, dyMm, sign: -1);                 // [p, y]
        Complex[] peDecode = Table(my, fovYMm, my, fovYMm / my, sign: +1);          // [p, j]
        Complex[] roEncode = Table(mx, fovXMm, nx, dxMm, sign: -1);                 // [k, x]
        Complex[] roDecode = Table(mx, fovXMm, mx, fovXMm / mx, sign: +1);          // [k, i]

        // When every acquired line has the same time (one echo per excitation), the decay and phase do not depend on the line:
        // apply them to the object once.
        double first = times.FirstOrDefault(t => !double.IsNaN(t), double.NaN);
        bool uniform = !double.IsNaN(first) && times.All(t => double.IsNaN(t) || t == first);
        if (uniform)
        {
            for (int v = 0; v < n; v++)
                m[v] = Weighted(m[v], r, df, v, first, decayReferenceMs, phaseReferenceMs, symmetricDecay);
            r = [];
            df = [];
        }

        // Phase encoding per object column x: S_x(p) = Σ_y m·decay·phase·e^(−i2π k_p y)·dy, then reconstructed to image rows j.
        var columns = new Complex[my * nx]; // [j, x]: image row j, object column x
        Parallel.For(0, nx, options, () => new Complex[my], (x, _, line) =>
        {
            Array.Clear(line);
            for (int p = 0; p < my; p++)
            {
                double t = times[p];
                if (double.IsNaN(t)) continue;
                Complex sum = Complex.Zero;
                int encodeRow = p * ny;
                for (int y = 0; y < ny; y++)
                {
                    int v = y * nx + x;
                    Complex value = m[v];
                    if (value == Complex.Zero) continue;
                    if (r.Length != 0 || df.Length != 0) value = Weighted(value, r, df, v, t, decayReferenceMs, phaseReferenceMs, symmetricDecay);
                    if (moving && level[v] != 0) value *= shiftFactor[p * (Levels + 1) + level[v]];
                    sum += value * peEncode[encodeRow + y];
                }
                line[p] = sum * dyMm;
            }
            for (int j = 0; j < my; j++)
            {
                Complex pixel = Complex.Zero;
                for (int p = 0; p < my; p++) pixel += line[p] * peDecode[p * my + j];
                columns[j * nx + x] = pixel / fovYMm;
            }
            return line;
        }, _ => { });

        // Readout: per image row, truncate along x to mx samples and reconstruct.
        var image = new Complex[my * mx];
        Parallel.For(0, my, options, () => new Complex[mx], (j, _, k) =>
        {
            int row = j * nx;
            for (int q = 0; q < mx; q++)
            {
                Complex sum = Complex.Zero;
                int encodeRow = q * nx;
                for (int x = 0; x < nx; x++) sum += columns[row + x] * roEncode[encodeRow + x];
                k[q] = sum * dxMm;
            }
            for (int i = 0; i < mx; i++)
            {
                Complex pixel = Complex.Zero;
                for (int q = 0; q < mx; q++) pixel += k[q] * roDecode[q * mx + i];
                image[j * mx + i] = pixel / fovXMm;
            }
            return k;
        }, _ => { });
        return image;
    }

    /// <summary>
    /// Acquisition times of the phase-encode lines of a single-shot EPI with linear, centric-at-TE ordering: line p is read at
    /// TE + (p − M/2)·ESP/R, where R is the in-plane acceleration (the acquired lines are R apart, so the effective spacing is
    /// ESP/R). Lines before <paramref name="firstLine"/> are not acquired (partial Fourier) and are NaN.
    /// </summary>
    public static double[] EpiLineTimes(int my, double teMs, double echoSpacingMs, int acceleration = 1, int firstLine = 0)
    {
        if (my < 2) throw new ArgumentOutOfRangeException(nameof(my), my, "Need at least two lines.");
        if (!(echoSpacingMs > 0)) throw new ArgumentOutOfRangeException(nameof(echoSpacingMs), echoSpacingMs, "The echo spacing must be positive.");
        if (acceleration < 1) throw new ArgumentOutOfRangeException(nameof(acceleration), acceleration, "Acceleration must be at least 1.");
        if (firstLine < 0 || firstLine >= my / 2) throw new ArgumentOutOfRangeException(nameof(firstLine), firstLine, "Partial Fourier must keep the centre of k-space.");
        var t = new double[my];
        for (int p = 0; p < my; p++) t[p] = p < firstLine ? double.NaN : teMs + (p - my / 2) * echoSpacingMs / acceleration;
        return t;
    }

    /// <summary>All lines at one time (a single spin or gradient echo per excitation: no blur along the phase-encode direction).</summary>
    public static double[] SingleEchoLineTimes(int my, double teMs) => Enumerable.Repeat(teMs, my).ToArray();

    /// <summary>
    /// Echo times of the phase-encode lines of a turbo spin echo with linear ordering in <paramref name="echoTrainLength"/>
    /// segments, one segment per echo: the order is shifted cyclically so that the centre segment gets the echo nearest
    /// <paramref name="teEffMs"/> and the segments after it the later echoes, wrapping to the earliest echoes at the edge of
    /// k-space (Bernstein et al. 2004, ch. 16.4). Every echo is used once.
    /// </summary>
    public static double[] TurboSpinEchoLineTimes(int my, int echoTrainLength, double echoSpacingMs, double teEffMs)
    {
        if (echoTrainLength < 1 || echoTrainLength > my) throw new ArgumentOutOfRangeException(nameof(echoTrainLength), echoTrainLength, "1 ≤ ETL ≤ lines.");
        if (!(echoSpacingMs > 0)) throw new ArgumentOutOfRangeException(nameof(echoSpacingMs), echoSpacingMs, "The echo spacing must be positive.");
        int centreEcho = Math.Clamp((int)Math.Round(teEffMs / echoSpacingMs), 1, echoTrainLength);
        int centreSegment = my / 2 * echoTrainLength / my;
        var t = new double[my];
        for (int p = 0; p < my; p++)
        {
            int segment = p * echoTrainLength / my;
            int echo = ((centreEcho - 1 + segment - centreSegment) % echoTrainLength + echoTrainLength) % echoTrainLength + 1;
            t[p] = echo * echoSpacingMs;
        }
        return t;
    }

    private static Complex Weighted(Complex value, float[] r, float[] df, int v, double t, double decayReferenceMs, double phaseReferenceMs, bool symmetric)
    {
        double dt = t - decayReferenceMs;
        if (symmetric) dt = Math.Abs(dt); // a spin echo's reversible dephasing peaks at the echo and decays both ways (D268)
        double amplitude = r.Length == 0 ? 1 : Math.Exp(-dt * r[v]);
        if (df.Length != 0 && df[v] != 0)
            return value * Complex.FromPolarCoordinates(amplitude, -2 * Math.PI * df[v] * (t - phaseReferenceMs) * 1e-3);
        return value * amplitude;
    }

    private static Complex[] Table(int kCount, double fovMm, int positions, double spacingMm, int sign)
    {
        var table = new Complex[kCount * positions];
        for (int p = 0; p < kCount; p++)
        {
            double k = (p - kCount / 2) / fovMm;
            for (int y = 0; y < positions; y++)
                table[p * positions + y] = Complex.FromPolarCoordinates(1, sign * 2 * Math.PI * k * (y - positions / 2) * spacingMm);
        }
        return table;
    }
}
