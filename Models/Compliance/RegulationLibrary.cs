using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Models.Compliance;

/// <summary>An agency that regulates something in a jurisdiction: what it covers, its name and its page.</summary>
public sealed record RegulationProgram(string Scope, string Agency, string Url);

/// <summary>A regulation that comes with Olympus: a citation and a public link. <see cref="Key"/> never changes once released: the practice's notes hang on it.</summary>
public sealed record BuiltInRegulation(string Key, string Modality, string Citation, string Title, string? Requirement, string Url);

/// <summary>
/// One jurisdiction (glossary): Federal, a state or the District of Columbia, with its agencies and built-in regulations.
/// <see cref="AgreementState"/> is null for Federal; false means that the NRC licenses the radioactive materials there.
/// </summary>
public sealed record Jurisdiction(string Name, bool? AgreementState, IReadOnlyList<RegulationProgram> Programs, string? Note, IReadOnlyList<BuiltInRegulation> Rules)
{
    /// <summary>The jurisdiction code (glossary): ISO 3166, such as <c>US</c> for a country or <c>US-TX</c> for one of its regions. Never changes once released.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>The code of the jurisdiction whose rules also apply here (<c>US</c> for a state); null for a country or a union of countries.</summary>
    public string? Parent { get; init; }

    /// <summary>The country's name where <see cref="Name"/> is not it (the United States is "Federal" on the Regulations tab); null otherwise.</summary>
    public string? CountryName { get; init; }

    public bool IsFederal => Name == RegulationLibrary.Federal;

    /// <summary>True for a union of countries (the European Union): its rules apply in its members, but no site is in it as its country.</summary>
    public bool IsUnion { get; init; }

    /// <summary>True for a jurisdiction that a site can be in as its country: a code without a dash that is not a union.</summary>
    public bool IsCountry => !IsUnion && Code.IndexOf('-') < 0;

    /// <summary>The name a country picker shows.</summary>
    public string CountryTitle => CountryName ?? Name;

    /// <summary>A state where the NRC, not the state, licenses the radioactive materials that medicine uses: one of its agencies is the NRC.</summary>
    public bool NrcLicensesMedicalUse => !IsFederal && Programs.Any(p => p.Agency == RegulationLibrary.Nrc);
}

/// <summary>
/// The regulations built into Olympus (<c>Regulations/regulations.json</c>, an embedded resource): public citations and links, read only. They show where to
/// look; they are not the text of a regulation and not legal advice. What the practice adds is in <see cref="Regulations"/>.
/// </summary>
public static class RegulationLibrary
{
    public const string ResourceName = "Regulations.regulations.json";

    /// <summary>The jurisdiction of the rules that apply in every state.</summary>
    public const string Federal = "Federal";

    /// <summary>The NRC's name in the built-in data.</summary>
    public const string Nrc = "U.S. Nuclear Regulatory Commission";

    private static readonly Lazy<(DateTime Collected, IReadOnlyList<Jurisdiction> All)> BuiltIn = new(Read);

    /// <summary>The day the built-in citations and links were collected.</summary>
    public static DateTime Collected => BuiltIn.Value.Collected;

    /// <summary>Federal, then the states in <see cref="UsStates.All"/> order.</summary>
    public static IReadOnlyList<Jurisdiction> All => BuiltIn.Value.All;

