using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The field sections both reference editors show (the reference model editor and the component editor): Core and Recommended
/// fields up front, Optional ones under More details, grouped by section; and the check of every field before a save. Change
/// tracking and tab switching stay in the model editor.
/// </summary>
public static class ReferenceFieldSections
{
    /// <summary>
    /// Builds the editors of <paramref name="fields"/>: Core and Recommended in the first list, Optional in the second, each grouped
    /// by section. <paramref name="valueOf"/> gives a field's starting value; <paramref name="linksFor"/> the records a link field
    /// may pick, asked once per link target.
    /// </summary>
    public static (IReadOnlyList<ReferenceFieldSection> Sections, IReadOnlyList<ReferenceFieldSection> MoreSections) Build(
        IEnumerable<ReferenceField> fields, Func<ReferenceField, string?> valueOf,
        Func<ReferenceLinkTarget, IReadOnlyList<LinkOption>> linksFor)
    {
        var links = new Dictionary<ReferenceLinkTarget, IReadOnlyList<LinkOption>>();
        IReadOnlyList<LinkOption> Cached(ReferenceLinkTarget target)
        {
            if (!links.TryGetValue(target, out var options)) links[target] = options = linksFor(target);
            return options;
        }

        var all = fields.ToList();
        List<ReferenceFieldSection> Group(Func<ReferenceField, bool> keep) => all.Where(keep).GroupBy(f => f.Section)
            .Select(g => new ReferenceFieldSection(g.Key, g.Select(f => new ReferenceFieldEditor(f, valueOf(f),
                f.Kind == ReferenceFieldKind.Link ? Cached(f.LinkTarget) : null)).ToList()))
            .ToList();

        return (Group(f => f.Tier != ReferenceFieldTier.Optional), Group(f => f.Tier == ReferenceFieldTier.Optional));
    }

    /// <summary>Every field editor of both lists, in the order shown.</summary>
    public static IEnumerable<ReferenceFieldEditor> All(IEnumerable<ReferenceFieldSection> sections, IEnumerable<ReferenceFieldSection> moreSections) =>
        sections.Concat(moreSections).SelectMany(s => s.Fields);

    /// <summary>The messages of every invalid field joined by a space, in the order shown; null when all are valid.</summary>
    public static string? ValidateFields(IEnumerable<ReferenceFieldSection> sections, IEnumerable<ReferenceFieldSection> moreSections)
    {
        var errors = All(sections, moreSections).Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue))
            .Where(e => e is not null).ToList();
        return errors.Count == 0 ? null : string.Join(" ", errors);
    }

    /// <summary>The records of a link target; empty (and logged) when the database cannot list them.</summary>
    public static IReadOnlyList<LinkOption> SafeLinks(Func<ReferenceLinkTarget, string?, IReadOnlyList<LinkOption>> source,
        ReferenceLinkTarget target, string? unitType)
    {
        try
        {
            return source(target, unitType);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn($"Could not list the records for {target} links", e);
            return Array.Empty<LinkOption>();
        }
    }
}
