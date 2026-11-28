using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.BuiltIns;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>
/// A built-in synthetic phantom whose test-pattern generators the generator parameters form can change: the parameters (typed,
/// with units, hints and ranges), their defaults (the built-in's values, so the defaults rebuild the built-in's regions) and the
/// build that turns values into a new phantom definition (key <c>&lt;built-in key&gt;-copy@1</c>, with a <see cref="PhantomGeneratorRecipe"/>).
/// </summary>
public sealed class ParametricPhantom
{
    /// <summary>The ending of a copy's key: <c>acr-ct-464-copy</c>.</summary>
    public const string CopyKeySuffix = "-copy";

    private readonly Func<Func<string, string>, PhantomDefinition> _build;

    internal ParametricPhantom(PhantomDefinition builtIn, IReadOnlyList<GeneratorParameter> parameters, Func<Func<string, string>, PhantomDefinition> build)
    {
        BuiltIn = builtIn;
        Parameters = parameters;
        _build = build;
    }

    /// <summary>The built-in synthetic phantom the parameters start from.</summary>
    public PhantomDefinition BuiltIn { get; }

    /// <summary>The built-in's <c>key@version</c> (a copy's <see cref="PhantomGeneratorRecipe.BasedOn"/>).</summary>
    public string BasedOn => BuiltIn.KeyAtVersion;

    /// <summary>The parameters in form order (grouped by <see cref="GeneratorParameter.Group"/>).</summary>
    public IReadOnlyList<GeneratorParameter> Parameters { get; }

    /// <summary>Every parameter's built-in value.</summary>
    public IReadOnlyDictionary<string, string> Defaults => Parameters.ToDictionary(p => p.Id, p => p.Default, StringComparer.Ordinal);

    /// <summary>Each value's problem (one sentence per bad field, in form order); empty when every value is valid.</summary>
    public IReadOnlyList<string> Problems(IReadOnlyDictionary<string, string> values, PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Parameters.Select(p => p.Problem(values.GetValueOrDefault(p.Id), materials)).OfType<string>().ToList();
    }

    /// <summary>
    /// A new synthetic phantom named <paramref name="name"/> from <paramref name="values"/> (missing ids take their default): key
    /// <c>&lt;built-in key&gt;-copy</c>, version 1, a description naming the changed parameters, and the recipe. Validated (regions and materials).
    /// </summary>
    /// <exception cref="ArgumentException">A value is not valid (the message is the first problem) or the name is blank.</exception>
    public PhantomDefinition Build(IReadOnlyDictionary<string, string> values, string name, PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(materials);
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a name for the phantom.", nameof(name));
        var all = Parameters.ToDictionary(p => p.Id, p => (values.GetValueOrDefault(p.Id) ?? p.Default).Trim(), StringComparer.Ordinal);
        if (Problems(all, materials) is [var first, ..]) throw new ArgumentException(first, nameof(values));
        PhantomDefinition built = _build(id => all[id]);
        var changed = Parameters.Where(p => !SameValue(p, all[p.Id])).Select(p => $"{p.Label} {Shown(p, all[p.Id], materials)}").ToList();
        string description = $"Based on {BuiltIn.Name} ({BasedOn}). "
                             + (changed.Count == 0 ? "No generator parameter changed." : "Changed: " + string.Join("; ", changed) + ".");
        var recipe = new PhantomGeneratorRecipe(BasedOn, new SortedDictionary<string, string>(all, StringComparer.Ordinal));
        var phantom = built with { Key = BuiltIn.Key + CopyKeySuffix, Version = 1, Name = name.Trim(), Description = description, Generator = recipe };
        phantom.Validate();
        phantom.ValidateMaterials(materials);
        return phantom;
    }

    private static bool SameValue(GeneratorParameter p, string value) => p.Kind switch
    {
        GeneratorParameterKind.Number => GeneratorParameter.ParseNumber(value) == GeneratorParameter.ParseNumber(p.Default),
        GeneratorParameterKind.NumberList => GeneratorParameter.ParseList(value).SequenceEqual(GeneratorParameter.ParseList(p.Default)),
        _ => string.Equals(value, p.Default, StringComparison.Ordinal),
    };

    private static string Shown(GeneratorParameter p, string value, PhantomMaterialLibrary materials) => p.Kind switch
    {
        GeneratorParameterKind.Material => materials.Resolve(value).DisplayName,
        GeneratorParameterKind.NumberList => $"{GeneratorParameter.Format(GeneratorParameter.ParseList(value))} {p.Unit}".TrimEnd(),
        _ => $"{GeneratorParameter.Format(GeneratorParameter.ParseNumber(value))} {p.Unit}".TrimEnd(),
    };
}

