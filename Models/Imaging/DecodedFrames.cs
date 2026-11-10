using System.Threading;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// The frames of one imported series that have been decoded ahead of viewing (the preload after an import).
/// Written from many threads, read from the panes; a frame that is not here yet is decoded on demand.
/// </summary>
public sealed class DecodedFrames
{
    private readonly ImageFrame?[] _frames;
    private int _count;

    public DecodedFrames(int frameCount) => _frames = new ImageFrame?[frameCount < 0 ? 0 : frameCount];

    /// <summary>How many frames are held.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>The decoded frame at <paramref name="index"/>, or null when it has not been preloaded.</summary>
    public ImageFrame? Get(int index) =>
        (uint)index < (uint)_frames.Length ? Volatile.Read(ref _frames[index]) : null;

    public void Set(int index, ImageFrame frame)
    {
        if ((uint)index >= (uint)_frames.Length) return;
        if (Interlocked.Exchange(ref _frames[index], frame) is null) Interlocked.Increment(ref _count);
    }

    /// <summary>Lets go of every frame (the series is no longer shown anywhere).</summary>
    public void Clear()
    {
        for (var i = 0; i < _frames.Length; i++)
            if (Interlocked.Exchange(ref _frames[i], null) is not null) Interlocked.Decrement(ref _count);
    }
}
