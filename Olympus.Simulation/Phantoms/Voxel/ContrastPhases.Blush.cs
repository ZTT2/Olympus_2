namespace Olympus.Simulation.Phantoms.Voxel;

public static partial class ContrastPhases
{
    /// <summary>
    /// The share of the blush's portal-venous iodine that has pooled over the grown blush (<see cref="BodyLesions.BlushPoolGrowth"/>) by
    /// the delayed phase (D219; assumed: extravasated contrast stays in the haematoma and spreads, so the pool grows and thins,
    /// Hamilton et al., RadioGraphics 2008;28:1603).
    /// </summary>
    public const double DelayedPoolShare = 0.5;

    /// <summary>
    /// The scales of a painted contrast blush's iodine at <paramref name="phase"/> (D219): its core (the painted blush) and the pooled
    /// rim round it. Non-contrast: none (the bleeding is there, but no contrast has been given). Arterial: the core as painted (contrast
    /// leaves the torn artery from the first pass; the painter's single pool is kept, its growth between phases is not modelled).
    /// Portal venous: as painted (the CT numbers D209 calibrated). Delayed: the core as painted and <see cref="DelayedPoolShare"/> of it
    /// over the pooled rim, so the blush is larger and its edge fainter.
    /// </summary>
    public static (double Core, double Pool) BlushScales(ContrastPhase phase) => phase switch
    {
        ContrastPhase.NonContrast => (0.0, 0.0),
        ContrastPhase.Delayed => (1.0, DelayedPoolShare),
        _ => (1.0, 0.0),
    };

    /// <summary>A content hash of a blush's voxels (part of the phase cache key).</summary>
    private static string BlushHash(IReadOnlyList<BlushVoxel> blush)
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var buffer = new byte[24];
        foreach (BlushVoxel b in blush)
        {
            BitConverter.TryWriteBytes(buffer.AsSpan(0, 8), b.Index);
            BitConverter.TryWriteBytes(buffer.AsSpan(8, 4), b.Core);
            BitConverter.TryWriteBytes(buffer.AsSpan(12, 4), b.Pooled);
            BitConverter.TryWriteBytes(buffer.AsSpan(16, 2), b.UnderHu);
            BitConverter.TryWriteBytes(buffer.AsSpan(18, 2), b.BlushHu);
            BitConverter.TryWriteBytes(buffer.AsSpan(20, 2), b.PaintedHu);
            sha.AppendData(buffer);
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
