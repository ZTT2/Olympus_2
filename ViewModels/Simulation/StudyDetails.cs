using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>One line of the Details tab: a label and its value (read-only, selectable text).</summary>
public sealed record DetailRow(string Label, string Value);

/// <summary>
/// The Details tab's lines (step 6.7): the recipe of the reconstruction on screen and its fingerprint made readable — the back end of each
/// stage and whether it came from the stage cache, the seed, the Monte Carlo histories and the smoothing σ used, the library and physics
/// data versions, the platform and the timings. Pure: from the stored JSON and the study.
/// </summary>
public static class StudyDetails
{
    /// <summary>The recipe lines: phantom, simulated unit, technique, quality, reconstruction and files.</summary>
    public static IReadOnlyList<DetailRow> Recipe(SimulatedStudy study, StudySettings? settings, ReconstructionRow? shown)
    {
        ArgumentNullException.ThrowIfNull(study);
        var c = CultureInfo.CurrentCulture;
        var recipe = StudyStates.RecipeOf(study);
        var rows = new List<DetailRow> { new("Synthetic phantom", recipe[0].Text), new("Simulated unit", recipe[1].Text) };
        if (settings is not null)
        {
            rows.Add(new("Technique", string.Create(c, $"{settings.Kv:0.#} kV · {settings.MAs:0.#} mAs · {settings.RotationTimeS:0.##} s · {settings.Bowtie} bowtie")));
            rows.Add(new("Collimation", string.Create(c, $"{settings.Rows} × {settings.RowWidthMm:0.###} mm")));
        }
        rows.Add(new("Quality", study.Quality.ToString()));
        if (shown is { Settings: { } r })
        {
            rows.Add(new("Reconstruction", shown.Name));
            rows.Add(new("Method", r.MethodText));
            rows.Add(new("Image", r.ImageText));
            rows.Add(new("Files", shown.HasFiles ? shown.Folder : "Not on this computer"));
        }
        if (study.DurationSeconds is { } seconds) rows.Add(new("Acquired in", SimulationEstimates.DurationText(seconds)));
        if (ReconstructionSettings.DurationIn(shown?.ParametersJson) is { } reconstructed) rows.Add(new("Reconstructed in", SimulationEstimates.DurationText(reconstructed)));
        return rows;
    }

    /// <summary>The fingerprint's lines; empty when there is none or it can't be read.</summary>
    public static IReadOnlyList<DetailRow> Fingerprint(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return [];
            var c = CultureInfo.CurrentCulture;
            var rows = new List<DetailRow>();
            rows.Add(new("Recipe", Str(root, "recipe") ?? "?"));
            if (root.TryGetProperty("seed", out var seed)) rows.Add(new("Seed", seed.ToString()));
            rows.AddRange(KernelDetails.Rows(json));
            rows.AddRange(IterativeDetails.Rows(json));
            if (root.TryGetProperty("stages", out var stages) && stages.ValueKind == JsonValueKind.Array)
                foreach (var stage in stages.EnumerateArray())
                {
                    var name = Str(stage, "stage") ?? "?";
                    var text = Bool(stage, "skipped") ? "Skipped"
                        : $"{Backend(Str(stage, "backend"))} · {Str(stage, "operator")} {Str(stage, "operatorVersion")}" + (Bool(stage, "cacheHit") ? " · from the stage cache" : string.Empty)
                          + (Bool(stage, "isPlaceholder") ? " · placeholder" : string.Empty);
                    rows.Add(new("Stage: " + StudyScreenViewModel.StageLabel(name), text));
                }
            if (root.TryGetProperty("scatter", out var scatter) && scatter.ValueKind == JsonValueKind.Object)
            {
                rows.Add(new("Scatter", $"{Str(scatter, "model")} · correction {(Bool(scatter, "correction") ? "on" : "off")} · grid {Str(scatter, "grid")}"));
                if (scatter.TryGetProperty("rotations", out var rotations) && rotations.ValueKind == JsonValueKind.Array && rotations.GetArrayLength() > 0)
                {
                    var histories = rotations.EnumerateArray().SelectMany(r => Numbers(r, "historiesPerView")).ToList();
                    var sigma = rotations.EnumerateArray().SelectMany(r => Numbers(r, "sigmaBinsPerView")).ToList();
                    if (histories.Count > 0) rows.Add(new("Histories per view", string.Create(c, $"{histories.Min():N0} to {histories.Max():N0}")));
                    if (sigma.Count > 0) rows.Add(new("Smoothing σ used", string.Create(c, $"{sigma.Min():0.##} to {sigma.Max():0.##} coarse bins")));
                }
            }
            rows.Add(new("Library version", Str(root, "libraryVersion") ?? "?"));
            // M08-1: the version the study recorded, beside this copy's when they differ
            var recorded = Str(root, "physicsVersion");
            rows.Add(new("Physics data version", recorded is null ? $"Not recorded (this copy of Olympus: {PhysicsDataVersion.PhysicsVersion})"
                : recorded == PhysicsDataVersion.PhysicsVersion ? recorded + " (as this copy of Olympus)"
                : $"{recorded} (this copy of Olympus: {PhysicsDataVersion.PhysicsVersion})"));
            rows.Add(new("Platform", $"{Str(root, "os")} · {Str(root, "architecture")} · {Str(root, "runtime")}"));
            return rows;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Every line as "Label: value", for Copy.</summary>
    public static string Text(IEnumerable<DetailRow> rows) => string.Join(Environment.NewLine, rows.Select(r => $"{r.Label}: {r.Value}"));

    private static string Backend(string? backend) => backend switch
    {
        "Cpu" => "CPU",
        "Gpu" => "GPU",
        null => "?",
        _ => backend,
    };

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString() : null;

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IEnumerable<double> Numbers(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetDouble()).ToList()
            : [];
}