    public static Jurisdiction? Find(string? name) => All.FirstOrDefault(j => string.Equals(j.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The country of a site whose country is not set.</summary>
    public const string DefaultCountry = "US";

    /// <summary>A jurisdiction by its code (<c>US-TX</c>, any case), or null.</summary>
    public static Jurisdiction? FindCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : All.FirstOrDefault(j => string.Equals(j.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The jurisdictions whose rules apply in <paramref name="code"/>: itself first, then its parent and the parent's parent (a Texas site: Texas, then the United
    /// States; a Bavarian one: Bavaria, Germany, the European Union). Empty for an unknown code.
    /// </summary>
    public static IReadOnlyList<Jurisdiction> Chain(string? code)
    {
        var chain = new List<Jurisdiction>();
        for (var j = FindCode(code); j is not null && !chain.Contains(j); j = FindCode(j.Parent)) chain.Add(j);
        return chain;
    }

    /// <summary>The countries a site can be in, in file order (the United States first).</summary>
    public static IReadOnlyList<Jurisdiction> Countries => All.Where(j => j.IsCountry).ToList();

    /// <summary>The regions of a country (the states of the United States), in file order; empty for a country without regions or an unknown code.</summary>
    public static IReadOnlyList<Jurisdiction> RegionsOf(string? countryCode)
    {
        var country = FindCode(string.IsNullOrWhiteSpace(countryCode) ? DefaultCountry : countryCode);
        return country is null ? [] : All.Where(j => !j.IsCountry && string.Equals(j.Parent, country.Code, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// What the Country box of the Regulations tab offers: every country and union of countries (a code without a dash), the United States first, then by
    /// <see cref="Jurisdiction.CountryTitle"/>.
    /// </summary>
    public static IReadOnlyList<Jurisdiction> National =>
        All.Where(j => j.Code.IndexOf('-') < 0).OrderBy(j => j.Code == DefaultCountry ? 0 : 1).ThenBy(j => j.CountryTitle, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The country (or union) that <paramref name="jurisdiction"/> belongs to: itself for a country, the country of a region; null for an unknown name.</summary>
    public static Jurisdiction? NationalOf(string? jurisdiction) =>
        Find(jurisdiction) is { } j ? FindCode(j.Code.IndexOf('-') is var dash and >= 0 ? j.Code[..dash] : j.Code) : null;

    /// <summary>The jurisdictions of a country's own page set: the country, then its regions (Federal, then the states). Empty for an unknown code.</summary>
    public static IReadOnlyList<Jurisdiction> Within(string? countryCode) =>
        FindCode(countryCode) is { } country ? RegionsOf(country.Code).Prepend(country).ToList() : [];

    /// <summary>
    /// The code of a place given as a country code (null: <see cref="DefaultCountry"/>) and a region name, abbreviation or code ("Texas", "TX", "US-TX"): the
    /// region's code, else the country's when the region is empty, else null (an unknown country, or a region the country does not have).
    /// </summary>
    public static string? CodeFor(string? countryCode, string? region)
    {
        var country = FindCode(string.IsNullOrWhiteSpace(countryCode) ? DefaultCountry : countryCode);
        if (country is null) return null;
        if (string.IsNullOrWhiteSpace(region)) return country.Code;
        return RegionNamed(country.Code, region)?.Code;
    }

    /// <summary>The region of a country by its name, the part of its code after the dash ("TX") or its whole code; null when there is none.</summary>
    public static Jurisdiction? RegionNamed(string? countryCode, string? region)
    {
        var text = UsStates.Normalize(region?.Trim());
        if (string.IsNullOrEmpty(text)) return null;
        return RegionsOf(countryCode).FirstOrDefault(j => string.Equals(j.Name, text, StringComparison.OrdinalIgnoreCase)
                                                          || string.Equals(j.Code, text, StringComparison.OrdinalIgnoreCase)
                                                          || string.Equals(j.Code[(j.Code.IndexOf('-') + 1)..], text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A built-in regulation by its key, with its jurisdiction, or null.</summary>
    public static (Jurisdiction Jurisdiction, BuiltInRegulation Rule)? FindRule(string? key) =>
        All.SelectMany(j => j.Rules, (j, r) => (j, r)).Where(x => x.r.Key == key).Select(x => ((Jurisdiction, BuiltInRegulation)?)(x.j, x.r)).FirstOrDefault();

    /// <summary>The order of the groups on a page: General first, then the modalities as everywhere in Resources.</summary>
    public static IReadOnlyList<string> Modalities { get; } = ModalityGroup.Names.Prepend(ModalityGroup.General).ToArray();

    private sealed record FileShape(DateTime Collected, List<Jurisdiction>? Jurisdictions);

    private static (DateTime, IReadOnlyList<Jurisdiction>) Read()
    {
        using var stream = typeof(RegulationLibrary).Assembly.GetManifestResourceStream(ResourceName) ?? throw new FileNotFoundException(ResourceName);
        var file = JsonSerializer.Deserialize<FileShape>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (file?.Jurisdictions is not { Count: > 0 } all) throw new InvalidDataException("The built-in regulations are empty.");
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var j in all)
            if (string.IsNullOrWhiteSpace(j.Code) || !codes.Add(j.Code)) throw new InvalidDataException($"The built-in jurisdiction {j.Name} has no code of its own.");
        foreach (var j in all)
            if (j.Parent is { } parent && !codes.Contains(parent)) throw new InvalidDataException($"The parent {parent} of {j.Name} is not a built-in jurisdiction.");
        return (file.Collected, all);
    }
}
