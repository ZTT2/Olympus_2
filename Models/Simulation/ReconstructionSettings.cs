using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// How one reconstruction (simulated) of a study is made (step 6.7, the Reconstruct… dialog): FBP with a kernel, OS-SART with its
/// iterations, subsets and total-variation smoothing, or SAFIRE-style or ADMIRE-style with a Siemens-style kernel and an IR strength
/// (step 8.7); the image matrix, the field of view, the slice thickness and the increment between
/// slice centres. Stored in <c>SimulationReconstructions.ParametersJson</c> with the run's fingerprint and duration. Units: mm.
/// </summary>
public sealed record ReconstructionSettings
{
    /// <summary>The image matrices the dialog offers (columns = rows).</summary>
    public static IReadOnlyList<int> Matrices { get; } = [256, 512, 768];

    /// <summary>OS-SART limits the dialog accepts (our choice: beyond them a run takes too long to be useful).</summary>
    public const int MaxIterations = 50, MaxSubsets = 100;

    public required ReconstructionMethod Method { get; init; }

    /// <summary>The kernel's name (FBP's, or the Siemens-style kernel of SAFIRE-style and ADMIRE-style; not used by OS-SART).</summary>
    public required string Kernel { get; init; }

    /// <summary>The IR strength 1–5 of SAFIRE-style and ADMIRE-style (3 by default; not used by FBP and OS-SART).</summary>
    public int IrStrength { get; init; } = IterativeMethods.DefaultStrength;

    /// <summary>OS-SART iterations.</summary>
    public int Iterations { get; init; } = OsSartSettings.Default.Iterations;

    /// <summary>OS-SART ordered subsets.</summary>
    public int Subsets { get; init; } = OsSartSettings.Default.Subsets;

    /// <summary>OS-SART total-variation smoothing on or off.</summary>
    public bool TotalVariation { get; init; }

    /// <summary>The total-variation weight in [0, 1] (<see cref="OsSartSettings.TvWeight"/>), used when <see cref="TotalVariation"/> is on.</summary>
    public double TvWeight { get; init; } = DefaultTvWeight;

    /// <summary>A moderate TV weight the dialog starts with when TV is switched on (our choice).</summary>
    public const double DefaultTvWeight = 0.3;

    public required int Matrix { get; init; }

    public required double FieldOfViewMm { get; init; }

    public required double SliceThicknessMm { get; init; }

    /// <summary>Distance between slice centres, mm.</summary>
    public required double SliceIncrementMm { get; init; }

    /// <summary>What the study's own acquisition reconstructed: its set-up and its recipe's matrix (FBP).</summary>
    public static ReconstructionSettings From(StudySettings settings, SimulationRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(recipe);
        return new ReconstructionSettings
        {
            Method = recipe.Method, Kernel = settings.Kernel, IrStrength = recipe.IrStrength, Iterations = recipe.OsSart.Iterations, Subsets = recipe.OsSart.Subsets,
            TotalVariation = recipe.OsSart.TvWeight > 0, TvWeight = recipe.OsSart.TvWeight > 0 ? recipe.OsSart.TvWeight : DefaultTvWeight,
            Matrix = recipe.Matrix, FieldOfViewMm = settings.FieldOfViewMm, SliceThicknessMm = settings.SliceThicknessMm,
            SliceIncrementMm = settings.SliceSpacingMm,
        };
    }

    /// <summary>The OS-SART settings these give (TV off when switched off).</summary>
    public OsSartSettings OsSart => OsSartSettings.Default with { Iterations = Iterations, Subsets = Subsets, TvWeight = TotalVariation ? TvWeight : 0.0 };

    /// <summary>"FBP Bone", "OS-SART 12 × 20 TV", "SAFIRE-style 3 Br40f" (the name a new reconstruction gets).</summary>
    public string MethodText => Method switch
    {
        ReconstructionMethod.OsSart => string.Create(CultureInfo.CurrentCulture, $"OS-SART {Iterations} × {Subsets}{(TotalVariation ? " TV" : string.Empty)}"),
        ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle => $"{IterativeMethods.Summary(Method, IrStrength)} {Kernel}",
        _ => $"FBP {Kernel}",
    };

    /// <summary>"512² · 250 mm · 5 mm every 5 mm".</summary>
    public string ImageText => string.Create(CultureInfo.CurrentCulture,
        $"{Matrix}² · {FieldOfViewMm:0.#} mm field · {SliceThicknessMm:0.##} mm every {SliceIncrementMm:0.##} mm");

