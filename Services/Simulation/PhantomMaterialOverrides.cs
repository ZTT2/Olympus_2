using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>Contents of phantom-materials.json: corrections to built-in phantom materials.</summary>
public sealed class PhantomMaterialsFile
{
    public List<PhantomMaterialOverride> Materials { get; set; } = new();
}

/// <summary>One entry of phantom-materials.json: a built-in material's key and the values that replace its cited ones; null keeps the built-in value.</summary>
public sealed class PhantomMaterialOverride
{
    public string? Key { get; set; }

    /// <summary>Where the values come from (free text, shown with the material).</summary>
    public string? Source { get; set; }

    /// <summary>Mass density, g/cm³.</summary>
    public double? DensityGPerCm3 { get; set; }

    /// <summary>Elemental mass fractions by atomic number ("1": 0.111, …); they must sum to 1.</summary>
    public Dictionary<string, double>? MassFractions { get; set; }

    /// <summary>MR relaxation times, ms, at a field strength (tesla) the built-in material lists.</summary>
    public List<MrRelaxationOverride>? MrRelaxation { get; set; }

    /// <summary>Speed of sound, m/s.</summary>
    public double? SpeedOfSoundMPerS { get; set; }

    /// <summary>Acoustic attenuation, dB/(cm·MHz).</summary>
    public double? AttenuationDbPerCmPerMHz { get; set; }

    /// <summary>Density used for acoustic impedance, g/cm³.</summary>
    public double? AcousticDensityGPerCm3 { get; set; }
}

/// <summary>MR relaxation times of one field strength in phantom-materials.json.</summary>
public sealed class MrRelaxationOverride
{
    public double FieldStrengthTesla { get; set; }
    public double? T1Ms { get; set; }
    public double? T2Ms { get; set; }
}

/// <summary>
/// What phantom-materials.json gave: the library (built-ins with the accepted overrides), the overridden materials, the
/// problems found (each entry with a problem is skipped and its built-in kept) and each overridden key's Source text.
/// </summary>
public sealed record PhantomMaterialOverrideResult(
    PhantomMaterialLibrary Library,
    IReadOnlyList<PhantomMaterial> Overrides,
    IReadOnlyList<string> Problems,
    IReadOnlyDictionary<string, string> SourceNotes)
{
    /// <summary>True when the material with <paramref name="key"/> has user-entered values.</summary>
    public bool IsUserEntered(string key) => Overrides.Any(m => m.Key == key);
}

/// <summary>
/// Loads phantom-materials.json from the data folder (D19): a qualified user may replace the cited values of built-in
/// phantom materials without a build. Only built-in materials, and only values that the built-in has with a cited source,
/// can be replaced (an assumed or fitted value is not cited); no material or property is added. Every replaced value
/// carries <see cref="SourceId.UserEntered"/> and the material's variant says "user-entered". A file that can't be read
/// is reported and the built-ins are used; a commented template is written when the file is missing.
/// </summary>
public static class PhantomMaterialOverrides
{
    public const string FileName = "phantom-materials.json";

    /// <summary>Added to an overridden material's variant name, so it shows wherever the material is named.</summary>
    public const string UserEnteredMark = "user-entered";

    /// <summary>Field strengths match within this, tesla.</summary>
    private const double FieldStrengthToleranceTesla = 1e-6;

    /// <summary>Sources that are not citations: an assumed starting value and a density fitted by Olympus.</summary>
    private static readonly HashSet<SourceId> NotCited = [SourceId.AssumedStartingValue, SourceId.FittedCtNumber, SourceId.UserEntered];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static (string Folder, PhantomMaterialOverrideResult Result)? _current;

    public static string FilePath(string appFolder) => Path.Combine(appFolder, FileName);

    /// <summary>The overrides of the current data folder, read once (<see cref="Reload"/> reads the file again).</summary>
    public static PhantomMaterialOverrideResult Current
    {
        get
        {
            var folder = GlobalConfig.appFolder;
            var cached = _current;
            if (cached is { } c && c.Folder == folder) return c.Result;
            var result = Load(folder);
            _current = (folder, result);
            return result;
        }
    }

    /// <summary>Forgets the cached overrides (after the file was edited).</summary>
    public static void Reload() => _current = null;

