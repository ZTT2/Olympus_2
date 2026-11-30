using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Loads the test protocols. Each unit type has a JSON file in the TestProtocols folder of the Olympus
/// data folder, which a physicist can edit (tests, limits, criteria and walkthrough text). Olympus
/// ships a default for every unit type and writes it when the file is missing. When a newer default
/// ships (higher "version"), the old file is kept as a backup and the new default replaces it.
/// A file that can't be read falls back to the built-in default, and the problem is reported.
/// </summary>
public static class TestProtocolService
{
    /// <summary>File name (without folder) for each unit type.</summary>
    public static readonly IReadOnlyDictionary<string, string> FileNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [Modalities.XRayRoom] = "xray-room.json",
        [Modalities.XRayPortable] = "xray-portable.json",
        [Modalities.FluoroRoom] = "fluoro-room.json",
        [Modalities.FluoroCArm] = "fluoro-c-arm.json",
        [Modalities.FluoroMiniCArm] = "fluoro-mini-c-arm.json",
        [Modalities.FluoroCathLab] = "fluoro-cath-lab.json",
        [Modalities.CT] = "ct.json",
        [Modalities.MRI] = "mri.json",
        [Modalities.Ultrasound] = "ultrasound.json",
        [Modalities.MammoRoom] = "mammo-room.json",
        [Modalities.MammoStereotactic] = "mammo-stereotactic.json",
        [Modalities.MammoMonitor] = "mammo-monitor.json",
        [Modalities.NMGammaCamera] = "nm-gamma-camera.json",
        [Modalities.NMPET] = "nm-pet.json",
        [Modalities.XRayCabinet] = "xray-cabinet.json",
        [Modalities.DentalIntraoral] = "dental-intraoral.json",
        [Modalities.DentalPanoramic] = "dental-panoramic.json",
        [Modalities.DentalCBCT] = "dental-cbct.json",
        [Modalities.DEXA] = "dexa.json"
    };

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly object Gate = new();
    private static readonly Dictionary<string, TestProtocol?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> Problems = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where the protocol files live. Tests point this at a temporary folder.</summary>
    public static string Folder { get; set; } = Path.Combine(GlobalConfig.appFolder, "TestProtocols");

    /// <summary>The protocol for a unit modality (any spelling), or null when there is none.</summary>
    public static TestProtocol? For(string? unitType)
    {
        var canonical = Modalities.Normalize(unitType);
        if (canonical is null || !FileNames.ContainsKey(canonical)) return null;
        lock (Gate)
        {
            if (!Cache.TryGetValue(canonical, out var protocol))
                Cache[canonical] = protocol = Load(canonical);
            return protocol;
        }
    }

    /// <summary>The problem found reading a unit type's file (shown in the test dialog), or null.</summary>
    public static string? ProblemFor(string? unitType)
    {
        var canonical = Modalities.Normalize(unitType);
        lock (Gate) return canonical is not null && Problems.TryGetValue(canonical, out var p) ? p : null;
    }

    /// <summary>Forgets what was loaded, so edited files are read again.</summary>
    public static void Reload()
    {
        lock (Gate)
        {
            Cache.Clear();
            Problems.Clear();
        }
    }

    /// <summary>Writes any missing or outdated protocol files (run at start-up).</summary>
    public static void EnsureFiles()
    {
        foreach (var unitType in FileNames.Keys) For(unitType);
    }

    /// <summary>The full path of a unit type's file.</summary>
    public static string PathFor(string unitType) => Path.Combine(Folder, FileNames[unitType]);

    /// <summary>The built-in default protocol for a unit type.</summary>
    public static TestProtocol? Default(string unitType)
    {
        var text = DefaultText(unitType);
        return text is null ? null : Parse(text);
    }

    private static string? DefaultText(string unitType)
    {
        if (!FileNames.TryGetValue(unitType, out var file)) return null;
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TestProtocols." + file);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static TestProtocol? Parse(string json) => JsonSerializer.Deserialize<TestProtocol>(json, Json);

    private static TestProtocol? Load(string unitType)
    {
        var defaultText = DefaultText(unitType);
        var fallback = defaultText is null ? null : Parse(defaultText);
        var path = PathFor(unitType);

        try
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(path))
            {
                if (defaultText is not null) File.WriteAllText(path, defaultText);
                return Finish(fallback, path);
            }

            var protocol = Parse(File.ReadAllText(path));
            var problems = protocol?.Validate() ?? new[] { "The file is empty." };
            if (problems.Count > 0)
            {
                Problems[unitType] = $"{Path.GetFileName(path)}: {string.Join(" ", problems)} The built-in default is used instead.";
                return Finish(fallback, null);
            }

            // A newer default ships with this version of Olympus: keep the old file and replace it.
            if (fallback is not null && defaultText is not null && fallback.Version > protocol!.Version)
            {
                var backup = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(path)}.v{protocol.Version}.bak.json");
                File.Copy(path, backup, overwrite: true);
                File.WriteAllText(path, defaultText);
                return Finish(fallback, path);
            }

            return Finish(protocol, path);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Problems[unitType] = $"{Path.GetFileName(path)} could not be read ({e.Message}). The built-in default is used instead.";
            Console.WriteLine($"[Olympus] {Problems[unitType]}");
            return Finish(fallback, null);
        }
    }

    private static TestProtocol? Finish(TestProtocol? protocol, string? file)
    {
        if (protocol is null) return null;
        protocol.SourceFile = file;
        protocol.UnitType = Modalities.Normalize(protocol.UnitType) ?? protocol.UnitType;
        return protocol;
    }
}
