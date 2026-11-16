namespace Olympus.Simulation.Gpu.Shaders;

/// <summary>Loads the embedded WGSL shaders (Shaders/*.wgsl) by file name.</summary>
internal static class ShaderSource
{
    private const string Prefix = "Olympus.Simulation.Gpu.Shaders.";

    /// <summary>The text of <paramref name="fileName"/>, e.g. "backproject.wgsl".</summary>
    public static string Load(string fileName)
    {
        using Stream stream = typeof(ShaderSource).Assembly.GetManifestResourceStream(Prefix + fileName)
            ?? throw new InvalidOperationException($"The shader {fileName} is not embedded in Olympus.Simulation.Gpu.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