    /// <summary>Reads phantom-materials.json in <paramref name="appFolder"/>, or writes the template there when it is missing.</summary>
    public static PhantomMaterialOverrideResult Load(string appFolder)
    {
        var path = FilePath(appFolder);
        PhantomMaterialsFile file;
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(appFolder);
                File.WriteAllText(path, Template(), Encoding.UTF8);
                return Apply(new PhantomMaterialsFile());
            }

            file = JsonSerializer.Deserialize<PhantomMaterialsFile>(File.ReadAllText(path), Json) ?? new PhantomMaterialsFile();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            var problem = $"{FileName} could not be read ({e.Message}). Olympus uses the built-in phantom materials only.";
            LogService.Warn(problem, e);
            return new PhantomMaterialOverrideResult(PhantomMaterialLibrary.BuiltIn, [], [problem], new Dictionary<string, string>());
        }

        var result = Apply(file);
        foreach (var p in result.Problems) LogService.Warn($"{FileName}: {p}");
        return result;
    }

    /// <summary>Checks every entry against the built-ins and builds the library; an entry with any problem is skipped whole.</summary>
    public static PhantomMaterialOverrideResult Apply(PhantomMaterialsFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var builtIn = PhantomMaterialLibrary.BuiltIn;
        var overrides = new List<PhantomMaterial>();
        var problems = new List<string>();
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (file.Materials is null)
        {
            problems.Add("Materials is null; it must be a list. Olympus uses the built-in phantom materials only.");
            return new PhantomMaterialOverrideResult(builtIn, overrides, problems, notes);
        }

        for (var i = 0; i < file.Materials.Count; i++)
        {
            var entry = file.Materials[i];
            var where = $"Materials[{i.ToString(CultureInfo.InvariantCulture)}]";
            var key = entry?.Key?.Trim();
            if (entry is null || string.IsNullOrEmpty(key))
            {
                problems.Add($"{where} has no Key.");
                continue;
            }

            where += $" ({key})";
            if (!builtIn.Contains(key))
            {
                problems.Add($"{where}: there is no built-in phantom material '{key}'. This file may only change built-in materials.");
                continue;
            }

            if (!seen.Add(key))
            {
                problems.Add($"{where}: '{key}' is listed more than once; only the first entry is used.");
                continue;
            }

            var entryProblems = new List<string>();
            var material = Override(builtIn.Resolve(key), entry, entryProblems);
            if (entryProblems.Count > 0 || material is null)
            {
                problems.AddRange(entryProblems.Select(p => $"{where}: {p}"));
                if (entryProblems.Count > 0) problems.Add($"{where} was skipped; the built-in values are used.");
                else problems.Add($"{where} changes nothing.");
                continue;
            }

            overrides.Add(material);
            if (!string.IsNullOrWhiteSpace(entry.Source)) notes[key] = entry.Source.Trim();
        }

        var library = overrides.Count == 0 ? builtIn : new PhantomMaterialLibrary(overrides);
        return new PhantomMaterialOverrideResult(library, overrides, problems, notes);
    }

    /// <summary>The built-in material with the entry's values, or null when the entry changes nothing; problems are added to <paramref name="problems"/>.</summary>
    private static PhantomMaterial? Override(PhantomMaterial b, PhantomMaterialOverride e, List<string> problems)
    {
        var changed = false;
        var density = b.DensityGPerCm3;
        if (e.DensityGPerCm3 is { } d && Allowed("DensityGPerCm3", b.DensityGPerCm3.Source, Positive("DensityGPerCm3", d, problems), problems))
        {
            density = new Sourced<double>(d, SourceId.UserEntered);
            changed = true;
        }

        IReadOnlyDictionary<int, double> fractions = b.MassFractions;
        var compositionSource = b.CompositionSource;
        if (e.MassFractions is { Count: > 0 } mf && Allowed("MassFractions", b.CompositionSource, true, problems))
        {
            var parsed = new Dictionary<int, double>();
            foreach (var (z, w) in mf)
            {
                if (int.TryParse(z, NumberStyles.Integer, CultureInfo.InvariantCulture, out var atomicNumber)) parsed[atomicNumber] = w;
                else problems.Add($"MassFractions: '{z}' is not an atomic number.");
            }

            fractions = parsed;
            compositionSource = SourceId.UserEntered;
            changed = true;
        }

        var mr = b.MrRelaxation.ToList();
        foreach (var o in e.MrRelaxation ?? [])
        {
            if (o is null)
            {
                problems.Add("MrRelaxation: an entry is null.");
                continue;
            }

            var index = mr.FindIndex(r => Math.Abs(r.FieldStrengthTesla - o.FieldStrengthTesla) <= FieldStrengthToleranceTesla);
            if (index < 0)
            {
                problems.Add($"MrRelaxation: the built-in material has no values at {o.FieldStrengthTesla.ToString(CultureInfo.InvariantCulture)} T.");
                continue;
            }

            var r = mr[index];
            var t1 = Replace("T1Ms", r.T1Ms, o.T1Ms, problems, ref changed);
            var t2 = Replace("T2Ms", r.T2Ms, o.T2Ms, problems, ref changed);
            mr[index] = r with { T1Ms = t1, T2Ms = t2 };
        }

        var acoustic = b.Acoustic;
        if (e.SpeedOfSoundMPerS is not null || e.AttenuationDbPerCmPerMHz is not null || e.AcousticDensityGPerCm3 is not null)
        {
            acoustic = new AcousticProperties(
                Replace("SpeedOfSoundMPerS", b.Acoustic?.SpeedOfSoundMPerS, e.SpeedOfSoundMPerS, problems, ref changed),
                Replace("AttenuationDbPerCmPerMHz", b.Acoustic?.AttenuationDbPerCmPerMHz, e.AttenuationDbPerCmPerMHz, problems, ref changed),
                Replace("AcousticDensityGPerCm3", b.Acoustic?.DensityGPerCm3, e.AcousticDensityGPerCm3, problems, ref changed));
        }

        if (problems.Count > 0 || !changed) return null;
        var variant = string.IsNullOrEmpty(b.VariantName) ? UserEnteredMark : $"{b.VariantName}, {UserEnteredMark}";
        try
        {
            return new PhantomMaterial(b.Key, b.DisplayName, variant, fractions, compositionSource, density, mr, acoustic, b.Fit);
        }
        catch (ArgumentException ex)
        {
            problems.Add(ex.Message);
            return null;
        }
    }

    /// <summary>A replaced value (user-entered) or the built-in one; refused when the built-in has none or it is not cited.</summary>
    private static Sourced<double>? Replace(string name, Sourced<double>? builtIn, double? value, List<string> problems, ref bool changed)
    {
        if (value is not { } v) return builtIn;
        if (builtIn is not { } b)
        {
            problems.Add($"{name}: the built-in material has no value to replace; this file can't add one.");
            return null;
        }

        if (!Allowed(name, b.Source, Positive(name, v, problems), problems)) return builtIn;
        changed = true;
        return new Sourced<double>(v, SourceId.UserEntered);
    }

    private static bool Positive(string name, double value, List<string> problems)
    {
        if (value > 0 && double.IsFinite(value)) return true;
        problems.Add($"{name} must be a positive number.");
        return false;
    }

    private static bool Allowed(string name, SourceId source, bool valid, List<string> problems)
    {
        if (!valid) return false;
        if (!NotCited.Contains(source)) return true;
        problems.Add($"{name}: the built-in value is not a cited value ({Sources.Get(source).ShortName}), so it can't be replaced here.");
        return false;
    }

    /// <summary>The file written when there is none: comments explaining the format, the built-in keys, and an empty list.</summary>
    internal static string Template()
    {
        var keys = string.Join(", ", PhantomMaterialLibrary.BuiltIn.Keys);
        return $$"""
                 // {{FileName}}: corrections to Olympus's built-in phantom materials (Simulation).
                 // Each entry names a built-in material by Key and gives only the values to replace; anything left out keeps
                 // its built-in value. Only values the built-in material has with a cited source can be replaced: this file
                 // can't add a material or a property, or replace an assumed or fitted value. Every replaced value is marked
                 // user-entered wherever it is shown. A file with an error is reported and the built-in values are used.
                 // Units: DensityGPerCm3 and AcousticDensityGPerCm3 in g/cm3; MassFractions by atomic number, summing to 1;
                 // MrRelaxation T1Ms and T2Ms in ms at a FieldStrengthTesla the material lists; SpeedOfSoundMPerS in m/s;
                 // AttenuationDbPerCmPerMHz in dB/(cm MHz). Source says where the values come from. Restart Olympus after editing.
                 // Built-in keys: {{keys}}
                 // Example (copy it into the list without the //):
                 // { "Key": "water", "DensityGPerCm3": 0.998, "Source": "Measured at 22 C, lab notebook 14" }
                 {
                   "Materials": []
                 }

                 """;
    }
}
