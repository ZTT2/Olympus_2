using System;
using System.Text.Json;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>
/// What the Primary, Scatter and Noise nodes of the Pipeline canvas say (lead check W2): the recipe that actually ran for an acquired
/// study (read from its fingerprint), otherwise the recipe its set-up would run (<see cref="SimulationRequestMapper.RecipeFor"/>: a
/// Preview-quality set-up has no scatter whatever the scatter model, so the Scatter node says "Off in Preview", never "Monte Carlo").
/// </summary>
/// <param name="IsPreview">The Preview recipe ran (or would run).</param>
/// <param name="Scatter">The scatter model of the scatter stage (<see cref="ScatterModel.Off"/>: the stage did not run).</param>
/// <param name="ScatterCorrection">The kernel scatter correction was applied (only when the scatter stage ran).</param>
/// <param name="Noise">Quantum noise was added.</param>
public sealed record PipelineRunValues(bool IsPreview, ScatterModel Scatter, bool ScatterCorrection, bool Noise)
{
    /// <summary>The Scatter node of a Preview recipe: Preview never simulates scatter.</summary>
    public const string ScatterOffInPreview = "Off in Preview";

    /// <summary>A stage that did not run (scatter off in Realistic, noise off).</summary>
    public const string OffText = "Off";

    /// <summary>The Noise node when noise was added.</summary>
    public const string NoiseOnText = "Quantum and electronic";

    /// <summary>The Primary node's quality words.</summary>
    public const string PreviewQualityText = "Preview quality", RealisticQualityText = "Realistic quality";

    /// <summary>The Primary node: the quality of the recipe.</summary>
    public string PrimaryText => IsPreview ? PreviewQualityText : RealisticQualityText;

    /// <summary>The Scatter node: "Off in Preview", "Off", or the model's label with "· corrected" when the correction was applied.</summary>
    public string ScatterText(Func<ScatterModel, string> label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (Scatter == ScatterModel.Off) return IsPreview ? ScatterOffInPreview : OffText;
        return ScatterCorrection ? label(Scatter) + " · corrected" : label(Scatter);
    }

    /// <summary>The Noise node: "Quantum and electronic" or "Off".</summary>
    public string NoiseText => Noise ? NoiseOnText : OffText;

    /// <summary>The recipe a set-up runs: its quality with its physics, through the request mapper's one rule.</summary>
    public static PipelineRunValues FromSetup(SimulationQuality quality, StudyPhysics physics)
    {
        ArgumentNullException.ThrowIfNull(physics);
        var recipe = SimulationRequestMapper.RecipeFor(quality, physics);
        var scatter = Enum.Parse<ScatterModel>(recipe.Scatter.ToString());
        return new(recipe.Name == SimulationRecipe.Preview.Name, scatter, scatter != ScatterModel.Off && recipe.ScatterCorrection.Enabled, recipe.QuantumNoise);
    }

    /// <summary>
    /// The recipe recorded in an acquisition's fingerprint (its <c>recipeSettings</c>: name, scatter model, scatter correction and quantum
    /// noise); null when there is none or it can't be read (an older study), so the caller falls back to the set-up.
    /// </summary>
    public static PipelineRunValues? FromFingerprint(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("recipeSettings", out var recipe) || recipe.ValueKind != JsonValueKind.Object
                || !recipe.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !recipe.TryGetProperty("scatter", out var scatterText) || scatterText.ValueKind != JsonValueKind.String
                || !Enum.TryParse<ScatterModel>(scatterText.GetString(), ignoreCase: true, out var scatter))
                return null;
            var noise = recipe.TryGetProperty("quantumNoise", out var n) && n.ValueKind == JsonValueKind.True;
            // the correction's own switch (on unless the recipe turned it off); it applies only when the scatter stage ran
            var correction = !(recipe.TryGetProperty("scatterCorrection", out var c) && c.ValueKind == JsonValueKind.Object
                               && c.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False);
            return new(name.GetString() == SimulationRecipe.Preview.Name, scatter, scatter != ScatterModel.Off && correction, noise);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
