using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Simulation;

/// <summary>How a simulated unit's scatter is simulated by default (plan §3.4 Physics toggles); stored by name.</summary>
public enum ScatterModel
{
    /// <summary>No scatter.</summary>
    Off,
    /// <summary>The fast kernel (convolution) estimate.</summary>
    Kernel,
    /// <summary>Monte Carlo transport.</summary>
    MonteCarlo,
}

/// <summary>
/// A simulated unit's physics defaults (glossary: Simulated unit physics defaults), the <c>SimulatedUnits.PhysicsJson</c> of a saved
/// one: what a new study's Physics starts with. The library's unit definition (<c>ParametersJson</c>) holds the hardware; these are
/// the simulation choices.
/// </summary>
public sealed record SimulatedUnitPhysics(ScatterModel Scatter, bool ScatterCorrection, bool BoneCorrection, bool Noise)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>
    /// The built-in simulated units' defaults: the Realistic recipe's physics (scatter on, the bone beam-hardening correction on,
    /// quantum noise on) with Monte Carlo scatter and scatter correction, as a scanner's own reconstruction corrects scatter.
    /// </summary>
    public static SimulatedUnitPhysics Default { get; } = new(ScatterModel.MonteCarlo, ScatterCorrection: true, BoneCorrection: true, Noise: true);

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>The defaults stored in <paramref name="json"/>; <see cref="Default"/> when it is empty or can't be read.</summary>
    public static SimulatedUnitPhysics FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}") return Default;
        try
        {
            return JsonSerializer.Deserialize<SimulatedUnitPhysics>(json, Options) ?? Default;
        }
        catch (JsonException)
        {
            return Default;
        }
    }
}
