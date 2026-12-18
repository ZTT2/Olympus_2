using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Compliance;

/// <summary>A regulatory requirement that comes with Olympus. <see cref="Key"/> never changes once released: an administrator's change to the row hangs on it.</summary>
public sealed record BuiltInRequirement(string Key, string Modality, string Topic, string Requirement, string? Limit, string? Frequency, string Citation, string Url);

/// <summary>The built-in regulatory requirements of one jurisdiction, and the day they were read at their source.</summary>
public sealed record RequirementSheet(string Jurisdiction, DateTime Read, IReadOnlyList<BuiltInRequirement> Rows)
{
    /// <summary>The code of <see cref="Jurisdiction"/> (<c>US-TX</c>).</summary>
    public string Code { get; init; } = string.Empty;
}

/// <summary>
/// The regulatory requirements built into Olympus (<c>Regulations/Requirements/*.json</c>, one embedded file per jurisdiction): what a regulation asks for, in
/// Olympus's own words, with its limit, how often, its citation and its link, so the practice can look it up without a network. They are a summary, not the text of a
/// regulation and not legal advice. What administrators change is in <see cref="RegulatoryRequirements"/>.
/// </summary>
public static class RequirementLibrary
{
    public const string ResourcePrefix = "Requirements.";

    private static readonly Lazy<IReadOnlyList<RequirementSheet>> BuiltIn = new(ReadAll);

    /// <summary>Federal, then the states that have requirements, in <see cref="RegulationLibrary.All"/> order.</summary>
    public static IReadOnlyList<RequirementSheet> All => BuiltIn.Value;

    public static RequirementSheet? Find(string? jurisdiction) => All.FirstOrDefault(s => string.Equals(s.Jurisdiction, jurisdiction?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>What a requirement is about, in the order the filter offers it.</summary>
    public static IReadOnlyList<string> Topics { get; } =
    [
        "Dose limits", "Monitoring", "Equipment", "Testing and QC", "Operation", "Personnel", "Shielding and surveys", "Posting and labels", "Radioactive materials",
        "Records", "Reports", "Registration and licensing"
    ];

    private static IReadOnlyList<RequirementSheet> ReadAll()
    {
        var assembly = typeof(RequirementLibrary).Assembly;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var sheets = new List<RequirementSheet>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
            var sheet = JsonSerializer.Deserialize<RequirementSheet>(stream, options);
            if (sheet?.Rows is not { Count: > 0 }) throw new InvalidDataException($"The built-in requirements in {name} are empty.");
            if (RegulationLibrary.FindCode(sheet.Code) is not { } place || !string.Equals(place.Name, sheet.Jurisdiction, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The code of the built-in requirements in {name} is not the code of {sheet.Jurisdiction}.");
            sheets.Add(sheet);
        }
        var order = RegulationLibrary.All.Select((j, i) => (j.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);
        return sheets.OrderBy(s => order.GetValueOrDefault(s.Jurisdiction, int.MaxValue)).ToList();
    }
}
