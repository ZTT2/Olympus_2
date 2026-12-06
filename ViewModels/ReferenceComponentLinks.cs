using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Link options and names for fields that point at a component catalogue (D116, D117).</summary>
public static class ReferenceComponentLinks
{
    /// <summary>The catalogue entries a link field of <paramref name="target"/> may pick.</summary>
    public static IReadOnlyList<LinkOption> OptionsFor(ReferenceLinkTarget target) =>
        ReferenceComponents.KindOf(target) is { } kind
            ? ReferenceComponents.GetComponents(kind).Where(c => !string.IsNullOrWhiteSpace(c.Uid))
                .Select(c => new LinkOption(c.Uid!, c.DisplayName)).ToList()
            : new List<LinkOption>();

    /// <summary>
    /// The name of the catalogue entry a stored Uid names. A built-in component deleted from this catalogue still shows
    /// its built-in name (D282), not its Uid; null when nothing matches.
    /// </summary>
    public static string? NameOf(ReferenceLinkTarget target, string uid) =>
        ReferenceComponents.KindOf(target) is null
            ? null
            : ReferenceComponents.GetComponentByUid(uid)?.DisplayName
              ?? (BuiltInNames.Value.TryGetValue(uid.Trim(), out var name) ? name : null);

    private static readonly System.Lazy<Dictionary<string, string>> BuiltInNames = new(() =>
        ReferenceComponentSeeder.Load().Components.ToDictionary(ReferenceComponentSeeder.UidOf,
            c => new ReferenceComponent { Kind = c.Kind, Make = c.Make, Model = c.Model }.DisplayName, System.StringComparer.Ordinal));
}
