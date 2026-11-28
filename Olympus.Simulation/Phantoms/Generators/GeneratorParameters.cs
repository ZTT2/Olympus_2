using System.Globalization;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>What a generator parameter holds: one number, a fixed-length list of numbers, or a phantom material key.</summary>
public enum GeneratorParameterKind
{
    /// <summary>One number in <see cref="GeneratorParameter.Unit"/>.</summary>
    Number,

    /// <summary>Exactly <see cref="GeneratorParameter.Count"/> different numbers, separated by commas.</summary>
    NumberList,

    /// <summary>A phantom material key of the material library.</summary>
    Material,
}

/// <summary>
/// One parameter of a test-pattern generator that the generator parameters form shows as a typed field: an id (the key in
/// <see cref="PhantomGeneratorRecipe.Values"/>), the group (module) it belongs to, its label, unit and one-line hint, and the allowed
/// range (numbers) or count (lists). Values are invariant text, so a saved recipe reads the same on every computer.
/// </summary>
public sealed record GeneratorParameter(string Id, string Group, string Label, GeneratorParameterKind Kind, string Unit, string Hint,
    double Min = 0, double Max = 0, int Count = 0)
{
    /// <summary>The built-in's value as invariant text.</summary>
    public string Default { get; init; } = string.Empty;

    /// <summary>A number parameter with its default.</summary>
    public static GeneratorParameter Number(string id, string group, string label, string unit, string hint, double min, double max, double value) =>
        new(id, group, label, GeneratorParameterKind.Number, unit, hint, min, max) { Default = Format(value) };

    /// <summary>A list parameter of <paramref name="values"/>.Count different numbers with its default.</summary>
    public static GeneratorParameter List(string id, string group, string label, string unit, string hint, double min, double max,
        IReadOnlyList<double> values) =>
        new(id, group, label, GeneratorParameterKind.NumberList, unit, hint, min, max, values.Count) { Default = Format(values) };

    /// <summary>A material parameter with its default key.</summary>
    public static GeneratorParameter Material(string id, string group, string label, string hint, string materialKey) =>
        new(id, group, label, GeneratorParameterKind.Material, string.Empty, hint) { Default = materialKey };

    /// <summary>A number as the form and the recipe write it (invariant, shortest round trip).</summary>
    public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A list as the form and the recipe write it: "12, 10, 9".</summary>
    public static string Format(IReadOnlyList<double> values) => string.Join(", ", values.Select(Format));

    /// <summary>The problem with <paramref name="text"/> as a sentence for the user, or null when it is a valid value.</summary>
    public string? Problem(string? text, Materials.PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(materials);
        switch (Kind)
        {
            case GeneratorParameterKind.Material:
                return !string.IsNullOrWhiteSpace(text) && materials.Contains(text.Trim()) ? null : $"Choose a phantom material for {Label}.";
            case GeneratorParameterKind.Number:
                return TryNumber(text, out var v) && v >= Min && v <= Max ? null : $"{Label} must be a number from {Range}.";
            default:
                if (!TryList(text, out var list) || list.Count != Count)
                    return $"{Label}: enter {Count} numbers separated by commas, each from {Range}.";
                if (list.Any(x => x < Min || x > Max)) return $"{Label}: each value must be from {Range}.";
                return list.Select(GeneratorMath.Num).Distinct().Count() == list.Count ? null : $"{Label}: the values must all be different.";
        }
    }

    /// <summary>The number in <paramref name="text"/>; throws <see cref="FormatException"/> when it is not one.</summary>
    public static double ParseNumber(string text) =>
        TryNumber(text, out var v) ? v : throw new FormatException($"'{text}' is not a number.");

    /// <summary>The numbers in <paramref name="text"/>; throws <see cref="FormatException"/> when one is not a number.</summary>
    public static IReadOnlyList<double> ParseList(string text) =>
        TryList(text, out var v) ? v : throw new FormatException($"'{text}' is not a list of numbers.");

    private string Range => string.IsNullOrEmpty(Unit) ? $"{Format(Min)} to {Format(Max)}" : $"{Format(Min)} to {Format(Max)} {Unit}";

    private static bool TryNumber(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static bool TryList(string? text, out IReadOnlyList<double> values)
    {
        var list = new List<double>();
        values = list;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var part in text.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryNumber(part, out var v)) return false;
            list.Add(v);
        }
        return list.Count > 0;
    }
}
