using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>
/// Keeps step images (and, later, test report template images) as PNG files under an Assets subfolder, e.g.
/// <c>TestSuites/images</c>. An image is stored once, scaled down to at most <c>maxPixels</c> on its long side, and
/// is named by its content so the same picture is never kept twice. The stored path (such as
/// <c>TestSuites/images/&lt;name&gt;.png</c>) is what a walkthrough step or a template block holds.
/// </summary>
public sealed class ContentImageStore
{
    /// <summary>Creates a store for one Assets subfolder.</summary>
    /// <param name="assetSubfolder">The folder under Assets, for example <c>TestSuites/images</c>.</param>
    /// <param name="maxPixels">The longest side an image is scaled down to.</param>
    public ContentImageStore(string assetSubfolder, int maxPixels = 1600)
    {
        throw new NotImplementedException();
    }

    /// <summary>Decodes any picture format, scales it down, saves it as PNG and returns its stored path, or null when it cannot be read as an image.</summary>
    public Task<string?> AddAsync(byte[] sourceBytes, CancellationToken ct) => throw new NotImplementedException();

    /// <summary>Saves PNG bytes that are already stored-format (for example from an imported file) and returns the stored path, or null when they are not a PNG.</summary>
    public Task<string?> AddStoredAsync(byte[] pngBytes, CancellationToken ct) => throw new NotImplementedException();

    /// <summary>The full file path of a stored path, or null when the path is empty or does not stay inside the Assets folder.</summary>
    public string? Resolve(string? storedPath) => throw new NotImplementedException();

    /// <summary>True when the stored path points at a file that exists.</summary>
    public bool Exists(string? storedPath) => throw new NotImplementedException();

    /// <summary>The bytes of a stored image, or null when the file is missing.</summary>
    public byte[]? ReadBytes(string? storedPath) => throw new NotImplementedException();

    /// <summary>Deletes stored images that no step or block refers to and that are older than the given time; returns how many were deleted.</summary>
    /// <param name="referenced">Every stored path still in use.</param>
    /// <param name="olderThan">Only files last written before this time are removed.</param>
    public int Sweep(IReadOnlySet<string> referenced, DateTime olderThan) => throw new NotImplementedException();
}