    /// <summary>The name of a new reconstruction made with these: the method, then what differs from <paramref name="original"/>.</summary>
    public string NameAgainst(ReconstructionSettings original)
    {
        ArgumentNullException.ThrowIfNull(original);
        var parts = new List<string> { MethodText };
        if (Matrix != original.Matrix) parts.Add(string.Create(CultureInfo.CurrentCulture, $"{Matrix}²"));
        if (Math.Abs(SliceThicknessMm - original.SliceThicknessMm) > Tolerance) parts.Add(string.Create(CultureInfo.CurrentCulture, $"{SliceThicknessMm:0.##} mm"));
        if (Math.Abs(FieldOfViewMm - original.FieldOfViewMm) > Tolerance) parts.Add(string.Create(CultureInfo.CurrentCulture, $"{FieldOfViewMm:0.#} mm field"));
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// How many slices a reconstruction makes over the study's slice range (<see cref="StudySettings.SliceRangeMm"/>) at
    /// <paramref name="incrementMm"/>: the same range, so a range of exactly n increments keeps n + 1 slices. One without an increment.
    /// </summary>
    public static int SliceCountOver(double rangeMm, double incrementMm) =>
        incrementMm > 0 ? (int)Math.Floor(Math.Max(0, rangeMm) / incrementMm + SliceCountTolerance) + 1 : 1;

    /// <summary>Rounding allowance when the slice range is divided by the increment.</summary>
    private const double SliceCountTolerance = 1e-9;

    /// <summary>True when the slices differ from <paramref name="original"/>'s (the projections are then computed again).</summary>
    public bool ChangesSlices(ReconstructionSettings original)
    {
        ArgumentNullException.ThrowIfNull(original);
        return Math.Abs(SliceThicknessMm - original.SliceThicknessMm) > Tolerance || Math.Abs(SliceIncrementMm - original.SliceIncrementMm) > Tolerance;
    }

    private const double Tolerance = 1e-6;

    /// <summary>The <c>ParametersJson</c> of a reconstruction: these settings, plus the run's fingerprint and duration (s) when known.</summary>
    public string ParametersJson(string? fingerprintJson = null, double? durationSeconds = null)
    {
        var node = new JsonObject
        {
            ["method"] = IterativeMethods.Label(Method), ["kernel"] = Kernel, ["iterations"] = Iterations, ["subsets"] = Subsets,
            ["totalVariation"] = TotalVariation, ["tvWeight"] = TvWeight, ["matrix"] = Matrix, ["fieldOfViewMm"] = FieldOfViewMm,
            ["sliceThicknessMm"] = SliceThicknessMm, ["sliceIncrementMm"] = SliceIncrementMm,
        };
        if (IterativeMethods.IsIterative(Method)) node["strength"] = IrStrength;
        if (durationSeconds is { } d) node["durationSeconds"] = d;
        if (!string.IsNullOrWhiteSpace(fingerprintJson)) node["fingerprint"] = JsonNode.Parse(fingerprintJson);
        return node.ToJsonString();
    }

    /// <summary>
    /// Reads a reconstruction's <c>ParametersJson</c>; a value it lacks comes from <paramref name="fallback"/> (the default reconstruction of
    /// an acquisition stores only method, kernel, matrix and field). Unreadable JSON gives <paramref name="fallback"/>.
    /// </summary>
    public static ReconstructionSettings Read(string? json, ReconstructionSettings fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        if (string.IsNullOrWhiteSpace(json)) return fallback;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return fallback;
            return new ReconstructionSettings
            {
                Method = Text(root, "method") is { } m ? IterativeMethods.Parse(m) ?? ReconstructionMethod.Fbp : fallback.Method,
                Kernel = Text(root, "kernel") is { Length: > 0 } k ? k : fallback.Kernel,
                IrStrength = (int?)Number(root, "strength") is >= SiemensStyleIrSettings.MinStrength and <= SiemensStyleIrSettings.MaxStrength and var strength
                    ? strength : fallback.IrStrength,
                Iterations = (int?)Number(root, "iterations") ?? fallback.Iterations, Subsets = (int?)Number(root, "subsets") ?? fallback.Subsets,
                TotalVariation = root.TryGetProperty("totalVariation", out var tv) && tv.ValueKind is JsonValueKind.True or JsonValueKind.False ? tv.GetBoolean() : fallback.TotalVariation,
                TvWeight = Number(root, "tvWeight") ?? fallback.TvWeight, Matrix = (int?)Number(root, "matrix") ?? fallback.Matrix,
                FieldOfViewMm = Number(root, "fieldOfViewMm") ?? fallback.FieldOfViewMm, SliceThicknessMm = Number(root, "sliceThicknessMm") ?? fallback.SliceThicknessMm,
                SliceIncrementMm = Number(root, "sliceIncrementMm") ?? fallback.SliceIncrementMm,
            };
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    /// <summary>The fingerprint JSON a reconstruction stored, or null.</summary>
    public static string? FingerprintIn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("fingerprint", out var f) ? f.GetRawText() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The duration (s) a reconstruction stored, or null.</summary>
    public static double? DurationIn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? Number(document.RootElement, "durationSeconds") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
