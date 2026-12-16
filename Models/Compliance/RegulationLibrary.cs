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
    public bool IsFederal => Name == RegulationLibrary.Federal;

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
        return (file.Collected, all);
    }
}