/// <summary>
/// The built-in synthetic phantoms that the generator parameters form can copy (glossary: Test-pattern generator), with their
/// parameters. Ranges are our choice: each keeps every feature inside the phantom body and ids unique (values within a list differ).
/// </summary>
public static class ParametricPhantoms
{
    private const string Module1 = "Module 1: CT number";
    private const string Module2 = "Module 2: low contrast";
    private const string Module4 = "Module 4: high contrast";
    private const string Body = "Body";

    // ACR ranges (mm unless stated): inserts up to 40 mm stay clear of the 200 mm body (ring radius 62.6 mm); rods up to 6 mm on a
    // 55–75 mm ring keep the five clusters apart (45° steps) and inside the body; bars 2–20 lp/cm fill the 15 mm squares with at
    // least two bars; a 30–70 mm bar ring keeps the squares inside the body.
    private const double MinInsertMm = 5, MaxInsertMm = 40, MinRodMm = 1, MaxRodMm = 6, MinRodRingMm = 55, MaxRodRingMm = 75;
    private const double MinRodScale = 0.9, MaxRodScale = 1.1, MinBarLpCm = 2, MaxBarLpCm = 20, MinBarRingMm = 30, MaxBarRingMm = 70;

    // Cylinder ranges (mm): the scan fields of CT units (≤ 500 mm), and holes that leave PMMA around them (below twice the 10 mm peripheral depth, so no hole reaches the surface).
    private const double MinCylinderMm = 50, MaxCylinderMm = 500, MinLengthMm = 10, MaxLengthMm = 500, MinHoleMm = 5, MaxHoleMm = 16;
    private const double MinCtdiDiameterMm = 100;

    private static readonly Lazy<IReadOnlyList<ParametricPhantom>> AllLazy = new(Create);

    /// <summary>Every built-in that can be copied with changed parameters, in the registry's key order.</summary>
    public static IReadOnlyList<ParametricPhantom> All => AllLazy.Value;

    /// <summary>The parametric form of the built-in <paramref name="keyOrKeyAtVersion"/> (<c>acr-ct-464</c> or <c>acr-ct-464@1</c>), or null.</summary>
    public static ParametricPhantom? For(string? keyOrKeyAtVersion)
    {
        if (string.IsNullOrWhiteSpace(keyOrKeyAtVersion)) return null;
        string key = keyOrKeyAtVersion.Contains('@') ? keyOrKeyAtVersion[..keyOrKeyAtVersion.LastIndexOf('@')] : keyOrKeyAtVersion;
        return All.FirstOrDefault(p => p.BuiltIn.Key == key);
    }

    /// <summary>The parametric form a phantom definition can be edited with: its recipe's built-in, or itself when it is a built-in.</summary>
    public static ParametricPhantom? For(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        return For(phantom.Generator?.BasedOn ?? phantom.Key);
    }

    private static List<ParametricPhantom> Create() =>
    [
        Acr(BuiltInDefinitions.Phantoms.Latest(AcrCt464.Key)),
        Ctdi(BuiltInDefinitions.Phantoms.Latest(CtdiPhantoms.HeadKey), CtdiPhantoms.HeadDiameterMm),
        Ctdi(BuiltInDefinitions.Phantoms.Latest(CtdiPhantoms.BodyKey), CtdiPhantoms.BodyDiameterMm),
        Water(BuiltInDefinitions.Phantoms.Latest(WaterKey)),
    ];

    /// <summary>The key of the built-in water cylinder.</summary>
    public const string WaterKey = "water-200";

