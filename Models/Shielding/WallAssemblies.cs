using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Shielding;

/// <summary>One layer of a wall assembly: a shielding material and its thickness as typed ("2 mm", "5/8 in").</summary>
public sealed record WallLayer(string Material, string Thickness);

/// <summary>
/// A named wall build saved once and applied to barriers (glossary: Wall assembly, SHD.03), e.g. "Std CT wall": 2 mm lead and two
/// layers of 16 mm gypsum. The calculation still uses one material per barrier: applying an assembly sets the barrier's material and
/// thickness to its shielding layer (the first lead layer, else the first layer); the other layers are recorded with the barrier but
/// not counted, which errs on the safe side.
/// </summary>
public sealed record WallAssembly(string Name, IReadOnlyList<WallLayer> Layers)
{
    /// <summary>The layer the calculation uses: the first lead layer, else the first layer; null without layers.</summary>
    public WallLayer? ShieldingLayer => Layers.FirstOrDefault(l => ShieldingMaterials.IsLead(l.Material)) ?? Layers.FirstOrDefault();

    /// <summary>"2 mm Lead + 2 × 16 mm Gypsum Wallboard": the layers in order, equal neighbours counted.</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            for (var i = 0; i < Layers.Count;)
            {
                var layer = Layers[i];
                var n = 1;
                while (i + n < Layers.Count && Layers[i + n] == layer) n++;
                var text = $"{layer.Thickness.Trim()} {layer.Material}";
                parts.Add(n > 1 ? $"{n.ToString(CultureInfo.CurrentCulture)} × {text}" : text);
                i += n;
            }

            return parts.Count == 0 ? "No layers" : string.Join(" + ", parts);
        }
    }

    /// <summary>"Std CT wall · 2 mm Lead + 2 × 16 mm Gypsum Wallboard": what a barrier records once the assembly is applied.</summary>
    public string Display => $"{Name.Trim()} · {Summary}";

    public override string ToString() => Display;
}

/// <summary>
/// The wall assembly library (SHD.03): the assemblies kept on this computer (local setting <see cref="SettingKey"/>, not synced) and
/// applying one to a floorplan barrier. Pure except <see cref="Load"/> and <see cref="Save"/>.
/// </summary>
public static class WallAssemblies
{
    /// <summary>The local AppSettings key holding the library as JSON. Not in the synced keys: each computer keeps its own.</summary>
    public const string SettingKey = "ShieldingWallAssemblies";

    private sealed record Stored(string Name, List<WallLayer> Layers);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>The assemblies in <paramref name="json"/>, sorted by name; an unreadable value gives none (logged).</summary>
    public static IReadOnlyList<WallAssembly> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<WallAssembly>();
        try
        {
            return (JsonSerializer.Deserialize<List<Stored>>(json, Json) ?? new())
                .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                .Select(s => new WallAssembly(s.Name.Trim(), (s.Layers ?? new()).Where(l => l is not null).ToList()))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (JsonException e)
        {
            LogService.Warn("Could not read the wall assembly library", e);
            return Array.Empty<WallAssembly>();
        }
    }

    public static string ToJson(IEnumerable<WallAssembly> assemblies) =>
        JsonSerializer.Serialize(assemblies.Select(a => new Stored(a.Name.Trim(), a.Layers.ToList())).ToList(), Json);

    public static IReadOnlyList<WallAssembly> Load() => Parse(AppSettings.Get(SettingKey));

    public static void Save(IEnumerable<WallAssembly> assemblies)
    {
        using var connection = Db.Open();
        AppSettings.Set(connection, SettingKey, ToJson(assemblies));
    }

    /// <summary>Why <paramref name="assembly"/> can't be saved, or null: a name, at least one layer, listed materials, readable thicknesses.</summary>
    public static string? Problem(WallAssembly assembly)
    {
        var name = string.IsNullOrWhiteSpace(assembly.Name) ? "An assembly" : assembly.Name.Trim();
        if (string.IsNullOrWhiteSpace(assembly.Name)) return "Give every assembly a name.";
        if (assembly.Layers.Count == 0) return $"{name}: add at least one layer.";
        foreach (var layer in assembly.Layers)
        {
            if (!ShieldingMaterials.IsListed(layer.Material)) return $"{name}: choose a material for every layer.";
            if (!ThicknessParser.TryParse(layer.Thickness, out _, out _, out var problem))
                return $"{name}: {problem ?? "enter a thickness for every layer"} (e.g. 2 mm, 5/8 in).";
        }

        return null;
    }

    /// <summary>The first problem of the library: an assembly's own, or two with the same name.</summary>
    public static string? Problem(IReadOnlyList<WallAssembly> assemblies)
    {
        if (assemblies.Select(Problem).FirstOrDefault(p => p is not null) is { } own) return own;
        var twice = assemblies.GroupBy(a => a.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return twice is null ? null : $"Two assemblies are named {twice.Key}. Give each its own name.";
    }

    /// <summary>
    /// Applies <paramref name="assembly"/> to <paramref name="wall"/>: its material and thickness become the shielding layer's, and
    /// the wall records the assembly. False (nothing changed) when the assembly has no layers.
    /// </summary>
    public static bool Apply(FloorplanWall wall, WallAssembly assembly)
    {
        if (assembly.ShieldingLayer is not { } layer) return false;
        wall.ApplyAssembly(layer.Material, layer.Thickness.Trim(), assembly.Display);
        return true;
    }

    /// <summary>A one-layer assembly from a barrier's material and thickness (Save as Assembly), named <paramref name="name"/>.</summary>
    public static WallAssembly FromWall(string name, FloorplanWall wall) =>
        new(name.Trim(), string.IsNullOrWhiteSpace(wall.Material) || string.IsNullOrWhiteSpace(wall.Thickness)
            ? Array.Empty<WallLayer>()
            : new[] { new WallLayer(wall.Material!, wall.Thickness!.Trim()) });
}
