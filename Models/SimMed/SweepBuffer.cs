using System;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The samples of one patient monitor trace across the screen. New samples overwrite the oldest from left to right and
/// wrap, like a monitor's sweep; <see cref="WriteIndex"/> is where the next one goes (the sweep cursor).
/// </summary>
public sealed class SweepBuffer
{
    private readonly float[] _samples;

    public SweepBuffer(int length, float fill = float.NaN)
    {
        if (length < 2) throw new ArgumentOutOfRangeException(nameof(length), "A sweep needs at least two samples.");
        _samples = new float[length];
        Array.Fill(_samples, fill);
    }

    public int Length => _samples.Length;

    /// <summary>Where the next sample is written.</summary>
    public int WriteIndex { get; private set; }

    /// <summary>The sample at <paramref name="index"/>; NaN where nothing has been drawn yet.</summary>
    public float this[int index] => _samples[index];

    /// <summary>Changes on every write, so a view can tell the trace has moved.</summary>
    public long Written { get; private set; }

    public void Add(double value)
    {
        _samples[WriteIndex] = (float)value;
        WriteIndex = (WriteIndex + 1) % _samples.Length;
        Written++;
    }
}