    private static ParametricPhantom Acr(PhantomDefinition builtIn)
    {
        var d = AcrCt464Options.Default;
        GeneratorParameter[] parameters =
        [
            GeneratorParameter.Number("insertDiameterMm", Module1, "Insert diameter", "mm",
                "Diameter of the four CT number inserts (the 50 mm water insert stays).", MinInsertMm, MaxInsertMm, d.InsertDiameterMm),
            GeneratorParameter.Material("polyethyleneInsert", Module1, "Insert at 10:30 (polyethylene)", "Material of the upper-left insert.", d.PolyethyleneInsertMaterialKey),
            GeneratorParameter.Material("boneInsert", Module1, "Insert at 1:30 (bone)", "Material of the upper-right insert.", d.BoneInsertMaterialKey),
            GeneratorParameter.Material("acrylicInsert", Module1, "Insert at 7:30 (acrylic)", "Material of the lower-left insert.", d.AcrylicInsertMaterialKey),
            GeneratorParameter.Material("airInsert", Module1, "Insert at 4:30 (air)", "Material of the lower-right insert.", d.AirInsertMaterialKey),
            GeneratorParameter.List("rodDiametersMm", Module2, "Rod diameters", "mm",
                "The five rod clusters, clockwise from 1:30 (the 25 mm rod stays).", MinRodMm, MaxRodMm, d.RodDiametersMm),
            GeneratorParameter.Number("rodRingRadiusMm", Module2, "Rod ring radius", "mm", "Distance of the rod clusters from the centre.",
                MinRodRingMm, MaxRodRingMm, d.RodRingRadiusMm),
            GeneratorParameter.Number("rodDensityScale", Module2, "Rod contrast", "× density",
                "Multiplies the rods' density: above 1 raises their contrast, below 1 lowers it.", MinRodScale, MaxRodScale, d.RodDensityScale),
            GeneratorParameter.List("barFrequencies", Module4, "Bar frequencies", "lp/cm",
                "The eight bar patterns, clockwise from 12 o'clock. Higher frequencies test finer resolution.", MinBarLpCm, MaxBarLpCm, d.BarFrequencies),
            GeneratorParameter.Number("barRingRadiusMm", Module4, "Bar ring radius", "mm", "Distance of the bar patterns from the centre.",
                MinBarRingMm, MaxBarRingMm, d.BarRingRadiusMm),
        ];
        return new ParametricPhantom(builtIn, parameters, v => AcrCt464.Build(new AcrCt464Options
        {
            InsertDiameterMm = Num(v("insertDiameterMm")),
            PolyethyleneInsertMaterialKey = v("polyethyleneInsert"),
            BoneInsertMaterialKey = v("boneInsert"),
            AcrylicInsertMaterialKey = v("acrylicInsert"),
            AirInsertMaterialKey = v("airInsert"),
            RodDiametersMm = GeneratorParameter.ParseList(v("rodDiametersMm")),
            RodRingRadiusMm = Num(v("rodRingRadiusMm")),
            RodDensityScale = Num(v("rodDensityScale")),
            BarFrequencies = GeneratorParameter.ParseList(v("barFrequencies")),
            BarRingRadiusMm = Num(v("barRingRadiusMm")),
        }));
    }

    private static ParametricPhantom Ctdi(PhantomDefinition builtIn, double diameterMm)
    {
        GeneratorParameter[] parameters =
        [
            GeneratorParameter.Number("diameterMm", Body, "Diameter", "mm", "Outer diameter of the PMMA cylinder.", MinCtdiDiameterMm, MaxCylinderMm, diameterMm),
            GeneratorParameter.Number("lengthMm", Body, "Length", "mm", "Length along the scanner axis.", MinLengthMm, MaxLengthMm, CtdiPhantoms.LengthMm),
            GeneratorParameter.Number("holeDiameterMm", Body, "Hole diameter", "mm", "Diameter of the five air-filled chamber holes.",
                MinHoleMm, MaxHoleMm, CtdiPhantoms.HoleDiameterMm),
        ];
        return new ParametricPhantom(builtIn, parameters, v =>
            CtdiPhantoms.Build(builtIn.Key, builtIn.Name, Num(v("diameterMm")), Num(v("lengthMm")), Num(v("holeDiameterMm"))));
    }

    private static ParametricPhantom Water(PhantomDefinition builtIn)
    {
        var body = builtIn.AllRegions.First();
        var cylinder = (CylinderSpec)body.Solid;
        GeneratorParameter[] parameters =
        [
            GeneratorParameter.Number("diameterMm", Body, "Diameter", "mm", "Diameter of the cylinder.", MinCylinderMm, MaxCylinderMm, 2 * cylinder.RadiusXMm),
            GeneratorParameter.Number("lengthMm", Body, "Length", "mm", "Length along the scanner axis.", MinLengthMm, MaxLengthMm, cylinder.LengthMm),
            GeneratorParameter.Material("material", Body, "Material", "What the cylinder is filled with.", body.MaterialKey),
        ];
        return new ParametricPhantom(builtIn, parameters, v => builtIn with
        {
            Modules = [new PhantomModule(builtIn.Modules[0].Name,
                [body with { Solid = CylinderSpec.Circular(Num(v("diameterMm")), Num(v("lengthMm"))), MaterialKey = v("material") }])],
        });
    }

    private static double Num(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
