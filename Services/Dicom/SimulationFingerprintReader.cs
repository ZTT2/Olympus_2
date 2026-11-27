using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>Reads what a simulated file's fingerprint (the Olympus private block, <see cref="DicomSimulationWriter.FingerprintTag"/>) says about how it was made.</summary>
public static class SimulationFingerprintReader
{
    /// <summary>
    /// Whether the recipe that made the file at <paramref name="path"/> added quantum noise; null when the file has no readable fingerprint
    /// (a real file, a damaged or older one).
    /// </summary>
    public static bool? QuantumNoise(string path)
    {
        try
        {
            DicomSetup.EnsureInitialised();
            var ds = DicomFile.Open(path, FileReadOption.SkipLargeTags).Dataset;
            var element = ds.OfType<DicomElement>().FirstOrDefault(e => e.Tag.Group == DicomSimulationWriter.FingerprintTag.Group && e.Tag.Element == DicomSimulationWriter.FingerprintTag.Element);
            if (element is null) return null;
            using var json = JsonDocument.Parse(element.Get<string>(0));
            return json.RootElement.TryGetProperty("recipeSettings", out var recipe) && recipe.TryGetProperty("quantumNoise", out var flag)
                && flag.ValueKind is JsonValueKind.True or JsonValueKind.False ? flag.GetBoolean() : null;
        }
        catch (Exception e) when (e is IOException or DicomFileException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
