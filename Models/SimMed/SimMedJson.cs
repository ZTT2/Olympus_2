using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// The JSON of Sim Med storage (D152): scenarios, saved drugs and comorbidities, the patient, the event log and the trend.
/// Enums are written by name and computed properties are left out, so a stored value reads back the same after the code
/// grows. <see cref="Version"/> is written in a scenario file so an import can refuse one from a newer Olympus.
/// </summary>
public static class SimMedJson
{
    /// <summary>The format of a scenario file (<c>.olympus-scenario.json</c>).</summary>
    public const int Version = 1;

    public const string FileExtension = ".olympus-scenario.json";

    public static readonly JsonSerializerOptions Options = Create(indented: false);

    /// <summary>For files a person may open: indented.</summary>
    public static readonly JsonSerializerOptions FileOptions = Create(indented: true);

    private static JsonSerializerOptions Create(bool indented)
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = indented,
            IgnoreReadOnlyProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        o.Converters.Add(new JsonStringEnumConverter());
        o.Converters.Add(new ComorbiditySetConverter());
        return o;
    }

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Reads a stored value; throws <see cref="JsonException"/> when the JSON is not one.</summary>
    public static T Read<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException($"No {typeof(T).Name} in the stored JSON.");

    /// <summary>A scenario file: the format version, the scenario and the saved drugs and comorbidities it uses.</summary>
    public sealed record ScenarioFile(
        int Version,
        Scenario Scenario,
        IReadOnlyList<SimDrug>? Drugs = null,
        IReadOnlyList<CustomComorbidity>? Comorbidities = null);

    /// <summary>The file text of a scenario with the saved drugs and comorbidities it refers to.</summary>
    public static string WriteFile(Scenario scenario)
    {
        var drugs = UsedDrugs(scenario).ToList();
        var comorbid = scenario.Patient.CustomComorbidities.ToList();
        return JsonSerializer.Serialize(new ScenarioFile(Version, scenario, drugs.Count == 0 ? null : drugs,
            comorbid.Count == 0 ? null : comorbid), FileOptions);
    }

    /// <summary>Reads a scenario file; throws <see cref="JsonException"/> (with a sentence for the person) when it is not one.</summary>
    public static ScenarioFile ReadFile(string text)
    {
        ScenarioFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ScenarioFile>(text, Options);
        }
        catch (JsonException e)
        {
            throw new JsonException("This file isn't an Olympus scenario.", e);
        }

        if (file?.Scenario is null) throw new JsonException("This file isn't an Olympus scenario.");
        if (file.Version > Version) throw new JsonException("This scenario was saved by a newer Olympus. Update Olympus to open it.");
        return file;
    }

    /// <summary>The saved drugs a scenario's expected actions and triggers refer to.</summary>
    public static IEnumerable<SimDrug> UsedDrugs(Scenario scenario) =>
        scenario.Phases.SelectMany(p => p.Triggers.Select(t => t.ActionKey).Concat(p.Expected.Select(e => e.ActionKey)))
            .OfType<string>()
            .Where(k => k.StartsWith(SimDrugs.CustomPrefix, StringComparison.Ordinal))
            .Distinct()
            .Select(SimDrugs.Find)
            .OfType<SimDrug>();

    /// <summary>The comorbidity set as an array of names.</summary>
    private sealed class ComorbiditySetConverter : JsonConverter<IReadOnlySet<Comorbidity>>
    {
        public override IReadOnlySet<Comorbidity> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var set = new HashSet<Comorbidity>();
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a list of comorbidities.");
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                // A name this version doesn't know (from a newer Olympus) is skipped, not an error.
                if (reader.TokenType == JsonTokenType.String && Enum.TryParse<Comorbidity>(reader.GetString(), out var c)) set.Add(c);
            return set;
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlySet<Comorbidity> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var c in value.OrderBy(c => c)) writer.WriteStringValue(c.ToString());
            writer.WriteEndArray();
        }
    }
}
